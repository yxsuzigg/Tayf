using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using Draw = System.Drawing;

namespace Tayf;

/// Uygulamanın tek durumu. Arayüz buradan okur, değişiklikleri buraya bildirir.
public static class Core
{
    public static AppData Data = new();
    public static readonly ColorEngine Engine = new();
    public static readonly MonitorPanel Panel = new();
    public static List<Look> BuiltIn = new();
    public static GameProfile? Active { get; private set; }
    public static bool Comparing { get; private set; }
    public static bool Dry; // görüntü alma kipinde ekrana dokunma
    public static string LastApp { get; private set; } = "";
    public static CrosshairWindow? Cross;
    public static Hotkeys? Keys;

    /// Değerler dışarıdan (kısayol, oyun, kod) değişti: arayüz yeniden okusun.
    public static event Action? Changed;
    public static event Action<string>? Notice;

    static readonly DispatcherTimer Paint = new(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(16) };
    static readonly DispatcherTimer Write = new() { Interval = TimeSpan.FromMilliseconds(600) };
    static readonly DispatcherTimer Watch = new() { Interval = TimeSpan.FromMilliseconds(800) };
    static readonly DispatcherTimer Settle = new() { Interval = TimeSpan.FromMilliseconds(900) };
    static readonly Dictionary<uint, string> Names = new();
    static GameProfile? _modeGame; static string _modeDevice = "";
    static int _tick;

    public static Look Live => Active?.Look ?? Data.Current!;
    public static IEnumerable<Look> AllLooks => BuiltIn.Concat(Data.Looks);

    public static void Start(bool dry)
    {
        Dry = dry;
        Data = Store.Load<AppData>("ayarlar.json") ?? new AppData();
        if (!dry) Engine.Start();
        BuiltIn = BuiltIns.Make(dry ? 50 : Engine.FirstVibrance);
        foreach (var l in BuiltIn) l.Hotkey = Data.BuiltInKeys.GetValueOrDefault(l.Id, "");
        Data.Current ??= BuiltIn[0].Copy("Normal");

        Paint.Tick += (_, _) => { Paint.Stop(); ApplyNow(); };
        Write.Tick += (_, _) => { Write.Stop(); SaveNow(); };
        Watch.Tick += (_, _) => Tick();
        Settle.Tick += (_, _) => { Settle.Stop(); Screens.Refresh(); Engine.Forget(); ApplyNow(); Cross?.Update(); Changed?.Invoke(); };
        if (dry) return;
        SystemEvents.DisplaySettingsChanged += OnDisplay;
        SystemEvents.PowerModeChanged += OnPower;
        Watch.Start();
        ApplyNow();
    }

    static void OnDisplay(object? s, EventArgs e) => Application.Current?.Dispatcher.BeginInvoke(() => { Settle.Stop(); Settle.Start(); });
    static void OnPower(object s, PowerModeChangedEventArgs e) { if (e.Mode == PowerModes.Resume) OnDisplay(s, e); }

    public static void Stop()
    {
        if (Dry) return;
        Watch.Stop(); Paint.Stop();
        SystemEvents.DisplaySettingsChanged -= OnDisplay; SystemEvents.PowerModeChanged -= OnPower;
        EndMode(); SaveNow(); Engine.Stop();
    }

    public static void Say(string text) => Notice?.Invoke(text);
    public static void Touch() { if (!Paint.IsEnabled) Paint.Start(); Save(); }
    public static void Save() { Write.Stop(); Write.Start(); }
    public static void Raise() => Changed?.Invoke();

    static void SaveNow()
    {
        if (Dry) return;
        foreach (var l in BuiltIn) if (l.Hotkey.Length > 0) Data.BuiltInKeys[l.Id] = l.Hotkey; else Data.BuiltInKeys.Remove(l.Id);
        try { Store.Save("ayarlar.json", Data); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Say("Ayarlar kaydedilemedi: " + e.Message); }
    }

    public static void ApplyNow()
    {
        if (Dry) return;
        bool on = Data.Enabled && !Comparing;
        Engine.Apply(on ? Live : null, Data, on);
    }

    public static void SetEnabled(bool on) { Data.Enabled = on; Touch(); Raise(); }
    public static void Compare(bool on) { if (Comparing == on) return; Comparing = on; ApplyNow(); }

    public static void Use(Look l)
    {
        Live.TakeValues(l); Data.Enabled = true; Touch(); Raise();
    }

    public static void NextLook(int step)
    {
        var all = AllLooks.ToList();
        int i = all.FindIndex(l => l.Name == Live.Name);
        var l = all[((i < 0 ? (step > 0 ? -1 : 0) : i) + step + all.Count) % all.Count];
        Use(l); Toast.Show(l.Name);
    }

    // ---- Oyun takibi: yalnızca öndeki pencerenin işlem adına bakılır, oyuna erişilmez
    static void Tick()
    {
        _tick++;
        if (Data.Watchdog && _tick % 2 == 0) Engine.Check();
        Native.GetWindowThreadProcessId(Native.GetForegroundWindow(), out var pid);
        if (pid != 0 && pid != Environment.ProcessId)
        {
            if (!Names.TryGetValue(pid, out var name))
            {
                try { using var p = Process.GetProcessById((int)pid); name = p.ProcessName; } catch (Exception e) when (e is ArgumentException or InvalidOperationException) { name = ""; }
                if (Names.Count > 300) Names.Clear();
                Names[pid] = name;
            }
            LastApp = name;
            var g = Data.Games.FirstOrDefault(x => x.On && x.Exe.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (g != Active)
            {
                Active = g; ApplyNow(); Cross?.Update(); Raise();
                if (g?.Mode != null && _modeGame != g) BeginMode(g);
            }
        }
        if (_modeGame != null && _tick % 4 == 0)
        {
            var ps = Process.GetProcessesByName(_modeGame.Exe);
            foreach (var p in ps) p.Dispose();
            if (ps.Length == 0) EndMode();
        }
    }

    static void BeginMode(GameProfile g)
    {
        EndMode();
        _modeDevice = Screens.All().First().Device;
        if (Screens.Current(_modeDevice) == g.Mode) return;
        if (Screens.Set(_modeDevice, g.Mode!, Screens.Change.Temporary) is { } err) Say($"{g.Name}: {err}"); else _modeGame = g;
    }

    static void EndMode() { if (_modeGame == null) return; _modeGame = null; Screens.Reset(_modeDevice); }

    public static void DropActive(GameProfile g) { if (Active == g) { Active = null; ApplyNow(); } if (_modeGame == g) EndMode(); }

    public static bool CrossVisible => Active?.Cross switch { 1 => true, 2 => false, _ => Data.CrossOn };

    // ---- Kısayollar
    public static readonly (string Id, string Name)[] Actions =
    {
        ("toggle", "Renkleri aç / kapat"), ("quick", "Hızlı renk penceresi"), ("main", "Ana pencere"), ("next", "Sonraki görünüm"),
        ("cross", "Nişangâh"), ("shot", "Renkli ekran görüntüsü"),
        ("play", "Müzik: oynat / duraklat"), ("fwd", "Müzik: sonraki"), ("back", "Müzik: önceki"),
    };

    public static void Run(string id)
    {
        switch (id)
        {
            case "toggle": SetEnabled(!Data.Enabled); Toast.Show(Data.Enabled ? "Renkler açık" : "Renkler kapalı"); break;
            case "quick": QuickWindow.Toggle(); break;
            case "main": App.ShowMain(); break;
            case "next": NextLook(1); break;
            case "cross": Data.CrossOn = !Data.CrossOn; if (Active != null) Active.Cross = 0; Cross?.Update(); Save(); Raise(); break;
            case "shot": Shot(); break;
            case "play": Media(0xB3); break;
            case "fwd": Media(0xB0); break;
            case "back": Media(0xB1); break;
            default: if (id.StartsWith("look:") && AllLooks.FirstOrDefault(l => l.Id == id[5..]) is { } l) { Use(l); Toast.Show(l.Name); } break;
        }
    }

    static void Media(byte vk) { Native.keybd_event(vk, 0, 1, IntPtr.Zero); Native.keybd_event(vk, 0, 3, IntPtr.Zero); }

    // ---- Ekran görüntüsü
    /// Windows'un yakaladığı görüntüde renk katmanı var mı? Küçük bir kareyle ölçülür.
    public static bool? CaptureSeesLayer()
    {
        if (!Engine.LayerOk) return null;
        var w = new Window { WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, Topmost = true, ShowInTaskbar = false, ShowActivated = false, Width = 90, Height = 90, Left = 40, Top = 40, Background = new SolidColorBrush(Color.FromRgb(180, 90, 90)) };
        w.Show();
        try
        {
            Native.MagSetFullscreenColorEffect(ColorMath.Saturate(0, ColorMath.Formulas[0]).ToWindows());
            var end = DateTime.Now.AddMilliseconds(350);
            while (DateTime.Now < end) { w.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle); System.Threading.Thread.Sleep(15); }
            var p = w.PointToScreen(new Point(45, 45));
            using var bmp = Grab((int)p.X, (int)p.Y, 1, 1);
            var c = bmp.GetPixel(0, 0);
            return Math.Abs(c.R - c.G) < 30;
        }
        finally { w.Close(); ApplyNow(); }
    }

    static Draw.Bitmap Grab(int x, int y, int w, int h)
    {
        var bmp = new Draw.Bitmap(w, h, Draw.Imaging.PixelFormat.Format32bppRgb);
        using var g = Draw.Graphics.FromImage(bmp);
        g.CopyFromScreen(x, y, 0, 0, new Draw.Size(w, h));
        return bmp;
    }

    static bool? _sees;
    public static async void Shot()
    {
        try
        {
            var s = Screens.All().First();
            _sees ??= CaptureSeesLayer() ?? false;
            using var bmp = Grab(s.X, s.Y, s.W, s.H);
            var look = Live.Copy(); bool on = Data.Enabled; bool sees = _sees.Value;
            var tune = Data.Monitors.GetValueOrDefault(s.Device);
            bool driver = Engine.Driver && !Data.SoftwareVibrance;
            double warmth = Data.EyeWarmth, dim = Data.EyeDim;
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Tayf");
            var file = Path.Combine(dir, $"Tayf {DateTime.Now:yyyy-MM-dd HH.mm.ss}.png");
            await System.Threading.Tasks.Task.Run(() =>
            {
                Directory.CreateDirectory(dir);
                if (on) Bake(bmp, look, tune, sees, driver, warmth, dim);
                bmp.Save(file, Draw.Imaging.ImageFormat.Png);
            });
            Toast.Show("Resimler\\Tayf klasörüne kaydedildi");
        }
        catch (Exception e) when (e is ExternalException or IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception) { Toast.Show("Görüntü alınamadı"); }
    }

    static void Bake(Draw.Bitmap bmp, Look look, MonitorTune? tune, bool sees, bool driver, double warmth, double dim)
    {
        // Yakalamada eksik kalan adımlar yazılımla eklenir: katman (gerekirse), sürücü canlılığı, eğri.
        var m = sees ? Mat.Identity : ColorMath.Build(look, ColorMath.SoftVibrance(look.Vibrance, driver), warmth, dim);
        if (driver) m = m.Then(ColorMath.Saturate(ColorMath.SoftVibrance(Math.Min(100, look.Vibrance), false), ColorMath.Formulas[0]));
        var curve = ColorMath.Curve(look, tune);
        var d = bmp.LockBits(new Draw.Rectangle(0, 0, bmp.Width, bmp.Height), Draw.Imaging.ImageLockMode.ReadWrite, Draw.Imaging.PixelFormat.Format32bppRgb);
        var px = new byte[d.Stride * d.Height]; Marshal.Copy(d.Scan0, px, 0, px.Length);
        int stride = d.Stride, width = d.Width;
        System.Threading.Tasks.Parallel.For(0, d.Height, y =>
        {
            for (int i = y * stride, e = i + width * 4; i < e; i += 4)
            {
                var (r, g, b) = m.On(px[i + 2] / 255.0, px[i + 1] / 255.0, px[i] / 255.0);
                byte Q(double v, int ch) => (byte)Math.Round(curve[ch * 256 + (int)Math.Round(Math.Clamp(v, 0, 1) * 255)] * 255);
                px[i + 2] = Q(r, 0); px[i + 1] = Q(g, 1); px[i] = Q(b, 2);
            }
        });
        Marshal.Copy(px, 0, d.Scan0, px.Length); bmp.UnlockBits(d);
    }

    // ---- Windows ile açılma
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public static bool AutoStart
    {
        get { using var k = Registry.CurrentUser.OpenSubKey(RunKey); return k?.GetValue("Tayf") is string s && s.Contains(Environment.ProcessPath!, StringComparison.OrdinalIgnoreCase); }
        set { using var k = Registry.CurrentUser.CreateSubKey(RunKey); if (value) k.SetValue("Tayf", $"\"{Environment.ProcessPath}\" --sessiz"); else k.DeleteValue("Tayf", false); }
    }

    public static List<(string, string)> SystemInfo()
    {
        var s = Screens.All().First();
        return new()
        {
            ("Renk katmanı", Engine.LayerOk ? "Çalışıyor" : "Kullanılamıyor"),
            ("NVIDIA canlılığı", Engine.Driver ? $"Var, şu an %{Engine.ReadDriver()}" : "Yok, yazılımla yapılıyor"),
            ("Ton eğrisi", Engine.CurveShare >= .999 ? "Tam uygulanıyor" : $"Windows %{Engine.CurveShare * 100:0} kadarına izin verdi"),
            ("HDR", Screens.Hdr(s.Device) ? "Açık, ton eğrisi çalışmayabilir" : "Kapalı"),
            ("Ekran", $"{Screens.All().Length} adet, {Screens.Current(s.Device)}"),
            ("Renk onarımı", Engine.Repairs == 0 ? "Gerekmedi" : $"{Engine.Repairs} kez"),
            ("Windows", Environment.OSVersion.Version.ToString()),
            ("Tayf", "1.0.0"),
        };
    }
}

/// Genel kısayollar. "Ctrl+Shift+F8" biçiminde saklanır.
public sealed class Hotkeys
{
    readonly HwndSource _src;
    readonly Dictionary<int, string> _map = new();
    public readonly HashSet<string> Failed = new();

    public Hotkeys()
    {
        _src = new HwndSource(new HwndSourceParameters("TayfKisayol") { Width = 0, Height = 0, WindowStyle = 0, ParentWindow = new IntPtr(-3) });
        _src.AddHook((IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled) =>
        {
            if (msg == 0x0312 && _map.TryGetValue((int)w, out var id)) { handled = true; Core.Run(id); }
            return IntPtr.Zero;
        });
    }

    public void Reload()
    {
        Clear(); Failed.Clear();
        int n = 1;
        foreach (var (id, keys) in Core.Data.Keys.Select(k => (k.Key, k.Value)).Concat(Core.AllLooks.Select(l => ("look:" + l.Id, l.Hotkey))))
        {
            if (string.IsNullOrEmpty(keys)) continue;
            if (!Parse(keys, out var mod, out var vk) || !Native.RegisterHotKey(_src.Handle, n, mod | 0x4000, vk)) { Failed.Add(id); continue; }
            _map[n++] = id;
        }
    }

    public void Clear() { foreach (var i in _map.Keys) Native.UnregisterHotKey(_src.Handle, i); _map.Clear(); }

    static bool Parse(string s, out uint mod, out uint vk)
    {
        mod = 0; vk = 0;
        foreach (var part in s.Split('+'))
            switch (part)
            {
                case "Ctrl": mod |= 2; break;
                case "Shift": mod |= 4; break;
                case "Alt": mod |= 1; break;
                default: if (!Enum.TryParse<Key>(part, out var k)) return false; vk = (uint)KeyInterop.VirtualKeyFromKey(k); break;
            }
        return vk != 0;
    }

    /// Basılan tuşu metne çevirir. Tek başına harf kabul edilmez (yazı yazmayı bozar).
    public static string? Describe(KeyEventArgs e)
    {
        var k = e.Key == Key.System ? e.SystemKey : e.Key;
        if (k is Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift or Key.LeftAlt or Key.RightAlt or Key.LWin or Key.RWin or Key.None or Key.DeadCharProcessed) return null;
        var m = Keyboard.Modifiers;
        bool alone = k is >= Key.F1 and <= Key.F24;
        if (!alone && (m & (ModifierKeys.Control | ModifierKeys.Alt)) == 0) return null;
        return (m.HasFlag(ModifierKeys.Control) ? "Ctrl+" : "") + (m.HasFlag(ModifierKeys.Shift) ? "Shift+" : "") + (m.HasFlag(ModifierKeys.Alt) ? "Alt+" : "") + k;
    }
}
