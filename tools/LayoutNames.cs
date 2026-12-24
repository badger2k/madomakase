// LayoutNames: the tiling layouts of Layouts.cs and which one a workspace has (settings.json). Shared by MadomakaseHelper
// and MadomakaseSettings. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Linq;

public static class LayoutNames
{
    public static readonly string[] Ids = { "columns", "rows", "main-left", "main-top", "spiral", "scrolling" };
    public static readonly string[] Titles = { "Columns", "Rows", "Main + stack right", "Main + row below", "Spiral", "Scrolling" };
    public const string DefaultKey = "default_layout", OwnKey = "layouts";

    static string Known(object o) { var s = o as string; return s != null && Ids.Contains(s) ? s : null; }
    public static string Default(Dictionary<string, object> settings) { return Known(Json.Get(settings, DefaultKey)); }

    // the layout set for a workspace: its own, else the default, else null
    public static string Of(Dictionary<string, object> settings, string workspace)
    {
        return Known(Json.Get(Json.Get(settings, OwnKey), workspace)) ?? Default(settings);
    }

    // does any workspace have this layout?
    public static bool Uses(Dictionary<string, object> settings, string layout)
    {
        var own = Json.Obj(Json.Get(settings, OwnKey));
        return Default(settings) == layout || own != null && own.Values.Any(v => v as string == layout);
    }

    // the next layout for a workspace; returns its title
    public static string Next(Dictionary<string, object> settings, string workspace)
    {
        int i = (Array.IndexOf(Ids, Of(settings, workspace) ?? Ids[0]) + 1) % Ids.Length;
        var own = Json.Obj(Json.Get(settings, OwnKey)) ?? new Dictionary<string, object>();
        own[workspace] = Ids[i];
        settings[OwnKey] = own;
        Small(settings, workspace);
        return Titles[i];
    }

    // no window large any more (Win+F, ScrollingGlaze): another layout is to be seen
    public static void Small(Dictionary<string, object> settings, string workspace)
    {
        var large = Json.List(Json.Get(settings, "scroll_single"));
        if (large.RemoveAll(x => x as string == workspace) > 0) settings["scroll_single"] = large;
    }
}
