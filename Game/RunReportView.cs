using System;
using System.Linq;
using Godot;
using RelicLedger.Core;

namespace RelicLedger.Game;

internal static class RunReportView
{
    private const string Text = "f0f3ed", Subtle = "aec3c8", Gold = "ffda89", Teal = "94e5d2", Coral = "ffad97";
    private const Control.SizeFlags Fill = Control.SizeFlags.ExpandFill;
    private static string Number(decimal value) => RelicBreakdown.Format(value);
    internal static string Count(int value, string noun) => value + " " + noun + (value == 1 ? "" : "s");

    internal static Label Label(string text, int size, string color, bool fill = false)
    {
        var item = new Label
        {
            Text = text, ClipText = fill, TooltipText = fill ? text : "",
            SizeFlagsHorizontal = fill ? Fill : Control.SizeFlags.Fill
        };
        if (fill) item.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        item.AddThemeFontSizeOverride("font_size", size);
        item.AddThemeColorOverride("font_color", new Color(color));
        return item;
    }

    internal static StyleBoxFlat Surface(string background, string accent, int x, int y) => new()
    {
        BgColor = new Color(background), BorderColor = new Color(accent), BorderWidthTop = 3,
        ContentMarginLeft = x, ContentMarginRight = x, ContentMarginTop = y, ContentMarginBottom = y,
        CornerRadiusTopLeft = 6, CornerRadiusTopRight = 6, CornerRadiusBottomLeft = 6, CornerRadiusBottomRight = 6
    };

    private static VBoxContainer Card(Container parent, string accent, float ratio = 1)
    {
        var pane = new PanelContainer { SizeFlagsHorizontal = Fill, SizeFlagsStretchRatio = ratio };
        pane.AddThemeStyleboxOverride("panel", Surface("1d303a", accent, 19, 15));
        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 9);
        pane.AddChild(box);
        parent.AddChild(pane);
        return box;
    }

    private static HBoxContainer Row(Container parent, int gap = 14)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", gap);
        parent.AddChild(row);
        return row;
    }

    private static void Gauge(Container parent, string name, decimal used, decimal offered, string color)
    {
        var line = Row(parent);
        line.AddChild(Label(name, 20, Text, true));
        var share = MetricTotals.Percent(used, offered);
        line.AddChild(Label(share == null ? "No data" :
            $"{Number(used)} / {Number(offered)}   ·   {ResourceUse.Percent(share)}", 20, color));
        var meter = new ProgressBar
        {
            Value = Math.Clamp((double)(share ?? 0), 0, 100), ShowPercentage = false,
            CustomMinimumSize = new Vector2(0, 9), MouseFilter = Control.MouseFilterEnum.Ignore
        };
        meter.AddThemeStyleboxOverride("background", new StyleBoxFlat { BgColor = new Color("0c191f") });
        meter.AddThemeStyleboxOverride("fill", new StyleBoxFlat { BgColor = new Color(color) });
        parent.AddChild(meter);
    }

    private static void Pair(Container parent, string name, string value, string color = Text)
    {
        var line = Row(parent);
        line.AddChild(Label(name, 19, Subtle, true));
        line.AddChild(Label(value, 19, color));
    }

    public static ScrollContainer Build(LedgerSnapshot run, FinishedRun? end, string owner,
        Action<string, Metric> jump)
    {
        var scroll = new ScrollContainer
        {
            Name = "RunReport", SizeFlagsVertical = Fill, SizeFlagsHorizontal = Fill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
        };
        var layout = new VBoxContainer { SizeFlagsHorizontal = Fill };
        layout.AddThemeConstantOverride("separation", 18);
        scroll.AddChild(layout);
        var rows = run.Relics.Where(r => owner.Length == 0 || owner == r.Source.OwnerId).ToArray();
        var usage = ResourceUse.Combine(rows.Select(r => ResourceUse.For(r.Totals, r.Source.RelicId)));
        var heading = Row(layout);
        string outcome = end?.Outcome ?? "In progress";
        heading.AddChild(Label(outcome.ToUpperInvariant(), 28,
            outcome == "Defeat" ? Coral : outcome == "Victory" ? Gold : Teal));
        var character = end == null ? "" : $"{end.Character}   ·   A{end.Ascension}   ·   Floor {end.Floor}   ·   ";
        heading.AddChild(Label(character + Count(run.Fights.Count, "fight") + "   ·   " +
            Count(rows.Length, "relic"), 22, Text, true));
        if (end != null)
            heading.AddChild(Label($"{end.FinishedUtc.ToLocalTime():dd MMM yyyy  HH:mm}    ·    Seed {end.Seed}", 18, Subtle));

        var highlights = RunAnalysis.Highlights(run, owner);
        var cards = Row(layout, 12);
        string[] accents = { Coral, "efc495", "9dc5fa", Teal, "d3b6ff", Gold };
        for (int i = 0; i < highlights.Length; i++)
        {
            var stat = highlights[i];
            var card = Card(cards, accents[i]);
            card.AddChild(Label(stat.Title.ToUpperInvariant(), 17, accents[i], true));
            card.AddChild(Label(Number(stat.Total), 34, Text, true));
            card.AddChild(Label(stat.Best == 0 ? "–" : $"{stat.Leader}  ·  {Number(stat.Best)}", 18, Subtle, true));
        }

        var body = Row(layout, 16);
        var peaks = Card(body, "607e8c", 1.32f);
        peaks.AddChild(Label("Fight highlights", 24, Gold));
        peaks.AddChild(Label("Select an encounter to inspect its relics.", 18, Subtle, true));
        foreach (var peak in highlights.Where(h => h.FightId != null))
        {
            var line = Row(peaks);
            var title = Label(peak.Title, 19, Text);
            title.CustomMinimumSize = new Vector2(158, 0);
            line.AddChild(title);
            var link = new Button
            {
                Text = peak.FightLabel, TooltipText = peak.FightLabel, ClipText = true,
                Alignment = HorizontalAlignment.Left, SizeFlagsHorizontal = Fill,
                CustomMinimumSize = new Vector2(0, 39), FocusMode = Control.FocusModeEnum.None
            };
            link.AddThemeFontSizeOverride("font_size", 18);
            link.AddThemeColorOverride("font_color", new Color(Teal));
            link.AddThemeStyleboxOverride("normal", Surface("243f49", "243f49", 12, 4));
            link.AddThemeStyleboxOverride("hover", Surface("34505c", "34505c", 12, 4));
            link.Pressed += () => jump(peak.FightId!, peak.Metric);
            line.AddChild(link);
            var amount = Label(Number(peak.FightTotal), 20, Text);
            amount.CustomMinimumSize = new Vector2(70, 0);
            amount.HorizontalAlignment = HorizontalAlignment.Right;
            line.AddChild(amount);
        }
        if (highlights.All(h => h.FightId == null))
            peaks.AddChild(Label("No completed fights with measured gains yet.", 18, Subtle, true));
        var efficiency = Card(body, "607e8c");
        efficiency.AddChild(Label("Efficiency", 24, Gold));
        Gauge(efficiency, "Block used", usage.Absorbed, usage.Block, "9dc5fa");
        Pair(efficiency, "Unused block", Number(usage.Unused));
        efficiency.AddChild(new Control { CustomMinimumSize = new Vector2(0, 6) });
        Gauge(efficiency, "Healing used", usage.Restored, usage.Offered, Teal);
        Pair(efficiency, "Overhealing", Number(usage.Overheal));
        Pair(efficiency, "Damage reduced", Number(rows.Sum(r => r.Totals.DamageReduced)));
        Pair(efficiency, "Energy gained", Number(rows.Sum(r => r.Totals.Energy)));
        Pair(efficiency, "Relic triggers", Number(rows.Sum(r => r.Totals.Activations)));
        var shop = Card(body, "607e8c");
        shop.AddChild(Label("Gold & purchases", 24, Gold));
        Pair(shop, "Gold gained", Number(rows.Sum(r => r.Totals.GoldGained)));
        Pair(shop, "Gold saved", Number(rows.Sum(r => r.Totals.GoldSaved)));
        Pair(shop, "Gold lost or blocked", Number(rows.Sum(r => r.Totals.GoldLost)));
        Pair(shop, "Spent on relics", Number(usage.Spent));
        shop.AddChild(new HSeparator());
        if (usage.Profit is { } profit)
        {
            Gauge(shop, "Paid back", usage.Returned, usage.Investment, Gold);
            Pair(shop, "After cost", Number(profit), profit >= 0 ? Teal : Coral);
            shop.AddChild(Label("Payback covers gold-producing relics only.", 16, Subtle, true));
        }
        else shop.AddChild(Label("No gold-producing relic purchases.", 17, Subtle, true));
        var foot = Label("Each total lists its leading relic. Direct and bonus damage can overlap. Net gold excludes purchase prices.", 17, Subtle, true);
        layout.AddChild(foot);
        return scroll;
    }
}
