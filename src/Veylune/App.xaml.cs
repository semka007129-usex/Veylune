using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Veylune;

/// <summary>
/// Режимы запуска:
///   Veylune.exe               — окно программы;
///   Veylune.exe --background  — фоновый режим (автозапуск с Windows): окно не открывается, работают трей, горячие клавиши и виджет;
///   Veylune.exe --uninstall   — удаление программы;
///   Veylune-Setup-*.exe       — мастер установки (тот же файл, запущенный под именем с «Setup»).
/// </summary>
public partial class App : Application
{
    static App() => System.Windows.Forms.Application.SetHighDpiMode(System.Windows.Forms.HighDpiMode.PerMonitorV2);

    static Mutex? _mutex;
    static EventWaitHandle? _showEvent;
    static bool _exiting;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        // Запас потоков: поток вывода звука берётся из пула и не должен ждать очереди (иначе песня стартует с задержкой)
        ThreadPool.GetMinThreads(out var wt, out var io);
        ThreadPool.SetMinThreads(Math.Max(wt, 16), Math.Max(io, 16));
        // Против «заикания» звука: Windows 11 не переводит плеер в режим энергосбережения (EcoQoS), когда окно
        // свёрнуто или закрыто в трей, а сборщик мусора не делает длинных остановок всех потоков
        NoPowerThrottling();
        try { System.Runtime.GCSettings.LatencyMode = System.Runtime.GCLatencyMode.SustainedLowLatency; } catch { }
        DispatcherUnhandledException += (_, ex) =>
        {
            Paths.Log(ex.Exception, "ui");
            ex.Handled = true;
            try { UI.MainWindow.Instance?.Toast(G.Error, L.T("Произошла ошибка — подробности в errors.log")); } catch { }
        };
        AppDomain.CurrentDomain.UnhandledException += (_, ex) => { if (ex.ExceptionObject is Exception x) Paths.Log(x, "domain"); };
        TaskScheduler.UnobservedTaskException += (_, ex) => { Paths.Log(ex.Exception, "task"); ex.SetObserved(); };

        L.Init(Settings.Current.Language);
        Theme.Init();

        // Установка/удаление без окна (для проверки и сценариев): --install-silent "<папка>", --uninstall-silent
        var si = Array.IndexOf(e.Args, "--install-silent");
        if (si >= 0 && si + 1 < e.Args.Length)
        {
            try { await Setup.Installer.InstallAsync(e.Args[si + 1], false, false, new Progress<(double, string)>()); Environment.ExitCode = 0; }
            catch (Exception ex) { Paths.Log(ex, "silent install"); Environment.ExitCode = 1; }
            Shutdown();
            return;
        }
        // Выгрузка текста лицензии в файл (для LICENSE.txt): --export-license "<файл>"
        var el = Array.IndexOf(e.Args, "--export-license");
        if (el >= 0 && el + 1 < e.Args.Length)
        {
            File.WriteAllText(e.Args[el + 1], LicenseText.Full(false) + Environment.NewLine + new string('=', 90) + Environment.NewLine + Environment.NewLine + LicenseText.Full(true), new System.Text.UTF8Encoding(true));
            Shutdown();
            return;
        }
        if (e.Args.Contains("--uninstall-silent"))
        {
            Setup.Installer.Uninstall(false);
            Shutdown();
            return;
        }

        // Мастер установки / удаления
        if (e.Args.Contains("--uninstall") || Setup.Installer.IsSetupMode(e.Args))
        {
            ShutdownMode = ShutdownMode.OnLastWindowClose;
            new Setup.SetupWindow(e.Args.Contains("--uninstall")).Show();
            return;
        }

        // Проверка разработчика (VEYLUNE_TOUR): отдельная копия рядом с обычной — без горячих клавиш, трея и автозапуска,
        // чтобы не мешать настоящей программе пользователя
        var tourDir = Environment.GetEnvironmentVariable("VEYLUNE_TOUR");
        if (tourDir is { Length: > 0 })
        {
            Library.Load();
            Player.Init();
            new UI.MainWindow().Show();
            UI.DevTour.Run(tourDir, Environment.GetEnvironmentVariable("VEYLUNE_TOUR_STEPS") ?? "");
            return;
        }

        // Одна копия программы: повторный запуск показывает уже открытое окно
        _mutex = new Mutex(true, "Veylune.SingleInstance", out var created);
        _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, "Veylune.ShowWindow", out _);
        if (!created)
        {
            if (!e.Args.Contains("--background")) _showEvent.Set();
            Shutdown();
            return;
        }
        var t = new Thread(() =>
        {
            while (_showEvent.WaitOne())
            {
                if (_exiting) return;
                Current.Dispatcher.BeginInvoke(ShowMain);
            }
        }) { IsBackground = true };
        t.Start();

        Library.Load();
        Player.Init();
        if (Settings.Current.MicMusic) MicRouter.Apply();
        var win = new UI.MainWindow();
        Hotkeys.Init();
        Tray.Init();
        Autostart.Sync();

        var background = e.Args.Contains("--background");
        if (!background) win.Show();
        Player.RestoreLast();

        // Файлы, переданные в командной строке («Открыть с помощью»)
        var files = e.Args.Where(a => !a.StartsWith("--") && File.Exists(a) && Paths.IsAudio(a)).ToList();
        if (files.Count > 0)
        {
            await Library.AddFilesAsync(files);
            if (Library.All.FirstOrDefault(x => string.Equals(x.Path, Path.GetFullPath(files[0]), StringComparison.OrdinalIgnoreCase)) is { } first)
                Player.Play(first);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct PowerThrottlingState { public uint Version, ControlMask, StateMask; }

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool SetProcessInformation(IntPtr process, int infoClass, ref PowerThrottlingState info, uint size);

    /// <summary>Отключить для процесса «троттлинг» Windows (EcoQoS и огрубление таймеров) — для ровного звука.</summary>
    static void NoPowerThrottling()
    {
        try
        {
            // ProcessPowerThrottling = 4; EXECUTION_SPEED = 1, IGNORE_TIMER_RESOLUTION = 4; StateMask = 0 — выключено
            var st = new PowerThrottlingState { Version = 1, ControlMask = 1 | 4, StateMask = 0 };
            if (!SetProcessInformation(Process.GetCurrentProcess().Handle, 4, ref st, (uint)Marshal.SizeOf<PowerThrottlingState>()))
            {
                st.ControlMask = 1; // старые сборки Windows 10 знают только EXECUTION_SPEED
                SetProcessInformation(Process.GetCurrentProcess().Handle, 4, ref st, (uint)Marshal.SizeOf<PowerThrottlingState>());
            }
        }
        catch { }
    }

    public static void ShowMain()
    {
        if (UI.MainWindow.Instance is { } w) w.ShowFromTray();
    }

    public static void ToggleMain()
    {
        var w = UI.MainWindow.Instance;
        if (w is null) return;
        if (w.IsVisible && w.WindowState != WindowState.Minimized && w.IsActive)
        {
            if (Settings.Current.BackgroundMode) w.Hide(); else w.WindowState = WindowState.Minimized;
        }
        else w.ShowFromTray();
    }

    public static void ExitApp()
    {
        if (_exiting) return;
        _exiting = true;
        try
        {
            UI.Widget.Close_();
            Hotkeys.UnregisterAll();
            UI.WifiTransfer.Active?.Stop();
            MicRouter.Stop();
            Player.Shutdown();
            Library.SaveNow();
            Settings.SaveNow();
            Tray.Dispose();
        }
        catch (Exception ex) { Paths.Log(ex, "exit"); }
        try { _showEvent?.Set(); } catch { }
        Current.Shutdown();
    }
}

/// <summary>Значок в области уведомлений (для фонового режима).</summary>
public static class Tray
{
    static System.Windows.Forms.NotifyIcon? _icon;
    static bool _hinted;

    public static void Init()
    {
        Settings.Current.BackgroundMode = Settings.Current.BackgroundMode; // загрузка настроек
        Update();
        L.Changed += Rebuild;
    }

    /// <summary>Значок виден, когда включено «Проигрывание в фоне».</summary>
    public static void Update()
    {
        if (Settings.Current.BackgroundMode)
        {
            if (_icon is null)
            {
                using var s = Application.GetResourceStream(new Uri("pack://application:,,,/Assets/app.ico"))!.Stream;
                _icon = new System.Windows.Forms.NotifyIcon { Icon = new System.Drawing.Icon(s), Text = "Veylune", Visible = true };
                _icon.MouseClick += (_, e) => { if (e.Button == System.Windows.Forms.MouseButtons.Left) App.ShowMain(); };
                Rebuild();
            }
        }
        else Dispose();
    }

    static void Rebuild()
    {
        if (_icon is null) return;
        var m = new System.Windows.Forms.ContextMenuStrip { ShowImageMargin = false };
        m.Items.Add(L.T("Открыть Veylune"), null, (_, _) => App.ShowMain());
        m.Items.Add(new System.Windows.Forms.ToolStripSeparator());
        m.Items.Add(L.T("Играть / пауза"), null, (_, _) => Player.TogglePlay());
        m.Items.Add(L.T("Следующая песня"), null, (_, _) => Player.Next());
        m.Items.Add(L.T("Предыдущая песня"), null, (_, _) => Player.Previous());
        m.Items.Add(L.T("Случайная песня"), null, (_, _) => Player.PlayRandom());
        m.Items.Add(L.T("Показать / скрыть виджет"), null, (_, _) => UI.Widget.Toggle());
        m.Items.Add(new System.Windows.Forms.ToolStripSeparator());
        m.Items.Add(L.T("Выход"), null, (_, _) => App.ExitApp());
        _icon.ContextMenuStrip = m;
    }

    public static void ShowHint()
    {
        if (_icon is null || _hinted) return;
        _hinted = true;
        try { _icon.ShowBalloonTip(3000, "Veylune", L.T("Программа продолжает работать в фоне. Откройте её значком в трее или горячей клавишей."), System.Windows.Forms.ToolTipIcon.None); } catch { }
    }

    public static void Dispose()
    {
        if (_icon is null) return;
        _icon.Visible = false;
        _icon.Dispose();
        _icon = null;
    }
}

/// <summary>Автозапуск с Windows в фоновом режиме.</summary>
public static class Autostart
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    public static void Sync() => Set(Settings.Current.BackgroundMode);

    public static void Set(bool on)
    {
        try
        {
            using var k = Registry.CurrentUser.CreateSubKey(RunKey, true);
            if (on) k.SetValue("Veylune", $"\"{Paths.ExePath}\" --background");
            else if (k.GetValue("Veylune") is not null) k.DeleteValue("Veylune");
        }
        catch (Exception ex) { Paths.Log(ex, "autostart"); }
    }
}
