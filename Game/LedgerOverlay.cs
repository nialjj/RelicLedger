using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;
using RelicLedger.Core;

namespace RelicLedger.Game;

/// <summary>Asset-free overlay. All nodes are native Godot classes; no generated scripts required.</summary>
public static class LedgerOverlay
{
    private static CanvasLayer? _layer;
    private static Control? _panel;
    private static OptionButton? _scope;
    private static OptionButton? _owner;
    private static LineEdit? _search;
    private static Tree? _table;
    private static Label? _summary;
    private static Label? _status;
    private static string _runId = "";
    private static string _scopeId = "";
    private static string _ownerId = "";
    private static string _scopeSignature = "";
    private static string _ownerSignature = "";
    private static readonly List<string> ScopeIds = new();
    private static readonly List<string> OwnerIds = new();
    private static string _renderSignature = "";

    private static readonly (string Title, string Tooltip, Func<MetricTotals, decimal> Value)[] Columns =
    {
        ("Damage", "Actual enemy HP lost to direct relic effects; overkill is excluded.", x => x.Damage),
        ("Bonus dmg", "Additional damage from observed relic damage modifiers. Indirect effects may be unmeasured.", x => x.BonusDamage),
        ("Draw", "Cards actually drawn by relic effects.", x => x.CardsDrawn),
        ("Heal", "HP actually restored; overhealing is excluded.", x => x.Healing),
        ("Block", "Block actually gained from a relic. Unused block is not counted as HP saved.", x => x.BlockGained),
        ("HP saved", "Relic block actually consumed by incoming damage, attributed in the order block was gained.", x => x.HealthSaved),
        ("Reduced", "Incoming damage removed at observed multiplier and HP-loss stages. Some of it could have been blocked.", x => x.DamageReduced),
        ("Energy", "Energy actually gained from relic effects.", x => x.Energy),
        ("Triggers", "Observed relic activations. A trigger does not always produce a measurable effect.", x => x.Activations),
        ("Powers", "Power stacks applied by relics. Later indirect value is not assumed.", x => x.PowersApplied),
        ("Gold gained", "Relic payouts and extra gold that reached the wallet.", x => x.GoldGained),
        ("Gold saved", "Discounts on completed shop purchases, after any shop sale.", x => x.GoldSaved),
        ("Gold lost", "Relic costs and gold denied by Ectoplasm. Excludes regular purchases.", x => x.GoldLost),
        ("Net gold", "Gold gained plus discounts, minus relic costs and blocked gold.", x => x.NetGold)
    };

    public static void Install()
    {
        if (_layer != null && GodotObject.IsInstanceValid(_layer)) return;
        if (Engine.GetMainLoop() is not SceneTree scene) return;

        _layer = new CanvasLayer { Name = "RelicLedgerOverlay", Layer = 110 };
        _layer.ProcessMode = Node.ProcessModeEnum.Always;
        var root = new Control { Name = "RelicLedgerRoot", MouseFilter = Control.MouseFilterEnum.Ignore };
        root.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _layer.AddChild(root);

        var launch = new Button
        {
            Text = "Relic stats  [F8]",
            TooltipText = "Open per-relic fight statistics and whole-run totals.",
            FocusMode = Control.FocusModeEnum.None,
            Shortcut = new Shortcut
            {
                Events = new Godot.Collections.Array { new InputEventKey { Keycode = Key.F8 } }
            }
        };
        launch.SetAnchorsPreset(Control.LayoutPreset.BottomRight);
        // Leave the bottom corner free for the discard pile. The game scales
        // these canvas offsets along with the End Turn button.
        launch.OffsetLeft = -205;
        launch.OffsetTop = -142;
        launch.OffsetRight = -20;
        launch.OffsetBottom = -101;
        launch.AddThemeFontSizeOverride("font_size", 18);
        root.AddChild(launch);

        var panel = new PanelContainer
        {
            Name = "RelicLedgerPanel",
            Visible = false,
            MouseFilter = Control.MouseFilterEnum.Stop,
            AnchorLeft = 0.035f,
            AnchorTop = 0.10f,
            AnchorRight = 0.965f,
            AnchorBottom = 0.88f
        };
        panel.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color("142028"),
            BorderColor = new Color("b29b68"),
            BorderWidthLeft = 1, BorderWidthRight = 1, BorderWidthTop = 1, BorderWidthBottom = 1,
            CornerRadiusTopLeft = 10, CornerRadiusTopRight = 10,
            CornerRadiusBottomLeft = 10, CornerRadiusBottomRight = 10,
            ContentMarginLeft = 22, ContentMarginRight = 22, ContentMarginTop = 18, ContentMarginBottom = 18,
            ShadowColor = new Color(0, 0, 0, 0.55f), ShadowSize = 18
        });
        root.AddChild(panel);
        _panel = panel;
        var layout = new VBoxContainer();
        layout.AddThemeConstantOverride("separation", 14);
        panel.AddChild(layout);

        var heading = new HBoxContainer();
        layout.AddChild(heading);
        var title = new Label { Text = "RELIC LEDGER", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        title.AddThemeFontSizeOverride("font_size", 28);
        title.AddThemeColorOverride("font_color", new Color("e4d3a9"));
        heading.AddChild(title);
        var save = new Button { Text = "Save report", TooltipText = "Save current statistics to the mod's local JSON report." };
        save.Pressed += () => { Tracker.Save(); Refresh(true); };
        heading.AddChild(save);
        var close = new Button { Text = "Close  [F8]", FocusMode = Control.FocusModeEnum.None };
        close.Pressed += () => panel.Hide();
        heading.AddChild(close);

        var filters = new HBoxContainer();
        filters.AddThemeConstantOverride("separation", 12);
        layout.AddChild(filters);
        _scope = new OptionButton { CustomMinimumSize = new Vector2(300, 38), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _scope.TooltipText = "Choose whole-run totals or one specific fight.";
        _scope.ItemSelected += i =>
        {
            if (i < 0 || i >= ScopeIds.Count) return;
            _scopeId = ScopeIds[(int)i]; Refresh(true);
        };
        filters.AddChild(_scope);
        _owner = new OptionButton { CustomMinimumSize = new Vector2(180, 38) };
        _owner.TooltipText = "Filter relics by their owner in multiplayer.";
        _owner.ItemSelected += i =>
        {
            if (i < 0 || i >= OwnerIds.Count) return;
            _ownerId = OwnerIds[(int)i]; Refresh(true);
        };
        filters.AddChild(_owner);
        _search = new LineEdit { PlaceholderText = "Search relics…", ClearButtonEnabled = true, CustomMinimumSize = new Vector2(210, 38) };
        _search.TextChanged += _ => Refresh(true);
        filters.AddChild(_search);

        _summary = new Label { Text = "No run tracked yet." };
        _summary.AddThemeColorOverride("font_color", new Color("8ccec0"));
        layout.AddChild(_summary);
        _table = new Tree
        {
            Columns = Columns.Length + 1,
            ColumnTitlesVisible = true,
            HideRoot = true,
            HideFolding = true,
            AllowSearch = false,
            ScrollHorizontalEnabled = true,
            ScrollVerticalEnabled = true,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0, 200)
        };
        _table.AddThemeFontSizeOverride("font_size", 17);
        _table.AddThemeColorOverride("font_color", new Color("e6ecec"));
        _table.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color("0e171e"),
            ContentMarginLeft = 8, ContentMarginRight = 8, ContentMarginTop = 8, ContentMarginBottom = 8
        });
        _table.SetColumnTitle(0, "Relic");
        _table.SetColumnCustomMinimumWidth(0, 225);
        _table.SetColumnExpand(0, true);
        _table.SetColumnExpandRatio(0, 3);
        for (var i = 0; i < Columns.Length; i++)
        {
            _table.SetColumnTitle(i + 1, Columns[i].Title);
            _table.SetColumnCustomMinimumWidth(i + 1, Columns[i].Title.Length switch
            {
                >= 11 => 122, >= 9 => 109, >= 8 => 98, _ => 85
            });
            _table.SetColumnTitleAlignment(i + 1, HorizontalAlignment.Right);
            _table.SetColumnExpand(i + 1, false);
        }
        layout.AddChild(_table);
        var note = new Label
        {
            Text = "HP saved counts relic block that absorbed damage, in gain order. Net gold adds gains and discounts, then subtracts relic costs and blocked income.",
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        note.AddThemeFontSizeOverride("font_size", 15);
        note.AddThemeColorOverride("font_color", new Color("b0bec7"));
        layout.AddChild(note);
        _status = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
        _status.AddThemeFontSizeOverride("font_size", 14);
        _status.AddThemeColorOverride("font_color", new Color("a5afb5"));
        layout.AddChild(_status);

        launch.Pressed += () =>
        {
            panel.Visible = !panel.Visible;
            if (panel.Visible) Refresh(true);
            else _search?.ReleaseFocus();
        };
        var refresh = new Timer { WaitTime = 0.5, Autostart = true, IgnoreTimeScale = true };
        refresh.Timeout += () =>
        {
            Tracker.FlushGoldReport();
            if (panel.Visible) Refresh(false);
        };
        _layer.AddChild(refresh);
        scene.Root.CallDeferred(Node.MethodName.AddChild, _layer);
    }

    private static void Refresh(bool force)
    {
        if (_scope == null || _owner == null || _search == null || _table == null || _summary == null || _status == null) return;
        try
        {
            LedgerSnapshot? snapshot;
            lock (Tracker.Gate) snapshot = Tracker.Current?.Snapshot();
            _status.Text = Tracker.Status;
            if (snapshot == null)
            {
                ScopeIds.Clear(); ScopeIds.Add("");
                OwnerIds.Clear(); OwnerIds.Add("");
                _runId = ""; _scopeId = ""; _ownerId = "";
                _scopeSignature = ""; _ownerSignature = ""; _renderSignature = "";
                _scope.Clear(); _scope.AddItem("Whole run");
                _owner.Clear(); _owner.AddItem("All players");
                _owner.Visible = false;
                _table.Clear();
                _summary.Text = "Start or continue a run to track relic effects.";
                return;
            }
            if (_runId != snapshot.RunId)
            {
                _runId = snapshot.RunId;
                _scopeId = ""; _ownerId = "";
                ScopeIds.Clear(); OwnerIds.Clear();
                _scopeSignature = ""; _ownerSignature = "";
                _search.Text = "";
                force = true;
            }
            var scopeSignature = string.Join("|", snapshot.Fights.Select(f => f.Id + f.Label + f.Completed));
            if (_scopeSignature != scopeSignature || ScopeIds.Count == 0)
            {
                _scopeSignature = scopeSignature;
                _scope.Clear(); ScopeIds.Clear();
                _scope.AddItem("Whole run"); ScopeIds.Add("");
                foreach (var fight in snapshot.Fights)
                {
                    _scope.AddItem(fight.Label + (fight.Completed ? "" : "  • current"));
                    ScopeIds.Add(fight.Id);
                }
                var selected = ScopeIds.IndexOf(_scopeId);
                _scope.Select(Math.Max(selected, 0));
                if (selected < 0) _scopeId = "";
                force = true;
            }
            var owners = snapshot.Relics.Select(r => r.Source.OwnerId).Distinct().OrderBy(x => x).ToArray();
            var ownerSignature = string.Join("|", owners);
            if (_ownerSignature != ownerSignature || OwnerIds.Count == 0)
            {
                _ownerSignature = ownerSignature;
                _owner.Clear(); OwnerIds.Clear();
                _owner.AddItem("All players"); OwnerIds.Add("");
                foreach (var owner in owners) { _owner.AddItem($"P{OwnerIds.Count}  ·  {owner}"); OwnerIds.Add(owner); }
                var selected = OwnerIds.IndexOf(_ownerId);
                _owner.Select(Math.Max(selected, 0));
                if (selected < 0) _ownerId = "";
                _owner.Visible = owners.Length > 1;
                force = true;
            }

            var fightScope = snapshot.Fights.FirstOrDefault(f => f.Id == _scopeId);
            var relics = fightScope == null ? snapshot.Relics : fightScope.Relics;
            var rows = relics
                .Where(r => _ownerId.Length == 0 || r.Source.OwnerId == _ownerId)
                .Where(r => string.IsNullOrWhiteSpace(_search.Text) || r.Source.DisplayName.Contains(_search.Text.Trim(), StringComparison.OrdinalIgnoreCase) || r.Source.RelicId.Contains(_search.Text.Trim(), StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(r => r.Totals.Damage + r.Totals.BonusDamage + r.Totals.HealthSaved + r.Totals.Healing)
                .ThenBy(r => r.Source.DisplayName)
                .ToArray();
            var signature = _scopeId + _ownerId + _search.Text + string.Join(";", rows.Select(r => r.Source.Key + ":" + r.Source.DisplayName + ":" + string.Join(",", Columns.Select(c => c.Value(r.Totals)))));
            if (!force && signature == _renderSignature) return;
            _renderSignature = signature;
            var vertical = _table.GetChildren(true).OfType<VScrollBar>().FirstOrDefault();
            var scroll = vertical?.Value ?? 0;
            _table.Clear();
            var root = _table.CreateItem();
            var total = _table.CreateItem(root);
            total.CustomMinimumHeight = 34;
            total.SetText(0, "TOTAL  ·  " + rows.Length + " relics");
            for (var i = 0; i <= Columns.Length; i++)
            {
                total.SetCustomColor(i, new Color("e4d3a9"));
                total.SetCustomBgColor(i, new Color("263536"));
                if (i > 0)
                {
                    var measuredNet = Columns[i - 1].Title == "Net gold" && rows.Any(r => HasGold(r.Totals));
                    total.SetText(i, Format(rows.Sum(r => Columns[i - 1].Value(r.Totals)), measuredNet));
                    total.SetTextAlignment(i, HorizontalAlignment.Right);
                    total.SetTooltipText(i, Columns[i - 1].Tooltip);
                }
            }
            foreach (var relic in rows)
            {
                var item = _table.CreateItem(root);
                item.CustomMinimumHeight = 31;
                var ownerSuffix = owners.Length > 1 && _ownerId.Length == 0 ? "  ·  P" + (Array.IndexOf(owners, relic.Source.OwnerId) + 1) : "";
                item.SetText(0, relic.Source.DisplayName + ownerSuffix);
                item.SetTooltipText(0, relic.Source.RelicId + "\nOwner: " + relic.Source.OwnerId);
                for (var i = 0; i < Columns.Length; i++)
                {
                    var amount = Columns[i].Value(relic.Totals);
                    var measuredNet = Columns[i].Title == "Net gold" && HasGold(relic.Totals);
                    item.SetText(i + 1, Format(amount, measuredNet));
                    item.SetTextAlignment(i + 1, HorizontalAlignment.Right);
                    item.SetTooltipText(i + 1, Columns[i].Tooltip);
                    item.SetCustomColor(i + 1, amount == 0 && !measuredNet ? new Color("64717d")
                        : amount < 0 ? new Color("ffab96") : measuredNet ? new Color("ffda89") : new Color("e6ecec"));
                }
            }
            if (vertical != null) vertical.Value = scroll;
            _summary.Text = fightScope == null
                ? $"Whole run  ·  {snapshot.Fights.Count} fights recorded  ·  includes effects between fights"
                : fightScope.Label + (fightScope.Completed ? "  ·  completed" : "  ·  live");
        }
        catch (Exception ex)
        {
            _status.Text = "Relic Ledger display: " + ex.Message;
        }
    }

    private static bool HasGold(MetricTotals t) => t.GoldGained != 0 || t.GoldSaved != 0 || t.GoldLost != 0;
    private static string Format(decimal value, bool showZero = false) =>
        value == 0 && !showZero ? "–" : RelicBreakdown.Format(value);
}
