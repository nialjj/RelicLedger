using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.RestSite;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Modifiers;
using MegaCrit.Sts2.Core.Models.Relics;
using MegaCrit.Sts2.Core.Runs;
using RelicLedger.Core;
using RelicLedger.Game;

public static partial class IntegrationSmoke
{
    private static readonly RelicSource PillowSource = new("0", "REGAL_PILLOW", "Regal Pillow");

    // RelicModel's static initializer requires Godot. Supply the same +15 callback
    // through a test listener, without constructing the native relic inventory.
    private sealed class CampListener : PowerModel
    {
        public Player? Beneficiary;
        public override MegaCrit.Sts2.Core.Entities.Powers.PowerType Type => default;
        public override MegaCrit.Sts2.Core.Entities.Powers.PowerStackType StackType => default;
        public override decimal ModifyRestSiteHealAmount(Creature creature, decimal amount)
        {
            var result = creature.Player == Beneficiary ? amount + 15m : amount;
            AccessTools.Method(typeof(RestHealing), "ObserveBonus").Invoke(null,
                new object[] { Blank<RegalPillow>(), creature, amount, result, true });
            return result;
        }
    }

    private static bool ResolvePillow(RelicModel relic, ref RelicSource? __result)
    {
        if (relic is not RegalPillow) return true;
        __result = PillowSource;
        return false;
    }

    private static bool RestCommand(Creature creature, decimal amount, ref Task __result)
    {
        // Keep actual HP mutation, skip native audio, animation and the reward UI.
        Call(creature, "HealInternal", amount);
        __result = Task.FromCanceled(new CancellationToken(true));
        return false;
    }

    private static void RestHealingCases()
    {
        var previous = Tracker.Current;
        var priorSource = Active.Value;
        var current = AccessTools.PropertySetter(typeof(Tracker), "Current");
        var ledger = new Ledger("rest");
        var owner = Blank<Player>();
        var hero = Blank<Creature>();
        Set(hero, "<Player>k__BackingField", owner);
        Set(hero, "<Side>k__BackingField", (CombatSide)1);
        Set(hero, "_powers", new List<PowerModel>());
        Set(hero, "_maxHp", 80);
        Set(owner, "<Creature>k__BackingField", hero);
        var run = DispatchProxy.Create<IRunState, SmokeStateProxy>();
        Set(owner, "_runState", run);
        var hooks = (SmokeStateProxy)(object)run;
        var pillow = Blank<CampListener>();
        pillow.Beneficiary = owner;
        hooks.Listeners = new AbstractModel[] { pillow };
        var harness = new Harmony("RelicLedger.rest-test");
        void Rest(int hp, bool mimicked = false)
        {
            Set(hero, "_currentHp", hp);
            var task = HealRestSiteOption.ExecuteRestSiteHeal(owner, mimicked);
            if (task.IsFaulted) throw task.Exception!;
            Check(task.IsCanceled, "Rest command did not reach test boundary");
        }
        try
        {
            harness.Patch(AccessTools.Method(typeof(Tracker), nameof(Tracker.Source)),
                prefix: new HarmonyMethod(typeof(IntegrationSmoke), nameof(ResolvePillow)));
            harness.Patch(AccessTools.Method(typeof(CreatureCmd), nameof(CreatureCmd.Heal)),
                prefix: new HarmonyMethod(typeof(IntegrationSmoke), nameof(RestCommand)));
            current.Invoke(null, new object[] { ledger });
            Active.Value = null;
            for (var i = 0; i < 10; i++)
                Check(HealRestSiteOption.GetHealAmount(owner) == 39m, "Rest preview changed");
            Check(ledger.Snapshot().Relics.Count == 0, "Previews credited Regal Pillow");
            Rest(28);
            var captured = Totals(ledger, PillowSource);
            Check(hero.CurrentHp == 67 && captured.Healing == 15 && captured.HealingMeasured == 15 &&
                captured.HealingOffered == 15, "Base rest was credited as a relic bonus");
            Rest(51, true);
            Rest(72);
            Rest(80);
            Set(hero, "_maxHp", 83);
            Rest(55);
            var capped = Totals(ledger, PillowSource);
            Check(hero.CurrentHp == 83 && capped.Healing == 24 && capped.HealingMeasured == 24 &&
                capped.HealingOffered == 75, "Capped, mimicked or fractional rest miscounted");
            Set(hero, "_currentHp", 40);
            Call(hero, "HealInternal", 39.9m);
            hooks.Listeners = new AbstractModel[] { pillow, Blank<NightTerrors>() };
            Rest(30);
            pillow.Beneficiary = Blank<Player>();
            hooks.Listeners = new AbstractModel[] { pillow };
            Rest(30);
            Check(hero.CurrentHp == 54 && Totals(ledger, PillowSource) == capped,
                "Replaced, unrelated or another player's rest credited");
            System.Console.WriteLine("PASS: Regal Pillow rest previews, base and capped healing, mimicked rests and owner isolation.");
        }
        finally
        {
            harness.UnpatchAll(harness.Id);
            Active.Value = priorSource;
            current.Invoke(null, new object?[] { previous });
        }
    }
}
