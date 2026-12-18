using System;
using System.Collections.Generic;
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
        ("Flashes", "How often the relic flashed. Some effects happen silently.", x => x.Activations),
        ("Powers", "Power stacks applied by relics. Later indirect value is not assumed.", x => x.PowersApplied),
        ("Gold gained", "Relic payouts and extra gold that reached the wallet.", x => x.GoldGained),
        ("Gold saved", "Discounts on completed shop purchases, after any shop sale.", x => x.GoldSaved),
        ("Gold lost", "Relic costs and gold denied by Ectoplasm. Excludes regular purchases.", x => x.GoldLost),
        ("Net gold", "Gold gained plus discounts, minus relic costs and blocked gold.", x => x.NetGold)
    };


    private enum Page { Relics, Mechanics, Efficiency, Report }
    private static Mechanic[] _mechanics = Array.Empty<Mechanic>();
    private static Page _page;
    private static int _sort = -1;
    private static bool _ascending;
    private static readonly List<Button> Tabs = new();
    private static readonly List<FinishedRun?> Runs = new();
    private static FinishedRun? _archive;
    private static FinishedRun? _knownEnd;
    private static Ledger? _knownLedger;
    private static VBoxContainer _layout = null!;
    private static Label _note = null!;
    private static OptionButton _runs = null!;
    private static Button _save = null!;
    private static HBoxContainer _filters = null!;
    private static Button _launch = null!;
    private static ScrollContainer? _recap;
    private static readonly (string Title, string Tooltip, Func<ResourceUse, decimal?> Value, bool Percent)[] Uses =
    {
        ("Block", "Block granted.", x => x.Block > 0 ? x.Block : null, false),
        ("Absorbed", "Relic block spent against incoming hits.", x => x.Block > 0 ? x.Absorbed : null, false),
        ("Unused", "Includes block still available in a live fight.", x => x.Block > 0 ? x.Unused : null, false),
        ("Block used", "Share of granted block that absorbed damage.", x => x.BlockPercent, true),
        ("Heal offered", "Total healing before the max HP cap, observed since v0.5.", x => x.Offered > 0 ? x.Offered : null, false),
        ("Restored", "Healing received from these measured offers.", x => x.Offered > 0 ? x.Restored : null, false),
        ("Overheal", "Healing above the missing HP.", x => x.Offered > 0 ? x.Overheal : null, false),
        ("Heal used", "Share of offered HP that was restored.", x => x.HealPercent, true),
        ("Price paid", "Amount actually charged for this relic.", x => x.Spent > 0 ? x.Spent : null, false),
        ("Returned", "Net gold credited to purchased gold-producing relics.", x => x.Investment > 0 ? x.Returned : null, false),
        ("After cost", "Net gold minus the price of gold-producing relics.", x => x.Profit, false),
        ("Paid back", "100% means the relic has paid for itself in gold.", x => x.Payback, true)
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
            AnchorTop = 0.07f,
            AnchorRight = 0.965f,
            AnchorBottom = 0.93f
        };
        LedgerStyle.Frame(panel);
        root.AddChild(panel);
        _panel = panel;
        var layout = new VBoxContainer();
        layout.AddThemeConstantOverride("separation", 14);
        panel.AddChild(layout);

        _layout = layout;
        Tabs.Clear();
        var heading = new HBoxContainer();
        heading.AddThemeConstantOverride("separation", 10);
        layout.AddChild(heading);
        var title = RunReportView.Label("Relic Ledger", 35, LedgerStyle.Gold, 1, true);
        heading.AddChild(title);
        foreach (var (name, page) in new[] { ("Relics", Page.Relics), ("Mechanics", Page.Mechanics), ("Efficiency & shop", Page.Efficiency), ("Run report", Page.Report) })
        {
            var tab = new Button
            {
                Name = "Ledger" + page, Text = name, FocusMode = Control.FocusModeEnum.None,
                CustomMinimumSize = new Vector2(page == Page.Efficiency ? 224 : 156, 43)
            };
            tab.AddThemeFontSizeOverride("font_size", 19);
            tab.Pressed += () => SelectPage(page);
            Tabs.Add(tab);
            heading.AddChild(tab);
        }
        _save = new Button { Text = "Save report", TooltipText = "Save current statistics to the mod's local JSON report." };
        _save.Pressed += () => { Tracker.Save(); Refresh(true); };
        heading.AddChild(_save);
        var close = new Button { Text = "Close  [F8]", FocusMode = Control.FocusModeEnum.None };
        close.Pressed += () => panel.Hide();
        heading.AddChild(close);

        layout.AddChild(LedgerStyle.Line());
        var filters = _filters = new HBoxContainer();
        filters.AddThemeConstantOverride("separation", 12);
        layout.AddChild(filters);
        _scope = new OptionButton { Name = "EncounterPicker", CustomMinimumSize = new Vector2(300, 38), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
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
        _search = new LineEdit { PlaceholderText = "Search relics…", ClearButtonEnabled = true, CustomMinimumSize = new Vector2(350, 38) };
        _search.TextChanged += _ => Refresh(true);
        filters.AddChild(_search);


        _runs = new OptionButton
        {
            Name = "RunPicker", FitToLongestItem = false, CustomMinimumSize = new Vector2(405, 38),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            TooltipText = "View the current run or select a recent finished run."
        };
        _runs.ItemSelected += i =>
        {
            if (i < 0 || i >= Runs.Count) return;
            _archive = Runs[(int)i];
            _runId = "";
            SelectPage(_archive == null ? Page.Relics : Page.Report);
        };
        heading.AddChild(_runs);
        heading.MoveChild(_runs, 1);
        _runs.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
        _runs.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        foreach (var button in new[] { _runs, _scope, _owner }) LedgerStyle.ButtonStyle(button, field:true);
        LedgerStyle.ButtonStyle(close);
        LedgerStyle.ButtonStyle(_save);
        LedgerStyle.ButtonStyle(launch,field:true);
        _search.AddThemeStyleboxOverride("normal", LedgerStyle.Field(LedgerStyle.Deep, LedgerStyle.Rule,12,6));
        _search.AddThemeFontSizeOverride("font_size",18);
        _summary = new Label { Text = "No run tracked yet." };
        _summary.AddThemeColorOverride("font_color", new Color(LedgerStyle.Muted));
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
        LedgerStyle.Table(_table);
        _table.SetColumnTitle(0, "Relic");
        _table.SetColumnCustomMinimumWidth(0, 225);
        _table.SetColumnExpand(0, true);
        _table.SetColumnExpandRatio(0, 3);
        layout.AddChild(_table);
        var note = new Label
        {
            Text = "HP saved counts relic block that absorbed damage, in gain order. Net gold adds gains and discounts, then subtracts relic costs and blocked income.",
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        note.AddThemeFontSizeOverride("font_size", 15);
        note.AddThemeColorOverride("font_color", new Color(LedgerStyle.Muted));
        _note = note;
        layout.AddChild(note);
        _status = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
        _status.AddThemeFontSizeOverride("font_size", 14);
        _status.AddThemeColorOverride("font_color", new Color(LedgerStyle.Muted));
        layout.AddChild(_status);

        _launch = launch;
        panel.VisibilityChanged += () =>
        {
            // Keep the shortcut active, but don't leave a button under the open report.
            launch.Modulate = panel.Visible ? Colors.Transparent : Colors.White;
            launch.MouseFilter = panel.Visible ? Control.MouseFilterEnum.Ignore : Control.MouseFilterEnum.Stop;
        };
        launch.Pressed += () =>
        {
            if (panel.Visible)
            {
                _search?.ReleaseFocus();
                panel.Hide();
            }
            else
            {
                Open();
                panel.Show();
            }
        };
        _table.ColumnTitleClicked += (col, mouse) =>
        {
            if (mouse != (long)MouseButton.Left || col < 0 || col >= _table.Columns) return;
            _ascending = _sort == col ? !_ascending : col == 0;
            _sort = (int)col;
            Callable.From(() => Refresh(true)).CallDeferred();
        };
        var refresh = new Timer { WaitTime = 0.5, Autostart = true, IgnoreTimeScale = true };
        refresh.Timeout += () =>
        {
            Tracker.FlushGoldReport();
            var end = RunReports.Current;
            if (_knownLedger != Tracker.Current || _knownEnd != end)
            {
                UpdateLaunch(end);
                if (panel.Visible) Open();
            }
            if (panel.Visible) Refresh(false);
        };
        _layer.AddChild(refresh);
        scene.Root.CallDeferred(Node.MethodName.AddChild, _layer);
    }

    private static void UpdateLaunch(FinishedRun? end)
    {
        _knownLedger = Tracker.Current;
        _knownEnd = end;
        _launch.Text = end == null ? "Relic stats  [F8]" : "Run report  [F8]";
        _launch.TooltipText = end == null ? "Open relic statistics and past runs."
            : "View your fights, relic leaders and shop payback.";
        _launch.AddThemeColorOverride("font_color", new Color(end == null ? "e8edef" : "ffda89"));
        _launch.OffsetLeft = end == null ? -205 : -258;
        _launch.OffsetTop = end == null ? -142 : -160;
        LedgerStyle.ButtonStyle(_launch, field:true);
    }

    private static void Open()
    {
        try
        {
            UpdateLaunch(RunReports.Current);
            Runs.Clear();
            _runs.Clear();
            if (_knownLedger != null && _knownEnd == null)
            {
                Runs.Add(null);
                _runs.AddItem("Current run");
            }
            foreach (var report in RunReports.History())
            {
                Runs.Add(report);
                _runs.AddItem(report.Caption);
            }
            _runs.Visible = Runs.Count > 1 || Runs.FirstOrDefault() != null;
            if (Runs.Count > 0) _runs.Select(0);
            _archive = Runs.FirstOrDefault();
            _runId = "";
            SelectPage(_archive == null ? Page.Relics : Page.Report);
        }
        catch (Exception ex) { Tracker.Log("Report list: " + ex.Message); }
    }

    private static void SelectPage(Page page)
    {
        if (page != _page) { _sort = -1; _ascending = false; }
        _page = page;
        for (int i = 0; i < Tabs.Count; i++)
        {
            bool selected = i == (int)page;
            LedgerStyle.ButtonStyle(Tabs[i], selected);
        }
        _save.Visible = _archive == null && Tracker.Current != null;
        _note.Text = page == Page.Mechanics
            ? "Only relic contributions count. Orb damage, block and energy are included in the Relics totals."
            : page == Page.Efficiency
            ? "Unused block includes block still available. Payback compares gold returns to the price of gold-producing relics only."
            : "Select a column to sort. HP saved counts block spent on hits. Net gold excludes the price of relics.";
        Refresh(true);
    }

    private static void Jump(string fightId, Metric metric)
    {
        _scopeId = fightId;
        _search!.Text = "";
        _scope!.Select(ScopeIds.IndexOf(fightId));
        var mechanic = Array.FindIndex(_mechanics, m => m.Metric == metric);
        SelectPage(mechanic < 0 ? Page.Relics : Page.Mechanics);
        _sort = mechanic >= 0 ? mechanic + 1 : metric switch
        {
            Metric.Damage => 1, Metric.BonusDamage => 2, Metric.CardsDrawn => 3, Metric.Healing => 4,
            Metric.HealthSaved => 6, Metric.NetGold => 14, _ => -1
        };
        _ascending = false;
        Refresh(true);
    }

    private static void Refresh(bool force)
    {
        if (!force && _archive != null) return;
        if (_scope == null || _owner == null || _search == null || _table == null || _summary == null || _status == null) return;
        try
        {
            LedgerSnapshot? snapshot;
            lock (Tracker.Gate) snapshot = _archive?.Snapshot ?? Tracker.Current?.Snapshot();
            _status.Text = _archive?.Caption ?? Tracker.Status;
            foreach (var tab in Tabs) tab.Disabled = snapshot == null;
            if (snapshot == null)
            {
                Tabs[(int)Page.Mechanics].Hide();
                _mechanics = Array.Empty<Mechanic>();
                ScopeIds.Clear(); ScopeIds.Add("");
                OwnerIds.Clear(); OwnerIds.Add("");
                _runId = ""; _scopeId = ""; _ownerId = "";
                _scopeSignature = ""; _ownerSignature = ""; _renderSignature = "";
                _scope.Clear(); _scope.AddItem("Whole run");
                _owner.Clear(); _owner.AddItem("All players");
                _owner.Visible = false;
                _table.Clear();
                if (_recap != null) _recap.Hide();
                _filters.Show();
                _summary.Visible = _table.Visible = _scope.Visible = _search.Visible = _note.Visible = _status.Visible = true;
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

            // A new column may appear mid-fight. Keep sorting by the same
            // mechanic and keep the columns stable between the fight and run.
            var metrics = Mechanics.Present(snapshot.Relics.Where(r =>
                _ownerId.Length == 0 || r.Source.OwnerId == _ownerId));
            if (!_mechanics.SequenceEqual(metrics))
            {
                if (_page == Page.Mechanics && _sort > 0 && _sort <= _mechanics.Length)
                {
                    var next = Array.IndexOf(metrics, _mechanics[_sort - 1]);
                    _sort = next < 0 ? -1 : next + 1;
                }
                _mechanics = metrics;
                force = true;
            }
            Tabs[(int)Page.Mechanics].Visible = _mechanics.Length > 0 || _page == Page.Mechanics;
            bool recap = _page == Page.Report;
            _summary.Visible = _table.Visible = _scope.Visible = _search.Visible = _note.Visible = !recap;
            _status.Visible = !recap && _archive == null;
            _filters.Visible = !recap || _owner.Visible;
            if (_archive != null)
                _runs.Text = "History    ·    " + _archive.FinishedUtc.ToLocalTime().ToString("dd MMM yyyy, HH:mm");
            else if (_runs.ItemCount > 0) _runs.Text = "Current run";
            if (_recap != null) _recap.Visible = recap;
            if (recap)
            {
                var stamp = _runId + _ownerId + _scopeSignature + string.Join("|", snapshot.Relics.Select(r => r.Totals));
                if (!force && stamp == _renderSignature) return;
                if (_recap != null) { _layout.RemoveChild(_recap); _recap.QueueFree(); }
                _recap = RunReportView.Build(snapshot, _archive, _ownerId, Jump);
                _layout.AddChild(_recap);
                _renderSignature = stamp;
                return;
            }

            var fightScope = snapshot.Fights.FirstOrDefault(f => f.Id == _scopeId);
            var relics = fightScope == null ? snapshot.Relics : fightScope.Relics;
            var rows = relics
                .Where(r => _ownerId.Length == 0 || r.Source.OwnerId == _ownerId)
                .Where(r => _page != Page.Mechanics || _mechanics.Any(m => r.Totals.Get(m.Metric) > 0))
                .Where(r => string.IsNullOrWhiteSpace(_search.Text) || r.Source.DisplayName.Contains(_search.Text.Trim(), StringComparison.OrdinalIgnoreCase) || r.Source.RelicId.Contains(_search.Text.Trim(), StringComparison.OrdinalIgnoreCase))
                .ToArray();
            var signature = _scopeId + _ownerId + _search.Text + string.Join(";", rows.Select(r => r.Source.Key + r.Source.DisplayName + r.Totals));
            if (!force && signature == _renderSignature) return;
            RenderTable(rows, owners);
            _renderSignature = signature;
            _summary.Text = _page == Page.Mechanics && rows.Length == 0
                ? "No matching relic mechanics recorded for this selection."
                : fightScope == null
                ? "Whole run  ·  " + RunReportView.Count(snapshot.Fights.Count, "fight") + " recorded  ·  includes effects between fights"
                : fightScope.Label + (fightScope.Completed ? "  ·  completed" : "  ·  live");
        }
        catch (Exception ex)
        {
            _status.Text = "Relic Ledger display: " + ex.Message;
            Tracker.Log(_status.Text);
        }
    }

    private static void RenderTable(RelicSnapshot[] rows, string[] owners)
    {
        var table = _table!;
        bool efficiency = _page == Page.Efficiency;
        bool mechanics = _page == Page.Mechanics;
        int count = mechanics ? _mechanics.Length : efficiency ? Uses.Length : Columns.Length;
        var uses = rows.ToDictionary(r => r.Source.Key, r => ResourceUse.For(r.Totals, r.Source.RelicId));
        var combined = ResourceUse.Combine(uses.Values);
        decimal? Get(RelicSnapshot r, int index) => mechanics ? r.Totals.Get(_mechanics[index].Metric) : efficiency ? Uses[index].Value(uses[r.Source.Key]) : Columns[index].Value(r.Totals);
        string Title(int i) => i == 0 ? "Relic" : mechanics ? _mechanics[i-1].Title : efficiency ? Uses[i-1].Title : Columns[i-1].Title;
        string Tip(int i) => mechanics ? _mechanics[i].Tooltip : efficiency ? Uses[i].Tooltip : Columns[i].Tooltip;
        string Cell(decimal? value, int i, bool goldActivity)
        {
            if (!value.HasValue) return "–";
            if (efficiency && Uses[i].Percent) return ResourceUse.Percent(value);
            return Format(value.Value, efficiency || !mechanics && i == Columns.Length - 1 && goldActivity);
        }

        IOrderedEnumerable<RelicSnapshot> ordered;
        if (_sort == 0) ordered = _ascending ? rows.OrderBy(r => r.Source.DisplayName)
            : rows.OrderByDescending(r => r.Source.DisplayName);
        else if (_sort > 0 && _sort <= count)
        {
            var withValue = rows.OrderBy(r => !Get(r, _sort - 1).HasValue);
            ordered = _ascending ? withValue.ThenBy(r => Get(r, _sort - 1))
                : withValue.ThenByDescending(r => Get(r, _sort - 1));
        }
        else if (efficiency) ordered = rows.OrderByDescending(r => uses[r.Source.Key].Spent)
            .ThenByDescending(r => uses[r.Source.Key].Block + uses[r.Source.Key].Offered);
        else ordered = rows.OrderByDescending(r => r.Totals.Damage + r.Totals.BonusDamage + r.Totals.HealthSaved + r.Totals.Healing);

        var vertical = table.GetChildren(true).OfType<VScrollBar>().FirstOrDefault();
        var scroll = vertical?.Value ?? 0;
        table.Clear();
        if (table.Columns != count + 1) table.Columns = count + 1;
        for (var i = 0; i <= count; i++)
        {
            var name = Title(i);
            table.SetColumnTitle(i, name + (_sort != i ? "" : _ascending ? " ▲" : " ▼"));
            if (i == 0) continue;
            table.SetColumnCustomMinimumWidth(i, mechanics ? Math.Max(124, name.Length * 12 + 39) : (name.Length switch
            {
                >= 11 => 122, >= 9 => 109, >= 8 => 98, _ => 85
            }) + (_sort == i ? 19 : 0));
            table.SetColumnTitleAlignment(i, HorizontalAlignment.Right);
            table.SetColumnExpand(i, mechanics);
        }

        var root = table.CreateItem();
        var total = table.CreateItem(root);
        total.CustomMinimumHeight = 42;
        total.SetText(0, "TOTAL  ·  " + RunReportView.Count(rows.Length, "relic"));
        for (var i = 0; i <= count; i++)
        {
            total.SetCustomColor(i, new Color(LedgerStyle.Gold));
            total.SetCustomBgColor(i, new Color("39302a"));
            if (i == 0) continue;
            var value = efficiency ? Uses[i-1].Value(combined) : rows.Sum(r => Get(r, i-1) ?? 0);
            total.SetText(i, Cell(value, i-1, rows.Any(r => HasGold(r.Totals))));
            total.SetTextAlignment(i, HorizontalAlignment.Right);
            total.SetTooltipText(i, Tip(i-1));
        }
        foreach (var relic in ordered.ThenBy(r => r.Source.DisplayName))
        {
            var item = table.CreateItem(root);
            item.CustomMinimumHeight = 44;
            if (LedgerStyle.Icon(relic.Source.RelicId) is { } icon)
            {
                item.SetIcon(0, icon);
                item.SetIconMaxWidth(0, 40);
            }
            var ownerSuffix = owners.Length > 1 && _ownerId.Length == 0 ? "  ·  P" + (Array.IndexOf(owners, relic.Source.OwnerId) + 1) : "";
            item.SetText(0, relic.Source.DisplayName + ownerSuffix);
            item.SetTooltipText(0, relic.Source.RelicId + "\nOwner: " + relic.Source.OwnerId);
            for (var i = 0; i < count; i++)
            {
                var amount = Get(relic, i);
                var value = Cell(amount, i, HasGold(relic.Totals));
                item.SetText(i + 1, value);
                item.SetTextAlignment(i + 1, HorizontalAlignment.Right);
                item.SetTooltipText(i + 1, Tip(i));
                var color = value == "–" ? "6a605b" : amount < 0 ? "ffab96"
                    : efficiency && Uses[i].Percent ? "94e5d2" : !mechanics && i == count - 1 ? "ffda89" : LedgerStyle.Ivory;
                item.SetCustomColor(i + 1, new Color(color));
            }
        }
        if (vertical != null) vertical.Value = scroll;
    }

    private static bool HasGold(MetricTotals t) => t.GoldGained != 0 || t.GoldSaved != 0 || t.GoldLost != 0;
    private static string Format(decimal value, bool showZero = false) =>
        value == 0 && !showZero ? "–" : RelicBreakdown.Format(value);
}
