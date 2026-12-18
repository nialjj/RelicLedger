using System;
using System.Threading;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.FoolArrows;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Models.Relics;
using RelicLedger.Core;

namespace RelicLedger.Game;

/// <summary>Observe Aim actually spent by an attack and dislodges that trigger Twine.</summary>
internal static class FoolEffects
{
    private static readonly AsyncLocal<AimPower?> Spending = new();

    internal static void Install(Harmony harmony)
    {
        HarmonyMethod Patch(string name) => new(typeof(FoolEffects), name);
        harmony.Patch(AccessTools.DeclaredMethod(typeof(AimPower), nameof(AimPower.AfterAttack)),
            prefix: Patch(nameof(BeginAttackCost)), finalizer: Patch(nameof(Restore)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(Twine), nameof(Twine.AfterArrowDislodged)),
            postfix: Patch(nameof(AfterDislodge)));
    }

    // The game decides which attacks qualify. A preview, a multi-hit animation or
    // removal of unspent Aim on combat cleanup is not a separate expenditure.
    private static void BeginAttackCost(AimPower __instance, out AimPower? __state)
    {
        __state = Spending.Value;
        Spending.Value = __instance;
    }

    private static Exception? Restore(Exception? __exception, AimPower? __state)
    {
        Spending.Value = __state;
        return __exception;
    }

    // Called under Tracker.Gate while the old stack shares are still available.
    internal static void ObservePowerChange(PowerModel power, int before, int after)
    {
        if (before <= 0 || after >= before || !ReferenceEquals(Spending.Value, power)) return;
        decimal remaining = before - Math.Max(0, after);
        var spent = remaining;
        foreach (var (source, stacks) in EventPatches.PowerShares(power))
        {
            var share = Math.Min(remaining, AttributionMath.Proportion(stacks, before, spent));
            Tracker.Record(source, Metric.AimSpent, share);
            remaining -= share;
        }
    }

    private static void AfterDislodge(Twine __instance, ArrowSlot arrow, bool __runOriginal)
    {
        // Twine reacts only to its owner's dislodged arrows. Its block and the HP
        // that block saves are measured independently by the normal observers.
        if (!__runOriginal || arrow == null || arrow.owner != __instance.Owner) return;
        Tracker.Record(Tracker.Source(__instance), Metric.ArrowDislodges, 1);
    }
}
