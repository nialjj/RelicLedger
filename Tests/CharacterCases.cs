using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Combat.History;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Cards;
using MegaCrit.Sts2.Core.Models.Relics;
using MegaCrit.Sts2.Core.Runs;
using RelicLedger.Core;
using RelicLedger.Game;

public static partial class IntegrationSmoke
{
    private static bool SkipForgeVisuals() => false;

    private static void CharacterCases(Harmony harmony)
    {
        var observer = typeof(Tracker).Assembly.GetType("RelicLedger.Game.CharacterEffects")!;
        var previous = Tracker.Current;
        var active = Active.Value;
        var ledger = new Ledger("character-test");
        ledger.BeginFight("first", "First fight");
        var stars = new RelicSource("1", "RELIC.DIVINE_RIGHT", "Divine Right");
        var forge = new RelicSource("1", "RELIC.FENCING_MANUAL", "Fencing Manual");
        var osty = new RelicSource("1", "RELIC.BOUND_PHYLACTERY", "Bound Phylactery");
        var shivs = new RelicSource("1", "RELIC.NINJA_SCROLL", "Ninja Scroll");
        var combat = DispatchProxy.Create<ICombatState, SmokeStateProxy>();
        ((SmokeStateProxy)(object)combat).Run = DispatchProxy.Create<IRunState, SmokeStateProxy>();
        var history = new CombatHistory();
        var player = Blank<Player>();
        var state = Blank<PlayerCombatState>();
        var hand = new CardPile(PileType.Hand);
        var cards = new List<CardModel>();
        Set(player, "<PlayerCombatState>k__BackingField", state);
        Set(state, "_piles", new[] { hand });
        Set(hand, "_cards", cards);
        T AddCard<T>() where T : CardModel
        {
            var card = Blank<T>();
            Set(card, "<IsMutable>k__BackingField", true);
            Set(card, "_owner", player);
            cards.Add(card);
            return card;
        }
        void Generated(CardModel card) => Hook.AfterCardGeneratedForCombat(combat, card, player).GetAwaiter().GetResult();
        try
        {
            AccessTools.PropertySetter(typeof(Tracker), "Current").Invoke(null, new object[] { ledger });
            AccessTools.Method(observer, "Install").Invoke(null, new object[] { harmony });
            var patched = harmony.GetPatchedMethods().Select(m => m.DeclaringType).ToHashSet();
            foreach (var relic in new[] { typeof(DivineRight), typeof(DivineDestiny), typeof(LunarPastry),
                         typeof(FencingManual), typeof(NinjaScroll), typeof(BoundPhylactery), typeof(PhylacteryUnbound) })
                Check(patched.Contains(relic), "No character attribution scope for " + relic.Name);

            Active.Value = stars;
            history.StarsModified(combat, 3, player);
            history.StarsModified(combat, -2, player);
            Active.Value = null;
            history.StarsModified(combat, 7, player);
            Check(Totals(ledger, stars).Stars == 3, "Spent or unrelated Stars counted");

            // Exercise the real multi-blade mutation without a native combat room.
            foreach (var method in new[] { "PlayCombatRoomForgeVfx", "PreviewSovereignBlade" })
                harmony.Patch(AccessTools.Method(typeof(ForgeCmd), method),
                    prefix: new HarmonyMethod(typeof(IntegrationSmoke), nameof(SkipForgeVisuals)));
            var increase = AccessTools.Method(typeof(ForgeCmd), "IncreaseSovereignBladeDamage");
            Active.Value = forge;
            increase.Invoke(null, new object[] { 10m, player });
            var first = AddCard<SovereignBlade>();
            var second = AddCard<SovereignBlade>();
            var start = first.DynamicVars.Damage.BaseValue;
            increase.Invoke(null, new object[] { 10m, player });
            Check(first.DynamicVars.Damage.BaseValue == start + 10 && second.DynamicVars.Damage.BaseValue == start + 10 &&
                  Totals(ledger, forge).Forge == 10, "Forge counted an empty action or multiplied by blade count");

            Active.Value = shivs;
            Generated(first);
            Generated(Blank<Shiv>());
            for (var i = 0; i < 3; i++) Generated(AddCard<Shiv>());
            Active.Value = null;
            Generated(AddCard<Shiv>());
            Check(Totals(ledger, shivs).ShivsCreated == 3, "Non-Shiv, missing pile or non-relic generation counted");

            Active.Value = osty;
            var pet = Blank<Creature>();
            Set(pet, "_petOwner", player);
            Set(pet, "_currentHp", 1);
            Set(pet, "_maxHp", 20);
            object?[] args = { player, null };
            AccessTools.Method(observer, "BeforeSummon").Invoke(null, args);
            try
            {
                Call(pet, "HealInternal", 5m);
                history.Summoned(combat, 5, player);
                history.Summoned(combat, 8, Blank<Player>());
            }
            finally
            {
                AccessTools.Method(observer, "Restore").Invoke(null, new[] { null, args[1] });
            }
            history.Summoned(combat, 9, player);
            var summon = Totals(ledger, osty);
            Check(pet.CurrentHp == 6 && summon.OstyHp == 5 && summon.Healing == 0,
                "Summoning double-counted HP as healing or credited an unrelated summon");
            Call(pet, "HealInternal", 2m);
            Check(Totals(ledger, osty).Healing == 2, "Summoning suppressed subsequent ordinary healing");
            ledger.EndFight();
            ledger.BeginFight("second", "Second fight");
            Active.Value = stars;
            history.StarsModified(combat, 3, player);
            ledger.EndFight();
            var fights = ledger.Snapshot().Fights;
            Check(fights[0].Relics.Single(x => x.Source == stars).Totals.Stars == 3 &&
                  fights[1].Relics.Single().Totals.Stars == 3 && Totals(ledger, stars).Stars == 6,
                "Character metrics leaked between fights or were lost from run totals");
            Console.WriteLine("PASS: Stars, multi-blade Forge, generated Shivs and Osty HP across two fights.");
        }
        finally
        {
            Active.Value = active;
            AccessTools.PropertySetter(typeof(Tracker), "Current").Invoke(null, new object?[] { previous });
        }
    }
}
