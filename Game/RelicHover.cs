using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.HoverTips;
using MegaCrit.Sts2.Core.Nodes.Relics;
using MegaCrit.Sts2.Core.Nodes.Screens.InspectScreens;
using RelicLedger.Core;

namespace RelicLedger.Game;

/// <summary>Inventory highlights and full stats on the native inspect screen.</summary>
public static class RelicHover
{
    private const string Section = "RelicLedgerHighlights";
    private const string Panel = "RelicLedgerDetails";
    private const Control.MouseFilterEnum Ignore = Control.MouseFilterEnum.Ignore;

    public static void Install(Harmony harmony)
    {
        try
        {
            var init = AccessTools.DeclaredMethod(typeof(NHoverTipSet), "Init",
                new[] { typeof(Control), typeof(IEnumerable<IHoverTip>) })
                ?? throw new MissingMethodException("NHoverTipSet.Init");
            harmony.Patch(init, postfix: new HarmonyMethod(typeof(RelicHover), nameof(AfterInit)));
        }
        catch (Exception ex)
        {
            // Keep tracking and F8 available if the beta changes its tooltip API.
            Tracker.Log("Inventory highlights unavailable: " + ex.Message);
        }
        try
        {
            var display = AccessTools.DeclaredMethod(typeof(NInspectRelicScreen), "UpdateRelicDisplay", Type.EmptyTypes)
                ?? throw new MissingMethodException("NInspectRelicScreen.UpdateRelicDisplay");
            harmony.Patch(display, postfix: new HarmonyMethod(typeof(RelicHover), nameof(AfterDisplay)));
        }
        catch (Exception ex)
        {
            Tracker.Log("Relic details unavailable: " + ex.Message);
        }
    }

    private static void AfterInit(NHoverTipSet __instance, Control __0)
    {
        if (__0 is not NRelicInventoryHolder holder) return;
        try
        {
            var relic = holder.Relic.Model;
            if (Tracker.ReadRelic(relic) is not { } previous) return;
            // Append to the main description and leave all other keyword tips intact.
            if (__instance.FindChild("Description", true, false) is not Control description
                || description.GetParent() is not VBoxContainer box
                || box.HasNode(Section)) return;

            var font = description.GetThemeFont("normal_font");
            var section = new VBoxContainer { Name = Section, MouseFilter = Ignore };
            section.AddThemeConstantOverride("separation", 5);
            section.AddChild(new ColorRect
            {
                Color = new Color("958463"), CustomMinimumSize = new Vector2(0, 1), MouseFilter = Ignore
            });
            box.AddChild(section);
            Populate(section, relic, previous, font, holder);
        }
        catch (Exception ex)
        {
            Tracker.Log("Hover stats skipped: " + ex.Message);
        }
    }

    // The game reuses this screen on subsequent clicks, arrow navigation and
    // compendium visits. Always retire our previous panel before testing ownership.
    private static void AfterDisplay(Control ____popup, IReadOnlyList<RelicModel> ____relics,
        int ____index, Control ____description)
    {
        try
        {
            if (____popup.GetNodeOrNull<Control>(Panel) is { } old)
            {
                ____popup.RemoveChild(old);
                old.QueueFree();
            }
            if ((uint)____index >= (uint)____relics.Count) return;
            var relic = ____relics[____index];
            if (Tracker.ReadRelic(relic) is not { } stats) return;

            var panel = new PanelContainer
            {
                Name = Panel, MouseFilter = Ignore, CustomMinimumSize = new Vector2(420, 0)
            };
            panel.AddThemeStyleboxOverride("panel", new StyleBoxFlat
            {
                BgColor = new Color("202e36"), BorderColor = new Color("4c6873"),
                BorderWidthLeft = 4, BorderWidthTop = 5, BorderWidthRight = 4, BorderWidthBottom = 4,
                CornerRadiusTopLeft = 7, CornerRadiusTopRight = 7,
                CornerRadiusBottomLeft = 7, CornerRadiusBottomRight = 7,
                ContentMarginLeft = 20, ContentMarginTop = 13, ContentMarginRight = 20, ContentMarginBottom = 16,
                ShadowColor = new Color(0, 0, 0, .5f), ShadowSize = 6, ShadowOffset = new Vector2(3, 5)
            });
            // Mirror the keyword tips on the right. A tall table clears the left arrow.
            panel.Resized += () => panel.Position = new Vector2(
                (panel.Size.Y > 300 ? -80 : 76) - panel.Size.X, 16);
            ____popup.AddChild(panel);
            Populate(panel, relic, stats, ____description.GetThemeFont("normal_font"), null);
        }
        catch (Exception ex)
        {
            Tracker.Log("Relic details skipped: " + ex.Message);
        }
    }

    private static void Populate(Container section, RelicModel relic, RelicBreakdown previous,
        Font font, NRelicInventoryHolder? holder)
    {
        var grid = BuildGrid(previous, relic.Id.Entry, font, holder == null);
        section.AddChild(grid);
        var timer = new Timer
        {
            WaitTime = 0.25, Autostart = true, IgnoreTimeScale = true, ProcessMode = Node.ProcessModeEnum.Always
        };
        timer.Timeout += () =>
        {
            try
            {
                if (!section.IsVisibleInTree()
                    || (holder != null && (!GodotObject.IsInstanceValid(holder) || !holder.IsInsideTree()
                        || !ReferenceEquals(holder.Relic.Model, relic)))
                    || Tracker.ReadRelic(relic) is not { } next)
                {
                    timer.Stop();
                    section.QueueFree();
                    return;
                }
                if (next == previous) return;
                var replacement = BuildGrid(next, relic.Id.Entry, font, holder == null);
                section.RemoveChild(grid);
                grid.QueueFree();
                grid = replacement;
                section.AddChild(grid);
                previous = next;
            }
            catch (Exception ex)
            {
                timer.Stop();
                Tracker.Log("Relic stats refresh skipped: " + ex.Message);
            }
        };
        section.AddChild(timer);
    }

    private static GridContainer BuildGrid(RelicBreakdown stats, string entry, Font font, bool full)
    {
        var grid = new GridContainer { Columns = stats.Fight == null ? 2 : 3, MouseFilter = Ignore };
        grid.AddThemeConstantOverride("h_separation", full ? 26 : 19);
        grid.AddThemeConstantOverride("v_separation", full ? 7 : 1);
        void Cell(string text, string color, bool numeric = false, int size = 20)
        {
            var cell = new Label
            {
                Text = text, MouseFilter = Ignore,
                HorizontalAlignment = numeric ? HorizontalAlignment.Right : HorizontalAlignment.Left,
                SizeFlagsHorizontal = numeric ? Control.SizeFlags.Fill : Control.SizeFlags.ExpandFill
            };
            cell.AddThemeFontOverride("font", font);
            cell.AddThemeFontSizeOverride("font_size", full ? 23 : size);
            cell.AddThemeColorOverride("font_color", new Color(color));
            grid.AddChild(cell);
        }

        const string gold = "ffda89", teal = "96ebdf", white = "f3ede0";
        var rows = (full ? stats.Details(entry) : stats.Highlights(entry)).ToArray();
        if (rows.Length == 0 && (!full || stats.Run.PurchasePrice == 0 && stats.Run.HealingOffered == 0))
        {
            Cell("No tracked effects yet", "c7cfce", size: 18);
            return grid;
        }
        Cell("Relic stats", gold, size: 18);
        if (stats.FightHeader is { } header) Cell(header, teal, true, 18);
        Cell("Run", gold, true, 18);
        foreach (var (metric, label) in rows)
        {
            Cell(full ? metric switch
            {
                Metric.BonusDamage => "Bonus damage",
                Metric.DamageReduced => "Damage reduced",
                _ => label
            } : label, white);
            if (stats.Fight is { } fight) Cell(RelicBreakdown.Format(fight.Get(metric)), teal, true);
            Cell(RelicBreakdown.Format(stats.Run.Get(metric)), gold, true);
        }
        if (full)
        {
            var run = ResourceUse.For(stats.Run, entry);
            var fightUse = stats.Fight == null ? default : ResourceUse.For(stats.Fight, entry);
            void Extra(string name, string combat, string total)
            {
                Cell(name, white);
                if (stats.Fight != null) Cell(combat, teal, true);
                Cell(total, gold, true);
            }
            if (run.Block > 0)
                Extra("Block used", ResourceUse.Percent(fightUse.BlockPercent), ResourceUse.Percent(run.BlockPercent));
            if (run.Offered > 0)
            {
                Extra("Overheal", RelicBreakdown.Format(fightUse.Overheal), RelicBreakdown.Format(run.Overheal));
                Extra("Heal used", ResourceUse.Percent(fightUse.HealPercent), ResourceUse.Percent(run.HealPercent));
            }
            if (run.Spent > 0) Extra("Price paid", "–", RelicBreakdown.Format(run.Spent));
            if (run.Profit is { } profit)
            {
                Extra("Paid back", "–", ResourceUse.Percent(run.Payback));
                Extra("After cost", "–", RelicBreakdown.Format(profit));
            }
        }
        return grid;
    }
}
