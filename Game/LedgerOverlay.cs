using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Nodes;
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
    private static ScrollContainer? _table;
    private static OptionButton _effect = null!;
    private static Metric? _metric;
    private static Button _order = null!;
    private static bool _byName;
    private static bool _reverse;
    private static string? _expanded;
    private static bool _closing;
    private static string _filterSignature = "";
    private static Label? _status;
    private static string _runId = "";
    private static string _scopeId = "";
    private static string _ownerId = "";
    private static string _scopeSignature = "";
    private static string _ownerSignature = "";
    private static readonly List<string> ScopeIds = new();
    private static readonly List<string> OwnerIds = new();
    private static string _renderSignature = "";

    private enum Page { Relics, Mechanics, Efficiency, Report }
    private static Page _page;
    private static readonly List<Button> Tabs = new();
    private static readonly List<FinishedRun?> Runs = new();
    private static FinishedRun? _archive;
    private static FinishedRun? _knownEnd;
    private static Ledger? _knownLedger;
    private static VBoxContainer _layout = null!;
    private static OptionButton _runs = null!;
    private static Button _save = null!;
    private static HBoxContainer _filters = null!;
    private static Button _launch = null!;
    private static ScrollContainer? _recap;

    // Intercept the key before the game turns it into pause/back, even when
    // the search box owns keyboard focus. Leave other menus' Escape alone.
    private static bool HandleEscape(NGame __instance, InputEvent __0)
    {
        if (__0 is not InputEventKey key || (key.Keycode != Key.Escape && key.PhysicalKeycode != Key.Escape))
            return true;
        if (key.Pressed && !key.Echo)
        {
            _closing = GodotObject.IsInstanceValid(_panel) && _panel!.IsVisibleInTree();
            if (_closing) Close();
        }
        if (!_closing) return true;
        __instance.GetViewport().SetInputAsHandled();
        if (!key.Pressed) _closing = false;
        return false;
    }

    // An open OptionButton routes key events to its own Window instead of NGame.
    private static void PreparePicker(OptionButton picker)
    {
        LedgerStyle.ButtonStyle(picker, field:true);
        var popup = picker.GetPopup();
        popup.AddThemeStyleboxOverride("panel", LedgerStyle.Field("211e23", LedgerStyle.Rule, 10, 8));
        popup.AddThemeStyleboxOverride("hover", LedgerStyle.Field("40352d", LedgerStyle.Rule, 5, 3, 0));
        popup.AddThemeColorOverride("font_color", new Color(LedgerStyle.Ivory));
        popup.AddThemeColorOverride("font_hover_color", new Color(LedgerStyle.Gold));
        popup.AddThemeFontSizeOverride("font_size", 20);
        popup.AddThemeConstantOverride("v_separation", 10);
        popup.WindowInput += input =>
        {
            if (input is not InputEventKey { Pressed:true, Echo:false } key || !popup.Visible) return;
            bool escape = key.Keycode == Key.Escape || key.PhysicalKeycode == Key.Escape;
            if (!escape && key.Keycode != Key.F8) return;
            _closing = escape;
            popup.SetInputAsHandled();
            popup.Hide();
            Close();
        };
    }

    private static void Close()
    {
        _search?.ReleaseFocus();
        _panel?.Hide();
    }

    public static void Install(Harmony harmony)
    {
        if (_layer != null && GodotObject.IsInstanceValid(_layer)) return;
        if (Engine.GetMainLoop() is not SceneTree scene) return;

        harmony.Patch(AccessTools.DeclaredMethod(typeof(NGame), nameof(NGame._Input)),
            prefix: new HarmonyMethod(typeof(LedgerOverlay), nameof(HandleEscape)));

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

        var shade = new ColorRect
        {
            Name = "LedgerBackdrop", Color = new Color(0, 0, 0, .43f), Visible = false,
            MouseFilter = Control.MouseFilterEnum.Stop
        };
        shade.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        root.AddChild(shade);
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
        var close = new Button { Name = "LedgerClose", Text = "Close  [Esc]", FocusMode = Control.FocusModeEnum.None };
        close.Pressed += Close;
        heading.AddChild(close);

        layout.AddChild(LedgerStyle.Line());
        var filters = _filters = new HBoxContainer();
        filters.AddThemeConstantOverride("separation", 12);
        layout.AddChild(filters);
        _scope = new OptionButton { Name = "EncounterPicker", CustomMinimumSize = new Vector2(265, 38), FitToLongestItem = false, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _scope.TooltipText = "Choose whole-run totals or one specific fight.";
        _scope.ItemSelected += i =>
        {
            if (i < 0 || i >= ScopeIds.Count) return;
            _scopeId = ScopeIds[(int)i];
            if (_table != null) _table.ScrollVertical = 0;
            Refresh(true);
        };
        filters.AddChild(_scope);
        _owner = new OptionButton { FitToLongestItem = false, CustomMinimumSize = new Vector2(155, 38) };
        _owner.TooltipText = "Filter relics by their owner in multiplayer.";
        _owner.ItemSelected += i =>
        {
            if (i < 0 || i >= OwnerIds.Count) return;
            _ownerId = OwnerIds[(int)i];
            if (_table != null) _table.ScrollVertical = 0;
            Refresh(true);
        };
        filters.AddChild(_owner);
        _search = new LineEdit { Name = "RelicSearch", PlaceholderText = "Search relics…", ClearButtonEnabled = true, CustomMinimumSize = new Vector2(290, 38) };
        _search.TextChanged += _ =>
        {
            if (_table != null) _table.ScrollVertical = 0;
            Refresh(true);
        };
        _effect = new OptionButton { Name = "EffectPicker", CustomMinimumSize = new Vector2(360, 38),
            FitToLongestItem = false, TooltipText = "Choose an effect to see its total and rank contributing relics." };
        _effect.ItemSelected += index =>
        {
            _metric = index > 0 ? (Metric)_effect.GetItemId((int)index) : null;
            _byName = _reverse = false;
            _expanded = null;
            if (_table != null) _table.ScrollVertical = 0;
            Refresh(true);
        };
        filters.AddChild(_effect);
        _order = new Button { Name = "RelicOrder", FocusMode = Control.FocusModeEnum.None,
            CustomMinimumSize = new Vector2(148, 38) };
        _order.Pressed += () =>
        {
            if (_metric.HasValue || _page == Page.Efficiency) _reverse = !_reverse;
            else _byName = !_byName;
            Refresh(true);
        };
        LedgerStyle.ButtonStyle(_order, field:true);
        filters.AddChild(_order);
        filters.AddChild(_search);


        _runs = new OptionButton
        {
            Name = "RunPicker", FitToLongestItem = false, CustomMinimumSize = new Vector2(340, 38),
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
        foreach (var button in new[] { _runs, _scope, _owner, _effect }) PreparePicker(button);
        LedgerStyle.ButtonStyle(close);
        LedgerStyle.ButtonStyle(_save);
        LedgerStyle.ButtonStyle(launch,field:true);
        _search.AddThemeStyleboxOverride("normal", LedgerStyle.Field(LedgerStyle.Deep, LedgerStyle.Rule,12,6));
        _search.AddThemeFontSizeOverride("font_size",18);
        _status = RunReportView.Label("", 17, LedgerStyle.Coral);
        _status.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _status.Visible = false;
        layout.AddChild(_status);
        _launch = launch;
        panel.VisibilityChanged += () =>
        {
            shade.Visible = panel.Visible;
            // Keep the shortcut active, but don't leave a button under the open report.
            launch.Modulate = panel.Visible ? Colors.Transparent : Colors.White;
            launch.MouseFilter = panel.Visible ? Control.MouseFilterEnum.Ignore : Control.MouseFilterEnum.Stop;
        };
        launch.Pressed += () =>
        {
            if (panel.Visible)
            {
                Close();
            }
            else
            {
                Open();
                panel.Show();
            }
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
        if (page != _page) ResetView();
        _page = page;
        for (int i = 0; i < Tabs.Count; i++)
        {
            bool selected = i == (int)page;
            LedgerStyle.ButtonStyle(Tabs[i], selected);
        }
        _save.Visible = _archive == null && Tracker.Current != null;
        Refresh(true);
    }

    private static void ResetView()
    {
        _byName = _reverse = false;
        _metric = null;
        _expanded = null;
        _filterSignature = "";
        if (_table != null) _table.ScrollVertical = 0;
    }

    private static void Jump(string fightId, Metric metric)
    {
        _scopeId = fightId;
        _search!.Text = "";
        _scope!.Select(Math.Max(0, ScopeIds.IndexOf(fightId)));
        var page = metric >= Metric.Focus ? Page.Mechanics : Page.Relics;
        ResetView();
        _metric = metric;
        _page = page;
        SelectPage(page);
    }

    // Keep the filter bar still while searching, sorting and expanding rows.
    // Size the window for this page's unfiltered run, up to a scrollable maximum.
    private static void FitPanel(int count, bool report = false)
    {
        var panel = _panel!;
        var height = panel.GetViewportRect().Size.Y;
        if (height < 1) return;
        var wanted = report ? 858 : count == 0 ? 525 : Math.Max(456, 308 + Math.Min(count, 7) * 105);
        var half = Math.Min(.43f, wanted / (height * 2));
        panel.AnchorTop = .5f - half;
        panel.AnchorBottom = .5f + half;
    }

    private static void ShowTable(ScrollContainer next, bool keepScroll = true)
    {
        int offset = 0;
        if (_table != null)
        {
            if (keepScroll) offset = _table.ScrollVertical;
            _layout.RemoveChild(_table);
            _table.QueueFree();
        }
        _table = next;
        _layout.AddChild(next);
        if (offset > 0) next.SetDeferred(ScrollContainer.PropertyName.ScrollVertical, offset);
    }

    private static void Refresh(bool force)
    {
        if (!force && _archive != null) return;
        if (_scope == null || _owner == null || _search == null || _status == null) return;
        try
        {
            LedgerSnapshot? snapshot;
            lock (Tracker.Gate) snapshot = _archive?.Snapshot ?? Tracker.Current?.Snapshot();
            _status.Visible = _archive == null && Tracker.Status.StartsWith("Relic Ledger: ", StringComparison.Ordinal);
            _status.Text = _status.Visible ? Tracker.Status : "";
            foreach (var tab in Tabs) tab.Disabled = snapshot == null;
            if (snapshot == null)
            {
                Tabs[(int)Page.Mechanics].Hide();
                Tabs[(int)Page.Efficiency].Hide();
                ScopeIds.Clear(); ScopeIds.Add("");
                OwnerIds.Clear(); OwnerIds.Add("");
                _runId = ""; _scopeId = ""; _ownerId = "";
                _scopeSignature = ""; _ownerSignature = ""; _renderSignature = "";
                _scope.Clear(); _scope.AddItem("Whole run");
                _owner.Clear(); _owner.AddItem("All players");
                _owner.Visible = false;
                if (_recap != null) _recap.Hide();
                FitPanel(0);
                _filters.Hide();
                if (_table?.Name != "LedgerEmpty") ShowTable(ImpactView.Empty("Start a run to see your relics here."));
                return;
            }
            if (_runId != snapshot.RunId)
            {
                _runId = snapshot.RunId;
                ResetView();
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
                foreach (var owner in owners) { _owner.AddItem($"Player {OwnerIds.Count}"); OwnerIds.Add(owner); }
                var selected = OwnerIds.IndexOf(_ownerId);
                _owner.Select(Math.Max(selected, 0));
                if (selected < 0) _ownerId = "";
                _owner.Visible = owners.Length > 1;
                force = true;
            }

            var owned = snapshot.Relics.Where(r => _ownerId.Length == 0 || r.Source.OwnerId == _ownerId).ToArray();
            Tabs[(int)Page.Mechanics].Visible = _page == Page.Mechanics || Mechanics.Present(owned).Length > 0;
            Tabs[(int)Page.Efficiency].Visible = _page == Page.Efficiency || owned.Any(r => LedgerDisplay.HasEfficiency(r.Totals));
            bool recap = _page == Page.Report;
            if (_table != null) _table.Visible = !recap;
            _scope.Visible = _search.Visible = !recap;
            _filters.Visible = !recap || _owner.Visible;
            if (recap) _order.Visible = _effect.Visible = false;
            if (_archive != null)
                _runs.Text = _archive.Character + "   ·   Floor " + _archive.Floor + "   ·   " + _archive.FinishedUtc.ToLocalTime().ToString("d MMM");
            else if (_runs.ItemCount > 0) _runs.Text = "Current run";
            if (_recap != null) _recap.Visible = recap;
            if (recap)
            {
                var stamp = _runId + _ownerId + _scopeSignature + string.Join("|", snapshot.Relics.Select(r => r.Totals));
                if (!force && stamp == _renderSignature) return;
                FitPanel(0, report:true);
                if (_recap != null) { _layout.RemoveChild(_recap); _recap.QueueFree(); }
                _recap = RunReportView.Build(snapshot, _archive, _ownerId, Jump);
                _layout.AddChild(_recap);
                _renderSignature = stamp;
                return;
            }

            var fightScope = snapshot.Fights.FirstOrDefault(f => f.Id == _scopeId);
            var relics = fightScope == null ? snapshot.Relics : fightScope.Relics;
            var search = _search.Text.Trim();
            var rows = relics
                .Where(r => _ownerId.Length == 0 || r.Source.OwnerId == _ownerId)
                .Where(r => search.Length == 0 || r.Source.DisplayName.Contains(search, StringComparison.OrdinalIgnoreCase)
                    || r.Source.RelicId.Contains(search, StringComparison.OrdinalIgnoreCase)).ToArray();
            var signature = _scopeId + _ownerId + search + string.Join(";", owned.Select(r => r.Source.Key + r.Source.DisplayName + r.Totals))
                + (fightScope == null ? "" : string.Join(";", rows.Select(r => r.Source.Key + r.Totals)));
            if (!force && signature == _renderSignature) return;
            FitPanel(owned.Count(r => _page == Page.Efficiency ? LedgerDisplay.HasEfficiency(r.Totals)
                : LedgerDisplay.Effects(r.Totals, _page == Page.Mechanics).Length != 0));
            RenderTable(rows, owners, snapshot, fightScope);
            _renderSignature = signature;
        }
        catch (Exception ex)
        {
            _status.Visible = true;
            _status.Text = "Relic Ledger display: " + ex.Message;
            Tracker.Log(_status.Text);
        }
    }

    private static void RenderTable(RelicSnapshot[] rows, string[] owners, LedgerSnapshot run, FightSnapshot? fight)
    {
        bool efficiency = _page == Page.Efficiency;
        var choices = rows.Select(r => new ImpactView.Entry(r, LedgerDisplay.Effects(r.Totals, _page == Page.Mechanics)))
            .Where(e => efficiency ? LedgerDisplay.HasEfficiency(e.Row.Totals) : e.Effects.Length > 0).ToArray();
        var available = choices.SelectMany(e => e.Effects).Distinct().OrderBy(LedgerDisplay.Name).ToList();
        if (available.Any(m => m is >= Metric.GoldGained and <= Metric.GoldLost) &&
            !available.Contains(Metric.NetGold) && available.Count(m => m is >= Metric.GoldGained and <= Metric.GoldLost) > 1)
            available.Add(Metric.NetGold);

        _effect.Visible = !efficiency && available.Count > 0;
        // A report jump to net gold can land in a fight with just one flow.
        // Keep that flow in focus without offering a duplicate net column.
        if (_metric == Metric.NetGold && !available.Contains(Metric.NetGold))
            _metric = available.Where(m => m is >= Metric.GoldGained and <= Metric.GoldLost)
                .Select(m => (Metric?)m).FirstOrDefault();
        if (_metric.HasValue && !available.Contains(_metric.Value)) { _metric = null; _reverse = false; }
        if (_effect.Visible)
        {
            var titles = available.Select(m => LedgerDisplay.Name(m) + "   ·   " +
                RelicBreakdown.Format(choices.Sum(e => e.Row.Totals.Get(m)))).ToArray();
            var filter = string.Join("|", titles);
            if (filter != _filterSignature)
            {
                _filterSignature = filter;
                _effect.Clear();
                _effect.AddItem("All effects", 999);
                for (int i = 0; i < available.Count; i++) _effect.AddItem(titles[i], (int)available[i]);
            }
            _effect.Select(_metric is { } focus ? available.IndexOf(focus) + 1 : 0);
        }

        if (_metric is { } metric)
            choices = choices.Where(e => e.Row.Totals.Get(metric) != 0).ToArray();
        _order.Visible = choices.Length > 1 && (!efficiency || choices.Any(e => e.Row.Totals.PurchasePrice > 0));
        _order.Text = efficiency ? (_reverse ? "Name  A–Z" : "Price paid")
            : _metric != null ? (_reverse ? "Lowest first" : "Highest first")
            : _byName ? "Name  A–Z" : "By effect";
        _order.TooltipText = _metric != null ? "Reverse order" : "Switch between the default order and relic name.";
        if (choices.Length == 0)
        {
            ShowTable(ImpactView.Empty(_search!.Text.Trim().Length > 0 ? "No matching relics."
                : efficiency ? "No block, healing or purchases for this selection."
                : _page == Page.Mechanics ? "No character effects in this fight."
                : "No relic effects recorded yet."), false);
            return;
        }
        IEnumerable<ImpactView.Entry> ordered = choices;
        if (_byName || (efficiency && _reverse)) ordered = choices.OrderBy(e => e.Row.Source.DisplayName);
        else if (efficiency) ordered = choices.OrderByDescending(e => e.Row.Totals.PurchasePrice);
        else if (_metric is { } sort) ordered = _reverse ? choices.OrderBy(e => e.Row.Totals.Get(sort))
            : choices.OrderByDescending(e => e.Row.Totals.Get(sort));
        else ordered = choices.OrderBy(e => e.Effects[0]).ThenByDescending(e => e.Row.Totals.Get(e.Effects[0]));
        var showOwner = owners.Length > 1 && _ownerId.Length == 0;
        ShowTable(ImpactView.Build(ordered.ToArray(), run, fight, showOwner ? owners : Array.Empty<string>(),
            efficiency, _metric, _expanded, key =>
            {
                _expanded = _expanded == key ? null : key;
                Refresh(true);
            }, id =>
            {
                _scopeId = id;
                _scope!.Select(Math.Max(0, ScopeIds.IndexOf(id)));
                Refresh(true);
            }));
    }
}
