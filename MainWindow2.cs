using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Tayf;

public sealed partial class MainWindow
{
    // ================= Oyunlar
    UIElement GamePage()
    {
        var list = new StackPanel(); var open = new ComboBox { MinWidth = 280, Tag = "Açık programlardan seç" }; AutomationProperties.SetName(open, "Açık programlar");
        void FillOpen()
        {
            open.Items.Clear();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in Process.GetProcesses())
                using (p)
                    try { if (p.MainWindowHandle != IntPtr.Zero && p.MainWindowTitle.Length > 0 && p.Id != Environment.ProcessId && seen.Add(p.ProcessName)) open.Items.Add(new ComboBoxItem { Content = $"{Short(p.MainWindowTitle)} ({p.ProcessName})", Tag = (p.ProcessName, Short(p.MainWindowTitle)) }); }
                    catch (InvalidOperationException) { }
        }
        open.DropDownOpened += (_, _) => FillOpen();
        void Add(string exe, string name)
        {
            if (Core.Data.Games.Any(g => g.Exe.Equals(exe, StringComparison.OrdinalIgnoreCase))) { Tell("Bu oyun zaten listede."); return; }
            Core.Data.Games.Add(new GameProfile { Exe = exe, Name = name, Look = Core.Live.Copy(Core.Live.Name) }); Core.Save(); Pull(); Tell($"{name} şu anki renklerle eklendi.");
        }
        _ui.OnPull(() =>
        {
            list.Children.Clear();
            foreach (var g in Core.Data.Games.ToArray()) list.Children.Add(GameRow(g));
            if (Core.Data.Games.Count == 0) list.Children.Add(UiKit.Note("Henüz oyun yok. Oyunu aç, yukarıdan seç ve ekle."));
        });
        return UiKit.Page(
            UiKit.Section("Oyun ekle", "Oyun öne gelince kendi renkleri açılır, çıkınca genel ayara dönülür.",
                UiKit.Side(open, UiKit.Button("Ekle", () => { if (open.SelectedItem is ComboBoxItem { Tag: (string exe, string n) }) Add(exe, n); else Tell("Önce açık programlardan birini seç."); })),
                UiKit.Side(UiKit.Button("Dosyadan seç", () => { var d = new OpenFileDialog { Filter = "Program|*.exe" }; if (d.ShowDialog(this) == true) { var n = Path.GetFileNameWithoutExtension(d.FileName); Add(n, n); } }))),
            UiKit.Section("Oyunların", "Tayf yalnızca öndeki programın adına bakar. Oyunun dosyasına ve belleğine erişmez.", list));
    }

    static string Short(string s) => s.Length > 38 ? s[..37] + "…" : s;

    FrameworkElement GameRow(GameProfile g)
    {
        var head = new DockPanel();
        var kit = new UiKit();
        var tools = new StackPanel { Orientation = Orientation.Horizontal };
        tools.Children.Add(UiKit.Button("Adı değiştir", () => { if (Ask.Text(this, "Oyunun adı", g.Name) is { } n) { g.Name = n; Core.Save(); Pull(); } }, true));
        tools.Children.Add(UiKit.Button("Kaldır", () => { if (Ask.Yes(this, $"“{g.Name}” kaldırılsın mı?", "Bu oyunun renk profili silinir.", "Kaldır")) { Core.Data.Games.Remove(g); Core.DropActive(g); Core.Save(); Pull(); } }, true));
        DockPanel.SetDock(tools, Dock.Right); head.Children.Add(tools);
        head.Children.Add(kit.Switch(g.Name, () => g.On, v => { g.On = v; if (!v) Core.DropActive(g); Core.Save(); }));

        ComboBox Box(string name, IEnumerable<(string, object?)> items, Func<object?, bool> sel, Action<object?> set)
        {
            var c = new ComboBox { MinWidth = 168, Margin = new Thickness(0, 0, 8, 0), ToolTip = name }; AutomationProperties.SetName(c, name);
            foreach (var (t, v) in items) c.Items.Add(new ComboBoxItem { Content = t, Tag = v, IsSelected = sel(v) });
            c.SelectionChanged += (_, _) => { if (c.SelectedItem is ComboBoxItem i) { set(i.Tag); Core.Save(); } };
            return c;
        }
        var looks = Core.AllLooks.Select(l => (l.Name, (object?)l)).ToList();
        if (looks.All(l => l.Name != g.Look.Name) || !((Look)looks.First(l => l.Name == g.Look.Name).Item2!).SameValues(g.Look)) looks.Insert(0, ("Bu oyuna özel", null));
        bool first = looks[0].Item2 == null;
        var look = Box("Görünüm", looks, v => first ? v == null : v is Look l && l.Name == g.Look.Name, v => { if (v is Look l) { g.Look.TakeValues(l); Core.Touch(); Core.Raise(); } });
        var dev = Screens.All().First().Device;
        var modes = new List<(string, object?)> { ("Çözünürlüğe dokunma", null) };
        modes.AddRange(Screens.Modes(dev).GroupBy(m => (m.W, m.H)).Select(x => x.First()).Select(m => (m.ToString(), (object?)m)));
        if (g.Mode != null && modes.All(m => !Equals(m.Item2, g.Mode))) modes.Add((g.Mode.ToString(), g.Mode));
        var mode = Box("Çözünürlük", modes, v => Equals(v, g.Mode), v => g.Mode = v as ScreenMode);
        var cross = Box("Nişangâh", new[] { ("Nişangâh: genel ayar", (object?)0), ("Nişangâh: açık", 1), ("Nişangâh: kapalı", 2) }, v => (int)v! == g.Cross, v => { g.Cross = (int)v!; Core.Cross?.Update(); });
        var note = UiKit.Note(g.Exe + ".exe" + (Core.Active == g ? ", şu an önde" : "")); note.Margin = new Thickness(42, -3, 0, 8);
        var line = new WrapPanel { Margin = new Thickness(42, 0, 0, 0), Children = { look, mode, cross } };
        kit.PullAll();
        return new StackPanel { Margin = new Thickness(0, 0, 0, 20), Children = { head, note, line } };
    }

    // ================= Görünüm
    UIElement LookPage()
    {
        UiPrefs U() => Core.Data.Ui;
        void Edit(Action a) { a(); Dress(); Core.Save(); }
        var file = UiKit.Note("");
        _ui.OnPull(() => file.Text = U().Backdrop.Length == 0 ? "Resim seçilmedi." : Path.GetFileName(U().Backdrop));
        return UiKit.Page(
            UiKit.Section("Panel", "Bu sayfa yalnızca Tayf penceresini değiştirir, oyun renklerini değil.",
                _ui.Picks(new[] { "Düz", "Saydam" }, () => U().Glass ? 1 : 0, i => Edit(() => U().Glass = i == 1)),
                _ui.Row("Panel dolgusu", 60, 100, 78, 1, "%", () => U().PanelOpacity, v => Edit(() => U().PanelOpacity = v)),
                UiKit.Note("Saydam panel bir arka plan resmi seçilince görünür. Yazı okunsun diye en az %60 dolgu kalır.")),
            UiKit.Section("Arka plan", "Resim ya da GIF. GIF yalnızca pencere öndeyken oynar.",
                UiKit.Side(UiKit.Button("Resim seç", () =>
                {
                    var d = new OpenFileDialog { Filter = "Resim|*.png;*.jpg;*.jpeg;*.bmp;*.gif" };
                    if (d.ShowDialog(this) == true) { Edit(() => { U().Backdrop = d.FileName; U().Glass = true; }); Pull(); }
                }), UiKit.Button("Kaldır", () => { Edit(() => U().Backdrop = ""); Pull(); })), file,
                _ui.Row("Karartma", 0, 90, 45, 1, "%", () => U().Dim, v => Edit(() => U().Dim = v)),
                _ui.Row("Bulanıklık", 0, 40, 0, 1, "", () => U().Blur, v => Edit(() => U().Blur = v))),
            UiKit.Section("Pencere", null, _ui.Row("Opaklık", 50, 100, 100, 1, "%", () => U().WindowOpacity, v => Edit(() => U().WindowOpacity = v))));
    }

    // ================= Ayarlar
    UIElement SettingsPage()
    {
        FrameworkElement KeyRow(string id, string name, Func<string> get, Action<string> set)
        {
            var d = new DockPanel { Margin = new Thickness(0, 3, 0, 3) }; var b = _ui.KeyButton(id, get, set);
            AutomationProperties.SetName(b, name + " kısayolu"); DockPanel.SetDock(b, Dock.Right); d.Children.Add(b);
            d.Children.Add(new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center }); return d;
        }
        var keys = Core.Actions.Select(a => KeyRow(a.Id, a.Name, () => Core.Data.Keys.GetValueOrDefault(a.Id, ""), v => Core.Data.Keys[a.Id] = v)).ToArray();
        var looks = Core.AllLooks.Select(l => KeyRow("look:" + l.Id, l.Name, () => l.Hotkey, v => l.Hotkey = v)).ToArray();

        var info = new Grid(); info.ColumnDefinitions.Add(new() { Width = new GridLength(150) }); info.ColumnDefinitions.Add(new());
        _ui.OnPull(() =>
        {
            info.Children.Clear(); info.RowDefinitions.Clear(); int r = 0;
            foreach (var (k, v) in Core.SystemInfo())
            {
                info.RowDefinitions.Add(new() { Height = GridLength.Auto });
                var a = UiKit.Text(k, Theme.Mute); var b = UiKit.Text(v); a.Margin = b.Margin = new Thickness(0, 3, 0, 3);
                Grid.SetRow(a, r); Grid.SetRow(b, r++); Grid.SetColumn(b, 1); info.Children.Add(a); info.Children.Add(b);
            }
        });
        var test = UiKit.Note("Ekranda yaklaşık yarım saniyelik bir renk değişimi görürsün.");
        return UiKit.Page(
            UiKit.Section("Çalışma", null,
                _ui.SwitchNote("Windows ile aç", "Saatin yanında başlar ve son renklerini getirir.", () => Core.AutoStart, v => { try { Core.AutoStart = v; } catch (Exception e) when (e is UnauthorizedAccessException or System.Security.SecurityException) { Tell("Windows bu ayara izin vermedi."); } }),
                _ui.SwitchNote("Silinen rengi geri getir", "Bir oyun ya da ekran değişimi rengi silerse yeniden uygular.", () => Core.Data.Watchdog, v => { Core.Data.Watchdog = v; Core.Save(); }),
                UiKit.Side(UiKit.Button("Tayf'tan çık", App.Quit))),
            UiKit.Section("Kısayollar", "Oyun içinden de çalışır. “Dolu” yazanı başka bir program kullanıyor.", keys),
            UiKit.Section("Görünüm kısayolları", "Tek tuşla görünüm değiştir.", looks),
            UiKit.Section("Kayıt ve yayın", "Oyun yakalama kipi renkleri görmez. OBS'de ekran yakalamayı kullan.",
                _ui.SwitchNote("Canlılığı kayıtların görebileceği katmana taşı", "NVIDIA ayarı yerine Windows katmanını kullanır. Görünüm biraz değişebilir.", () => Core.Data.SoftwareVibrance, v => { Core.Data.SoftwareVibrance = v; Core.Touch(); }),
                UiKit.Side(UiKit.Button("Yakalamayı dene", () => test.Text = Core.CaptureSeesLayer() switch
                {
                    true => "Windows'un ekran yakalaması renk katmanını görüyor. Ton eğrisi ve NVIDIA canlılığı kayda geçmez.",
                    false => "Windows'un ekran yakalaması renk katmanını görmüyor. Kayıtta renkler eksik çıkabilir.",
                    _ => "Renk katmanı bu bilgisayarda kullanılamadığı için denenemedi.",
                })), test),
            UiKit.Section("Bu bilgisayar", null, info, UiKit.Side(UiKit.Button("Bilgileri kopyala", () => Copy(string.Join("\n", Core.SystemInfo().Select(x => $"{x.Item1}: {x.Item2}")))))));
    }
}

/// Pencere arkasındaki resim ya da GIF.
public sealed class Backdrop : Grid
{
    readonly Image _img = new() { Stretch = Stretch.UniformToFill, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    readonly Border _dim = new() { Background = Brushes.Black };
    readonly DispatcherTimer _t = new(DispatcherPriority.Background);
    readonly List<(BitmapSource, int)> _frames = new();
    int _i; string _path = "";

    public Backdrop()
    {
        ClipToBounds = true; Children.Add(_img); Children.Add(_dim); Visibility = Visibility.Collapsed;
        _t.Tick += (_, _) => { _i = (_i + 1) % _frames.Count; _img.Source = _frames[_i].Item1; _t.Interval = TimeSpan.FromMilliseconds(_frames[_i].Item2); };
    }

    public void Load(string path, double blur, double dim)
    {
        _dim.Opacity = dim / 100;
        _img.Effect = blur > 0 ? new BlurEffect { Radius = blur, RenderingBias = RenderingBias.Performance } : null; _img.Margin = new Thickness(-blur);
        if (path == _path) return;
        _path = path; _t.Stop(); _frames.Clear(); _img.Source = null; Visibility = path.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (path.Length == 0) return;
        try
        {
            if (Path.GetExtension(path).Equals(".gif", StringComparison.OrdinalIgnoreCase)) LoadGif(path);
            else { var b = new BitmapImage(); b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.DecodePixelWidth = 1920; b.UriSource = new Uri(path); b.EndInit(); b.Freeze(); _img.Source = b; }
            Play(true);
        }
        catch (Exception e) when (e is IOException or NotSupportedException or FileFormatException or UnauthorizedAccessException or ArgumentException) { Visibility = Visibility.Collapsed; Core.Say("Arka plan resmi açılamadı."); }
    }

    public void Play(bool on) { if (on && _frames.Count > 1) { _t.Interval = TimeSpan.FromMilliseconds(_frames[_i].Item2); _t.Start(); } else _t.Stop(); }

    void LoadGif(string path)
    {
        using var fs = File.OpenRead(path);
        var dec = new GifBitmapDecoder(fs, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        static int Meta(BitmapFrame f, string q, int d) { try { return f.Metadata is BitmapMetadata m && m.GetQuery(q) is { } v ? Convert.ToInt32(v) : d; } catch (Exception e) when (e is NotSupportedException or InvalidOperationException or ArgumentException) { return d; } }
        int w = dec.Frames.Max(f => Meta(f, "/imgdesc/Left", 0) + f.PixelWidth), h = dec.Frames.Max(f => Meta(f, "/imgdesc/Top", 0) + f.PixelHeight);
        double k = Math.Min(1, 1120.0 / w); int ow = (int)(w * k), oh = (int)(h * k);
        int limit = Math.Max(1, (int)(400_000_000L / Math.Max(1L, (long)ow * oh * 4))); // bellek sınırı
        BitmapSource? keep = null;
        foreach (var f in dec.Frames.Take(limit))
        {
            var r = new Rect(Meta(f, "/imgdesc/Left", 0) * k, Meta(f, "/imgdesc/Top", 0) * k, f.PixelWidth * k, f.PixelHeight * k);
            var v = new DrawingVisual();
            using (var dc = v.RenderOpen()) { if (keep != null) dc.DrawImage(keep, new Rect(0, 0, ow, oh)); dc.DrawImage(f, r); }
            var bmp = new RenderTargetBitmap(ow, oh, 96, 96, PixelFormats.Pbgra32); bmp.Render(v); bmp.Freeze();
            _frames.Add((bmp, Math.Max(20, Meta(f, "/grctlext/Delay", 10) * 10)));
            int disposal = Meta(f, "/grctlext/Disposal", 0);
            if (disposal == 2) keep = null; else if (disposal != 3) keep = bmp;
        }
        _i = 0; _img.Source = _frames[0].Item1;
    }
}

/// Küçük soru pencereleri.
public static class Ask
{
    static Window Make(Window owner, UIElement body)
    {
        var w = new Window
        {
            Owner = owner.IsVisible ? owner : null, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, SizeToContent = SizeToContent.Height, Width = 380, ShowInTaskbar = false, Title = "Tayf",
            WindowStartupLocation = owner.IsVisible ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen, Background = Theme.Back, Foreground = Theme.Ink, FontFamily = Theme.Body, FontSize = 13, Topmost = true,
            Content = new Border { BorderBrush = Theme.Edge, BorderThickness = new Thickness(1), Padding = new Thickness(24, 20, 24, 20), Child = body },
        };
        return w;
    }
    static TextBlock Head(string s) => new() { Text = s, FontFamily = Theme.Display, FontSize = 18, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
    static StackPanel Buttons(params Button[] b) { var s = UiKit.Side(b); s.HorizontalAlignment = HorizontalAlignment.Right; s.Margin = new Thickness(0, 16, -8, 0); return s; }

    public static string? Text(Window owner, string title, string start)
    {
        var box = new TextBox { Text = start, MaxLength = 40 }; AutomationProperties.SetName(box, title); Window w = null!;
        var ok = UiKit.Button("Tamam", () => { if (box.Text.Trim().Length > 0) w.DialogResult = true; }); ok.IsDefault = true;
        var no = UiKit.Button("Vazgeç", () => { }); no.IsCancel = true;
        w = Make(owner, new StackPanel { Children = { Head(title), box, Buttons(no, ok) } });
        w.Loaded += (_, _) => { box.Focus(); box.SelectAll(); };
        return w.ShowDialog() == true ? box.Text.Trim() : null;
    }

    public static bool Yes(Window owner, string title, string note, string action)
    {
        Window w = null!;
        var ok = UiKit.Button(action, () => w.DialogResult = true); var no = UiKit.Button("Vazgeç", () => { }); no.IsCancel = true;
        w = Make(owner, new StackPanel { Children = { Head(title), UiKit.Note(note), Buttons(no, ok) } });
        w.Loaded += (_, _) => no.Focus();
        return w.ShowDialog() == true;
    }

    public static bool Countdown(Window owner, string title, string what, int seconds)
    {
        Window w = null!; var note = UiKit.Note("");
        void Label() => note.Text = $"{what}\n{seconds} saniye sonra eski ayara dönülecek.";
        var ok = UiKit.Button("Kalsın", () => w.DialogResult = true); var no = UiKit.Button("Geri al", () => { }); no.IsCancel = true;
        w = Make(owner, new StackPanel { Children = { Head(title), note, Buttons(no, ok) } });
        var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        t.Tick += (_, _) => { if (--seconds <= 0) w.DialogResult = false; else Label(); };
        Label(); w.Loaded += (_, _) => { no.Focus(); t.Start(); }; w.Closed += (_, _) => t.Stop();
        return w.ShowDialog() == true;
    }
}
