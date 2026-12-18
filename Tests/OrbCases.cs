using System;
using System.Reflection;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Combat.History;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Orbs;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Orbs;
using RelicLedger.Core;
using RelicLedger.Game;

public static partial class IntegrationSmoke
{
    private static void OrbCases(Harmony harmony)
    {
        var observer = typeof(Tracker).Assembly.GetType("RelicLedger.Game.OrbEffects")!;
        var previous = Tracker.Current;
        var active = Active.Value;
        var ledger = new Ledger("orb-test");
        ledger.BeginFight("orb-fight", "Orbs");
        var source = new RelicSource("1", "RELIC.CRACKED_CORE", "Cracked Core");
        var second = new RelicSource("1", "RELIC.EMOTION_CHIP", "Emotion Chip");
        var orb = Blank<LightningOrb>();
        Set(orb, "<IsMutable>k__BackingField", true);
        Set(orb, "_owner", Blank<MegaCrit.Sts2.Core.Entities.Players.Player>());
        var combat = DispatchProxy.Create<ICombatState, SmokeStateProxy>();
        var history = new CombatHistory();
        var enemy = Blank<Creature>();
        Set(enemy, "_currentHp", 7);
        Set(enemy, "_maxHp", 7);
        Set(enemy, "<Side>k__BackingField", (CombatSide)2);
        void Signal(OrbModel instance, bool evoke, Action? act = null)
        {
            object?[] args = { instance, null };
            AccessTools.Method(observer, evoke ? "BeginEvoke" : "BeginPassive").Invoke(null, args);
            try
            {
                if (evoke) Call(instance, "ActivateEvoke", (object)Array.Empty<Creature>());
                else Call(instance, "ActivatePassive");
                act?.Invoke();
            }
            finally
            {
                AccessTools.Method(observer, "EndEffect").Invoke(null, new object?[] { args[1], null });
            }
        }
        try
        {
            AccessTools.PropertySetter(typeof(Tracker), "Current").Invoke(null, new object[] { ledger });
            AccessTools.Method(observer, "Install").Invoke(null, new object[] { harmony });
            Active.Value = source;
            history.OrbChanneled(combat, orb);
            var queue = Blank<OrbQueue>();
            Call(queue, "AddCapacity", 2);
            Active.Value = null;
            Call(queue, "AddCapacity", 3);
            var channeled = Totals(ledger, source);
            Check(channeled.OrbsChanneled == 1 && channeled.LightningChanneled == 1 &&
                  channeled.OrbSlots == 2 && channeled.FrostChanneled == 0,
                "Orb channel or slot gain was lost or duplicated");
            Signal(orb, false, () => {
                Call(enemy, "LoseHpInternal", 6m, true);
                Call(enemy, "LoseHpInternal", 3m, false);
            });
            Check(Active.Value == null, "Passive leaked after resolution");
            Active.Value = second;
            Signal(orb, false);
            Signal(Blank<FrostOrb>(), true);
            Check(Active.Value == second, "Unowned eviction disturbed incoming channel");
            Active.Value = null;
            Signal(orb, true, () => Call(enemy, "LoseHpInternal", 100m, false));
            var totals = Totals(ledger, source);
            Check(totals.OrbPassives == 1 && totals.OrbsEvoked == 1 &&
                  totals.OrbDamage == 7 && totals.Damage == 7, "Delayed orb ownership, dry run or capped damage");
            Check(Totals(ledger, second).OrbPassives == 1 && Totals(ledger, second).OrbsEvoked == 0,
                "Forced passive was credited to the wrong owner, or unowned eviction was inherited");
            history.OrbChanneled(combat, orb);
            Signal(orb, false);
            Check(Totals(ledger, source) == totals, "Rechanneling retained the previous source");
            Console.WriteLine("PASS: orb ownership, rechanneling, slot deltas, forced passives, evictions and capped damage.");
        }
        finally
        {
            Active.Value = active;
            AccessTools.PropertySetter(typeof(Tracker), "Current").Invoke(null, new object?[] { previous });
        }
    }
}
