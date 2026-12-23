using System;
using System.Collections.Generic;
using System.Linq;

namespace Tayf;

/// 3x3 renk matrisi ve kaydırma: çıkış = A * giriş + O
public readonly struct Mat
{
    public readonly double[] A, O;
    public Mat(double[] a, double[]? o = null) { A = a; O = o ?? new double[3]; }
    public static Mat Identity => new(new double[] { 1, 0, 0, 0, 1, 0, 0, 0, 1 });
    public static Mat Gain(double r, double g, double b) => new(new[] { r, 0, 0, 0, g, 0, 0, 0, b });

    public Mat Then(Mat n)
    {
        var a = new double[9]; var o = new double[3];
        for (int r = 0; r < 3; r++)
        {
            for (int c = 0; c < 3; c++) for (int k = 0; k < 3; k++) a[r * 3 + c] += n.A[r * 3 + k] * A[k * 3 + c];
            o[r] = n.O[r]; for (int k = 0; k < 3; k++) o[r] += n.A[r * 3 + k] * O[k];
        }
        return new Mat(a, o);
    }

    public Mat Mix(Mat other, double t)
    {
        var (a, o) = (A, O);
        return new Mat(a.Select((v, i) => v + (other.A[i] - v) * t).ToArray(), o.Select((v, i) => v + (other.O[i] - v) * t).ToArray());
    }

    public (double r, double g, double b) On(double r, double g, double b) =>
        (A[0] * r + A[1] * g + A[2] * b + O[0], A[3] * r + A[4] * g + A[5] * b + O[1], A[6] * r + A[7] * g + A[8] * b + O[2]);

    /// Windows satır vektörü kullanır: sütunlar çıkış kanalıdır.
    public float[] ToWindows()
    {
        var m = new float[25];
        for (int i = 0; i < 3; i++) for (int j = 0; j < 3; j++) m[i * 5 + j] = (float)A[j * 3 + i];
        for (int j = 0; j < 3; j++) m[20 + j] = (float)O[j];
        m[18] = 1; m[24] = 1;
        return m;
    }
}

public static class ColorMath
{
    public sealed record Formula(string Name, string Note, double[] W, double[] K);
    static readonly double[] One = { 1, 1, 1 };
    // W: gri hesabının ağırlıkları, K: kanalın itilme payı. Gri her zaman gri kalır.
    public static readonly Formula[] Formulas =
    {
        new("Ekran", "Rec. 709 ağırlıkları", new[] { .2126, .7152, .0722 }, One),
        new("Yayın", "Rec. 601 ağırlıkları", new[] { .299, .587, .114 }, One),
        new("Geniş", "Rec. 2020 ağırlıkları", new[] { .2627, .678, .0593 }, One),
        new("Eşit", "Üç kanal aynı ağırlıkta", new[] { 1 / 3.0, 1 / 3.0, 1 / 3.0 }, One),
        new("Sakin yeşil", "Yeşili daha az iter", new[] { .2126, .7152, .0722 }, new[] { 1, .6, 1 }),
        new("Derin mavi", "Maviyi daha çok iter", new[] { .25, .69, .06 }, new[] { .85, .95, 1.3 }),
        new("Ten koruma", "Kırmızıyı daha az iter", new[] { .299, .587, .114 }, new[] { .6, .9, 1 }),
        new("Ateş", "Kırmızıyı daha çok iter", new[] { .18, .74, .08 }, new[] { 1.3, .95, .85 }),
    };
    public static readonly string[] Visions = { "Kapalı", "Yeşil zayıf", "Kırmızı zayıf", "Mavi zayıf" };

    public static Mat Saturate(double s, Formula f)
    {
        var a = new double[9];
        for (int r = 0; r < 3; r++)
        {
            double k = s < 1 ? s : 1 + (s - 1) * f.K[r];
            for (int c = 0; c < 3; c++) a[r * 3 + c] = f.W[c] * (1 - k) + (r == c ? k : 0);
        }
        return new Mat(a);
    }

    public static Mat HueRotate(double deg)
    {
        double c = Math.Cos(deg * Math.PI / 180), s = Math.Sin(deg * Math.PI / 180);
        const double lr = .213, lg = .715, lb = .072;
        return new Mat(new[]
        {
            lr + c * (1 - lr) - s * lr, lg - c * lg - s * lg, lb - c * lb + s * (1 - lb),
            lr - c * lr + s * .143, lg + c * (1 - lg) + s * .14, lb - c * lb - s * .283,
            lr - c * lr - s * (1 - lr), lg - c * lg + s * lg, lb + c * (1 - lb) + s * lb,
        });
    }

    public static double[] PureHue(double h)
    {
        double F(double n) { double k = (n + h / 60) % 6; return 1 - Math.Max(0, Math.Min(1, Math.Min(k, 4 - k))); }
        return new[] { F(5), F(3), F(1) };
    }

    static Mat Darken(double hue, double amount, double complement)
    {
        var u = PureHue(hue); var v = PureHue((hue + 180) % 360);
        double mean = u.Average(); var d = u.Select(x => x - mean).ToArray();
        double norm = d.Zip(u, (x, y) => x * y).Sum();
        var a = Mat.Identity.A;
        for (int r = 0; r < 3; r++) for (int c = 0; c < 3; c++) a[r * 3 + c] += d[c] / norm * (complement * v[r] * .7 - amount * u[r] * .7);
        return new Mat(a);
    }

    static Mat Vision(int kind)
    {
        // Machado ve ark. 2009 benzetimi: kaybolan fark, görülebilen kanallara taşınır.
        double[] sim = kind switch
        {
            1 => new[] { .367322, .860646, -.227968, .280085, .672501, .047413, -.01182, .04294, .968881 },
            2 => new[] { .152286, 1.052583, -.204868, .114503, .786281, .099216, -.003882, -.048116, 1.051998 },
            _ => new[] { 1.255528, -.076749, -.178779, -.078411, .930809, .147602, .004733, .691367, .3039 },
        };
        double[] move = kind == 3 ? new[] { 1, 0, .7, 0, 1, .7, 0, 0, 0 } : new[] { 0, 0, 0, .7, 1, 0, .7, 0, 1 };
        var id = Mat.Identity.A;
        var lost = new Mat(id.Select((x, i) => x - sim[i]).ToArray()).Then(new Mat(move));
        return new Mat(id.Select((x, i) => x + lost.A[i]).ToArray());
    }

    public static Mat Build(Look l, double softVibrance, double eyeWarmth, double eyeDim)
    {
        var m = Mat.Identity;
        if (l.Vision is > 0 and < 4) m = m.Then(Vision(l.Vision));
        if (l.DarkAmount > 0 || l.Complement > 0) m = m.Then(Darken(l.DarkHue, l.DarkAmount / 100, l.Complement / 100));
        if (l.HueTurn != 0 && l.HueAmount > 0) m = m.Then(Mat.Identity.Mix(HueRotate(l.HueTurn), l.HueAmount / 100));
        double s = l.Saturation / 100 * softVibrance;
        if (Math.Abs(s - 1) > 1e-4) m = m.Then(Saturate(s, Formulas[Math.Clamp(l.Formula, 0, Formulas.Length - 1)]));
        double t = l.Temperature / 100;
        if (t > 0) m = m.Then(Mat.Gain(1, 1 - .12 * t, 1 - .42 * t)); else if (t < 0) m = m.Then(Mat.Gain(1 + .34 * t, 1 + .1 * t, 1));
        double c = l.Contrast / 100, b = l.Brightness / 100;
        if (c != 1) { var o = .5 - .5 * c; m = m.Then(new Mat(Mat.Gain(c, c, c).A, new[] { o, o, o })); }
        if (b != 1) m = m.Then(Mat.Gain(b, b, b));
        return Eye(m, eyeWarmth, eyeDim);
    }

    public static Mat Eye(Mat m, double warmth, double dim)
    {
        if (warmth > 0) m = m.Then(Mat.Gain(1, 1 - .28 * warmth / 100, 1 - .65 * warmth / 100));
        if (dim > 0) { var g = 1 - dim / 100; m = m.Then(Mat.Gain(g, g, g)); }
        return m;
    }

    /// Canlılığın sürücünün yapamadığı kısmı (1 = ek yok).
    public static double SoftVibrance(double v, bool driver) =>
        driver ? (v > 100 ? 1 + (v - 100) / 125 : 1)
               : v <= 50 ? v / 50 : v <= 100 ? 1 + (v - 50) / 100 : 1.5 + (v - 100) / 125;

    public static bool NeedsCurve(Look? l, MonitorTune? t) =>
        (t != null && !t.Neutral) || (l != null && (l.Gamma != 1 || l.Highlights != 0 || l.Shadows != 0 || l.Whites != 0 || l.Blacks != 0 || l.ShadowTint != 0 || l.HighlightTint != 0));

    /// Ton eğrisi: [kanal * 256 + i], 0..1, hiç azalmaz.
    public static double[] Curve(Look? l, MonitorTune? t)
    {
        var y = new double[768];
        for (int ch = 0; ch < 3; ch++)
        {
            double prev = 0, dir = ch == 0 ? 1 : ch == 2 ? -1 : .12;
            for (int i = 0; i < 256; i++)
            {
                double v = i / 255.0;
                if (l != null)
                {
                    v = Math.Pow(v, 1 / Math.Clamp(l.Gamma, .5, 2));
                    double q = 1 - v, x = v;
                    v += .9 * l.Shadows / 100 * x * q * q * q + .9 * l.Highlights / 100 * x * x * x * q
                       + .12 * l.Blacks / 100 * q * q * q * q + .12 * l.Whites / 100 * x * x * x * x
                       + .6 * dir * (l.ShadowTint / 100 * x * q * q + l.HighlightTint / 100 * x * x * q);
                }
                if (t != null)
                {
                    v = Math.Pow(Math.Clamp(v, 0, 1), 1 / Math.Clamp(t.Gamma, .5, 2));
                    if (ch == 1) v *= 1 - .2 * t.Warmth / 100;
                    if (ch == 2) v *= (1 - .45 * t.Warmth / 100) * (1 - .45 * t.BlueCut / 100);
                }
                y[ch * 256 + i] = prev = Math.Max(prev, Math.Clamp(v, 0, 1));
            }
        }
        return y;
    }
}

/// Ekrana dokunan tek yer. İlk durum saklanır, kapanışta geri verilir.
public sealed class ColorEngine
{
    public sealed class Recovery { public int? Vibrance { get; set; } public Dictionary<string, ushort[]> Ramps { get; set; } = new(); }

    static readonly float[] Identity = Mat.Identity.ToWindows();
    readonly NvVibrance _nv = new();
    Recovery _first = new();
    float[] _want = Identity;
    readonly Dictionary<string, ushort[]> _ramps = new();
    int? _driver;
    int _fixes; DateTime _fixStart;

    public bool LayerOk { get; private set; }
    public bool Driver => _nv.Available;
    public int FirstVibrance => _first.Vibrance ?? 50;
    public double CurveShare { get; private set; } = 1; // Windows'un kabul ettiği pay
    public bool Recovered { get; private set; }
    public int Repairs { get; private set; }
    public Mat Matrix { get; private set; } = Mat.Identity;

    public void Start()
    {
        LayerOk = Native.MagInitialize() && Native.MagSetFullscreenColorEffect(Identity);
        var old = Store.Load<Recovery>("kurtarma.json");
        _first = old ?? new Recovery { Vibrance = _nv.Read() };
        foreach (var s in Screens.All())
            if (!_first.Ramps.ContainsKey(s.Device) && ReadRamp(s.Device) is { } r) _first.Ramps[s.Device] = r;
        if (old != null) { Recovered = true; RestoreScreen(); }
        Store.Save("kurtarma.json", _first);
    }

    public void Apply(Look? look, AppData d, bool tunes)
    {
        bool useDriver = Driver && !d.SoftwareVibrance;
        Matrix = look != null ? ColorMath.Build(look, ColorMath.SoftVibrance(look.Vibrance, useDriver), d.EyeWarmth, d.EyeDim) : Mat.Identity;
        _want = Matrix.ToWindows();
        if (LayerOk) Native.MagSetFullscreenColorEffect(_want);

        if (Driver)
        {
            int v = look == null ? FirstVibrance : useDriver ? (int)Math.Round(Math.Min(100, look.Vibrance)) : 50;
            if (v != _driver) { _nv.Write(v); _driver = v; }
        }

        CurveShare = 1;
        foreach (var s in Screens.All())
        {
            if (!_first.Ramps.TryGetValue(s.Device, out var first))
            {
                if (ReadRamp(s.Device) is not { } r) continue;
                _first.Ramps[s.Device] = first = r; Store.Save("kurtarma.json", _first);
            }
            var tune = tunes ? d.Monitors.GetValueOrDefault(s.Device) : null;
            if (!ColorMath.NeedsCurve(look, tune))
            {
                if (_ramps.Remove(s.Device)) WriteRamp(s.Device, first);
                continue;
            }
            WriteCurve(s.Device, first, ColorMath.Curve(look, tune));
        }
    }

    void WriteCurve(string dev, ushort[] first, double[] curve)
    {
        ushort[] Make(double share)
        {
            var r = new ushort[768];
            for (int ch = 0; ch < 3; ch++) for (int i = 0; i < 256; i++)
            {
                double id = i / 255.0, x = (id + (curve[ch * 256 + i] - id) * share) * 255;
                int lo = (int)x, hi = Math.Min(255, lo + 1);
                r[ch * 256 + i] = (ushort)Math.Round(first[ch * 256 + lo] + (first[ch * 256 + hi] - first[ch * 256 + lo]) * (x - lo));
            }
            return r;
        }
        var full = Make(1);
        if (WriteRamp(dev, full)) { _ramps[dev] = full; return; }
        // Windows aşırı eğrileri reddeder: kabul ettiği en güçlü hâli bul.
        double a = 0, b = 1; ushort[]? best = null;
        for (int n = 0; n < 7; n++)
        {
            double m = (a + b) / 2; var r = Make(m);
            if (WriteRamp(dev, r)) { a = m; best = r; } else b = m;
        }
        CurveShare = Math.Min(CurveShare, a);
        if (best != null) { WriteRamp(dev, best); _ramps[dev] = best; }
    }

    /// Oyunlar ve ekran değişimleri rengi silebilir. true: düzeltildi.
    public bool Check()
    {
        bool bad = false;
        if (LayerOk)
        {
            var now = new float[25];
            if (Native.MagGetFullscreenColorEffect(now) && now.Where((x, i) => Math.Abs(x - _want[i]) > .001f).Any())
            { Native.MagSetFullscreenColorEffect(_want); bad = true; }
        }
        // Başka bir program da eğriyi yönetiyorsa (gece ışığı vb.) onunla kavga etme.
        if ((DateTime.Now - _fixStart).TotalMinutes > 1) { _fixes = 0; _fixStart = DateTime.Now; }
        if (_fixes < 5)
            foreach (var (dev, want) in _ramps.ToArray())
                if (ReadRamp(dev) is { } now && now.Where((x, i) => Math.Abs(x - want[i]) > 300).Any()) { WriteRamp(dev, want); _fixes++; bad = true; }
        if (bad) Repairs++;
        return bad;
    }

    public void Forget() => _driver = null; // ekran değişti, sürücü ayarını yeniden yaz

    void RestoreScreen()
    {
        if (_first.Vibrance is { } v) _nv.Write(v);
        foreach (var (dev, r) in _first.Ramps) WriteRamp(dev, r);
    }

    public void Stop()
    {
        if (LayerOk) { Native.MagSetFullscreenColorEffect(Identity); Native.MagUninitialize(); LayerOk = false; }
        RestoreScreen();
        Store.Delete("kurtarma.json");
    }

    public int? ReadDriver() => _nv.Read();

    public static ushort[]? ReadRamp(string dev)
    {
        var dc = Native.CreateDC(dev, null, null, IntPtr.Zero); if (dc == IntPtr.Zero) return null;
        try { var r = new ushort[768]; return Native.GetDeviceGammaRamp(dc, r) ? r : null; } finally { Native.DeleteDC(dc); }
    }

    static bool WriteRamp(string dev, ushort[] r)
    {
        var dc = Native.CreateDC(dev, null, null, IntPtr.Zero); if (dc == IntPtr.Zero) return false;
        try { return Native.SetDeviceGammaRamp(dc, r); } finally { Native.DeleteDC(dc); }
    }
}
