using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using RelicLedger.Core;
using static RelicLedger.Game.LedgerStyle;
using static RelicLedger.Game.RunReportView;

namespace RelicLedger.Game;

/// <summary>One line per contributing relic. Each history plot is in the units of its own headline.</summary>
internal static class ImpactView
{
    internal sealed record Entry(RelicSnapshot Row, Metric[] Effects);
    private const Control.SizeFlags Fill = Control.SizeFlags.ExpandFill;
    private static string Number(decimal n) => RelicBreakdown.Format(n);

    private static ScrollContainer Page(out VBoxContainer list)
    {
        var scroll = new ScrollContainer
        {
            Name = "LedgerRows", SizeFlagsHorizontal = Fill, SizeFlagsVertical = Fill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
        };
        var pad = new MarginContainer { SizeFlagsHorizontal = Fill };
        pad.AddThemeConstantOverride("margin_right", 14);
        scroll.AddChild(pad);
        list = new VBoxContainer { SizeFlagsHorizontal = Fill };
        list.AddThemeConstantOverride("separation", 0);
        pad.AddChild(list);
        return scroll;
    }

    internal static ScrollContainer Empty(string message)
    {
        var view = Page(out var list);
        view.Name = "LedgerEmpty";
        list.AddChild(new Control { CustomMinimumSize = new Vector2(0, 132) });
        var art = Skyline();
        art.CustomMinimumSize = new Vector2(0, 124);
        list.AddChild(art);
        var label = Label(message, 27, Muted, 0, true);
        label.HorizontalAlignment = HorizontalAlignment.Center;
        list.AddChild(label);
        return view;
    }

    private static HBoxContainer Row(Container parent, int height)
    {
        var row = new HBoxContainer { CustomMinimumSize = new Vector2(0, height) };
        row.AddThemeConstantOverride("separation", 32);
        parent.AddChild(row);
        return row;
    }

    private static VBoxContainer Cell(Container parent, float share, int gap = 5)
    {
        var cell = new VBoxContainer { SizeFlagsHorizontal = Fill, SizeFlagsStretchRatio = share,
            Alignment = BoxContainer.AlignmentMode.Center };
        cell.AddThemeConstantOverride("separation", gap);
        parent.AddChild(cell);
        return cell;
    }

    private static Button Link(Container parent, string text, string tooltip, string color, Action click)
    {
        var button = new Button
        {
            Text = text, TooltipText = tooltip, ClipText = true, Alignment = HorizontalAlignment.Left,
            FocusMode = Control.FocusModeEnum.None, MouseDefaultCursorShape = Control.CursorShape.PointingHand,
            SizeFlagsHorizontal = Fill, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter
        };
        ButtonStyle(button);
        foreach (var key in new[] { "normal", "hover", "pressed" })
            button.AddThemeStyleboxOverride(key, Field(key == "normal" ? "00000000" : "342e2a", Rule, 0, 5, 0));
        button.AddThemeColorOverride("font_color", new Color(color));
        button.AddThemeColorOverride("font_hover_color", new Color(Gold));
        button.Pressed += () => Callable.From(click).CallDeferred();
        parent.AddChild(button);
        return button;
    }

    private static void Value(Container cell, string value, string title, string color, string tip = "")
    {
        var line = Row(cell, 38);
        line.AddThemeConstantOverride("separation", 14);
        var num = Label(value, 30, color);
        var label = Label(title, 21, Ivory, 1);
        num.TooltipText = label.TooltipText = tip.Length > 0 ? tip : title;
        num.MouseFilter = label.MouseFilter = Control.MouseFilterEnum.Pass;
        line.AddChild(num);
        line.AddChild(label);
    }

    private static string Caption(Metric metric, MetricTotals t)
    {
        var value = t.Get(metric);
        if (metric == Metric.Damage && t.OrbDamage == value) return "Orb damage";
        if (metric == Metric.OrbsChanneled)
        {
            foreach (var type in new[] { Metric.LightningChanneled, Metric.FrostChanneled, Metric.DarkChanneled,
                Metric.GlassChanneled, Metric.PlasmaChanneled })
                if (t.Get(type) == value) return Caption(type, t);
        }
        if (value != 1) return LedgerDisplay.Name(metric);
        return metric switch
        {
            Metric.CardsDrawn => "Card drawn", Metric.OrbsEvoked => "Orb evoked",
            Metric.OrbsChanneled => "Orb channeled", Metric.OrbPassives => "Orb passive",
            Metric.OrbSlots => "Orb slot", Metric.ArrowDislodges => "Dislodge",
            Metric.Stars => "Star", Metric.ShivsCreated => "Shiv",
            >= Metric.LightningChanneled and <= Metric.GlassChanneled => LedgerDisplay.Name(metric).TrimEnd('s'),
            _ => LedgerDisplay.Name(metric)
        };
    }

    private static string Tone(Metric metric) => metric switch
    {
        Metric.Damage or Metric.BonusDamage or Metric.OrbDamage or Metric.GoldLost or Metric.FocusLost => Coral,
        Metric.HealthSaved or Metric.BlockGained or Metric.DamageReduced or Metric.Healing or Metric.OrbBlock => Teal,
        Metric.CardsDrawn or Metric.Energy or Metric.Stars or Metric.Aim or Metric.Focus => "aec9ed",
        _ => Gold
    };

    private static void History(Container cell, IReadOnlyList<FightSnapshot> fights, decimal[] values,
        int selected, int best, Metric metric, Action<string> jump)
    {
        var plot = new Control
        {
            Name = "RelicHistory",
            CustomMinimumSize = new Vector2(0, 66), SizeFlagsHorizontal = Fill,
            MouseDefaultCursorShape = Control.CursorShape.PointingHand,
            TooltipText = "Select a fight"
        };
        int hover = -1;
        int Index(float x) => Math.Clamp((int)(x * values.Length / Math.Max(plot.Size.X, 1)), 0, values.Length - 1);
        decimal scale = values.Max(v => Math.Abs(v));
        var hue = new Color(Tone(metric));
        plot.Draw += () =>
        {
            float step = plot.Size.X / values.Length;
            float width = Math.Max(1, Math.Min(28, step * .63f));
            float y = plot.Size.Y - 8;
            for (var i = 0; i < values.Length; i++)
            {
                float x = step * (i + .5f);
                bool over = hover == i, current = i == selected;
                if (over || current)
                    plot.DrawRect(new Rect2(i * step, 1, step, plot.Size.Y - 2), new Color("ffffff0d"));
                var value = values[i];
                float height = value == 0 ? 2 : Math.Max(4, (float)(Math.Abs(value) / scale) * (y - 6));
                var color = over ? new Color(Ivory) : current ? new Color(Gold)
                    : value == 0 ? new Color("534943") : value < 0 ? new Color(Coral)
                    : selected < 0 && i == best ? new Color(Gold) : hue;
                if (!over && !current && (selected >= 0 || i != best)) color.A *= selected >= 0 ? .45f : .78f;
                var bounds = new Rect2(x - width / 2, y - height, width, height);
                if (value != 0 && width > 6)
                {
                    var bevel = Math.Min(3f, height * .4f);
                    float left = bounds.Position.X, top = bounds.Position.Y;
                    plot.DrawColoredPolygon(new[] { new Vector2(left, y), new Vector2(left, top + bevel),
                        new Vector2(left + bevel, top), new Vector2(left + width - bevel, top),
                        new Vector2(left + width, top + bevel), new Vector2(left + width, y) }, color);
                    plot.DrawLine(new Vector2(left + bevel, top), new Vector2(left + width - bevel, top),
                        color.Lightened(.32f), 1.6f);
                }
                else plot.DrawRect(bounds, color);
                if (current) plot.DrawLine(new Vector2(x - width / 2, y + 5), new Vector2(x + width / 2, y + 5), color, 2);
            }
        };
        plot.MouseExited += () => { hover = -1; plot.QueueRedraw(); };
        plot.GuiInput += ev =>
        {
            if (ev is InputEventMouseMotion motion)
            {
                int i = Index(motion.Position.X);
                if (hover == i) return;
                hover = i;
                plot.TooltipText = fights[i].Label + "\n" + LedgerDisplay.Name(metric) + "   " + Number(values[i]);
                plot.QueueRedraw();
            }
            if (ev is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } press)
            {
                var id = fights[Index(press.Position.X)].Id;
                plot.AcceptEvent();
                Callable.From(() => jump(id)).CallDeferred();
            }
        };
        cell.AddChild(plot);
    }

    private static void Efficiency(HBoxContainer line, ResourceUse usage, bool measured)
    {
        var effect = Cell(line, 1.05f);
        if (!measured)
        {
            Value(effect, Number(usage.Spent), "Gold spent", Gold);
            return;
        }
        var meter = Cell(line, 1.05f);
        var balance = Cell(line, 1.2f);
        void Rate(string title, decimal used, decimal offered, decimal? rate, string color, string outcome)
        {
            Value(effect, Number(used) + " / " + Number(offered), title, color);
            var group = Row(meter, 38);
            group.AddThemeConstantOverride("separation", 12);
            var bar = new ProgressBar
            {
                ShowPercentage = false, Value = Math.Clamp((double)(rate ?? 0), 0, 100),
                SizeFlagsHorizontal = Fill, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
                CustomMinimumSize = new Vector2(0, 10)
            };
            bar.AddThemeStyleboxOverride("background", Field("100f13", Ink, 0, 0, 0));
            bar.AddThemeStyleboxOverride("fill", Field(color, color, 0, 0, 0));
            group.AddChild(bar);
            group.AddChild(Label(ResourceUse.Percent(rate), 22, color));
            balance.AddChild(Label(outcome, 21, Ivory, 1));
        }
        if (usage.Block > 0) Rate("Block used", usage.Absorbed, usage.Block, usage.BlockPercent, Teal,
            usage.Unused == 0 ? "All block used" : Number(usage.Unused) + " unused block");
        if (usage.Offered > 0) Rate("HP restored", usage.Restored, usage.Offered, usage.HealPercent, Coral,
            usage.Overheal == 0 ? "No overheal" : Number(usage.Overheal) + " overheal");
        if (usage.Profit is { } profit)
            Rate("Gold returned", usage.Returned, usage.Investment, usage.Payback, Gold,
                profit < 0 ? Number(-profit) + " to break even" : profit == 0 ? "Broke even" : "+" + Number(profit) + " after cost");
        else if (usage.Spent > 0)
            Value(effect, Number(usage.Spent), "Gold spent", Gold);
    }

    internal static ScrollContainer Build(Entry[] entries, LedgerSnapshot run, FightSnapshot? selected,
        string[] owners, bool efficiency, Metric? focus, string? expanded, Action<string> toggle, Action<string> jump)
    {
        var scroll = Page(out var list);
        var fights = run.Fights;
        int current = selected == null ? -1 : fights.ToList().FindIndex(f => f.Id == selected.Id);
        var totals = run.Relics.ToDictionary(r => r.Source.Key, r => r.Totals);
        var series = fights.Select(f => f.Relics.ToDictionary(r => r.Source.Key, r => r.Totals)).ToArray();
        var usage = entries.Select(e => ResourceUse.For(e.Row.Totals, e.Row.Source.RelicId)).ToArray();
        var measured = usage.Any(u => u.Block > 0 || u.Offered > 0 || u.Investment > 0);
        bool history = !efficiency && fights.Count > 1;
        bool showRight = efficiency ? measured : history;
        var head = Row(list, 58);
        head.AddChild(Label("Relic", 22, Gold, 1.24f, true));
        var scope = selected == null ? "Run total" : "This fight";
        head.AddChild(Label(efficiency ? "Value" : scope, 22, Gold, 1.05f, true));
        if (showRight)
        {
            head.AddChild(Label(efficiency ? "Efficiency" : "By fight", 22, Gold, 1.05f, true));
            head.AddChild(Label(efficiency ? "Result" : selected == null ? "Best fight" : "Run total", 22, Gold, 1.2f, true));
        }
        list.AddChild(Line());
        for (int index = 0; index < entries.Length; index++)
        {
            var entry = entries[index];
            var source = entry.Row.Source;
            var t = entry.Row.Totals;
            var key = source.Key;
            var metric = focus ?? entry.Effects.FirstOrDefault();
            bool open = key == expanded;
            var row = Row(list, entries.Length > 7 ? 86 : 104);
            var name = Cell(row, 1.24f);
            var owner = owners.Length == 0 ? "" : "   ·   P" + (Array.IndexOf(owners, source.OwnerId) + 1);
            string title = source.DisplayName + owner;
            var effects = entry.Effects.Where(m => m != metric && !(m == Metric.OrbsChanneled && metric is >= Metric.LightningChanneled and <= Metric.GlassChanneled && t.Get(m) == t.Get(metric))).ToArray();
            var detail = effects.Where(m => !(metric == Metric.OrbsChanneled &&
                m is >= Metric.LightningChanneled and <= Metric.GlassChanneled && t.Get(m) == t.OrbsChanneled)).ToArray();
            var secondary = detail.Contains(Metric.OrbPassives) && metric == Metric.Damage
                ? Metric.OrbPassives : detail.FirstOrDefault();
            var remaining = detail.Where(m => m != secondary).ToArray();
            bool canOpen = !efficiency && remaining.Length > 0;
            var label = Link(name, title, canOpen ? (open ? "Hide details" : "Show all effects") : title,
                open ? Gold : Ivory, () => { if (canOpen) toggle(key); });
            label.Name = "RelicName";
            if (!canOpen)
            {
                label.MouseFilter = Control.MouseFilterEnum.Ignore;
                label.MouseDefaultCursorShape = Control.CursorShape.Arrow;
            }
            else label.Text += open ? "   ▴" : "   ▾";
            label.Icon = Icon(source.RelicId);
            label.AddThemeConstantOverride("icon_max_width", 60);
            label.AddThemeConstantOverride("h_separation", 18);
            label.AddThemeFontSizeOverride("font_size", 24);
            if (efficiency)
            {
                Efficiency(row, usage[index], measured);
                list.AddChild(Line(false, "393233"));
                continue;
            }

            var primary = Cell(row, 1.05f, 1);
            var caption = Caption(metric, t);
            Value(primary, Number(t.Get(metric)), caption, t.Get(metric) < 0 ? Coral : Tone(metric), LedgerDisplay.Hint(metric));
            if (detail.Length > 0)
                primary.AddChild(Label(Number(t.Get(secondary)) + "  " + Caption(secondary, t), 18, Muted, 1));

            if (history)
            {
                var values = series.Select(f => f.TryGetValue(key, out var v) ? v.Get(metric) : 0).ToArray();
                int best = -1;
                for (int i = 0; i < values.Length; i++)
                    if (fights[i].Completed && values[i] > 0 && (best < 0 || values[i] > values[best])) best = i;
                var plot = Cell(row, 1.05f);
                var peak = Cell(row, 1.2f, 0);
                if (values.Any(v => v != 0))
                    History(plot, fights, values, current, best, metric, jump);
                else plot.AddChild(Label("Between fights", 20, Muted, 1));
                if (selected != null && totals.TryGetValue(key, out var total))
                    Value(peak, Number(total.Get(metric)), Caption(metric, total), Ivory);
                else if (best >= 0 && values.All(v => v == values[best]) && fights.All(f => f.Completed))
                    Value(peak, Number(values[best]), "Every fight", Teal);
                else if (best >= 0)
                {
                    var line = Row(peak, 42);
                    line.AddThemeConstantOverride("separation", 15);
                    var fight = fights[best];
                    Link(line, fight.Label, "Open " + fight.Label, Teal, () => jump(fight.Id));
                    line.AddChild(Label(Number(values[best]), 24, Gold));
                }
            }

            if (open && canOpen)
            {
                var extra = Row(list, 48);
                extra.AddChild(new Control { SizeFlagsHorizontal = Fill, SizeFlagsStretchRatio = 1.24f });
                var more = new HFlowContainer { SizeFlagsHorizontal = Fill, SizeFlagsStretchRatio = showRight ? 3.3f : 1.05f };
                more.AddThemeConstantOverride("h_separation", 28);
                extra.AddChild(more);
                foreach (var m in remaining)
                {
                    var value = Label(Number(t.Get(m)) + "  " + Caption(m, t), 20, Ivory);
                    value.TooltipText = LedgerDisplay.Hint(m);
                    value.MouseFilter = Control.MouseFilterEnum.Pass;
                    more.AddChild(value);
                }
            }
            list.AddChild(Line(false, "393233"));
        }
        return scroll;
    }
}
