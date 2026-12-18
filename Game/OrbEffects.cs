using System;
using System.Runtime.CompilerServices;
using System.Threading;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat.History;
using MegaCrit.Sts2.Core.Entities.Orbs;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Orbs;
using MegaCrit.Sts2.Core.Models.Relics;
using RelicLedger.Core;

namespace RelicLedger.Game;

/// <summary>Keep ownership on each successfully channeled, mutable orb, never on a slot.</summary>
internal static class OrbEffects
{
    private static readonly ConditionalWeakTable<OrbModel, RelicSource> Origins = new();

    // TriggerPassive invokes the concrete Passive once per resolved trigger. A
    // relic that grants an extra trigger gets just that invocation's effects.
    private sealed class Series
    {
        internal Series(OrbModel orb) => Orb = orb;
        internal readonly OrbModel Orb;
        internal int Next;
        internal int ExtraIndex = -1;
        internal RelicSource? Extra;
    }

    private static readonly AsyncLocal<Series?> Passives = new();

    internal static void Install(Harmony harmony)
    {
        HarmonyMethod? Method(string? name) => name == null ? null : new HarmonyMethod(typeof(OrbEffects), name);
        void Patch(Type type, string name, string? before = null, string? after = null, string? restore = null)
        {
            var method = AccessTools.DeclaredMethod(type, name) ?? throw new MissingMethodException(type.FullName, name);
            harmony.Patch(method, prefix: Method(before), postfix: Method(after), finalizer: Method(restore));
        }

        Patch(typeof(CombatHistory), "OrbChanneled", after: nameof(Channeled));
        Patch(typeof(OrbQueue), "AddCapacity", nameof(BeforeCapacity), nameof(AfterCapacity));
        Patch(typeof(OrbModel), "TriggerPassive", nameof(StartSeries), restore: nameof(EndSeries));
        Patch(typeof(GoldPlatedCables), "ModifyOrbPassiveTriggerCounts", after: nameof(ExtraTrigger));
        Patch(typeof(OrbModel), "ActivatePassive", after: nameof(PassiveActivated));
        Patch(typeof(OrbModel), "ActivateEvoke", after: nameof(EvokeActivated));
        foreach (var orb in new[] { typeof(LightningOrb), typeof(FrostOrb), typeof(PlasmaOrb), typeof(DarkOrb), typeof(GlassOrb) })
        {
            Patch(orb, "Passive", nameof(BeginPassive), restore: nameof(EndEffect));
            Patch(orb, "Evoke", nameof(BeginEvoke), restore: nameof(EndEffect));
        }
    }

    private static void BeforeCapacity(OrbQueue __instance, out int __state) => __state = __instance.Capacity;

    private static void AfterCapacity(OrbQueue __instance, int __state, bool __runOriginal)
    {
        if (__runOriginal && EffectScopes.Current is { } source)
            Tracker.Record(source, Metric.OrbSlots, __instance.Capacity - __state);
    }

    // The command writes this history entry only after TryEnqueue succeeds.
    // Rechanneling the same object must also clear any former owner.
    private static void Channeled(OrbModel __1, bool __runOriginal)
    {
        if (!__runOriginal || __1 == null) return;
        Origins.Remove(__1);
        if (EffectScopes.Current is not { } source) return;
        Origins.AddOrUpdate(__1, source);
        Tracker.Record(source, Metric.OrbsChanneled, 1);
        Metric? element = __1 switch
        {
            LightningOrb => Metric.LightningChanneled,
            FrostOrb => Metric.FrostChanneled,
            DarkOrb => Metric.DarkChanneled,
            PlasmaOrb => Metric.PlasmaChanneled,
            GlassOrb => Metric.GlassChanneled,
            _ => null
        };
        if (element.HasValue) Tracker.Record(source, element.Value, 1);
    }

    private static void StartSeries(OrbModel __instance, out Series? __state)
    {
        __state = Passives.Value;
        Passives.Value = new Series(__instance);
    }

    private static Exception? EndSeries(Series? __state, Exception? __exception)
    {
        Passives.Value = __state;
        return __exception;
    }

    private static void ExtraTrigger(GoldPlatedCables __instance, OrbModel __0, int __1, int __result, bool __runOriginal)
    {
        if (!__runOriginal || __result <= __1 || Passives.Value is not { } series || series.Orb != __0) return;
        series.ExtraIndex = __1;
        series.Extra = Tracker.Source(__instance);
    }

    private static void BeginPassive(OrbModel __instance, out EffectScopes.Scope __state)
    {
        // An explicit forced trigger (Emotion Chip) supersedes the channeling
        // relic. A repeat from Gold-Plated Cables supersedes both, once.
        Origins.TryGetValue(__instance, out var origin);
        var source = EffectScopes.Current ?? origin;
        if (Passives.Value is { } series && series.Orb == __instance && series.Next++ == series.ExtraIndex)
            source = series.Extra;
        __state = EffectScopes.EnterOrb(source);
    }

    private static void BeginEvoke(OrbModel __instance, out EffectScopes.Scope __state)
    {
        // A full queue can evict a card-created orb while a relic is channeling.
        // The incoming relic did not create that orb and should not inherit it.
        Origins.TryGetValue(__instance, out var source);
        __state = EffectScopes.EnterOrb(source);
    }

    private static Exception? EndEffect(EffectScopes.Scope __state, Exception? __exception)
        => EffectScopes.Restore(__exception, __state);

    // Activation signals exclude attempts skipped by e.g. Glass's no-target check.
    private static void PassiveActivated(bool __runOriginal)
    {
        if (__runOriginal) Tracker.Record(EffectScopes.CurrentOrb, Metric.OrbPassives, 1);
    }

    private static void EvokeActivated(bool __runOriginal)
    {
        if (__runOriginal) Tracker.Record(EffectScopes.CurrentOrb, Metric.OrbsEvoked, 1);
    }
}
