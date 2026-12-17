using System;
using Godot;
using MegaCrit.Sts2.Core.Models;

namespace RelicLedger.Game;

// Only the two display faces are shared. The game owns all relic textures.
internal static class LedgerStyle
{
    public const string Ivory="f4e6ca", Muted="bbad9e", Gold="e9be78", Teal="92cec2",
        Coral="f19a80", Rule="5b493b", Ink="1b191e", Deep="141318";
    private static readonly Lazy<SystemFont> Display = new(() => new SystemFont
    {
        FontNames = new[] { "Georgia", "Cambria", "Liberation Serif", "serif" }
    });
    internal static Font Serif => Display.Value;
    internal static Texture2D? Icon(string id)
    {
        if (!id.StartsWith("RELIC.", StringComparison.Ordinal)) return null;
        try { return ModelDb.GetByIdOrNull<RelicModel>(new ModelId("RELIC", id[6..]))?.Icon; }
        catch { return null; } // A modded relic can disappear between sessions.
    }

    public static StyleBoxFlat Field(string bg, string line, int x, int y, int edge = 1) => new()
    {
        BgColor = new Color(bg), BorderColor = new Color(line),
        BorderWidthBottom = edge, BorderWidthTop = edge, BorderWidthLeft = edge, BorderWidthRight = edge,
        CornerRadiusTopLeft = 4, CornerRadiusTopRight = 4, CornerRadiusBottomLeft = 4, CornerRadiusBottomRight = 4,
        ContentMarginLeft = x, ContentMarginRight = x, ContentMarginTop = y, ContentMarginBottom = y
    };

    public static void ButtonStyle(Button button, bool active = false, bool field = false)
    {
        var normal = Field(field ? Deep : "00000000", active ? Gold : Rule, 12, 6, field ? 1 : 0);
        if (active) normal.BorderWidthBottom = 2;
        button.AddThemeStyleboxOverride("normal", normal);
        button.AddThemeStyleboxOverride("hover", Field("37302c", "93744e", 12, 6, field ? 1 : 0));
        button.AddThemeStyleboxOverride("pressed", Field("302723", Gold, 12, 6, field ? 1 : 0));
        button.AddThemeColorOverride("font_color", new Color(active ? Gold : field ? Ivory : Muted));
        button.AddThemeColorOverride("font_hover_color", new Color(Ivory));
        button.AddThemeColorOverride("font_pressed_color", new Color(Gold));
        button.AddThemeFontSizeOverride("font_size", field ? 18 : 21);
    }

    public static void Frame(PanelContainer panel)
    {
        var leather = Field(Ink, "997344", 38, 28, 2);
        leather.ShadowColor = new Color(0,0,0,.68f);
        leather.ShadowSize = 28;
        panel.AddThemeStyleboxOverride("panel", leather);
        panel.Draw += () =>
        {
            var w = panel.Size.X;
            var h = panel.Size.Y;
            panel.DrawRect(new Rect2(9,9,w-18,h-18), new Color("594632"),false,1);
            foreach (var x in new[]{1,-1})
            foreach (var y in new[]{1,-1})
            {
                Vector2 Point(float i, float j) => new(x>0 ? i : w-i, y>0 ? j : h-j);
                var accent = new Color("c29860");
                panel.DrawPolyline(new[] { Point(9,69), Point(9,34), Point(34,9), Point(69,9) },accent,1.6f,true);
                panel.DrawColoredPolygon(new[] { Point(9,4),Point(14,9),Point(9,14),Point(4,9) },accent);
                panel.DrawColoredPolygon(new[] { Point(21,16),Point(26,21),Point(21,26),Point(16,21) },accent);
            }
        };
    }

    internal static Control Line(bool vertical = false, string color = Rule) => new ColorRect
    {
        CustomMinimumSize = vertical ? new Vector2(1,0) : new Vector2(0,1),
        Color = new Color(color), MouseFilter = Control.MouseFilterEnum.Ignore
    };

    public static void Table(Tree tree)
    {
        tree.AddThemeStyleboxOverride("panel", Field(Ink,Ink,0,0,0));
        tree.AddThemeStyleboxOverride("title_button_normal",Field("2e2927", Rule, 6, 10,0));
        tree.AddThemeStyleboxOverride("title_button_hover",Field("4a3930", Rule, 6, 10,0));
        tree.AddThemeStyleboxOverride("title_button_pressed",Field("3d332b", Rule, 6, 10,0));
        tree.AddThemeStyleboxOverride("selected",Field("433429", Rule,0,0,0));
        tree.AddThemeStyleboxOverride("selected_focus",Field("433429", Rule,0,0,0));
        tree.AddThemeColorOverride("guide_color",new Color("393233"));
        tree.AddThemeColorOverride("title_button_color", new Color("dec49d"));
        tree.AddThemeColorOverride("font_color", new Color(Ivory));
        tree.AddThemeFontSizeOverride("title_button_font_size",17);
        tree.AddThemeFontSizeOverride("font_size",18);
        tree.AddThemeConstantOverride("v_separation",7);
        tree.AddThemeConstantOverride("h_separation",10);
    }
}
