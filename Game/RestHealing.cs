using System;
using System.Threading;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.RestSite;
using MegaCrit.Sts2.Core.Models.Relics;
using RelicLedger.Core;

namespace RelicLedger.Game;

/// <summary>Regal Pillow changes the camp's single heal before the relic flashes.</summary>
public static class RestHealing
{
    private sealed class Rest
    {
        public Rest(Player player) => Player = player;
        public readonly Player Player;
        public RelicSource? Source;
        public decimal Base;
        public decimal Total;
    }

    private static readonly AsyncLocal<Rest?> Active = new();

    public static void Install(Harmony harmony)
    {
        HarmonyMethod Patch(string method) => new(typeof(RestHealing), method);
        harmony.Patch(AccessTools.DeclaredMethod(typeof(HealRestSiteOption), nameof(HealRestSiteOption.ExecuteRestSiteHeal)),
            prefix: Patch(nameof(Begin)), finalizer: Patch(nameof(Restore)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(RegalPillow), nameof(RegalPillow.ModifyRestSiteHealAmount)),
            postfix: Patch(nameof(ObserveBonus)));
    }

    private static void Begin(Player player, out Rest? __state)
    {
        __state = Active.Value;
        Active.Value = new Rest(player);
    }

    private static Exception? Restore(Exception? __exception, Rest? __state)
    {
        Active.Value = __state;
        return __exception;
    }

    private static void ObserveBonus(RegalPillow __instance, Creature creature, decimal amount,
        decimal __result, bool __runOriginal)
    {
        // GetHealAmount is also called by previews. Only the execution path owns a rest.
        if (!__runOriginal || Active.Value is not { } rest || rest.Player != creature.Player || __result <= amount) return;
        if (Tracker.Source(__instance) is not { } source) return;
        if (rest.Source != source || rest.Total != amount) rest.Base = amount;
        rest.Source = source;
        rest.Total = __result;
    }

    internal static RelicSource? TakeBonus(Creature target, decimal amount, ref decimal offered, ref decimal gained)
    {
        if (Active.Value is not { Source: { } source } rest || rest.Player != target.Player) return null;
        rest.Source = null;
        // A later modifier such as Night Terrors can replace the entire offer.
        if (rest.Total != amount) return null;
        decimal baseline = Math.Max(0m, decimal.Truncate(rest.Base));
        offered = Math.Max(0m, offered - baseline);
        gained = Math.Clamp(gained - baseline, 0m, offered);
        return source;
    }
}
