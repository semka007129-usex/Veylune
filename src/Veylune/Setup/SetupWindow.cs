using System.Diagnostics;
using System.Windows.Shell;
using System.Windows.Shapes;

namespace Veylune.Setup;

/// <summary>Мастер установки и удаления Veylune в стиле программы.</summary>
public sealed class SetupWindow : Window
{
    readonly bool _uninstall;
    readonly ContentControl _content = new() { Focusable = false };
    readonly StackPanel _steps = new() { Margin = new Thickness(0, 30, 0, 0) };
    readonly StackPanel _footer = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
    readonly TextBlock _side1 = new(), _side2 = new();
    int _page;
    string _dir;
    bool _desktop = true, _startMenu = true, _launch = true, _accepted, _removeData, _busy;
    string? _error;
    ProgressBar? _bar;
    TextBlock? _status;

    string[] StepNames => _uninstall
        ? [L.T("Подтверждение"), L.T("Удаление"), L.T("Готово")]
        : [L.T("Приветствие"), L.T("Лицензия"), L.T("Параметры"), L.T("Установка"), L.T("Готово")];

    public SetupWindow(bool uninstall)
    {
        _uninstall = uninstall;
        _dir = Installer.Installed()?.Dir ?? Installer.DefaultDir;
        if (!Settings.Current.LanguageChosen && !File.Exists(Paths.SettingsFile))
            L.Init(System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName is "ru" or "uk" or "be" or "kk" ? "ru" : "en");

        Title = uninstall ? "Veylune — Uninstall" : "Veylune Setup";
        Icon = new BitmapImage(new Uri("pack://application:,,,/Assets/app.ico"));
        Width = 780; Height = 540;
        ResizeMode = ResizeMode.NoResize;
        WindowStyle = WindowStyle.None;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        FontFamily = Theme.Font;
        Foreground = Theme.B("Text");
        Background = Theme.B("Bg");
        WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = 40, GlassFrameThickness = new Thickness(0), ResizeBorderThickness = new Thickness(0), UseAeroCaptionButtons = false });

        var root = new Grid();
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(240) });
        root.ColumnDefinitions.Add(new ColumnDefinition());

        // Левая панель: логотип, версия, шаги
        var side = new Grid { Background = Theme.B("Sidebar") };
        side.Children.Add(new Ellipse { Fill = Theme.GlowRadial, Width = 360, Height = 360, Margin = new Thickness(-120, -140, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top });
        var sp = new StackPanel { Margin = new Thickness(28, 34, 20, 20) };
        var logo = Ui.Logo(64);
        logo.HorizontalAlignment = HorizontalAlignment.Left;
        sp.Children.Add(logo);
        _side1.FontSize = 26; _side1.FontWeight = FontWeights.Bold; _side1.Text = "Veylune"; _side1.Margin = new Thickness(0, 14, 0, 0);
        _side2.FontSize = 13; _side2.Foreground = Theme.B("AccentFg"); _side2.FontWeight = FontWeights.SemiBold;
        sp.Children.Add(_side1); sp.Children.Add(_side2);
        sp.Children.Add(_steps);
        side.Children.Add(sp);
        var copy = Ui.Text("© 2026 mrsemkaz", 11.5, "TextFaint");
        copy.VerticalAlignment = VerticalAlignment.Bottom; copy.Margin = new Thickness(28, 0, 0, 20);
        side.Children.Add(copy);
        root.Children.Add(side);

        // Правая часть
        var right = new Grid { Margin = new Thickness(30, 16, 22, 20) };
        Grid.SetColumn(right, 1);
        right.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        right.RowDefinitions.Add(new RowDefinition());
        right.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var close = new Button { Style = Ui.S("Btn.WindowClose"), Content = G.Close, HorizontalAlignment = HorizontalAlignment.Right, ToolTip = L.T("Закрыть") };
        WindowChrome.SetIsHitTestVisibleInChrome(close, true);
        close.Click += (_, _) => Close();
        right.Children.Add(close);
        Grid.SetRow(_content, 1);
        _content.Margin = new Thickness(0, 4, 8, 12);
        right.Children.Add(_content);
        Grid.SetRow(_footer, 2);
        right.Children.Add(_footer);
        root.Children.Add(right);

        Content = new Border { Background = Theme.B("Bg"), BorderBrush = Theme.B("Border"), BorderThickness = new Thickness(1), Child = root };
        Closing += (_, e) => { if (_busy) e.Cancel = true; };
        SourceInitialized += (_, _) =>
        {
            var h = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            var round = 2;
            DwmSetWindowAttribute(h, 33, ref round, sizeof(int));
        };
        MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) try { DragMove(); } catch { } };
        Rebuild();
        if (Environment.GetEnvironmentVariable("VEYLUNE_TOUR") is { Length: > 0 } tour) Loaded += async (_, _) => await Tour(tour);
    }

    /// <summary>Только для разработки: снимки страниц мастера (без установки).</summary>
    async Task Tour(string dir)
    {
        Directory.CreateDirectory(dir);
        var pages = _uninstall ? new[] { 0 } : new[] { 0, 1, 2, 4 };
        foreach (var p in pages)
        {
            _page = p; _accepted = true;
            Rebuild();
            await Task.Delay(700);
            if (Content is FrameworkElement fe)
            {
                var dpi = VisualTreeHelper.GetDpi(fe);
                var rtb = new RenderTargetBitmap((int)(fe.ActualWidth * dpi.DpiScaleX), (int)(fe.ActualHeight * dpi.DpiScaleY), dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
                rtb.Render(fe);
                var enc = new PngBitmapEncoder();
                enc.Frames.Add(BitmapFrame.Create(rtb));
                using var fs = File.Create(Path.Combine(dir, $"setup{(_uninstall ? "-un" : "")}-{p}.png"));
                enc.Save(fs);
            }
        }
        Close();
    }

    [System.Runtime.InteropServices.DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    int Last => StepNames.Length - 1;
    bool IsProgress => _uninstall ? _page == 1 : _page == 3;

    void Rebuild()
    {
        _side2.Text = L.F("Версия {0}", Installer.Version);
        _steps.Children.Clear();
        for (var i = 0; i < StepNames.Length; i++)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 12) };
            var done = i < _page; var cur = i == _page;
            var dot = new Grid { Width = 24, Height = 24 };
            dot.Children.Add(new Ellipse { Fill = cur || done ? Theme.AccentGrad : Theme.B("SurfaceHi") });
            dot.Children.Add(done ? Ui.Icon(G.Check, 11, "AccentText") : new TextBlock { Text = (i + 1).ToString(), FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = Theme.B(cur ? "AccentText" : "TextDim"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
            row.Children.Add(dot);
            row.Children.Add(Ui.Text(StepNames[i], 14, cur ? "Text" : "TextDim", cur ? FontWeights.SemiBold : FontWeights.Normal, margin: new Thickness(12, 2, 0, 0)));
            _steps.Children.Add(row);
        }

        _content.Content = _uninstall
            ? _page switch { 0 => UninstallPage(), 1 => ProgressPage(), _ => FinishPage() }
            : _page switch { 0 => WelcomePage(), 1 => LicensePage(), 2 => OptionsPage(), 3 => ProgressPage(), _ => FinishPage() };
        Ui.FadeIn((UIElement)_content.Content, 220, 8);

        _footer.Children.Clear();
        if (IsProgress) return;
        if (_page > 0 && _page < Last)
            _footer.Children.Add(Ui.Ghost(L.T("Назад"), () => { _page--; Rebuild(); }));
        string nextText = _uninstall
            ? _page == 0 ? L.T("Удалить") : L.T("Готово")
            : _page switch { 2 => Installer.Installed() is null ? L.T("Установить") : L.T("Обновить"), 4 => L.T("Готово"), _ => L.T("Далее") };
        var next = Ui.Primary(nextText, Next);
        next.Margin = new Thickness(10, 0, 0, 0);
        next.MinWidth = 120;
        if (!_uninstall && _page == 1) next.IsEnabled = _accepted;
        if (_uninstall && _page == 0) next.Background = Theme.B("Danger");
        _nextBtn = next;
        _footer.Children.Add(next);
        if (_page < Last)
        {
            var cancel = Ui.Ghost(L.T("Отмена"), Close);
            cancel.Margin = new Thickness(10, 0, 0, 0);
            _footer.Children.Add(cancel);
        }
    }

    Button? _nextBtn;

    async void Next()
    {
        if (_page == Last)
        {
            if (!_uninstall && _launch)
                try { Process.Start(new ProcessStartInfo(Path.Combine(_dir, Installer.ExeName)) { UseShellExecute = true }); } catch { }
            Close();
            return;
        }
        if (!_uninstall && _page == 2 && !Installer.CanWrite(_dir))
        {
            _error = L.T("Нет доступа к этой папке. Выберите другую папку (например, в своей папке пользователя) или запустите установщик от имени администратора.");
            Rebuild();
            return;
        }
        _page++;
        _error = null;
        Rebuild();
        if (!IsProgress) return;
        _busy = true;
        var progress = new Progress<(double, string)>(p => { if (_bar is not null) _bar.Value = p.Item1; if (_status is not null) _status.Text = p.Item2; });
        try
        {
            if (_uninstall)
            {
                ((IProgress<(double, string)>)progress).Report((40, L.T("Удаление программы…")));
                await Task.Run(() => Installer.Uninstall(_removeData));
                ((IProgress<(double, string)>)progress).Report((100, L.T("Готово")));
                await Task.Delay(400);
            }
            else await Installer.InstallAsync(_dir, _desktop, _startMenu, progress);
            _page++;
        }
        catch (Exception ex)
        {
            Paths.Log(ex, "setup");
            _error = ex.Message;
            _page = _uninstall ? 0 : 2;
        }
        finally { _busy = false; }
        Rebuild();
    }

    static TextBlock H(string text) => Ui.Text(text, 24, "Text", FontWeights.Bold, wrap: true);
    static TextBlock P(string text, double top = 10, string brush = "TextDim") => Ui.Text(text, 14, brush, wrap: true, margin: new Thickness(0, top, 0, 0));

    UIElement WelcomePage()
    {
        var sp = new StackPanel();
        sp.Children.Add(H(L.T("Добро пожаловать в Veylune")));
        sp.Children.Add(P(L.T("Veylune — музыкальный плеер для вашей музыки: библиотека с обложками, плейлисты, альбомы и исполнители, эквалайзер, темы оформления, виджет поверх игр и перенос песен с телефона.")));
        if (Installer.Installed() is { } i)
        {
            var info = Ui.Panel(Ui.Text(i.Version == Installer.Version
                    ? L.F("Veylune {0} уже установлен — файлы программы будут переустановлены. Музыка, плейлисты и настройки сохранятся.", i.Version)
                    : L.F("Найдена установленная версия {0} — она будет обновлена до {1}. Музыка, плейлисты и настройки сохранятся.", i.Version, Installer.Version), 13.5, "Text", wrap: true), 14, 14);
            info.Margin = new Thickness(0, 16, 0, 0);
            info.BorderBrush = Theme.B("AccentSoft2");
            sp.Children.Add(info);
        }
        sp.Children.Add(Ui.Text(L.T("Язык / Language"), 13, "TextFaint", FontWeights.SemiBold, margin: new Thickness(0, 22, 0, 8)));
        var langs = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var (code, name) in new[] { ("ru", L.RussianName), ("en", "English") })
        {
            var b = new ToggleButton { Style = Ui.S("Chip"), Content = name, IsChecked = L.Lang == code, Margin = new Thickness(0, 0, 8, 0) };
            b.Click += (_, _) => { L.Set(code); Rebuild(); };
            langs.Children.Add(b);
        }
        sp.Children.Add(langs);
        sp.Children.Add(P(L.T("Ничего дополнительно устанавливать не нужно — всё необходимое уже внутри установщика. Права администратора не требуются."), 22, "TextFaint"));
        return sp;
    }

    UIElement LicensePage()
    {
        var dock = new DockPanel();
        var h = Ui.Text(LicenseText.Title, 17, "Text", FontWeights.Bold);
        DockPanel.SetDock(h, Dock.Top);
        dock.Children.Add(h);
        var accept = Ui.Check(L.T("Я принимаю условия лицензионного соглашения"), _accepted, v => { _accepted = v; if (_nextBtn is not null) _nextBtn.IsEnabled = v; });
        accept.Margin = new Thickness(0, 12, 0, 0);
        DockPanel.SetDock(accept, Dock.Bottom);
        dock.Children.Add(accept);
        var text = new StackPanel { Margin = new Thickness(16, 12, 18, 14) };
        text.Children.Add(Ui.Text(LicenseText.Copyright, 13, "AccentFg"));
        foreach (var (title, paras) in LicenseText.Sections)
        {
            text.Children.Add(Ui.Text(title, 13.5, "Text", FontWeights.SemiBold, wrap: true, margin: new Thickness(0, 12, 0, 0)));
            foreach (var p in paras) text.Children.Add(Ui.Text(p, 12.5, "TextDim", wrap: true, margin: new Thickness(0, 4, 0, 0)));
        }
        text.Children.Add(Ui.Text(LicenseText.Acceptance, 12.5, "Text", wrap: true, margin: new Thickness(0, 14, 0, 0)));
        var box = new Border
        {
            Margin = new Thickness(0, 12, 0, 0), CornerRadius = new CornerRadius(16), BorderThickness = new Thickness(1), BorderBrush = Theme.B("Border"),
            Background = Theme.B("Surface"), Child = new ScrollViewer { Content = text, VerticalScrollBarVisibility = ScrollBarVisibility.Auto },
        };
        dock.Children.Add(box);
        return dock;
    }

    UIElement OptionsPage()
    {
        var sp = new StackPanel();
        sp.Children.Add(H(L.T("Параметры установки")));
        sp.Children.Add(Ui.Text(L.T("Папка установки"), 14, "Text", FontWeights.SemiBold, margin: new Thickness(0, 18, 0, 8)));
        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var box = Ui.Input("", _dir);
        box.TextChanged += (_, _) => _dir = box.Text.Trim();
        row.Children.Add(box);
        var browse = Ui.Ghost(L.T("Обзор…"), () =>
        {
            var d = new Microsoft.Win32.OpenFolderDialog { Title = L.T("Папка установки") };
            if (d.ShowDialog() == true) { _dir = Path.Combine(d.FolderName, "Veylune"); box.Text = _dir; }
        }, G.FolderOpen);
        browse.Margin = new Thickness(8, 0, 0, 0);
        Grid.SetColumn(browse, 1);
        row.Children.Add(browse);
        sp.Children.Add(row);
        sp.Children.Add(P(L.T("Нужно около 80 МБ свободного места."), 6, "TextFaint"));
        var c1 = Ui.Check(L.T("Создать ярлык на рабочем столе"), _desktop, v => _desktop = v); c1.Margin = new Thickness(0, 20, 0, 0);
        var c2 = Ui.Check(L.T("Добавить в меню «Пуск»"), _startMenu, v => _startMenu = v); c2.Margin = new Thickness(0, 12, 0, 0);
        sp.Children.Add(c1); sp.Children.Add(c2);
        if (_error is not null)
        {
            var e = Ui.Panel(Ui.Text(_error, 13, "Danger", wrap: true), 12, 12);
            e.Margin = new Thickness(0, 18, 0, 0);
            sp.Children.Add(e);
            var admin = Ui.Ghost(L.T("Запустить от имени администратора"), () =>
            {
                try { Process.Start(new ProcessStartInfo(Paths.ExePath, "--setup") { UseShellExecute = true, Verb = "runas" }); Close(); } catch { }
            }, G.Shield);
            admin.HorizontalAlignment = HorizontalAlignment.Left;
            admin.Margin = new Thickness(0, 10, 0, 0);
            sp.Children.Add(admin);
        }
        return sp;
    }

    UIElement ProgressPage()
    {
        var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        sp.Children.Add(H(_uninstall ? L.T("Удаление Veylune") : Installer.Installed() is null ? L.T("Установка Veylune") : L.T("Обновление Veylune")));
        _bar = new ProgressBar { Height = 8, Margin = new Thickness(0, 26, 0, 10), Maximum = 100, Foreground = Theme.AccentGrad, Background = Theme.B("SurfaceHi"), BorderThickness = new Thickness(0) };
        _status = Ui.Text(L.T("Подготовка…"), 13.5, "TextDim");
        sp.Children.Add(_bar);
        sp.Children.Add(_status);
        return sp;
    }

    UIElement FinishPage()
    {
        var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var ic = new Border { Width = 72, Height = 72, CornerRadius = new CornerRadius(36), Background = Theme.AccentGrad, Child = Ui.Icon(G.Check, 30, "AccentText"), HorizontalAlignment = HorizontalAlignment.Left };
        sp.Children.Add(ic);
        if (_uninstall)
        {
            sp.Children.Add(Ui.Text(L.T("Veylune удалён"), 24, "Text", FontWeights.Bold, margin: new Thickness(0, 18, 0, 0)));
            sp.Children.Add(P(_removeData ? L.T("Программа и её данные удалены с компьютера. Ваши музыкальные файлы не затронуты.") : L.T("Программа удалена. Музыкальные файлы, библиотека и настройки остались — при повторной установке всё вернётся.")));
        }
        else
        {
            sp.Children.Add(Ui.Text(L.T("Готово! Veylune установлен"), 24, "Text", FontWeights.Bold, margin: new Thickness(0, 18, 0, 0)));
            sp.Children.Add(P(L.F("Версия {0} установлена в {1}", Installer.Version, _dir)));
            var c = Ui.Check(L.T("Запустить Veylune"), _launch, v => _launch = v);
            c.Margin = new Thickness(0, 20, 0, 0);
            sp.Children.Add(c);
        }
        return sp;
    }

    UIElement UninstallPage()
    {
        var sp = new StackPanel();
        sp.Children.Add(H(L.T("Удалить Veylune?")));
        sp.Children.Add(P(L.T("Программа, ярлыки и автозапуск будут удалены. Ваши музыкальные файлы останутся на месте.")));
        var c = Ui.Check(L.T("Удалить также библиотеку, плейлисты, темы и настройки"), _removeData, v => _removeData = v);
        c.Margin = new Thickness(0, 20, 0, 0);
        sp.Children.Add(c);
        if (_error is not null) sp.Children.Add(P(_error, 16, "Danger"));
        return sp;
    }
}
