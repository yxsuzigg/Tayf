using System;
using System.Linq;
using System.Threading;
using System.Windows;
using Forms = System.Windows.Forms;

namespace Tayf;

public partial class App : Application
{
    static MainWindow? _main;
    static Forms.NotifyIcon? _tray;
    static Mutex? _single; static EventWaitHandle? _wake;
    public static bool Quitting { get; private set; }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        // Kapali listeler fare tekerlegiyle degismesin; tekerlek sayfayi kaydirsin.
        EventManager.RegisterClassHandler(typeof(System.Windows.Controls.ComboBox), UIElement.PreviewMouseWheelEvent, new System.Windows.Input.MouseWheelEventHandler((s, w) =>
        {
            if (s is not System.Windows.Controls.ComboBox { IsDropDownOpen: false } c) return;
            w.Handled = true;
            (System.Windows.Media.VisualTreeHelper.GetParent(c) as UIElement)?.RaiseEvent(new System.Windows.Input.MouseWheelEventArgs(w.MouseDevice, w.Timestamp, w.Delta) { RoutedEvent = UIElement.MouseWheelEvent });
        }));
        if (e.Args.Length == 2 && e.Args[0] == "--goruntu") { DevTools.Shots(e.Args[1]); Shutdown(); return; }

        _single = new Mutex(true, "Tayf.TekKopya", out bool first);
        _wake = new EventWaitHandle(false, EventResetMode.AutoReset, "Tayf.Uyandir");
        if (!first) { _wake.Set(); _single = null; Shutdown(); return; }

        if (e.Args.Length == 2 && e.Args[0] == "--test") { DevTools.Test(e.Args[1]); Shutdown(); return; }

        DispatcherUnhandledException += (_, x) => { Core.Stop(); MessageBox.Show("Tayf beklenmedik bir hata yüzünden kapandı. Ekran renklerin geri alındı.\n\n" + x.Exception.Message, "Tayf"); Environment.Exit(1); };
        AppDomain.CurrentDomain.UnhandledException += (_, _) => { try { Core.Engine.Stop(); } catch { /* zaten çöküyor */ } };

        try { Core.Start(false); }
        catch (Exception x) when (x is UnauthorizedAccessException or System.IO.IOException)
        { MessageBox.Show("Tayf kendi klasörüne yazamıyor. Klasörü İndirilenler ya da Belgeler gibi bir yere taşıyıp yeniden aç.", "Tayf"); Shutdown(); return; }

        Core.Keys = new Hotkeys(); Core.Keys.Reload();
        Core.Cross = new CrosshairWindow(); Core.Cross.Update();
        MakeTray();
        new Thread(() => { while (_wake.WaitOne()) Dispatcher.BeginInvoke(ShowMain); }) { IsBackground = true }.Start();
        if (!e.Args.Contains("--sessiz")) ShowMain();
        if (Core.Engine.Recovered) Core.Say("Tayf geçen sefer düzgün kapanmamıştı. Ekranın ilk ayarları geri alındı.");
    }

    void MakeTray()
    {
        using var s = GetResourceStream(new Uri("pack://application:,,,/tayf.ico")).Stream;
        _tray = new Forms.NotifyIcon { Icon = new System.Drawing.Icon(s, 16, 16), Text = "Tayf", Visible = true };
        _tray.MouseClick += (_, m) => { if (m.Button == Forms.MouseButtons.Left) ShowMain(); };
        var menu = new Forms.ContextMenuStrip();
        menu.Opening += (_, c) =>
        {
            menu.Items.Clear(); c.Cancel = false;
            void Add(Forms.ToolStripItemCollection to, string t, bool on, Action a) { var i = new Forms.ToolStripMenuItem(t) { Checked = on }; i.Click += (_, _) => a(); to.Add(i); }
            Add(menu.Items, "Tayf'ı aç", false, ShowMain);
            Add(menu.Items, "Renkler açık", Core.Data.Enabled, () => Core.SetEnabled(!Core.Data.Enabled));
            Add(menu.Items, "Nişangâh", Core.CrossVisible, () => Core.Run("cross"));
            var looks = new Forms.ToolStripMenuItem("Görünümler"); menu.Items.Add(looks);
            foreach (var l in Core.AllLooks) Add(looks.DropDownItems, l.Name, Core.Live.Name == l.Name, () => Core.Use(l));
            menu.Items.Add(new Forms.ToolStripSeparator());
            Add(menu.Items, "Çık", false, Quit);
        };
        _tray.ContextMenuStrip = menu;
    }

    public static void ShowMain()
    {
        _main ??= new MainWindow();
        _main.Show(); if (_main.WindowState == WindowState.Minimized) _main.WindowState = WindowState.Normal;
        _main.Activate();
    }

    public static void NoteTray()
    {
        if (Core.Data.TrayNoted) return;
        Core.Data.TrayNoted = true; Core.Save();
        _tray?.ShowBalloonTip(4000, "Tayf çalışmaya devam ediyor", "Saatin yanındaki simgeden açabilir ya da kapatabilirsin.", Forms.ToolTipIcon.None);
    }

    public static void Quit() { Quitting = true; Current.Shutdown(); }

    protected override void OnExit(ExitEventArgs e)
    {
        if (_tray != null) { _tray.Visible = false; _tray.Dispose(); Core.Keys?.Clear(); Core.Stop(); }
        base.OnExit(e);
    }

    protected override void OnSessionEnding(SessionEndingCancelEventArgs e) { Quitting = true; base.OnSessionEnding(e); }
}
