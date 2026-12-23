using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Tayf;

public sealed partial class MainWindow : Window
{
    readonly UiKit _ui = new();
    readonly ContentControl _page = new() { Focusable = false };
    readonly StackPanel _looks = new();
    readonly TextBox _find = new();
    readonly TextBlock _notice = new() { Foreground = Theme.Mute, FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    readonly DispatcherTimer _noticeTimer = new() { Interval = TimeSpan.FromSeconds(6) };
    readonly Border _panel = new();
    readonly Backdrop _back = new();
    readonly RadioButton[] _tabs;
    static readonly string[] Names = { "Renk", "Çözünürlük", "Monitör", "Nişangâh", "Oyunlar", "Görünüm", "Ayarlar" };
    readonly Dictionary<int, UIElement> _pages = new();
    ScreenInfo _screen = null!;

    public MainWindow()
    {
        Title = "Tayf"; Width = 1120; Height = 760; MinWidth = 940; MinHeight = 560; WindowStartupLocation = WindowStartupLocation.CenterScreen;
        WindowStyle = WindowStyle.None; Background = Theme.Back; Foreground = Theme.Ink; FontFamily = Theme.Body; FontSize = 13; UseLayoutRounding = true;
        Icon = System.Windows.Media.Imaging.BitmapFrame.Create(new Uri("pack://application:,,,/tayf.ico"));
        WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = 48, ResizeBorderThickness = new Thickness(6), GlassFrameThickness = new Thickness(0, 0, 0, 1), CornerRadius = new CornerRadius(0), UseAeroCaptionButtons = false });
        _screen = Screens.All().First();

        // Üst satır: ad, sekmeler, ana anahtar
        var top = new DockPanel { Height = 48 };
        var name = new TextBlock { Text = "Tayf", FontFamily = Theme.Display, FontSize = 21, Margin = new Thickness(28, 0, 22, 1), VerticalAlignment = VerticalAlignment.Center };
        top.Children.Add(name);
        var right = new StackPanel { Orientation = Orientation.Horizontal };
        var on = _ui.Switch("Renkler açık", () => Core.Data.Enabled, Core.SetEnabled); on.Margin = new Thickness(0, 0, 18, 0);
        _ui.OnPull(() => on.Content = Core.Data.Enabled ? "Renkler açık" : "Renkler kapalı");
        right.Children.Add(Hit(on)); right.Children.Add(Glyph("M0,5 L10,5", "Küçült", () => WindowState = WindowState.Minimized)); right.Children.Add(Glyph("M0,0 L10,10 M10,0 L0,10", "Kapat", Close));
        DockPanel.SetDock(right, Dock.Right); top.Children.Add(right);
        var tabs = new StackPanel { Orientation = Orientation.Horizontal };
        _tabs = Names.Select((n, i) =>
        {
            var r = new RadioButton { Content = n, Style = (Style)Application.Current.Resources["Tab"], GroupName = "sekme" };
            r.Checked += (_, _) => Go(i); tabs.Children.Add(Hit(r)); return r;
        }).ToArray();
        top.Children.Add(tabs);

        var strip = new TestStrip { Height = 14, ToolTip = "Renk test şeridi: tonlar, ten, doğa, griler. Ekrandaki ayar burada da görünür." };
        var foot = new DockPanel { Height = 40, Margin = new Thickness(28, 0, 28, 0) };
        var cmp = new Button { Content = "Basılı tut: önceki hâli", VerticalAlignment = VerticalAlignment.Center, Padding = new Thickness(11, 4, 11, 5) };
        cmp.PreviewMouseLeftButtonDown += (_, _) => { cmp.CaptureMouse(); Core.Compare(true); };
        cmp.PreviewMouseLeftButtonUp += (_, _) => { cmp.ReleaseMouseCapture(); Core.Compare(false); };
        cmp.LostMouseCapture += (_, _) => Core.Compare(false);
        cmp.PreviewKeyDown += (_, e) => { if (e.Key == Key.Space) Core.Compare(true); };
        cmp.PreviewKeyUp += (_, e) => { if (e.Key == Key.Space) Core.Compare(false); };
        cmp.LostKeyboardFocus += (_, _) => Core.Compare(false);
        DockPanel.SetDock(cmp, Dock.Right); foot.Children.Add(cmp); foot.Children.Add(_notice);

        var head = new StackPanel { Children = { top, strip } };
        var layout = new DockPanel();
        DockPanel.SetDock(head, Dock.Top); layout.Children.Add(head);
        var footLine = new Border { BorderBrush = Theme.Line, BorderThickness = new Thickness(0, 1, 0, 0), Child = foot };
        DockPanel.SetDock(footLine, Dock.Bottom); layout.Children.Add(footLine);
        layout.Children.Add(_page);
        _panel.Child = layout;
        Content = new Grid { Children = { _back, _panel } };

        _noticeTimer.Tick += (_, _) => { _noticeTimer.Stop(); Status(); };
        Core.Notice += Tell; Core.Changed += Pull;
        Closing += (_, e) => { if (App.Quitting) return; e.Cancel = true; Hide(); App.NoteTray(); };
        SourceInitialized += (_, _) => Dress();
        StateChanged += (_, _) => { ((Grid)Content).Margin = new Thickness(WindowState == WindowState.Maximized ? 7 : 0); _back.Play(IsActive && WindowState != WindowState.Minimized); };
        Activated += (_, _) => _back.Play(true); Deactivated += (_, _) => _back.Play(false);
        _tabs[0].IsChecked = true; Dress();
    }

    static T Hit<T>(T e) where T : UIElement { WindowChrome.SetIsHitTestVisibleInChrome(e, true); return e; }

    static Button Glyph(string path, string name, Action click)
    {
        var b = UiKit.Button("", click, true); b.Width = 46; b.Height = 48;
        var p = new System.Windows.Shapes.Path { Data = Geometry.Parse(path), StrokeThickness = 1.2, SnapsToDevicePixels = true };
        p.SetBinding(System.Windows.Shapes.Shape.StrokeProperty, new System.Windows.Data.Binding("Foreground") { Source = b });
        b.Content = p; b.ToolTip = name; AutomationProperties.SetName(b, name);
        return Hit(b);
    }

    public void Go(int i)
    {
        if (_tabs[i].IsChecked != true) { _tabs[i].IsChecked = true; return; }
        if (!_pages.TryGetValue(i, out var p))
            _pages[i] = p = i switch { 0 => ColorPage(), 1 => ModePage(), 2 => MonitorPage(), 3 => CrossPage(), 4 => GamePage(), 5 => LookPage(), _ => SettingsPage() };
        _page.Content = p; Pull();
    }

    void Pull() { _ui.PullAll(); if (!_noticeTimer.IsEnabled) Status(); }
    void Tell(string s) { _notice.Text = s; _notice.Foreground = Theme.Ink; _noticeTimer.Stop(); _noticeTimer.Start(); }
    void Status()
    {
        _notice.Foreground = Theme.Mute;
        _notice.Text = Core.Active != null ? $"{Core.Active.Name} önde: ayarlar bu oyunun profiline kaydediliyor."
            : Core.Engine.CurveShare < .999 ? $"Windows ton eğrisinin %{Core.Engine.CurveShare * 100:0} kadarına izin veriyor." : $"Etkin görünüm: {Core.Live.Name}";
    }

    /// Görünüm tercihleri: panel, arka plan, saydamlık.
    void Dress()
    {
        var u = Core.Data.Ui; bool pic = u.Backdrop.Length > 0;
        _back.Load(u.Backdrop, u.Blur, u.Dim);
        var c = Theme.Back.Color; _panel.Background = new SolidColorBrush(Color.FromArgb((byte)(pic && u.Glass ? 255 * u.PanelOpacity / 100 : 255), c.R, c.G, c.B));
        _panel.Margin = new Thickness(pic && !u.Glass ? 14 : 0);
        var h = new WindowInteropHelper(this).Handle; if (h == IntPtr.Zero) return;
        int ex = Native.GetWindowLong(h, -20);
        if (u.WindowOpacity >= 100) Native.SetWindowLong(h, -20, ex & ~0x80000);
        else { Native.SetWindowLong(h, -20, ex | 0x80000); Native.SetLayeredWindowAttributes(h, 0, (byte)(u.WindowOpacity * 2.55), 2); }
    }

    // ================= Renk
    UIElement ColorPage()
    {
        var side = new DockPanel { Width = 218, Margin = new Thickness(28, 18, 0, 0) };
        AutomationProperties.SetName(_find, "Görünüm ara"); _find.Margin = new Thickness(0, 0, 0, 10); _find.Tag = "Görünüm ara";
        _find.TextChanged += (_, _) => FillLooks();
        var tools = new StackPanel { Margin = new Thickness(0, 10, 0, 16) };
        tools.Children.Add(UiKit.Button("Bu ayarları kaydet", SaveLook));
        tools.Children.Add(UiKit.Side(UiKit.Button("İçe aktar", ImportLook, true), UiKit.Button("Dışa aktar", ExportLook, true)));
        var title = new TextBlock { Text = "Görünümler", FontFamily = Theme.Display, FontSize = 16, Margin = new Thickness(0, 5, 0, 10) };
        DockPanel.SetDock(title, Dock.Top); DockPanel.SetDock(_find, Dock.Top); DockPanel.SetDock(tools, Dock.Bottom);
        side.Children.Add(title); side.Children.Add(_find); side.Children.Add(tools);
        side.Children.Add(new ScrollViewer { Content = _looks, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false });
        _ui.OnPull(FillLooks);

        var formulas = _ui.Picks(ColorMath.Formulas.Select(f => f.Name), () => Core.Live.Formula, i => { Core.Live.Formula = i; Core.Touch(); }, i => ColorMath.Formulas[i].Note);
        var vision = _ui.Picks(ColorMath.Visions, () => Core.Live.Vision, i => { Core.Live.Vision = i; Core.Touch(); });
        var vib = UiKit.Note(Core.Engine.Driver ? "Canlılıkta 50, NVIDIA'nın normalidir. 100'e kadar sürücü, üstünü Tayf yapar." : "Canlılıkta 50 normaldir. Bu bilgisayarda yazılımla uygulanır.");
        vib.Margin = new Thickness(154, 2, 64, 0);

        var code = new TextBox { MinWidth = 230 }; AutomationProperties.SetName(code, "Paylaşım kodu"); code.Tag = "TAYF- ile başlayan kod";
        var page = UiKit.Page(
            UiKit.Section("Doygunluk", "100 ekranın normal hâlidir. Çift tıklama sıfırlar.", _ui.Row(Params.Saturation), _ui.Row(Params.Vibrance), vib, UiKit.Side(UiKit.Button("Tümünü sıfırla", () => { Core.Use(Core.BuiltIn[0]); Tell("Tüm renk ayarları normale döndü."); }))),
            UiKit.Section("Işık", null, _ui.Row(Params.Brightness), _ui.Row(Params.Contrast), _ui.Row(Params.Gamma), _ui.Row(Params.Temperature)),
            UiKit.Section("Tonlar", "Renkler sola soğuk, sağa sıcak kayar.", _ui.Row(Params.Highlights), _ui.Row(Params.Shadows), _ui.Row(Params.Whites), _ui.Row(Params.Blacks), _ui.Row(Params.HighlightTint), _ui.Row(Params.ShadowTint)),
            UiKit.Section("Renk karakteri", "Doygunluğun hangi rengi ne kadar iteceği.", formulas),
            UiKit.Section("Renk bükme", "Tüm tonları döndür ya da tek bir rengi koyulaştır.", _ui.Row(Params.HueTurn), _ui.Row(Params.HueAmount), _ui.Row(Params.DarkHue), _ui.Row(Params.DarkAmount), _ui.Row(Params.Complement)),
            UiKit.Section("Renk ayırt etme", "Karışan renkleri birbirinden uzaklaştırır. Tıbbi bir araç değildir.", vision),
            UiKit.Section("Göz dinlendirme", "Hangi görünüm açık olursa olsun üstüne eklenir.",
                _ui.Row("Sıcak ışık", 0, 100, 0, 1, "%", () => Core.Data.EyeWarmth, v => { Core.Data.EyeWarmth = v; Core.Touch(); }),
                _ui.Row("Karartma", 0, 80, 0, 1, "%", () => Core.Data.EyeDim, v => { Core.Data.EyeDim = v; Core.Touch(); })),
            UiKit.Section("Paylaş", "Kodda yalnızca ayarlar bulunur.",
                UiKit.Side(UiKit.Button("Renk kodunu kopyala", () => Copy(ShareCode.Make(Core.Live))), UiKit.Button("Tüm kurulumu kopyala", () => Copy(ShareCode.Make(Core.Live, Core.Data.Cross, Screens.Current(_screen.Device))))),
                UiKit.Side(code, UiKit.Button("Kodu uygula", () => { if (UseCode(code.Text)) code.Clear(); }))));
        var g = new DockPanel(); g.Children.Add(side); g.Children.Add(page); return g;
    }

    void FillLooks()
    {
        _looks.Children.Clear();
        var q = _find.Text.Trim();
        foreach (var l in Core.AllLooks.Where(l => l.Name.Contains(q, StringComparison.CurrentCultureIgnoreCase)))
        {
            bool own = Core.Data.Looks.Contains(l), sel = Core.Live.Name == l.Name;
            var row = new DockPanel();
            var num = new TextBlock { Text = "%" + l.Saturation.ToString("0"), Foreground = Theme.Mute, FontFamily = Theme.Display, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(num, Dock.Right); row.Children.Add(num);
            row.Children.Add(new TextBlock { Text = l.Name + (sel && !Core.Live.SameValues(l) ? " (değişti)" : ""), TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center });
            var b = new Button { Content = row, HorizontalContentAlignment = HorizontalAlignment.Stretch, Template = LookTemplate, Tag = sel ? "1" : null, Height = 34, ToolTip = l.Hotkey.Length > 0 ? l.Hotkey : null };
            AutomationProperties.SetName(b, l.Name);
            b.Click += (_, _) => Core.Use(l);
            var menu = new ContextMenu();
            void Item(string t, Action a) { var m = new MenuItem { Header = t }; m.Click += (_, _) => a(); menu.Items.Add(m); }
            Item("Kısayol ata", () => { Go(6); Tell($"{l.Name} için kısayolu Kısayollar bölümünden ata."); });
            if (own)
            {
                Item("Şu anki ayarlarla güncelle", () => { var n = l.Name; l.TakeValues(Core.Live); l.Name = n; Core.Live.Name = n; Core.Save(); Core.Raise(); });
                Item("Yeniden adlandır", () => { if (Ask.Text(this, "Yeni ad", l.Name) is { } n) { if (sel) Core.Live.Name = n; l.Name = n; Core.Save(); Core.Raise(); } });
                Item("Sil", () => { if (Ask.Yes(this, $"“{l.Name}” silinsin mi?", "Bu işlem geri alınamaz.", "Sil")) { Core.Data.Looks.Remove(l); Core.Keys?.Reload(); Core.Save(); _pages.Remove(6); Core.Raise(); } });
            }
            b.ContextMenu = menu;
            _looks.Children.Add(b);
        }
        if (_looks.Children.Count == 0) _looks.Children.Add(UiKit.Note("Bu adla görünüm yok."));
    }

    static readonly ControlTemplate LookTemplate = (ControlTemplate)System.Windows.Markup.XamlReader.Parse("""
        <ControlTemplate TargetType="Button" xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
          <Border x:Name="b" Background="Transparent" BorderThickness="2,0,0,0" BorderBrush="Transparent" Padding="10,0,8,0"><ContentPresenter/></Border>
          <ControlTemplate.Triggers>
            <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="b" Property="Background" Value="#14ECEAE4"/></Trigger>
            <Trigger Property="Tag" Value="1"><Setter TargetName="b" Property="BorderBrush" Value="#F0643C"/><Setter TargetName="b" Property="Background" Value="#1FF0643C"/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
        """);

    void SaveLook()
    {
        if (Ask.Text(this, "Görünümün adı", "Görünümüm") is not { } n) return;
        if (Core.AllLooks.Any(l => l.Name.Equals(n, StringComparison.CurrentCultureIgnoreCase))) { Tell("Bu adla bir görünüm zaten var."); return; }
        Core.Data.Looks.Add(Core.Live.Copy(n)); Core.Live.Name = n; Core.Save(); _pages.Remove(6); Core.Raise(); Tell($"{n} kaydedildi.");
    }

    void ExportLook()
    {
        var d = new SaveFileDialog { Filter = "Tayf görünümü|*.tayf", FileName = string.Concat(Core.Live.Name.Split(Path.GetInvalidFileNameChars())) };
        if (d.ShowDialog(this) != true) return;
        try { File.WriteAllText(d.FileName, ShareCode.Make(Core.Live)); Tell("Görünüm dosyaya kaydedildi."); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Tell("Dosya yazılamadı."); }
    }

    void ImportLook()
    {
        var d = new OpenFileDialog { Filter = "Tayf görünümü|*.tayf" };
        if (d.ShowDialog(this) != true) return;
        try
        {
            if (new FileInfo(d.FileName).Length > 8000 || ShareCode.Read(File.ReadAllText(d.FileName))?.Look is not { } l) { Tell("Bu dosyada geçerli bir görünüm yok."); return; }
            AddLook(l);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Tell("Dosya okunamadı."); }
    }

    void AddLook(Look l)
    {
        var n = l.Name; for (int i = 2; Core.AllLooks.Any(x => x.Name.Equals(l.Name, StringComparison.CurrentCultureIgnoreCase)); i++) l.Name = $"{n} {i}";
        Core.Data.Looks.Add(l); _pages.Remove(6); Core.Use(l); Tell($"{l.Name} eklendi ve uygulandı.");
    }

    void Copy(string s) { try { Clipboard.SetText(s); Tell("Panoya kopyalandı."); } catch (System.Runtime.InteropServices.ExternalException) { Tell("Pano meşgul, yeniden dene."); } }

    bool UseCode(string s)
    {
        if (ShareCode.Read(s) is not { } r) { Tell("Kod okunamadı. Tamamını kopyaladığından emin ol."); return false; }
        if (r.Look != null) AddLook(r.Look);
        if (r.Cross != null) { Core.Data.Cross = r.Cross; Core.Cross?.Update(); Core.Save(); Core.Raise(); if (r.Look == null) Tell("Nişangâh uygulandı."); }
        if (r.Mode != null && r.Mode != Screens.Current(_screen.Device)) TryMode(r.Mode);
        return true;
    }

    // ================= Çözünürlük
    ScreenMode? _mode; WrapPanel _sizes = null!, _rates = null!;

    UIElement ScreenPicker()
    {
        var c = new ComboBox { MinWidth = 280, HorizontalAlignment = HorizontalAlignment.Left };
        AutomationProperties.SetName(c, "Ekran");
        bool fill = false;
        c.SelectionChanged += (_, _) => { if (fill || c.SelectedItem is not ComboBoxItem { Tag: ScreenInfo s }) return; _screen = s; _mode = null; Pull(); };
        _ui.OnPull(() =>
        {
            fill = true; c.Items.Clear(); var all = Screens.All(); _screen = all.FirstOrDefault(s => s.Device == _screen.Device) ?? all[0];
            foreach (var s in all) c.Items.Add(new ComboBoxItem { Content = s.Name + (s.Primary ? " (ana ekran)" : ""), Tag = s, IsSelected = s.Device == _screen.Device });
            fill = false;
        });
        return c;
    }

    UIElement ModePage()
    {
        _sizes = new WrapPanel(); _rates = new WrapPanel();
        var now = new TextBlock { FontFamily = Theme.Display, FontSize = 26, Margin = new Thickness(0, 0, 0, 10) };
        TextBox Num(string n, double w) { var t = new TextBox { Width = w }; AutomationProperties.SetName(t, n); t.Tag = n; return t; }
        TextBox w = Num("Genişlik", 86), h = Num("Yükseklik", 86), hz = Num("Hz", 60);
        var apply = UiKit.Button("Uygula", () => { if (_mode != null) TryMode(_mode); }); apply.HorizontalAlignment = HorizontalAlignment.Left;
        _ui.OnPull(() =>
        {
            var cur = Screens.Current(_screen.Device); now.Text = cur?.ToString() ?? "Okunamadı"; _mode ??= cur;
            var modes = Screens.Modes(_screen.Device); _sizes.Children.Clear(); _rates.Children.Clear();
            RadioButton Chip(string t, bool on, Action a) { var r = new RadioButton { Content = t, IsChecked = on, GroupName = Guid.NewGuid().ToString(), Style = (Style)Application.Current.Resources["Pick"] }; r.Click += (_, _) => { a(); Pull(); }; return r; }
            foreach (var m in modes.GroupBy(m => (m.W, m.H)).Select(g => g.First()))
                _sizes.Children.Add(Chip($"{m.W} × {m.H}" + (m.W * 3 == m.H * 4 ? "  4:3" : ""), _mode?.W == m.W && _mode.H == m.H,
                    () => _mode = modes.FirstOrDefault(x => x.W == m.W && x.H == m.H && x.Hz == _mode?.Hz) ?? m));
            foreach (var m in modes.Where(m => m.W == _mode?.W && m.H == _mode.H)) _rates.Children.Add(Chip($"{m.Hz} Hz", _mode == m, () => _mode = m));
            apply.IsEnabled = _mode != null && _mode != cur; apply.Content = _mode != null && _mode != cur ? $"{_mode} uygula" : "Şu an kullanılıyor";
        });
        FrameworkElement Quick(string n, string note, int qw, int qh)
        {
            var t = new StackPanel { Children = { UiKit.Text($"{n}  {qw} × {qh}"), UiKit.Note(note) } };
            var d = new DockPanel { Margin = new Thickness(0, 6, 0, 8) };
            var b = UiKit.Button("Seç", () => { var m = Screens.Modes(_screen.Device).FirstOrDefault(m => m.W == qw && m.H == qh); if (m == null) Tell($"Bu ekran {qw} × {qh} desteklemiyor."); else { _mode = m; Pull(); } });
            DockPanel.SetDock(b, Dock.Right); d.Children.Add(b); d.Children.Add(t); return d;
        }
        return UiKit.Page(
            UiKit.Section("Ekran", null, ScreenPicker()),
            UiKit.Section("Şu an", "15 saniye içinde onaylamazsan eski ayara döner.", now, apply),
            UiKit.Section("Çözünürlük", "Ekranın bildirdiği değerler.", _sizes),
            UiKit.Section("Yenileme hızı", null, _rates),
            UiKit.Section("4:3 seçenekleri", "Yanlardan görüş alanı kaybolur.", Quick("Gergin", "Görüntü yatay genişler, netlik orta düzeyde kalır.", 1440, 1080), Quick("Hafif", "Ekran kartına daha az yük biner, görüntü yumuşar.", 1280, 960)),
            UiKit.Section("Özel değer", null, UiKit.Side(w, h, hz, UiKit.Button("Dene", () =>
            {
                if (int.TryParse(w.Text, out var a) && int.TryParse(h.Text, out var b) && int.TryParse(hz.Text, out var c)) TryMode(new ScreenMode(a, b, c)); else Tell("Genişlik, yükseklik ve Hz için sayı yaz.");
            }))),
            UiKit.Section("Ölçekleme", "Küçük çözünürlüğün ekranı nasıl dolduracağı.", _ui.Picks(Screens.Scalings.Select(s => s.Name), () => Array.FindIndex(Screens.Scalings, s => s.Value == Screens.Scaling(_screen.Device)),
                i => Tell(Screens.SetScaling(_screen.Device, Screens.Scalings[i].Value) ? "Ölçekleme değişti." : "Ekran kartı bu ölçeklemeyi kabul etmedi."))));
    }

    void TryMode(ScreenMode m)
    {
        var old = Screens.Current(_screen.Device); if (old == null || old == m) return;
        if (Screens.Set(_screen.Device, m, Screens.Change.Temporary) is { } err) { Tell(err); return; }
        bool keep = Ask.Countdown(this, "Bu görüntü kalsın mı?", m.ToString(), 15);
        if (keep) Screens.Set(_screen.Device, m, Screens.Change.Keep); else Screens.Set(_screen.Device, old, Screens.Change.Temporary);
        _mode = null; Tell(keep ? $"{m} kaydedildi." : "Eski çözünürlüğe dönüldü."); Pull();
    }

    // ================= Monitör
    UIElement MonitorPage()
    {
        var hw = new StackPanel(); string shown = "";
        async void Load()
        {
            var s = _screen; if (shown == s.Device) return; shown = s.Device;
            hw.Children.Clear(); hw.Children.Add(UiKit.Note("Monitör okunuyor."));
            var b = await Core.Panel.Read(s, MonitorPanel.Brightness); var c = await Core.Panel.Read(s, MonitorPanel.Contrast);
            if (shown != s.Device) return;
            hw.Children.Clear();
            if (b == null && c == null) { hw.Children.Add(UiKit.Note("Bu monitör bilgisayardan ayarlanmaya izin vermiyor. Monitör menüsünde DDC/CI seçeneği varsa açıp yeniden dene.")); hw.Children.Add(UiKit.Side(UiKit.Button("Yeniden dene", () => { shown = ""; Load(); }))); return; }
            var kit = new UiKit(); uint bv = b?.Value ?? 0, cv = c?.Value ?? 0;
            if (b != null) hw.Children.Add(kit.Row("Parlaklık", 0, b.Max, Core.Panel.First(s, MonitorPanel.Brightness) ?? b.Value, 1, "", () => bv, v => { bv = (uint)v; Core.Panel.Write(s, MonitorPanel.Brightness, bv); }));
            if (c != null) hw.Children.Add(kit.Row("Kontrast", 0, c.Max, Core.Panel.First(s, MonitorPanel.Contrast) ?? c.Value, 1, "", () => cv, v => { cv = (uint)v; Core.Panel.Write(s, MonitorPanel.Contrast, cv); }));
            hw.Children.Add(UiKit.Side(UiKit.Button("İlk hâline döndür", () =>
            {
                if (Core.Panel.First(s, MonitorPanel.Brightness) is { } x && b != null) { bv = x; Core.Panel.Write(s, MonitorPanel.Brightness, x); }
                if (Core.Panel.First(s, MonitorPanel.Contrast) is { } y && c != null) { cv = y; Core.Panel.Write(s, MonitorPanel.Contrast, y); }
                kit.PullAll();
            })));
            kit.PullAll();
        }
        _ui.OnPull(() => { if (!Core.Dry && _page.Content == _pages.GetValueOrDefault(2)) Load(); });
        MonitorTune T() { if (!Core.Data.Monitors.TryGetValue(_screen.Device, out var t)) Core.Data.Monitors[_screen.Device] = t = new MonitorTune(); return t; }
        return UiKit.Page(
            UiKit.Section("Ekran", null, ScreenPicker()),
            UiKit.Section("Monitörün kendi ayarı", "Monitör menüsündeki değerler. Tayf kapansa da kalır.", hw),
            UiKit.Section("Bu ekranın rengi", "Yalnızca seçili ekrana uygulanır, tüm görünümlerin üstüne eklenir.",
                _ui.Row("Gama", .5, 2, 1, .01, "", () => T().Gamma, v => { T().Gamma = v; Core.Touch(); }),
                _ui.Row("Sıcaklık", 0, 100, 0, 1, "%", () => T().Warmth, v => { T().Warmth = v; Core.Touch(); }),
                _ui.Row("Mavi ışığı azalt", 0, 100, 0, 1, "%", () => T().BlueCut, v => { T().BlueCut = v; Core.Touch(); }),
                UiKit.Side(UiKit.Button("Sıfırla", () => { Core.Data.Monitors[_screen.Device] = new MonitorTune(); Core.Touch(); Pull(); }))));
    }

    // ================= Nişangâh
    UIElement CrossPage()
    {
        Crosshair C() => Core.Data.Cross;
        var real = new CrossView { Width = 150, Height = 150 }; var big = new CrossView { Height = 150, Zoom = 4 };
        void Draw() { real.Model = big.Model = C(); real.InvalidateVisual(); big.InvalidateVisual(); Core.Cross?.Update(); }
        void Edit(Action a) { a(); Draw(); Core.Save(); }
        FrameworkElement R(string n, double min, double max, double neutral, string unit, Func<double> g, Action<double> s) => _ui.Row(n, min, max, neutral, 1, unit, g, v => Edit(() => s(v)));
        FrameworkElement Colors(string label, Func<string> get, Action<string> set)
        {
            var row = new WrapPanel { Margin = new Thickness(0, 6, 0, 6) };
            row.Children.Add(new TextBlock { Text = label, Width = 150, VerticalAlignment = VerticalAlignment.Center });
            foreach (var (hex, n) in new[] { ("#F0643C", "Mercan"), ("#FFFFFF", "Beyaz"), ("#000000", "Siyah"), ("#6BE04B", "Yeşil"), ("#3FD6E0", "Turkuaz"), ("#F7D038", "Sarı"), ("#FF5FC4", "Pembe") })
            {
                var r = _ui.Pick("", () => get().Equals(hex, StringComparison.OrdinalIgnoreCase), () => Edit(() => set(hex)), n);
                r.Content = new Border { Width = 18, Height = 14, Background = Theme.Hex(hex) }; AutomationProperties.SetName(r, $"{label}: {n}"); row.Children.Add(r);
            }
            var box = new TextBox { Width = 84, Margin = new Thickness(0, 0, 0, 6) }; AutomationProperties.SetName(box, label + " kodu");
            void Commit() { var t = box.Text.Trim(); if (!t.StartsWith('#')) t = "#" + t; if (ShareCode.IsHex(t)) { if (!t.Equals(get(), StringComparison.OrdinalIgnoreCase)) { Edit(() => set(t.ToUpperInvariant())); Pull(); } } else box.Text = get(); }
            box.LostFocus += (_, _) => Commit(); box.KeyDown += (_, e) => { if (e.Key == Key.Enter) Commit(); };
            _ui.OnPull(() => box.Text = get()); row.Children.Add(box); return row;
        }
        var saved = new WrapPanel();
        _ui.OnPull(() =>
        {
            Draw(); saved.Children.Clear();
            foreach (var c in Core.Data.Crosses)
            {
                var b = UiKit.Button(c.Name, () => { Core.Data.Cross = c.Copy(); Core.Save(); Pull(); }); b.Margin = new Thickness(0, 0, 6, 6); b.ToolTip = "Sağ tık: sil";
                var m = new MenuItem { Header = "Sil" }; m.Click += (_, _) => { Core.Data.Crosses.Remove(c); Core.Save(); Pull(); };
                b.ContextMenu = new ContextMenu { Items = { m } }; saved.Children.Add(b);
            }
            if (saved.Children.Count == 0) saved.Children.Add(UiKit.Note("Henüz kayıtlı nişangâh yok."));
        });
        var stage = new Grid { Height = 150, Background = Theme.Hex("#5D6660"), Margin = new Thickness(0, 10, 0, 6), ClipToBounds = true };
        stage.ColumnDefinitions.Add(new() { Width = new GridLength(150) }); stage.ColumnDefinitions.Add(new());
        var zoom = new Border { Background = Theme.Hex("#474F4B"), Child = big, ClipToBounds = true }; Grid.SetColumn(zoom, 1); stage.Children.Add(real); stage.Children.Add(zoom);
        var code = new TextBox { MinWidth = 230 }; AutomationProperties.SetName(code, "Nişangâh kodu"); code.Tag = "TAYF- ile başlayan kod";
        return UiKit.Page(
            UiKit.Section("Nişangâh", "Ekranın üstüne çizilir. Bazı oyunlar yasaklar, önce oyunun kuralına bak.", _ui.Switch("Ekranda göster", () => Core.Data.CrossOn, v => { Core.Data.CrossOn = v; Core.Cross?.Update(); Core.Save(); }), stage, UiKit.Note("Solda gerçek boyut, sağda dört kat büyütülmüş hâli.")),
            UiKit.Section("Şekil", null, _ui.Picks(CrossView.Shapes, () => C().Shape, i => { if (i == 5 && C().Image.Length == 0) PickCross(); else Edit(() => C().Shape = i); }), _ui.Switch("Ortada nokta", () => C().Dot, v => Edit(() => C().Dot = v))),
            UiKit.Section("Ölçü", null, R("Boyut", 1, 60, 7, " px", () => C().Size, v => C().Size = v), R("Kalınlık", 1, 12, 2, " px", () => C().Thickness, v => C().Thickness = v), R("Boşluk", 0, 40, 4, " px", () => C().Gap, v => C().Gap = v),
                R("Dış çizgi", 0, 5, 1, " px", () => C().Outline, v => C().Outline = v), R("Opaklık", 10, 100, 100, "%", () => C().Opacity, v => C().Opacity = v), R("Yatay kaydırma", -300, 300, 0, " px", () => C().OffsetX, v => C().OffsetX = v), R("Dikey kaydırma", -300, 300, 0, " px", () => C().OffsetY, v => C().OffsetY = v)),
            UiKit.Section("Renk", null, Colors("Çizgi", () => C().Color, v => C().Color = v), Colors("Dış çizgi", () => C().OutlineColor, v => C().OutlineColor = v)),
            UiKit.Section("Kendi resmin", "Saydam arka planlı PNG en iyi sonucu verir.", UiKit.Side(UiKit.Button("Resim seç", PickCross)), R("Resim boyutu", 10, 300, 100, "%", () => C().ImageScale, v => C().ImageScale = v)),
            UiKit.Section("Kayıtlılar", null, saved, UiKit.Side(UiKit.Button("Bunu kaydet", () => { if (Ask.Text(this, "Nişangâhın adı", "Nişangâh " + (Core.Data.Crosses.Count + 1)) is { } n) { var c = C().Copy(); c.Name = n; Core.Data.Crosses.Add(c); Core.Save(); Pull(); } }), UiKit.Button("Kodunu kopyala", () => Copy(ShareCode.Make(null, C())))),
                UiKit.Side(code, UiKit.Button("Kodu uygula", () => { if (UseCode(code.Text)) code.Clear(); }))));
    }

    void PickCross()
    {
        var d = new OpenFileDialog { Filter = "Resim|*.png;*.jpg;*.jpeg;*.bmp;*.gif" };
        if (d.ShowDialog(this) == true) { Core.Data.Cross.Image = d.FileName; Core.Data.Cross.Shape = 5; Core.Save(); }
        Pull();
    }
}
