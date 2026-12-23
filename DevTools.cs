using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Tayf;

/// Geliştirme yardımcıları: "--test rapor.txt" ve "--goruntu klasör".
static class DevTools
{
    public static void Test(string report)
    {
        var log = new List<string>(); int bad = 0;
        void Is(string name, bool ok, string more = "") { if (!ok) bad++; log.Add($"{(ok ? "TAMAM" : "HATA ")} {name} {more}"); }
        bool Near(double a, double b, double e = .002) => Math.Abs(a - b) < e;

        // Renk hesabı
        foreach (var f in ColorMath.Formulas) foreach (var s in new[] { 0, .5, 1.45, 3 })
        { var (r, g, b) = ColorMath.Saturate(s, f).On(.4, .4, .4); if (!Near(r, .4) || !Near(g, .4) || !Near(b, .4)) Is($"gri korunur: {f.Name} {s}", false); }
        Is("formüllerin ağırlık toplamı 1", ColorMath.Formulas.All(f => Near(f.W.Sum(), 1)));
        Is("nötr görünüm birim matris", ColorMath.Build(new Look(), 1, 0, 0).ToWindows().SequenceEqual(Mat.Identity.ToWindows()));
        { var (r, g, b) = ColorMath.HueRotate(120).On(.5, .5, .5); Is("ton döndürme griyi korur", Near(r, .5) && Near(g, .5) && Near(b, .5)); }
        for (int v = 1; v < 4; v++) { var (r, g, b) = ColorMath.Build(new Look { Vision = v }, 1, 0, 0).On(.5, .5, .5); Is($"görme filtresi {v} griyi korur", Near(r, .5, .01) && Near(g, .5, .01) && Near(b, .5, .01), $"{r:0.000} {g:0.000} {b:0.000}"); }
        { var m = ColorMath.Build(new Look { DarkHue = 120, DarkAmount = 100 }, 1, 0, 0); Is("yeşil koyulaşır, gri kalır", m.On(0, 1, 0).g < .5 && Near(m.On(.5, .5, .5).g, .5)); }
        { var m = ColorMath.Build(new Look { DarkHue = 120, Complement = 100 }, 1, 0, 0); Is("karşıt renk (mor) koyulaşır", m.On(1, 0, 1).r < .8, $"{m.On(1, 0, 1).r:0.00}"); }
        Is("canlılık 50 ve 100'de süreklidir", Near(ColorMath.SoftVibrance(50, false), 1) && Near(ColorMath.SoftVibrance(100, false), 1.5) && Near(ColorMath.SoftVibrance(100, true), 1));
        var hard = new Look { Gamma = .5, Shadows = -100, Highlights = 100, Blacks = -100, Whites = 100, ShadowTint = -100, HighlightTint = 100 };
        var cv = ColorMath.Curve(hard, null); Is("ton eğrisi hiç azalmaz", Enumerable.Range(0, 768).All(i => i % 256 == 0 || cv[i] >= cv[i - 1]));

        // Paylaşım kodu
        var a = new Look { Name = "Deneme ığüş", Saturation = 234, Gamma = 1.23, HueTurn = -77, Formula = 5, Vision = 2 };
        var code = ShareCode.Make(a, new Crosshair { Shape = 4, Size = 11 }, new ScreenMode(1920, 1080, 240)); var back = ShareCode.Read(code);
        Is("kod gidiş dönüş", back?.Look?.SameValues(a) == true && back.Look.Name == a.Name && back.Cross?.Size == 11 && back.Mode?.Hz == 240, $"({code.Length} harf)");
        Is("bozuk kod reddedilir", new[] { "", "TAYF-", "TAYF-!!!!", "selam", code[..30], "TAYF-" + new string('A', 5000) }.All(s => ShareCode.Read(s) == null));
        Is("aşırı değer sınırlanır", ShareCode.Read(ShareCode.Make(new Look { Saturation = 99999 }))!.Look!.Saturation == 300);

        // Ekran katmanları: her şey sonunda geri alınır
        var dev = Screens.All().First().Device;
        var ramp0 = ColorEngine.ReadRamp(dev); var nv = new NvVibrance(); int? vib0 = nv.Read(); var mode0 = Screens.Current(dev);
        var e = Core.Engine; var d = new AppData(); e.Start();
        try
        {
            Is("Windows renk katmanı açıldı", e.LayerOk);
            e.Apply(new Look { Saturation = 180, Vibrance = 70, Gamma = 1.1, Shadows = 10 }, d, true); Thread.Sleep(250);
            var got = new float[25]; Native.MagGetFullscreenColorEffect(got);
            Is("renk katmanı geri okundu", got.Zip(e.Matrix.ToWindows(), (x, y) => Math.Abs(x - y)).Max() < .001);
            if (e.Driver) Is("NVIDIA canlılığı yazıldı", Math.Abs((nv.Read() ?? -1) - 70) <= 1, $"okunan %{nv.Read()}, önceki %{vib0}"); else log.Add("ATLANDI NVIDIA sürücüsü yok");
            var r1 = ColorEngine.ReadRamp(dev); Is("ton eğrisi değişti", r1 != null && ramp0 != null && !r1.SequenceEqual(ramp0), $"kabul edilen pay %{e.CurveShare * 100:0}");
            Native.MagSetFullscreenColorEffect(Mat.Identity.ToWindows()); Is("silinen renk geri getirilir", e.Check());
            Native.MagGetFullscreenColorEffect(got); Is("onarım sonrası katman doğru", got.Zip(e.Matrix.ToWindows(), (x, y) => Math.Abs(x - y)).Max() < .001);
            Is("onarım gereksiz yere çalışmaz", !e.Check());
            e.Apply(hard, d, true); log.Add($"BİLGİ aşırı eğride kabul edilen pay %{e.CurveShare * 100:0}");
            Core.Data = new AppData { Current = new Look() }; Core.BuiltIn = BuiltIns.Make(e.FirstVibrance); Core.Data.Current.Vibrance = e.FirstVibrance;
            e.Apply(null, d, false); log.Add($"BİLGİ ekran yakalama renk katmanını görüyor mu: {Core.CaptureSeesLayer()}");
        }
        finally { e.Stop(); }
        Is("eğri ilk hâlinde", ColorEngine.ReadRamp(dev)!.SequenceEqual(ramp0!)); Is("NVIDIA ilk hâlinde", nv.Read() == vib0, $"%{nv.Read()}");
        Is("kurtarma dosyası silindi", !File.Exists(Path.Combine(Store.Dir, "kurtarma.json")));

        // Çözünürlük: yalnızca yenileme hızı kısa süre değişir
        var modes = Screens.Modes(dev); log.Add($"BİLGİ {modes.Count} ekran değeri, şu an {mode0}, HDR {Screens.Hdr(dev)}, ölçekleme {Screens.Scaling(dev)}, ad {Screens.All()[0].Name}");
        Is("olmayan değer reddedilir", Screens.Set(dev, new ScreenMode(1234, 567, 89), Screens.Change.Test) != null);
        var other = modes.FirstOrDefault(m => m.W == mode0!.W && m.H == mode0.H && m.Hz != mode0.Hz && m.Hz >= 100);
        if (other != null)
        {
            var err = Screens.Set(dev, other, Screens.Change.Temporary); Thread.Sleep(1500); Is("yenileme hızı değişti", err == null && Screens.Current(dev) == other, other.ToString());
            Screens.Reset(dev); Thread.Sleep(1500); Is("yenileme hızı geri geldi", Screens.Current(dev) == mode0, Screens.Current(dev)?.ToString() ?? "");
        }
        foreach (var (n, v) in Screens.Scalings) log.Add($"BİLGİ ölçekleme '{n}' kabul: {Screens.SetScaling(dev, v, true)}");
        var pb = System.Threading.Tasks.Task.Run(() => Core.Panel.Read(Screens.All()[0], MonitorPanel.Brightness)).Result; log.Add($"BİLGİ monitör parlaklığı: {pb?.ToString() ?? "okunamadı"}");
        log.Add($"SONUÇ {(bad == 0 ? "hepsi geçti" : bad + " hata")}");
        File.WriteAllLines(report, log);
    }

    /// Her sekmeyi ekran dışında çizip PNG'ye yazar. Ekranın rengine dokunmaz.
    public static void Shots(string dir)
    {
        Directory.CreateDirectory(dir); Core.Start(true); Core.Data = new AppData { Current = Core.BuiltIn[1].Copy("Canlı") };
        Core.Data.Looks.Add(new Look { Name = "Akşam yarışı", Saturation = 168 });
        Core.Data.Games.Add(new GameProfile { Name = "Örnek oyun", Exe = "ornek", Look = Core.BuiltIn[4].Copy("Orman") });
        var w = new MainWindow { Left = -6000, Top = 0, WindowStartupLocation = WindowStartupLocation.Manual, ShowActivated = false, ShowInTaskbar = false }; w.Show();
        void Save(Window x, string name)
        {
            x.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            var el = (FrameworkElement)x.Content; var b = new RenderTargetBitmap((int)el.ActualWidth, (int)el.ActualHeight, 96, 96, PixelFormats.Pbgra32); b.Render(el);
            var p = new PngBitmapEncoder(); p.Frames.Add(BitmapFrame.Create(b)); using var f = File.Create(Path.Combine(dir, name + ".png")); p.Save(f);
        }
        for (int i = 0; i < 7; i++) { w.Go(i); Save(w, $"{i}"); }
        w.Height = 1900; foreach (var i in new[] { 0, 3, 6 }) { w.Go(i); Save(w, $"uzun{i}"); }
        var q = new QuickWindow { ShowActivated = false }; q.Show(); q.Left = -6000; Save(q, "hizli");
    }
}
