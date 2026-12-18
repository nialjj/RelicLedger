using System;
using System.Threading.Tasks;
using HarmonyLib;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Commands.Builders;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.ValueProps;
using RelicLedger.Core;
using RelicLedger.Game;

public static partial class IntegrationSmoke
{
    // Skip the native UI and audio portion of PowerCmd. Preserve the real attack
    // callbacks, their chosen cost and the underlying power mutation.
    private static bool ResolveAim(PowerModel power, decimal offset, ref Task<int> __result)
    {
        if (power is not AimPower) return true;
        __result = ApplyAfterAwait();
        return false;

        async Task<int> ApplyAfterAwait()
        {
            await Task.Yield();
            int remaining = Math.Max(0, power.Amount + (int)offset);
            Call(power, "SetAmount", remaining, true);
            return remaining;
        }
    }

    private static void FoolCases(Harmony harmony, Creature hero)
    {
        var impl = typeof(Tracker).Assembly.GetType("RelicLedger.Game.FoolEffects")!;
        AccessTools.Method(impl, "Install").Invoke(null, new object[] { harmony });
        var harness = new Harmony("RelicLedger.fool-test");
        var prior = Active.Value;
        var ledger = Tracker.Current!;
        var bow = new RelicSource("0", "RELIC.SONG_BOW", "Song Bow");
        var knife = new RelicSource("0", "RELIC.WHITTLING_KNIFE", "Whittling Knife");
        var aim = Blank<AimPower>();
        Set(aim, "<IsMutable>k__BackingField", true);
        Set(aim, "_owner", hero);
        Set(aim, "_internalData", Call(aim, "InitInternalData")!);
        void Grant(RelicSource? relic, int count)
        {
            Active.Value = relic;
            Call(aim, "SetAmount", aim.Amount + count, true);
            Active.Value = null;
        }
        void Attack(ValueProp props)
        {
            var command = Blank<AttackCommand>();
            Set(command, "<Attacker>k__BackingField", hero);
            Set(command, "<DamageProps>k__BackingField", props);
            aim.BeforeAttack(command).GetAwaiter().GetResult();
            aim.AfterAttack(null!, command).GetAwaiter().GetResult();
        }
        try
        {
            harness.Patch(AccessTools.Method(typeof(PowerCmd), nameof(PowerCmd.ModifyAmount)),
                prefix: new HarmonyMethod(typeof(IntegrationSmoke), nameof(ResolveAim)));
            Grant(bow, 6);
            Grant(knife, 5);
            Grant(null, 3);
            Attack(ValueProp.Move);
            Check(aim.Amount == 14 && Totals(ledger, bow).AimSpent == 0, "Ordinary hit spent Aim");
            Attack(ValueProp.Move | ValueProp.FromArrow);
            Check(aim.Amount == 0 && Totals(ledger, bow).Aim == 6 && Totals(ledger, bow).AimSpent == 6 &&
                Totals(ledger, knife).Aim == 5 && Totals(ledger, knife).AimSpent == 5,
                "Mixed Aim attributed another source's stacks");
            Grant(knife, 5);
            Grant(null, -5);
            Check(Totals(ledger, knife).Aim == 10 && Totals(ledger, knife).AimSpent == 5,
                "Unspent Aim removal counted as an arrow cost");
            Console.WriteLine("PASS: Fool Aim gains, ordinary attacks, shared arrow costs and unspent stacks.");
        }
        finally
        {
            harness.UnpatchAll(harness.Id);
            Active.Value = prior;
        }
    }
}
