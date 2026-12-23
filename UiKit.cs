using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace Tayf;

public static class Theme
{
    public static readonly FontFamily Body = new("Segoe UI"), Display = new("Bahnschrift");
    public static readonly SolidColorBrush Back = Hex("#191A1C"), Well = Hex("#222427"), Line = Hex("#2E3034"), Edge = Hex("#45484D"),
        Ink = Hex("#ECEAE4"), Mute = Hex("#A3A29D"), Accent = Hex("#F0643C"), AccentWash = Hex("#1FF0643C");

    public static SolidColorBrush Hex(string s)
    {
        SolidColorBrush b;
        try { b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(s)); } catch (FormatException) { b = new SolidColorBrush(Colors.White); }
        b.Freeze(); return b;
    }
}

/// Karışım masası sürgüsü: nötr noktadan değere doğru dolar.
public sealed class Fader : RangeBase
{
    public double Neutral, Step = 1;
    public Brush? Track;
    public Fader() { Focusable = true; Height = 24; Cursor = Cursors.Hand; FocusVisualStyle = null; }

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);
    sealed class Peer(Fader f) : RangeBaseAutomationPeer(f)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Slider;
    }

    double X(double v) => 4 + (ActualWidth - 8) * (v - Minimum) / (Maximum - Minimum);

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, y = Math.Round(ActualHeight / 2); if (w < 20) return;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, ActualHeight));
        double x = Math.Round(X(Value)), n = Math.Round(X(Neutral));
        if (Track != null) dc.DrawRectangle(Track, null, new Rect(4, y - 3, w - 8, 6));
        else
        {
            dc.DrawRectangle(Theme.Edge, null, new Rect(4, y - 1, w - 8, 2));
            dc.DrawRectangle(Theme.Mute, null, new Rect(n - .5, y - 6, 1, 12));
            if (x != n) dc.DrawRectangle(Theme.Accent, null, new Rect(Math.Min(x, n), y - 1, Math.Abs(x - n), 2));
        }
        if (IsKeyboardFocused) dc.DrawRoundedRectangle(null, new Pen(Theme.Ink, 1), new Rect(x - 6.5, y - 11.5, 13, 23), 3, 3);
        dc.DrawRoundedRectangle(Theme.Ink, null, new Rect(x - 3.5, y - 8, 7, 16), 1.5, 1.5);
    }

    protected override void OnValueChanged(double o, double n) { base.OnValueChanged(o, n); InvalidateVisual(); }
    protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e) { base.OnGotKeyboardFocus(e); InvalidateVisual(); }
    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e) { base.OnLostKeyboardFocus(e); InvalidateVisual(); }

    void Put(double v) => Value = Math.Clamp(Math.Round(v / Step) * Step, Minimum, Maximum);
    void At(double x)
    {
        if (Track == null && Math.Abs(x - X(Neutral)) < 4) { Value = Neutral; return; }
        Put(Minimum + (x - 4) / (ActualWidth - 8) * (Maximum - Minimum));
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        Focus();
        if (e.ClickCount == 2) { Value = Neutral; e.Handled = true; return; }
        CaptureMouse(); At(e.GetPosition(this).X); e.Handled = true;
    }
    protected override void OnMouseMove(MouseEventArgs e) { if (IsMouseCaptured) At(e.GetPosition(this).X); }
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) => ReleaseMouseCapture();

    protected override void OnKeyDown(KeyEventArgs e)
    {
        double? v = e.Key switch
        {
            Key.Left or Key.Down => Value - Step, Key.Right or Key.Up => Value + Step,
            Key.PageDown => Value - Step * 10, Key.PageUp => Value + Step * 10,
            Key.Home => Minimum, Key.End => Maximum, Key.Delete or Key.Back => Neutral, _ => null,
        };
        if (v is { } x) { Put(x); e.Handled = true; }
    }
}

/// Uygulamanın kendi renk test şeridi. Ekran katmanı bunu da boyadığı için etkisi doğrudan görünür.
public sealed class TestStrip : FrameworkElement
{
    static readonly Color[] Skin = { Rgb(0xF2D3BC), Rgb(0xDDAE8B), Rgb(0xB97F5B), Rgb(0x8A5638), Rgb(0x4E2F20) };
    static readonly Color[] Land = { Rgb(0x8FB7D6), Rgb(0x4F7FA8), Rgb(0x6E8B4A), Rgb(0x3E5A34), Rgb(0xB39B6B) };
    static Color Rgb(int v) => Color.FromRgb((byte)(v >> 16), (byte)(v >> 8), (byte)v);

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight, x = 0;
        void Cells(int n, double share, Func<int, Color> f)
        {
            double end = x + w * share;
            for (int i = 0; i < n; i++)
            {
                double a = Math.Round(x + (end - x) * i / n), b = Math.Round(x + (end - x) * (i + 1) / n);
                dc.DrawRectangle(new SolidColorBrush(f(i)), null, new Rect(a, 0, Math.Max(0, b - a), h));
            }
            x = end;
        }
        Cells(36, .46, i => { var u = ColorMath.PureHue(i * 10); byte P(double v) => (byte)(60 + 135 * v); return Color.FromRgb(P(u[0]), P(u[1]), P(u[2])); });
        Cells(5, .16, i => Skin[i]);
        Cells(5, .16, i => Land[i]);
        Cells(12, .22, i => { var g = (byte)(i * 255 / 11); return Color.FromRgb(g, g, g); });
    }
}

/// Arayüz parçaları. Her parça değerini "pull" ile yeniden okur, böylece kısayol ve oyun geçişleri ekrana yansır.
public sealed class UiKit
{
    readonly List<Action> _pull = new();
    bool _quiet;
    static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

    public void OnPull(Action a) => _pull.Add(a);
    public void PullAll() { _quiet = true; try { foreach (var a in _pull.ToArray()) a(); } finally { _quiet = false; } }

    public static TextBlock Text(string s, Brush? b = null, double size = 13) => new() { Text = s, Foreground = b ?? Theme.Ink, FontSize = size, TextWrapping = TextWrapping.Wrap };
    public static TextBlock Note(string s) => new() { Text = s, Foreground = Theme.Mute, FontSize = 12, TextWrapping = TextWrapping.Wrap, LineHeight = 17 };

    public FrameworkElement Row(Param p, double label = 150) =>
        Row(p.Label, p.Min, p.Max, p.Neutral, p.Step, p.Unit, () => p.Get(Core.Live), v => { p.Set(Core.Live, v); Core.Touch(); }, label,
            p == Params.DarkHue ? HueBrush() : null);

    static Brush HueBrush()
    {
        var g = new LinearGradientBrush { EndPoint = new Point(1, 0) };
        for (int i = 0; i <= 6; i++) { var u = ColorMath.PureHue(i * 60 % 360); g.GradientStops.Add(new GradientStop(Color.FromRgb((byte)(40 + 180 * u[0]), (byte)(40 + 180 * u[1]), (byte)(40 + 180 * u[2])), i / 6.0)); }
        g.Freeze(); return g;
    }

    public FrameworkElement Row(string name, double min, double max, double neutral, double step, string unit, Func<double> get, Action<double> set, double label = 150, Brush? track = null)
    {
        var g = new Grid { Height = 32 };
        g.ColumnDefinitions.Add(new() { Width = new GridLength(label) }); g.ColumnDefinitions.Add(new()); g.ColumnDefinitions.Add(new() { Width = new GridLength(64) });
        var t = Text(name); t.VerticalAlignment = VerticalAlignment.Center; t.TextWrapping = TextWrapping.NoWrap; t.TextTrimming = TextTrimming.CharacterEllipsis;
        var f = new Fader { Minimum = min, Maximum = max, Neutral = neutral, Step = step, Track = track, VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(f, name);
        var box = new TextBox { BorderThickness = new Thickness(0), Background = Brushes.Transparent, TextAlignment = TextAlignment.Right, Padding = new Thickness(0, 3, 0, 3), FontFamily = Theme.Display, FontSize = 14, VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(box, name + " değeri");
        string Show(double v) => unit == "%" ? "%" + v.ToString("0", Tr) : v.ToString(step < 1 ? "0.00" : "0", Tr) + unit;
        void Label() => box.Text = Show(f.Value);
        f.ValueChanged += (_, _) => { Label(); if (!_quiet) set(f.Value); };
        void Commit()
        {
            var s = box.Text.Replace(',', '.').Trim('%', '°', ' ', 'p', 'x');
            if (double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && double.IsFinite(v)) f.Value = Math.Clamp(Math.Round(v / step) * step, min, max);
            Label();
        }
        box.LostFocus += (_, _) => Commit();
        box.GotKeyboardFocus += (_, _) => box.Dispatcher.BeginInvoke(box.SelectAll);
        box.KeyDown += (_, e) => { if (e.Key == Key.Enter) { Commit(); box.SelectAll(); e.Handled = true; } };
        _pull.Add(() => { f.Value = get(); Label(); });
        Grid.SetColumn(f, 1); Grid.SetColumn(box, 2);
        g.Children.Add(t); g.Children.Add(f); g.Children.Add(box);
        return g;
    }

    public CheckBox Switch(string text, Func<bool> get, Action<bool> set)
    {
        var c = new CheckBox { Content = text, Margin = new Thickness(0, 6, 0, 6), VerticalAlignment = VerticalAlignment.Center };
        void On(object s, RoutedEventArgs e) { if (!_quiet) set(c.IsChecked == true); }
        c.Checked += On; c.Unchecked += On;
        _pull.Add(() => c.IsChecked = get());
        return c;
    }

    public FrameworkElement SwitchNote(string text, string note, Func<bool> get, Action<bool> set)
    {
        var n = Note(note); n.Margin = new Thickness(42, -2, 0, 8);
        return new StackPanel { Children = { Switch(text, get, set), n } };
    }

    public RadioButton Pick(string text, Func<bool> get, Action set, string? tip = null)
    {
        var r = new RadioButton { Content = text, Style = (Style)Application.Current.Resources["Pick"], GroupName = Guid.NewGuid().ToString(), ToolTip = tip };
        r.Click += (_, _) => { set(); PullAll(); };
        _pull.Add(() => r.IsChecked = get());
        return r;
    }

    public WrapPanel Picks(IEnumerable<string> names, Func<int> get, Action<int> set, Func<int, string?>? tip = null)
    {
        var w = new WrapPanel { Margin = new Thickness(0, 4, 0, 2) };
        int i = 0; foreach (var n in names) { int k = i++; w.Children.Add(Pick(n, () => get() == k, () => set(k), tip?.Invoke(k))); }
        return w;
    }

    public static Button Button(string text, Action click, bool quiet = false)
    {
        var b = new Button { Content = text, VerticalAlignment = VerticalAlignment.Center };
        if (quiet) b.Style = (Style)Application.Current.Resources["Quiet"];
        b.Click += (_, _) => click(); return b;
    }

    public static StackPanel Side(params UIElement[] items)
    {
        var s = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 6) };
        foreach (FrameworkElement i in items.Cast<FrameworkElement>()) { i.Margin = new Thickness(0, 0, 8, 0); s.Children.Add(i); }
        return s;
    }

    /// Başlık ve kısa not solda, ayarlar sağda; bölümler ince çizgiyle ayrılır.
    public static FrameworkElement Section(string title, string? note, params UIElement[] body)
    {
        var g = new Grid { Margin = new Thickness(0, 18, 0, 20) };
        g.ColumnDefinitions.Add(new() { Width = new GridLength(178) }); g.ColumnDefinitions.Add(new());
        var left = new StackPanel { Margin = new Thickness(0, 5, 24, 0) };
        left.Children.Add(new TextBlock { Text = title, FontFamily = Theme.Display, FontSize = 16, TextWrapping = TextWrapping.Wrap });
        if (note != null) { var n = Note(note); n.Margin = new Thickness(0, 5, 0, 0); left.Children.Add(n); }
        var right = new StackPanel(); foreach (var b in body) right.Children.Add(b);
        Grid.SetColumn(right, 1); g.Children.Add(left); g.Children.Add(right);
        return new Border { BorderBrush = Theme.Line, BorderThickness = new Thickness(0, 0, 0, 1), Child = g };
    }

    public static ScrollViewer Page(params UIElement[] sections)
    {
        var s = new StackPanel { Margin = new Thickness(28, 4, 28, 28), MaxWidth = 1064, HorizontalAlignment = HorizontalAlignment.Stretch };
        foreach (var x in sections) s.Children.Add(x);
        return new ScrollViewer { Content = s, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
    }

    public Button KeyButton(string id, Func<string> get, Action<string> set)
    {
        var b = new Button { MinWidth = 150, FontFamily = Theme.Display };
        bool wait = false;
        void Label() => b.Content = wait ? "Tuşlara bas" : get().Length == 0 ? "Ata" : Pretty(get()) + (Core.Keys?.Failed.Contains(id) == true ? " (dolu)" : "");
        void End() { wait = false; Core.Keys?.Reload(); Label(); }
        b.ToolTip = "Tıkla, sonra tuşlara bas. Delete siler, Esc vazgeçer.";
        b.Click += (_, _) => { wait = true; Core.Keys?.Clear(); Label(); };
        b.LostKeyboardFocus += (_, _) => { if (wait) End(); };
        b.PreviewKeyDown += (_, e) =>
        {
            if (!wait) return;
            e.Handled = true;
            if (e.Key == Key.Escape) { End(); return; }
            if (e.Key == Key.Delete) set(""); else if (Hotkeys.Describe(e) is { } s) set(s); else return;
            Core.Save(); End(); PullAll();
        };
        _pull.Add(Label);
        return b;
    }
    static string Pretty(string s) => s.Replace("+", " + ").Replace("D0", "0").Replace("Oem", "");
}
