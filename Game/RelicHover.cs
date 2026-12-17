using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Nodes.HoverTips;
using MegaCrit.Sts2.Core.Nodes.Relics;
using RelicLedger.Core;

namespace RelicLedger.Game;

/// <summary>Extend only the native tooltip for a relic in a player's inventory.</summary>
public static class RelicHover
{
    private const string Section = "RelicLedgerHighlights";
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
            var grid = BuildGrid(previous, relic.Id.Entry, font);
            section.AddChild(grid);
            box.AddChild(section);

            // The tooltip owns this timer. Closing it also releases the callback.
            var timer = new Timer
            {
                WaitTime = 0.25, Autostart = true, IgnoreTimeScale = true, ProcessMode = Node.ProcessModeEnum.Always
            };
            timer.Timeout += () =>
            {
                try
                {
                    if (!GodotObject.IsInstanceValid(holder) || !holder.IsInsideTree()
                        || !ReferenceEquals(holder.Relic.Model, relic) || Tracker.ReadRelic(relic) is not { } next)
                    {
                        timer.Stop();
                        section.Hide();
                        return;
                    }
                    if (next == previous) return;
                    var replacement = BuildGrid(next, relic.Id.Entry, font);
                    section.RemoveChild(grid);
                    grid.QueueFree();
                    grid = replacement;
                    section.AddChild(grid);
                    previous = next;
                }
                catch (Exception ex)
                {
                    timer.Stop();
                    Tracker.Log("Hover refresh skipped: " + ex.Message);
                }
            };
            section.AddChild(timer);
        }
        catch (Exception ex)
        {
            Tracker.Log("Hover stats skipped: " + ex.Message);
        }
    }

    private static GridContainer BuildGrid(RelicBreakdown stats, string entry, Font font)
    {
        var grid = new GridContainer { Columns = stats.Fight == null ? 2 : 3, MouseFilter = Ignore };
        grid.AddThemeConstantOverride("h_separation", 19);
        grid.AddThemeConstantOverride("v_separation", 1);
        void Cell(string text, string color, bool numeric = false, int size = 20)
        {
            var cell = new Label
            {
                Text = text, MouseFilter = Ignore,
                HorizontalAlignment = numeric ? HorizontalAlignment.Right : HorizontalAlignment.Left,
                SizeFlagsHorizontal = numeric ? Control.SizeFlags.Fill : Control.SizeFlags.ExpandFill
            };
            cell.AddThemeFontOverride("font", font);
            cell.AddThemeFontSizeOverride("font_size", size);
            cell.AddThemeColorOverride("font_color", new Color(color));
            grid.AddChild(cell);
        }

        const string gold = "ffda89", teal = "96ebdf", white = "f3ede0";
        var rows = stats.Highlights(entry).Take(3).ToArray();
        if (rows.Length == 0)
        {
            Cell("No tracked effects yet", "c7cfce", size: 18);
            return grid;
        }
        Cell("Relic stats", gold, size: 18);
        if (stats.FightHeader is { } header) Cell(header, teal, true, 18);
        Cell("Run", gold, true, 18);
        foreach (var (metric, label) in rows)
        {
            Cell(label, white);
            if (stats.Fight is { } fight) Cell(RelicBreakdown.Format(fight.Get(metric)), teal, true);
            Cell(RelicBreakdown.Format(stats.Run.Get(metric)), gold, true);
        }
        return grid;
    }
}
