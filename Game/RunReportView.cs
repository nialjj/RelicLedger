using System;
using System.Linq;
using Godot;
using RelicLedger.Core;
using static RelicLedger.Game.LedgerStyle;

namespace RelicLedger.Game;

internal static class RunReportView
{
    private const Control.SizeFlags Fill = Control.SizeFlags.ExpandFill;
    private static string Number(decimal value) => RelicBreakdown.Format(value);
    internal static string Count(int value, string noun) => value + " " + noun + (value == 1 ? "" : "s");

    internal static Label Label(string text, int size, string color, float share = 0, bool serif = false,
        bool right = false)
    {
        var cell = new Label
        {
            Text = text, ClipText = share > 0, TooltipText = share > 0 ? text : "",
            HorizontalAlignment = right ? HorizontalAlignment.Right : HorizontalAlignment.Left,
            SizeFlagsHorizontal = share > 0 ? Fill : Control.SizeFlags.Fill,
            SizeFlagsStretchRatio = share > 0 ? share : 1
        };
        if (share > 0) cell.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        if (serif) cell.AddThemeFontOverride("font", Serif);
        cell.AddThemeFontSizeOverride("font_size", size);
        cell.AddThemeColorOverride("font_color", new Color(color));
        return cell;
    }

    private static T Add<T>(Container parent, T child) where T:Control
    {
        parent.AddChild(child);
        return child;
    }

    private static HBoxContainer Row(Container parent, int gap = 16, int height = 0)
    {
        var row = Add(parent, new HBoxContainer { CustomMinimumSize = new Vector2(0, height) });
        row.AddThemeConstantOverride("separation", gap);
        return row;
    }

    private static VBoxContainer Column(Container parent, float share, int gap)
    {
        var box = Add(parent, new VBoxContainer { SizeFlagsHorizontal = Fill, SizeFlagsStretchRatio = share });
        box.AddThemeConstantOverride("separation", gap);
        return box;
    }

    private static void Gauge(Container parent, string name, decimal used, decimal offered, string color)
    {
        var line = Row(parent);
        line.AddChild(Label(name, 22, Ivory, 1));
        var share = MetricTotals.Percent(used, offered);
        line.AddChild(Label(share == null ? "–" :
            $"{Number(used)} / {Number(offered)}   ·   {ResourceUse.Percent(share)}", 21, color));
        var meter = new ProgressBar
        {
            Value = Math.Clamp((double)(share ?? 0), 0, 100), ShowPercentage = false,
            CustomMinimumSize = new Vector2(0, 7), MouseFilter = Control.MouseFilterEnum.Ignore
        };
        meter.AddThemeStyleboxOverride("background", Field("0e0e11",Deep,0,0,0));
        meter.AddThemeStyleboxOverride("fill", Field(color,color,0,0,0));
        parent.AddChild(meter);
    }

    private static void Pair(Container parent, string name, string value, string color = Ivory)
    {
        var line = Row(parent);
        line.AddChild(Label(name, 19, Muted, 1));
        line.AddChild(Label(value, 20, color));
    }

    private static void Leader(Container line, Highlight stat, RelicSnapshot[] rows, bool compact)
    {
        var leader = Add(line, new HBoxContainer { SizeFlagsHorizontal = Fill, SizeFlagsStretchRatio = 2.05f });
        if (stat.Best <= 0) return;
        leader.AddThemeConstantOverride("separation", 10);
        var first = rows.Where(r => r.Totals.Get(stat.Metric) == stat.Best)
            .OrderBy(r => r.Source.DisplayName).FirstOrDefault();
        if (first != null && Icon(first.Source.RelicId) is { } icon)
        {
            leader.AddChild(new TextureRect
            {
                Texture = icon, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                CustomMinimumSize = compact ? new Vector2(46,46) : new Vector2(54,54),
                SizeFlagsVertical = Control.SizeFlags.ShrinkCenter
            });
        }
        leader.AddChild(Label(stat.Leader, 21, Ivory, 1));
        if (first != null && stat.Best != stat.Total) leader.AddChild(Label(Number(stat.Best),20,Gold));
    }

    private static void BestFight(Container line, Highlight stat, Action<string, Metric> jump)
    {
        var peak = Add(line, new HBoxContainer { SizeFlagsHorizontal = Fill, SizeFlagsStretchRatio = 2.42f });
        if (stat.FightId == null) return;
        var link = new Button
        {
            Text = stat.FightLabel, TooltipText = "Inspect " + stat.FightLabel, ClipText = true,
            Alignment = HorizontalAlignment.Left, SizeFlagsHorizontal = Fill,
            CustomMinimumSize = new Vector2(0, 44), FocusMode = Control.FocusModeEnum.None,
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, MouseDefaultCursorShape = Control.CursorShape.PointingHand
        };
        ButtonStyle(link);
        link.AddThemeStyleboxOverride("normal", Field("00000000",Rule,0,4,0));
        link.AddThemeStyleboxOverride("hover", Field("2a3230",Rule,0,4,0));
        link.AddThemeFontSizeOverride("font_size", 20);
        link.AddThemeColorOverride("font_color", new Color(Teal));
        link.Pressed += () => jump(stat.FightId, stat.Metric);
        peak.AddChild(link);
        if (stat.FightTotal != stat.Total) peak.AddChild(Label(Number(stat.FightTotal),21,Ivory));
    }

    // A small copper engraving in the space between the run title and its seed.
    // It scales with the available line width and never pushes the text out.
    internal static Control Skyline()
    {
        var art = new Control { SizeFlagsHorizontal = Fill, MouseFilter = Control.MouseFilterEnum.Ignore };
        art.Draw += () =>
        {
            if (art.Size.X < 175) return;
            var scale = Math.Min(1f, art.Size.X / 565f);
            Vector2 P(float x, float y) => new(art.Size.X * .5f + x * scale, art.Size.Y * .5f + (y - 53) * scale);
            var bronze = new Color("8b6845");
            var light = new Color("cfa365");
            var shade = new Color("534032");
            var ink = new Color(Ink);
            void Stroke(Color color, params Vector2[] points) => art.DrawPolyline(points, color, 1.35f, true);
            var moon = P(20,42);
            art.DrawCircle(moon,31*scale,new Color("aa7742"),true,-1,true);
            art.DrawCircle(P(32,35),29*scale,ink,true,-1,true);
            art.DrawArc(moon,37*scale,-2.8f,-.78f,32,bronze,1.1f,true);
            foreach(var side in new[]{-1,1})
            {
                Vector2 S(int x,int y) => P(x*side,y);
                Stroke(shade,S(270,85),S(183,82),S(161,72),S(145,76),S(115,56),S(99,67),S(75,52),S(45,78),S(18,80));
                Stroke(bronze,S(235,90),S(152,87),S(117,81),S(96,84),S(74,72),S(51,80),S(26,68),S(13,74));
                Stroke(shade,S(145,92),S(30,90),S(12,85),S(0,85));
                foreach (int x in new[]{42,60,72,133,161})
                {
                    int y = (x*7+side*11)%29 + 18;
                    int r = x==72?5:2;
                    Stroke(light,S(x-r,y),S(x+r,y));
                    Stroke(light,S(x,y-r-1),S(x,y+r+1));
                }
            }
            var tower = new[] { P(-24,83),P(-18,72),P(-16,46),P(-20,48),P(-12,38),P(-8,29),
                P(-6,8),P(-2,28),P(4,35),P(1,38),P(2,56),P(9,48),P(12,40),P(15,58),
                P(11,62),P(16,78),P(32,85) };
            art.DrawColoredPolygon(tower,ink);
            Stroke(light,tower);
            Stroke(bronze,P(-12,58),P(-5,54),P(2,54));
            Stroke(bronze,P(-16,68),P(-6,62),P(10,61));
            Stroke(light,P(-8,43),P(-8,49));
            Stroke(light,P(-6,71),P(-6,78));
        };
        return art;
    }

    public static ScrollContainer Build(LedgerSnapshot run, FinishedRun? end, string owner, Action<string, Metric> jump)
    {
        var scroll = new ScrollContainer
        {
            Name = "RunReport", SizeFlagsVertical = Fill, SizeFlagsHorizontal = Fill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
        };
        var inset = Add(scroll, new MarginContainer { SizeFlagsHorizontal = Fill });
        inset.AddThemeConstantOverride("margin_right", 12);
        var layout = Column(inset,1,13);
        var rows = run.Relics.Where(r => owner.Length == 0 || owner == r.Source.OwnerId).ToArray();
        var usage = ResourceUse.Combine(rows.Select(r => ResourceUse.For(r.Totals, r.Source.RelicId)));
        var heading = Row(layout, 23, 104);
        string outcome = end?.Outcome ?? "In progress";
        heading.AddChild(Label(outcome, 43, outcome == "Defeat" ? Coral : Gold, 0, true));
        var character = end == null ? "" : $"{end.Character}   ·   A{end.Ascension}   ·   Floor {end.Floor}   ·   ";
        heading.AddChild(Label(character + Count(run.Fights.Count, "fight") + "   ·   " +
            Count(rows.Length, "relic"), 23, Ivory));
        heading.AddChild(Skyline());
        if (end != null) heading.AddChild(Label("Seed  " + end.Seed, 19, Muted));
        var gained = rows.Sum(r => r.Totals.GoldGained);
        var saved = rows.Sum(r => r.Totals.GoldSaved);
        var lost = rows.Sum(r => r.Totals.GoldLost);
        var flows = new[] { gained, saved, lost }.Count(n => n > 0);
        // A zero net can still represent real earnings and losses. A single
        // gold flow needs no second breakdown beside its total.
        var visible = RunAnalysis.Highlights(run, owner)
            .Where(s => s.Total != 0 || (s.Metric == Metric.NetGold && flows > 1))
            .ToArray();
        var efficiency = usage.Block > 0 || usage.Offered > 0;
        var shop = flows > 1 || usage.Spent > 0;
        if (visible.Length == 0 && !efficiency && !shop)
        {
            var empty = Label(end == null ? "No relic effects recorded yet." : "No relic effects recorded.", 25, Muted);
            empty.HorizontalAlignment = HorizontalAlignment.Center;
            layout.AddChild(empty);
            return scroll;
        }

        var body = Row(layout, 39);
        if (visible.Length > 0)
        {
            var compact = visible.Length > 6;
            var showLeaders = visible.Any(stat => stat.Best > 0);
            var showFights = visible.Any(stat => stat.FightId != null);
            var page = Column(body, 2.16f, compact ? 4 : 7);
            var header = Row(page, 28, 38);
            header.AddChild(Label("Effect", 20, Gold, 1.13f, true));
            header.AddChild(Label("Run total", 20, Gold, .78f, true, true));
            if (showLeaders) header.AddChild(Label("Leading relic", 20, Gold, 2.05f, true));
            if (showFights) header.AddChild(Label("Best fight", 20, Gold, 2.42f, true));
            page.AddChild(Line());
            foreach (var stat in visible)
            {
                var line = Row(page, 28, compact ? 54 : 70);
                var title = Label(stat.Title, 23, Ivory, 1.13f);
                if (stat.Metric == Metric.NetGold)
                    title.TooltipText = $"Gained {Number(gained)}   ·   Saved {Number(saved)}   ·   Lost {Number(lost)}";
                line.AddChild(title);
                line.AddChild(Label(Number(stat.Total), 27, stat.Total < 0 ? Coral : Gold, .78f, false, true));
                if (showLeaders) Leader(line, stat, rows, compact);
                if (showFights) BestFight(line, stat, jump);
                page.AddChild(Line(false, "3b3330"));
            }
            if (!efficiency && !shop) return scroll;
            body.AddChild(Line(true));
        }

        var aside = Column(body, 1, 10);
        if (efficiency)
        {
            var title = usage.Block == 0 ? "Healing" : usage.Offered == 0 ? "Block" : "Block & healing";
            aside.AddChild(Label(title, 28, Gold, 0, true));
            aside.AddChild(Line());
            if (usage.Block > 0)
            {
                Gauge(aside, "Block used", usage.Absorbed, usage.Block, "86bcb9");
                if (usage.Unused > 0) Pair(aside, "Unused block", Number(usage.Unused));
            }
            if (usage.Offered > 0)
            {
                Gauge(aside, "Healing used", usage.Restored, usage.Offered, "dc977b");
                if (usage.Overheal > 0) Pair(aside, "Overhealing", Number(usage.Overheal));
            }
        }
        if (!shop) return scroll;
        if (efficiency) aside.AddChild(new Control { CustomMinimumSize = new Vector2(0, 20) });
        aside.AddChild(Label(usage.Spent > 0 ? "Gold & purchases" : "Gold", 28, Gold, 0, true));
        aside.AddChild(Line());
        if (flows > 1)
        {
            if (gained > 0) Pair(aside, "Gold gained", Number(gained));
            if (saved > 0) Pair(aside, "Gold saved", Number(saved));
            if (lost > 0) Pair(aside, "Gold lost or blocked", Number(lost), Coral);
        }
        if (usage.Spent > 0) Pair(aside, "Spent on relics", Number(usage.Spent));
        if (usage.Profit is { } profit)
        {
            aside.AddChild(Line());
            Gauge(aside, "Paid back", usage.Returned, usage.Investment, Gold);
            Pair(aside, "After cost", Number(profit), profit >= 0 ? Teal : Coral);
        }
        return scroll;
    }
}
