using Microsoft.AspNetCore.Html;

namespace LandAdmin.Web.Models;

/// <summary>The app's own line icons, drawn in a 24 by 24 square.</summary>
public static class Icons
{
    private static readonly Dictionary<string, string> Paths = new()
    {
        ["home"] = "M3 11 L12 3.5 L21 11 M5.5 9.5 V20.5 H18.5 V9.5 M10 20.5 V14.5 H14 V20.5",
        ["map"] = "M3 6 L9 3.5 L15 6 L21 3.5 V18 L15 20.5 L9 18 L3 20.5 Z M9 3.5 V18 M15 6 V20.5",
        ["divide"] = "M4 4 H20 V20 H4 Z M4 12 H20 M9.3 4 V12 M14.7 4 V12 M9.3 12 V20 M14.7 12 V20",
        ["survey"] = "M6 12 a6 6 0 1 0 12 0 a6 6 0 1 0 -12 0 M12 2.5 V8 M12 16 V21.5 M2.5 12 H8 M16 12 H21.5",
        ["plan"] = "M6 3 H14.5 L19 7.5 V21 H6 Z M14 3 V8 H19 M9 17 L10.5 12 L15 13 L14 17 Z",
        ["size"] = "M3 8 H21 V16 H3 Z M7 8 V11.5 M11 8 V13 M15 8 V11.5 M18.5 8 V11",
        ["allot"] = "M5 3 H19 V21 H5 Z M8.5 8 H15.5 M8.5 12 H15.5 M8.5 16.5 L10 18 L13 15",
        ["people"] = "M5.5 8 a3.5 3.5 0 1 0 7 0 a3.5 3.5 0 1 0 -7 0 M2.5 20 C2.5 15.5 5.5 14 9 14 C12.5 14 15.5 15.5 15.5 20 M16 4.7 A3.5 3.5 0 0 1 16 11.3 M18 14.3 C20.5 15 21.5 17 21.5 20",
        ["money"] = "M3 6.5 H21 V17.5 H3 Z M9.4 12 a2.6 2.6 0 1 0 5.2 0 a2.6 2.6 0 1 0 -5.2 0 M6.2 10 V14 M17.8 10 V14",
        ["percent"] = "M19 5 L5 19 M4.5 7.5 a2.8 2.8 0 1 0 5.6 0 a2.8 2.8 0 1 0 -5.6 0 M13.9 16.5 a2.8 2.8 0 1 0 5.6 0 a2.8 2.8 0 1 0 -5.6 0",
        ["late"] = "M3 12 a9 9 0 1 0 18 0 a9 9 0 1 0 -18 0 M12 6.5 V12 L15.5 14.5",
        ["chart"] = "M4 20.5 H20.5 M6.5 20 V12 M11 20 V6 M15.5 20 V9.5 M20 20 V4",
        ["team"] = "M8.5 7.5 a3.5 3.5 0 1 0 7 0 a3.5 3.5 0 1 0 -7 0 M5 20.5 C5 16 8 14 12 14 C16 14 19 16 19 20.5 M9.5 17.5 L11.5 19.3 L15 16",
        ["log"] = "M4 6 H5 M9 6 H20.5 M4 12 H5 M9 12 H20.5 M4 18 H5 M9 18 H20.5",
        ["all"] = "M4 4 H10 V10 H4 Z M14 4 H20 V10 H14 Z M4 14 H10 V20 H4 Z M14 14 H20 V20 H14 Z",
        ["bell"] = "M6 16.5 V11 A6 6 0 0 1 18 11 V16.5 L20 18.5 H4 Z M10 21 H14",
        ["search"] = "M4 10.5 a6.5 6.5 0 1 0 13 0 a6.5 6.5 0 1 0 -13 0 M15.5 15.5 L21 21",
        ["plus"] = "M12 5 V19 M5 12 H19",
        ["menu"] = "M4 6.5 H20 M4 12 H20 M4 17.5 H20",
        ["check"] = "M4.5 12.5 L10 18 L20 6.5",
        ["x"] = "M6 6 L18 18 M18 6 L6 18",
        ["down"] = "M6 9 L12 15 L18 9",
        ["right"] = "M9 5 L16 12 L9 19",
        ["left"] = "M15 5 L8 12 L15 19",
        ["letter"] = "M3 5.5 H21 V18.5 H3 Z M3.5 6 L12 13 L20.5 6",
        ["receipt"] = "M5.5 3 H18.5 V21 L15.3 19 L12 21 L8.7 19 L5.5 21 Z M9 8 H15 M9 12 H15",
        ["phone"] = "M7 2.5 H17 V21.5 H7 Z M10.5 18.5 H13.5",
        ["call"] = "M5 3.5 H9 L11 8.5 L8.5 10.5 C9.5 13 11 14.5 13.5 15.5 L15.5 13 L20.5 15 V19 C20.5 20 19.5 20.5 18.5 20.5 C10.5 20 4 13.5 3.5 5.5 C3.5 4.5 4 3.5 5 3.5 Z",
        ["swap"] = "M4 8.5 H19 L15.5 5 M20 15.5 H5 L8.5 19",
        ["out"] = "M14 4 H5 V20 H14 M10 12 H21 L17.5 8.5 M21 12 L17.5 15.5",
        ["print"] = "M7 9 V3.5 H17 V9 M7 17 H3.5 V9 H20.5 V17 H17 M7 14 H17 V20.5 H7 Z",
        ["pin"] = "M12 21.5 C7 16 5 13 5 9.5 A7 7 0 0 1 19 9.5 C19 13 17 16 12 21.5 Z M9.6 9.5 a2.4 2.4 0 1 0 4.8 0 a2.4 2.4 0 1 0 -4.8 0",
        ["build"] = "M4 21 V6 L13 3 V21 M13 9 L20 11 V21 M2.5 21 H21.5 M7.5 9 H9.5 M7.5 13 H9.5 M7.5 17 H9.5 M16 14.5 H17 M16 17.5 H17",
        ["edit"] = "M4 20 L5 15.5 L16.5 4 L20 7.5 L8.5 19 Z M14 6.5 L17.5 10",
        ["send"] = "M3.5 11.5 L20.5 4 L15.5 20.5 L11.5 13.5 Z M11.5 13.5 L20.5 4",
        ["shield"] = "M12 3 L19.5 6 V11.5 C19.5 16.5 16.5 19.5 12 21.5 C7.5 19.5 4.5 16.5 4.5 11.5 V6 Z M8.5 12 L11 14.5 L15.5 9.5",
        ["camera"] = "M3.5 7.5 H8 L9.5 5 H14.5 L16 7.5 H20.5 V19 H3.5 Z M8.5 13 a3.5 3.5 0 1 0 7 0 a3.5 3.5 0 1 0 -7 0",
        ["more"] = "M5 12 H5.1 M12 12 H12.1 M19 12 H19.1",
    };

    /// <summary>Hidden from screen readers, because every icon has words beside it or a label on its button.</summary>
    public static IHtmlContent Icon(string name, int size = 20) => new HtmlString(
        $"<svg class=\"i\" width=\"{size}\" height=\"{size}\" viewBox=\"0 0 24 24\" aria-hidden=\"true\"><path d=\"{Paths[name]}\" /></svg>");
}
