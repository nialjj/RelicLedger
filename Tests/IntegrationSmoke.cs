// Standalone managed-game smoke test; run Tests/IntegrationSmoke.ps1 while the game is closed.
// Does not initialize Godot, edit game files, or open user saves.
using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Threading;
using System.Threading.Tasks;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.ValueProps;
using RelicLedger.Core;
using RelicLedger.Game;

internal static class SmokeBootstrap
{
    [ModuleInitializer]
    internal static void Initialize() => AssemblyLoadContext.Default.LoadFromAssemblyPath(
        Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location)!, "RelicLedger.dll"));
}

public sealed class SmokePower : PowerModel
{
    public decimal DrawBonus;
    public override decimal ModifyHandDraw(Player player,decimal amount) => amount + DrawBonus;
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;
    public override decimal ModifyDamageAdditive(Creature? target, decimal amount, ValueProp props, Creature? dealer, CardModel? cardSource, CardPlay? cardPlay) => 1;
    public override decimal ModifyBlockAdditive(Creature target, decimal block, ValueProp props, CardModel? cardSource, CardPlay? cardPlay) => 1;
    public override decimal ModifyHpLostAfterOsty(Creature target, decimal amount, ValueProp props, Creature? dealer, CardModel? cardSource, DamagePreviewTiming timing) => Math.Max(0, amount - 1);
    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<RelicSource?> BeforeProbe(Task gate)
    {
        await gate;
        return IntegrationSmoke.Active.Value;
    }
}

public class SmokeStateProxy : DispatchProxy
{
    public AbstractModel[] Listeners = Array.Empty<AbstractModel>();
    public IRunState? Run;
    protected override object? Invoke(MethodInfo? method, object?[]? args)
    {
        if (method!.Name == "IterateHookListeners") return Listeners;
        if (method.Name == "get_RunState") return Run;
        if (method.ReturnType == typeof(IReadOnlyList<Creature>)) return Array.Empty<Creature>();
        if (method.ReturnType == typeof(IReadOnlyList<Player>)) return Array.Empty<Player>();
        return method.ReturnType.IsValueType ? Activator.CreateInstance(method.ReturnType) : null;
    }
}

public static partial class IntegrationSmoke
{
    private static readonly Type Scopes = typeof(Tracker).Assembly.GetType("RelicLedger.Game.EffectScopes")!;
    public static AsyncLocal<RelicSource?> Active => (AsyncLocal<RelicSource?>)AccessTools.Field(Scopes, "Active").GetValue(null)!;
    private static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
    private static bool ConsoleLog(string message) { Console.WriteLine(message); return false; }
    private static bool UseCombatEffects(ref bool __result) { __result = false; return false; }
    private static T Blank<T>() where T : class => (T)RuntimeHelpers.GetUninitializedObject(typeof(T));
    private static void Set(object obj, string field, object value) => AccessTools.Field(obj.GetType(), field).SetValue(obj, value);
    private static object? Call(object obj, string method, params object[] args) => AccessTools.Method(obj.GetType(), method).Invoke(obj, args);
    private static object? Observer(string method, params object?[] args) => AccessTools.Method(typeof(EventPatches), method).Invoke(null, args);
    private static MetricTotals Totals(Ledger ledger, RelicSource source) => ledger.Snapshot().Relics.Single(x => x.Source == source).Totals;

    private static void NumericObservers(Ledger ledger, RelicSource source, Creature enemy, Creature ally)
    {
        new Harmony("RelicLedger.integration-smoke").Patch(AccessTools.PropertyGetter(typeof(CombatManager), "ShouldSkipCombatEffect"),
            prefix: new HarmonyMethod(typeof(IntegrationSmoke), "UseCombatEffects"));
        EventPatches.ResetCombat();
        var power = Blank<SmokePower>();
        Set(power, "_amount", 1);
        EventPatches.ObservePower(power, 0, 1, source);
        var run = DispatchProxy.Create<IRunState, SmokeStateProxy>();
        ((SmokeStateProxy)(object)run).Listeners = new AbstractModel[] { power };
        var combat = DispatchProxy.Create<ICombatState, SmokeStateProxy>();
        ((SmokeStateProxy)(object)combat).Listeners = new AbstractModel[] { power };
        ((SmokeStateProxy)(object)combat).Run = run;
        var before = Totals(ledger, source);
        var priorDamage = new object?[] { null };
        Observer("DamagePrefix", priorDamage);
        try
        {
            Active.Value = null;
            Set(enemy, "_currentHp", 4);
            var apply = new DamageResult(enemy, (ValueProp)0);
            AccessTools.PropertySetter(typeof(DamageResult), "UnblockedDamage").Invoke(apply, new object[] { 10 });
            var results = new DamageResults { original = apply };
            var modify = AccessTools.Method(typeof(Hook), "ModifyDamage");
            var args = new object?[] { run, combat, enemy, ally, 9m, (ValueProp)0, null, null, ModifyDamageHookType.All, CardPreviewMode.Normal, null };
            Check((decimal)modify.Invoke(null, args)! == 10, "Real preview modifier return incorrect");
            Observer("ApplyPrefix", results);
            Check(Totals(ledger, source).BonusDamage == before.BonusDamage, "Preview damage credited");
            args[9] = CardPreviewMode.None;
            Check((decimal)modify.Invoke(null, args)! == 10, "Real damage modifier return incorrect");
            Observer("ApplyPrefix", results);
            Check(Totals(ledger, source).BonusDamage - before.BonusDamage == 0.4m, "Bonus damage did not cap at actual available HP");
            var priorBlock = new object?[] { ally, null };
            Observer("BlockPrefix", priorBlock);
            try
            {
                var blockArgs = new object?[] { combat, ally, 7m, (ValueProp)0, null, null, null };
                Check((decimal)AccessTools.Method(typeof(Hook), "ModifyBlock").Invoke(null, blockArgs)! == 8, "Real block modifier return incorrect");
                AccessTools.PropertySetter(typeof(Creature), "Block").Invoke(ally, new object[] { 8 });
            }
            finally { Observer("BlockFinalizer", null, priorBlock[1]); }
            Check(Totals(ledger, source).BlockGained - before.BlockGained == 1, "Power-derived bonus block was not attributed");
            Call(ally, "DamageBlockInternal", 7m, (ValueProp)0, false);
            Check(Totals(ledger, source).HealthSaved == before.HealthSaved, "Bonus block spent before base block");
            Call(ally, "DamageBlockInternal", 1m, (ValueProp)0, false);
            Check(Totals(ledger, source).HealthSaved == before.HealthSaved + 1, "Final bonus block never spent");
            AccessTools.PropertySetter(typeof(Creature), "Block").Invoke(ally, new object[] { 0 });
            var getResults = AccessTools.Method(typeof(CreatureCmd), "GetDamageResults");
            var lossArgs = new object?[] { run, combat, ally, 5m, (ValueProp)0, enemy, null, DamagePreviewTiming.None };
            var discarded = (DamageResults)getResults.Invoke(null, lossArgs)!;
            var committed = (DamageResults)getResults.Invoke(null, lossArgs)!;
            Check(discarded.original.UnblockedDamage == 4 && committed.original.UnblockedDamage == 4, "Real reducer return incorrect");
            Check(Totals(ledger, source).DamageReduced == before.DamageReduced, "Uncommitted reduction calculation credited");
            Observer("ApplyPrefix", committed);
            Check(Totals(ledger, source).DamageReduced - before.DamageReduced == 1, "Duplicate reduction calculations counted more than once");
            Observer("ApplyPrefix", committed);
            Check(Totals(ledger, source).DamageReduced - before.DamageReduced == 1, "A committed reduction was credited twice");
        }
        finally { Observer("DamageFinalizer", null, priorDamage[0]); }
    }
    private static void MixedPlating(Ledger ledger, Creature ally)
    {
        var gorget = new RelicSource("0", "RELIC.GORGET", "Gorget");
        var plating = Blank<MegaCrit.Sts2.Core.Models.Powers.PlatingPower>();
        Set(plating, "<IsMutable>k__BackingField", true);
        Set(plating, "_owner", ally);
        EventPatches.ObservePower(plating, 0, 4, gorget);
        EventPatches.ObservePower(plating, 4, 8, null);
        EventPatches.ObservePower(plating, 8, 7, null);
        Check(EventPatches.PowerSource(plating) == null, "Mixed Plating cannot have an exclusive source");
        var block = AccessTools.PropertySetter(typeof(Creature), "Block");
        Active.Value = null;
        block.Invoke(ally, new object[] { 0 });
        var args = new object?[] { plating, null };
        AccessTools.Method(Scopes, "RelicPrefix").Invoke(null, args);
        try
        {
            // A nested event grants its own block in the middle of a mixed
            // callback. The Plating share belongs only to the following grant.
            var inner = new object?[] { null };
            AccessTools.Method(Scopes, "ClearPrefix").Invoke(null, inner);
            try { block.Invoke(ally, new object[] { 10 }); }
            finally { AccessTools.Method(Scopes, "Restore").Invoke(null, new[] { null, inner[0] }); }
            block.Invoke(ally, new object[] { 17 });
        }
        finally { AccessTools.Method(Scopes, "Restore").Invoke(null, new[] { null, args[1] }); }
        Call(ally, "DamageBlockInternal", 16m, (ValueProp)0, false);
        block.Invoke(ally, new object[] { 3 });
        Check(Totals(ledger, gorget).BlockGained == 3.5m && Totals(ledger, gorget).HealthSaved == 3m,
            "Mixed Plating was not split or escaped its scope");
        block.Invoke(ally, new object[] { 0 });
    }

    private static string Result(MethodInfo method, object?[] args)
    {
        try { return "value:" + method.Invoke(null, args); }
        catch (TargetInvocationException ex) { return "exception:" + ex.InnerException!.GetType().FullName; }
    }

    public static void Main()
    {
        var enemy = Blank<Creature>();
        Set(enemy, "_currentHp", 20); Set(enemy, "_maxHp", 30); Set(enemy, "<Side>k__BackingField", (CombatSide)2);
        Set(enemy, "_powers", new List<PowerModel>());
        var ally = Blank<Creature>();
        Set(ally, "_currentHp", 5); Set(ally, "_maxHp", 10); Set(ally, "<Side>k__BackingField", (CombatSide)1);
        Set(ally, "<Player>k__BackingField", Blank<Player>()); Set(ally, "_powers", new List<PowerModel>());

        // Real hook methods run before and after transpiling, with empty contexts.
        var hookCases = new[]
        {
            (AccessTools.Method(typeof(Hook), "ModifyHandDraw"), new object?[] { null, ally.Player, 5m, null }),
            (AccessTools.Method(typeof(Hook), "ModifyBlock"), new object?[] { null, ally, 7m, (ValueProp)0, null, null, null }),
            (AccessTools.Method(typeof(Hook), "ModifyDamageInternal"), new object?[] { null, null, enemy, ally, 9m, (ValueProp)0, null, null, (ModifyDamageHookType)0, null }),
            (AccessTools.Method(typeof(Hook), "ModifyHpLost"), new object?[] { null, null, ally, 11m, (ValueProp)0, enemy, null, (DamagePreviewTiming)0, (HpLossHookPhase)0, null })
        };
        var baseline = hookCases.Select(c => Result(c.Item1, c.Item2)).ToArray();
        var harmony = new Harmony("RelicLedger.integration-smoke");
        try
        {
            // GD.Print requires Godot's native interop table. Route only this test
            // process's diagnostics to the console before invoking installation.
            harmony.Patch(AccessTools.Method(typeof(Tracker), "Log"), prefix: new HarmonyMethod(typeof(IntegrationSmoke), "ConsoleLog"));
            EventPatches.Install(harmony);
            WalletGold.Install(harmony);
            MerchantGold.Install(harmony);
            RestHealing.Install(harmony);
            Tracker.Install(harmony);
            RelicHover.Install(harmony);
            Check(harmony.GetPatchedMethods().Any(method =>
                    method.DeclaringType == typeof(MegaCrit.Sts2.Core.Nodes.HoverTips.NHoverTipSet)
                    && method.Name == "Init"),
                "Missing inventory tooltip patch");
            Check(harmony.GetPatchedMethods().Any(method =>
                    method.DeclaringType == typeof(MegaCrit.Sts2.Core.Nodes.Screens.InspectScreens.NInspectRelicScreen)
                    && method.Name == "UpdateRelicDisplay"),
                "Missing relic inspection patch");
            var scopes = (int)AccessTools.Method(Scopes, "Install").Invoke(null, new object[] { harmony })!;
            Check(scopes > 0, "No effect scopes installed");
            for (var i = 0; i < hookCases.Length; i++)
                Check(Result(hookCases[i].Item1, hookCases[i].Item2) == baseline[i], "Hook behavior changed: " + hookCases[i].Item1.Name);

            var ledger = new Ledger("integration-smoke");
            ledger.BeginFight("test", "Managed smoke");
            AccessTools.PropertySetter(typeof(Tracker), "Current").Invoke(null, new object[] { ledger });
            var source = new RelicSource("0", "TEST.RELIC", "Test relic");
            Active.Value = source;
            var dry = (HpLossResult)Call(enemy, "LoseHpInternal", 7m, true)!;
            Check(enemy.CurrentHp == 20 && dry.hpLost == 7, "Dry-run damage changed game state/result");
            Call(enemy, "LoseHpInternal", 100m, false);
            Check(enemy.CurrentHp == 0, "Damage mutation failed");
            Call(ally, "HealInternal", 100m);
            Check(ally.CurrentHp == 10, "Healing failed to cap at max HP");
            AccessTools.PropertySetter(typeof(Creature), "Block").Invoke(ally, new object[] { 12 });
            var stopped = (decimal)Call(ally, "DamageBlockInternal", 5m, (ValueProp)0, false)!;
            Check(stopped == 5 && ally.Block == 7, "Block mutation changed");
            Call(ally, "DamageBlockInternal", 3m, (ValueProp)0, true);
            Check(ally.Block == 7, "Dry-run block mutated");
            AccessTools.PropertySetter(typeof(Creature), "Block").Invoke(ally, new object[] { 0 });
            try
            {
                AccessTools.PropertySetter(typeof(Creature), "Block").Invoke(ally, new object[] { -1 });
                throw new Exception("Original block exception was swallowed");
            }
            catch (TargetInvocationException ex) when (ex.InnerException is ArgumentException) { }
            var totals = ledger.Snapshot().Relics.Single(x => x.Source == source).Totals;
            Check(totals.Damage == 20 && totals.Healing == 5 && totals.BlockGained == 12 && totals.HealthSaved == 5,
                $"Resolved totals incorrect: damage={totals.Damage}, heal={totals.Healing}, block={totals.BlockGained}, saved={totals.HealthSaved}");

            // Exercise the actual scope prefix on a delayed power from the built mod.
            var power = Blank<SmokePower>();
            EventPatches.ObservePower(power, 0, 3, source);
            Check(EventPatches.PowerSource(power) == source, "Exclusive power source unavailable");
            harmony.Patch(AccessTools.Method(typeof(SmokePower), "BeforeProbe"),
                prefix: new HarmonyMethod(Scopes, "RelicPrefix"), finalizer: new HarmonyMethod(Scopes, "Restore"));
            var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            Active.Value = null;
            var pending = power.BeforeProbe(gate.Task);
            Check(Active.Value == null, "Scope leaked into its caller");
            gate.SetResult(true);
            Check(pending.GetAwaiter().GetResult() == source, "Exclusive power source lost across await");
            EventPatches.ObservePower(power, 3, 5, null);
            Check(EventPatches.PowerSource(power) == null, "Mixed stacks incorrectly attributed");
            Check(power.BeforeProbe(Task.CompletedTask).GetAwaiter().GetResult() == null, "Mixed power scope attributed");
            Check(Active.Value == null, "Scope was not restored");
            NumericObservers(ledger, source, enemy, ally);
            MixedPlating(ledger, ally);
            FoolCases(harmony, ally);
            DrawCases(ledger, source, ally.Player!);
            ExtraDamageCases(ledger, source, enemy, ally);
            MerchantCases();
            OrbCases(harmony);
            CharacterCases(harmony);
            WalletCases();
            EfficiencyCases();
            RestHealingCases();
            CheckpointCases.Run();
            Console.WriteLine($"PASS: {scopes} model scopes installed; all event patches/transpilers installed; four hook results preserved; real HP/heal/block/dry-run/exception observers validated; async power/mixed-stack checks passed; numeric bonus damage, preview exclusion, bonus block and duplicate reducer regressions passed.");
        }
        finally
        {
            Active.Value = null;
            AccessTools.PropertySetter(typeof(Tracker), "Current").Invoke(null, new object?[] { null });
            harmony.UnpatchAll("RelicLedger.integration-smoke");
        }
    }
}
