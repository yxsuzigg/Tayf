using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Tayf;

/// Nişangâhı ekran pikseline oturtarak çizer. Önizleme ve ekran aynı kodu kullanır.
public sealed class CrossView : FrameworkElement
{
    public static readonly string[] Shapes = { "Nokta", "Artı", "X", "Daire", "T", "Resim" };
    public Crosshair? Model;
    public double Zoom = 1;
    BitmapImage? _img; string _imgPath = "";

    public static int Extent(Crosshair c) => (int)Math.Ceiling(c.Shape == 5 ? 512 * Math.Max(1, c.ImageScale / 100) : (c.Size + c.Gap + c.Thickness + c.Outline) * 2 + 8) / 2 * 2;

    protected override void OnRender(DrawingContext dc)
    {
        if (Model is not { } c) return;
        double px = Zoom / VisualTreeHelper.GetDpi(this).DpiScaleX;
        dc.PushTransform(new TranslateTransform(ActualWidth / 2, ActualHeight / 2));
        dc.PushTransform(new ScaleTransform(px, px));
        dc.PushOpacity(c.Opacity / 100);
        if (c.Shape == 5) DrawImage(dc, c); else { if (c.Outline > 0) Shape(dc, c, Theme.Hex(c.OutlineColor), c.Outline); Shape(dc, c, Theme.Hex(c.Color), 0); }
        dc.Pop(); dc.Pop(); dc.Pop();
    }

    static void Shape(DrawingContext dc, Crosshair c, Brush b, double grow)
    {
        double t = c.Thickness, off = t % 2 == 0 ? 0 : .5; // tek kalınlıkta yarım piksel kaydır: kenarlar net kalsın
        void Bar(double x, double y, double w, double h) => dc.DrawRectangle(b, null, new Rect(x - grow + off, y - grow + off, w + grow * 2, h + grow * 2));
        void Arms(bool top)
        {
            Bar(-c.Gap - c.Size - (t % 2), -t / 2, c.Size, t); Bar(c.Gap, -t / 2, c.Size, t);
            Bar(-t / 2, c.Gap, t, c.Size); if (top) Bar(-t / 2, -c.Gap - c.Size - (t % 2), t, c.Size);
        }
        switch (c.Shape)
        {
            case 0: dc.DrawEllipse(b, null, new Point(0, 0), c.Size / 2 + grow, c.Size / 2 + grow); return;
            case 1: Arms(true); break;
            case 4: Arms(false); break;
            case 2: dc.PushTransform(new RotateTransform(45)); Arms(true); dc.Pop(); break;
            case 3: dc.DrawEllipse(null, new Pen(b, t + grow * 2), new Point(0, 0), c.Size + c.Gap, c.Size + c.Gap); break;
        }
        if (c.Dot) Bar(-t / 2, -t / 2, t, t);
    }

    void DrawImage(DrawingContext dc, Crosshair c)
    {
        if (_imgPath != c.Image)
        {
            _imgPath = c.Image; _img = null;
            try
            {
                if (File.Exists(c.Image))
                {
                    var b = new BitmapImage(); b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.UriSource = new Uri(c.Image); b.EndInit(); b.Freeze(); _img = b;
                }
            }
            catch (Exception e) when (e is NotSupportedException or IOException or FileFormatException or UnauthorizedAccessException) { Core.Say("Bu resim açılamadı."); }
        }
        if (_img == null) return;
        double k = Math.Min(1, 512.0 / Math.Max(_img.PixelWidth, _img.PixelHeight)) * c.ImageScale / 100;
        double w = Math.Round(_img.PixelWidth * k), h = Math.Round(_img.PixelHeight * k);
        dc.DrawImage(_img, new Rect(-Math.Floor(w / 2), -Math.Floor(h / 2), w, h));
    }
}

/// Fareyi geçiren, odak almayan saydam pencere. Oyunun kendisine dokunmaz.
public sealed class CrosshairWindow : Window
{
    readonly CrossView _view = new();
    readonly DispatcherTimer _top = new() { Interval = TimeSpan.FromSeconds(3) };

    public CrosshairWindow()
    {
        WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; Topmost = true; Title = "Tayf nişangâh";
        ShowInTaskbar = false; ShowActivated = false; IsHitTestVisible = false; Focusable = false; ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.Manual; Content = _view; Width = Height = 64;
        SourceInitialized += (_, _) =>
        {
            var h = new WindowInteropHelper(this).Handle;
            Native.SetWindowLong(h, -20, Native.GetWindowLong(h, -20) | 0x20 | 0x80 | 0x08000000);
        };
        _top.Tick += (_, _) => Place();
    }

    public void Update()
    {
        if (Core.Dry) return;
        if (!Core.CrossVisible) { _top.Stop(); Hide(); return; }
        _view.Model = Core.Data.Cross;
        if (!IsVisible) Show();
        Place(); _view.InvalidateVisual(); _top.Start();
    }

    void Place()
    {
        var s = Screens.All().FirstOrDefault(); var c = Core.Data.Cross; if (s == null) return;
        int n = CrossView.Extent(c);
        Native.SetWindowPos(new WindowInteropHelper(this).Handle, new IntPtr(-1), s.X + s.W / 2 - n / 2 + (int)c.OffsetX, s.Y + s.H / 2 - n / 2 + (int)c.OffsetY, n, n, 0x10);
    }
}

/// Kısayol sonrası ekranın altında beliren kısa yazı.
public sealed class Toast : Window
{
    static Toast? _one;
    readonly TextBlock _text = new() { FontSize = 14, Foreground = Theme.Ink };
    readonly DispatcherTimer _t = new() { Interval = TimeSpan.FromSeconds(1.4) };

    Toast()
    {
        WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; Topmost = true; ShowInTaskbar = false; ShowActivated = false;
        SizeToContent = SizeToContent.WidthAndHeight; IsHitTestVisible = false; ResizeMode = ResizeMode.NoResize; FontFamily = Theme.Body; Title = "Tayf bildirim";
        Content = new Border { Background = Theme.Hex("#191A1C"), BorderBrush = Theme.Line, BorderThickness = new Thickness(1), Padding = new Thickness(16, 9, 16, 10), Child = _text };
        SourceInitialized += (_, _) => { var h = new WindowInteropHelper(this).Handle; Native.SetWindowLong(h, -20, Native.GetWindowLong(h, -20) | 0x20 | 0x80 | 0x08000000); };
        SizeChanged += (_, _) => { Left = (SystemParameters.PrimaryScreenWidth - ActualWidth) / 2; Top = SystemParameters.PrimaryScreenHeight * .84; };
        _t.Tick += (_, _) => { _t.Stop(); Hide(); };
    }

    public static void Show(string text)
    {
        if (Core.Dry) return;
        _one ??= new Toast(); _one._text.Text = text; ((Window)_one).Show(); _one._t.Stop(); _one._t.Start();
    }
}

/// Oyunun üstünde açılan küçük pencere.
public sealed class QuickWindow : Window
{
    static QuickWindow? _one;

    public static void Toggle()
    {
        if (_one != null) { _one.Close(); return; }
        _one = new QuickWindow(); _one.Show(); _one.Activate();
    }

    public QuickWindow()
    {
        Title = "Tayf hızlı renk"; Width = 380; SizeToContent = SizeToContent.Height; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize;
        Topmost = true; ShowInTaskbar = false; Background = Theme.Back; FontFamily = Theme.Body; Foreground = Theme.Ink; FontSize = 13;
        WindowStartupLocation = WindowStartupLocation.Manual;
        var ui = new UiKit();
        var name = new TextBlock { FontFamily = Theme.Display, FontSize = 17, VerticalAlignment = VerticalAlignment.Center };
        var on = ui.Switch("Renkler açık", () => Core.Data.Enabled, Core.SetEnabled);
        ui.OnPull(() => name.Text = Core.Live.Name);
        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 12), LastChildFill = false };
        head.Children.Add(name); DockPanel.SetDock(on, Dock.Right); head.Children.Add(on);
        var looks = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
        foreach (var l in Core.AllLooks.Take(12)) looks.Children.Add(ui.Pick(l.Name, () => Core.Live.Name == l.Name, () => Core.Use(l)));
        var body = new StackPanel { Margin = new Thickness(18, 16, 18, 16), Children = { head, ui.Row(Params.Saturation, 92), ui.Row(Params.Vibrance, 92), ui.Row(Params.Brightness, 92), ui.Row(Params.Contrast, 92), looks } };
        Content = new Border { BorderBrush = Theme.Line, BorderThickness = new Thickness(1), Child = body };
        ui.PullAll();
        Core.Changed += ui.PullAll;
        bool closing = false;
        Closing += (_, _) => closing = true;
        Closed += (_, _) => { Core.Changed -= ui.PullAll; _one = null; };
        Deactivated += (_, _) => { if (!closing) Close(); };
        KeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
        Loaded += (_, _) => { Left = SystemParameters.WorkArea.Right - ActualWidth - 24; Top = SystemParameters.WorkArea.Bottom - ActualHeight - 24; };
    }
}
