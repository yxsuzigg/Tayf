using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace Tayf;

public sealed class Look
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "Görünüm";
    public string Hotkey { get; set; } = "";
    public double Saturation { get; set; } = 100;
    public double Vibrance { get; set; } = 50;
    public double Brightness { get; set; } = 100;
    public double Contrast { get; set; } = 100;
    public double Gamma { get; set; } = 1;
    public double Temperature { get; set; }
    public double Highlights { get; set; }
    public double Shadows { get; set; }
    public double Blacks { get; set; }
    public double Whites { get; set; }
    public double ShadowTint { get; set; }
    public double HighlightTint { get; set; }
    public double HueTurn { get; set; }
    public double HueAmount { get; set; } = 100;
    public double DarkHue { get; set; } = 120;
    public double DarkAmount { get; set; }
    public double Complement { get; set; }
    public int Formula { get; set; }
    public int Vision { get; set; }

    public Look Copy(string? name = null)
    {
        var l = (Look)MemberwiseClone();
        l.Id = Guid.NewGuid().ToString("N"); l.Hotkey = "";
        if (name != null) l.Name = name;
        return l;
    }

    public void TakeValues(Look o)
    {
        foreach (var p in Params.All) p.Set(this, p.Get(o));
        Formula = o.Formula; Vision = o.Vision; Name = o.Name;
    }

    public bool SameValues(Look o) =>
        Formula == o.Formula && Vision == o.Vision && Params.All.All(p => Math.Abs(p.Get(this) - p.Get(o)) < 0.001);
}

public sealed record Param(string Label, double Min, double Max, double Neutral, double Step, string Unit,
    Func<Look, double> Get, Action<Look, double> Set);

public static class Params
{
    public static readonly Param
        Saturation = new("Doygunluk", 0, 300, 100, 1, "%", l => l.Saturation, (l, v) => l.Saturation = v),
        Vibrance = new("Canlılık", 0, 350, 50, 1, "%", l => l.Vibrance, (l, v) => l.Vibrance = v),
        Brightness = new("Parlaklık", 50, 150, 100, 1, "%", l => l.Brightness, (l, v) => l.Brightness = v),
        Contrast = new("Kontrast", 50, 150, 100, 1, "%", l => l.Contrast, (l, v) => l.Contrast = v),
        Gamma = new("Gama", 0.5, 2, 1, 0.01, "", l => l.Gamma, (l, v) => l.Gamma = v),
        Temperature = new("Sıcaklık", -100, 100, 0, 1, "", l => l.Temperature, (l, v) => l.Temperature = v),
        Highlights = new("Açık tonlar", -100, 100, 0, 1, "", l => l.Highlights, (l, v) => l.Highlights = v),
        Shadows = new("Gölgeler", -100, 100, 0, 1, "", l => l.Shadows, (l, v) => l.Shadows = v),
        Whites = new("Beyazlar", -100, 100, 0, 1, "", l => l.Whites, (l, v) => l.Whites = v),
        Blacks = new("Siyahlar", -100, 100, 0, 1, "", l => l.Blacks, (l, v) => l.Blacks = v),
        HighlightTint = new("Açık ton rengi", -100, 100, 0, 1, "", l => l.HighlightTint, (l, v) => l.HighlightTint = v),
        ShadowTint = new("Gölge rengi", -100, 100, 0, 1, "", l => l.ShadowTint, (l, v) => l.ShadowTint = v),
        HueTurn = new("Tonu döndür", -180, 180, 0, 1, "°", l => l.HueTurn, (l, v) => l.HueTurn = v),
        HueAmount = new("Döndürme gücü", 0, 100, 100, 1, "%", l => l.HueAmount, (l, v) => l.HueAmount = v),
        DarkHue = new("Hedef renk", 0, 359, 120, 1, "°", l => l.DarkHue, (l, v) => l.DarkHue = v),
        DarkAmount = new("Koyulaştır", 0, 100, 0, 1, "%", l => l.DarkAmount, (l, v) => l.DarkAmount = v),
        Complement = new("Karşıt rengi koyulaştır", 0, 100, 0, 1, "%", l => l.Complement, (l, v) => l.Complement = v);

    // Sıra paylaşım kodunun parçasıdır: yalnızca sona ekle.
    public static readonly Param[] All = { Saturation, Vibrance, Brightness, Contrast, Gamma, Temperature, Highlights, Shadows,
        Whites, Blacks, HighlightTint, ShadowTint, HueTurn, HueAmount, DarkHue, DarkAmount, Complement };
}

public static class BuiltIns
{
    public static List<Look> Make(int driverVibrance) => new()
    {
        L("normal", "Normal", l => l.Vibrance = driverVibrance),
        L("canli", "Canlı", l => { l.Saturation = 145; l.Vibrance = 62; l.Contrast = 104; }),
        L("dogal", "Doğal", l => { l.Saturation = 112; l.Formula = 6; l.Shadows = 6; }),
        L("sinema", "Sinema", l => { l.Saturation = 92; l.Contrast = 108; l.ShadowTint = -34; l.HighlightTint = 28; l.Highlights = -10; }),
        L("orman", "Orman", l => { l.Saturation = 128; l.Formula = 4; l.DarkHue = 105; l.DarkAmount = 22; l.Temperature = 8; }),
        L("kar", "Kar", l => { l.Saturation = 134; l.Highlights = -38; l.Whites = -24; l.Temperature = 6; }),
        L("col", "Çöl", l => { l.Saturation = 126; l.Temperature = -18; l.Highlights = -20; l.Contrast = 105; }),
        L("arsiv", "Eski film", l => { l.Saturation = 78; l.Blacks = 24; l.Whites = -18; l.HighlightTint = 32; l.Temperature = 12; }),
        L("gece", "Gece", l => { l.Saturation = 94; l.Temperature = 44; l.Brightness = 86; l.Highlights = -18; }),
        L("gri", "Siyah beyaz", l => { l.Saturation = 0; l.Contrast = 106; }),
    };

    static Look L(string id, string name, Action<Look> f) { var l = new Look { Id = id, Name = name }; f(l); return l; }
}

public sealed class Crosshair
{
    public string Name { get; set; } = "Nişangâh";
    public int Shape { get; set; } = 1; // 0 nokta, 1 artı, 2 X, 3 daire, 4 T, 5 resim
    public double Size { get; set; } = 7;
    public double Thickness { get; set; } = 2;
    public double Gap { get; set; } = 4;
    public double Outline { get; set; } = 1;
    public double Opacity { get; set; } = 100;
    public double OffsetX { get; set; }
    public double OffsetY { get; set; }
    public double ImageScale { get; set; } = 100;
    public bool Dot { get; set; }
    public string Color { get; set; } = "#F0643C";
    public string OutlineColor { get; set; } = "#000000";
    public string Image { get; set; } = "";
    public Crosshair Copy() => (Crosshair)MemberwiseClone();
}

public sealed record ScreenMode(int W, int H, int Hz)
{
    public override string ToString() => $"{W} × {H}, {Hz} Hz";
}

public sealed class GameProfile
{
    public string Name { get; set; } = "";
    public string Exe { get; set; } = ""; // uzantısız işlem adı
    public Look Look { get; set; } = new();
    public ScreenMode? Mode { get; set; }
    public int Cross { get; set; } // 0 genel ayar, 1 açık, 2 kapalı
    public bool On { get; set; } = true;
}

public sealed class MonitorTune
{
    public double Gamma { get; set; } = 1;
    public double Warmth { get; set; }
    public double BlueCut { get; set; }
    public bool Neutral => Math.Abs(Gamma - 1) < .001 && Warmth == 0 && BlueCut == 0;
}

public sealed class UiPrefs
{
    public bool Glass { get; set; }
    public double PanelOpacity { get; set; } = 78;
    public string Backdrop { get; set; } = "";
    public double Dim { get; set; } = 45;
    public double Blur { get; set; }
    public double WindowOpacity { get; set; } = 100;
}

public sealed class AppData
{
    public bool Enabled { get; set; } = true;
    public Look? Current { get; set; }
    public List<Look> Looks { get; set; } = new();
    public Dictionary<string, string> BuiltInKeys { get; set; } = new();
    public double EyeWarmth { get; set; }
    public double EyeDim { get; set; }
    public bool SoftwareVibrance { get; set; }
    public bool Watchdog { get; set; } = true;
    public Dictionary<string, MonitorTune> Monitors { get; set; } = new();
    public bool CrossOn { get; set; }
    public Crosshair Cross { get; set; } = new();
    public List<Crosshair> Crosses { get; set; } = new();
    public List<GameProfile> Games { get; set; } = new();
    public Dictionary<string, string> Keys { get; set; } = new()
    {
        ["toggle"] = "Ctrl+Shift+F8", ["quick"] = "Ctrl+Shift+F9", ["next"] = "Ctrl+Shift+F10",
        ["cross"] = "Ctrl+Shift+F11", ["shot"] = "Ctrl+Shift+F7",
    };
    public UiPrefs Ui { get; set; } = new();
    public bool TrayNoted { get; set; }
}

public static class Store
{
    public static readonly string Dir = Path.Combine(Path.GetDirectoryName(Environment.ProcessPath)!, "Veri");
    static readonly JsonSerializerOptions Opt = new() { WriteIndented = true };

    public static T? Load<T>(string name) where T : class
    {
        var path = Path.Combine(Dir, name);
        if (!File.Exists(path)) return null;
        try { return JsonSerializer.Deserialize<T>(File.ReadAllText(path)); }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            try { File.Copy(path, path + ".bozuk", true); } catch (IOException) { }
            return null;
        }
    }

    public static void Save<T>(string name, T value)
    {
        Directory.CreateDirectory(Dir);
        var path = Path.Combine(Dir, name);
        File.WriteAllText(path + ".yeni", JsonSerializer.Serialize(value, Opt));
        File.Move(path + ".yeni", path, true);
    }

    public static void Delete(string name) { var p = Path.Combine(Dir, name); if (File.Exists(p)) File.Delete(p); }
}

/// Paylaşım kodları. Dışarıdan gelen her değer sınırlanır.
public static class ShareCode
{
    sealed class Pack
    {
        public string? N { get; set; } public double[]? V { get; set; } public int F { get; set; } public int S { get; set; }
        public Crosshair? C { get; set; } public ScreenMode? M { get; set; }
    }

    public sealed record Result(Look? Look, Crosshair? Cross, ScreenMode? Mode);

    public static string Make(Look? look, Crosshair? cross = null, ScreenMode? mode = null)
    {
        var p = new Pack { M = mode };
        if (look != null) { p.N = look.Name; p.V = Params.All.Select(x => Math.Round(x.Get(look), 2)).ToArray(); p.F = look.Formula; p.S = look.Vision; }
        if (cross != null) { p.C = cross.Copy(); p.C.Image = ""; if (p.C.Shape == 5) p.C.Shape = 1; }
        using var ms = new MemoryStream();
        using (var d = new DeflateStream(ms, CompressionLevel.SmallestSize, true)) JsonSerializer.Serialize(d, p, new JsonSerializerOptions { DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull });
        return "TAYF-" + Convert.ToBase64String(ms.ToArray()).TrimEnd('=').Replace('+', '.').Replace('/', '_');
    }

    public static Result? Read(string code)
    {
        code = code.Trim();
        if (!code.StartsWith("TAYF-", StringComparison.OrdinalIgnoreCase) || code.Length > 6000) return null;
        try
        {
            var b = code[5..].Replace('.', '+').Replace('_', '/');
            b = b.PadRight((b.Length + 3) / 4 * 4, '=');
            using var d = new DeflateStream(new MemoryStream(Convert.FromBase64String(b)), CompressionMode.Decompress);
            var buf = new byte[32768]; int n = d.ReadAtLeast(buf, buf.Length, false);
            if (n == buf.Length) return null;
            var p = JsonSerializer.Deserialize<Pack>(buf.AsSpan(0, n));
            if (p == null) return null;
            Look? l = null;
            if (p.V != null)
            {
                l = new Look { Name = Clean(p.N, "Gelen görünüm") };
                for (int i = 0; i < Math.Min(p.V.Length, Params.All.Length); i++)
                    Params.All[i].Set(l, Math.Clamp(p.V[i], Params.All[i].Min, Params.All[i].Max));
                l.Formula = Math.Clamp(p.F, 0, ColorMath.Formulas.Length - 1); l.Vision = Math.Clamp(p.S, 0, 3);
            }
            if (p.C is { } c)
            {
                c.Name = Clean(c.Name, "Gelen nişangâh"); c.Image = ""; c.Shape = Math.Clamp(c.Shape, 0, 4);
                c.Size = Math.Clamp(c.Size, 1, 60); c.Thickness = Math.Clamp(c.Thickness, 1, 12); c.Gap = Math.Clamp(c.Gap, 0, 40);
                c.Outline = Math.Clamp(c.Outline, 0, 5); c.Opacity = Math.Clamp(c.Opacity, 10, 100); c.ImageScale = 100;
                c.OffsetX = Math.Clamp(c.OffsetX, -300, 300); c.OffsetY = Math.Clamp(c.OffsetY, -300, 300);
                if (!IsHex(c.Color)) c.Color = "#F0643C"; if (!IsHex(c.OutlineColor)) c.OutlineColor = "#000000";
            }
            var m = p.M is { W: >= 320 and <= 16384, H: >= 200 and <= 16384, Hz: >= 20 and <= 1000 } ? p.M : null;
            return l == null && p.C == null && m == null ? null : new Result(l, p.C, m);
        }
        catch (Exception e) when (e is FormatException or JsonException or InvalidDataException) { return null; }
    }

    static string Clean(string? s, string fallback)
    {
        var t = new string((s ?? "").Where(ch => !char.IsControl(ch)).Take(40).ToArray()).Trim();
        return t.Length == 0 ? fallback : t;
    }
    public static bool IsHex(string? s) => s is { Length: 7 } && s[0] == '#' && s.Skip(1).All(Uri.IsHexDigit);
}
