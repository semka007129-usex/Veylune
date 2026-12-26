using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Shell;
using Veylune.UI.Pages;

namespace Veylune.UI;

/// <summary>Главное окно: боковое меню, поиск, страницы, строка воспроизведения, уведомления, диалоги.</summary>
public sealed class MainWindow : Window
{
    public static MainWindow Instance { get; private set; } = null!;

    readonly Grid _root = new();
    readonly Grid _scaled = new();
    readonly ScaleTransform _scale = new(1, 1);
    readonly Image _bgImage = new() { Stretch = Stretch.UniformToFill };
    readonly Border _bgDim = new() { Background = Brushes.Black };
    readonly StackPanel _nav = new();
    readonly Dictionary<string, RadioButton> _navButtons = new();
    readonly ContentControl _host = new() { Focusable = false };
    readonly TextBox _search;
    readonly TextBlock _brand;
    readonly PlayerBar _bar = new();
    readonly Grid _overlay = new() { Visibility = Visibility.Collapsed };
    readonly StackPanel _toasts = new() { VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Center, IsHitTestVisible = false };
    readonly Grid _dropDock = new() { Visibility = Visibility.Collapsed, HorizontalAlignment = HorizontalAlignment.Right, Width = 250, Margin = new Thickness(0, 120, 16, 120) };
    readonly Border _dropZone = new() { Visibility = Visibility.Collapsed };
    readonly Button _maxBtn;
    readonly Grid _searchGrid;
    readonly Stack<View> _back = new();
    View? _current;
    readonly DispatcherTimer _searchTimer;
    bool _fullscreen;
    WindowState _stateBeforeFull;

    public View? Current => _current;

    public MainWindow()
    {
        Instance = this;
        Title = "Veylune";
        Icon = new BitmapImage(new Uri("pack://application:,,,/Assets/app.ico"));
        FontFamily = Theme.Font;
        Foreground = Theme.B("Text");
        Background = Theme.B("Bg");
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.CanResize;
        MinWidth = 420; MinHeight = 600;
        UseLayoutRounding = true;
        TextOptions.SetTextRenderingMode(this, TextRenderingMode.ClearType);
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
        TextOptions.SetTextHintingMode(this, TextHintingMode.Fixed);
        SnapsToDevicePixels = true;
        WindowChrome.SetWindowChrome(this, new WindowChrome
        {
            CaptionHeight = 44, ResizeBorderThickness = new Thickness(6), GlassFrameThickness = new Thickness(0),
            CornerRadius = new CornerRadius(0), UseAeroCaptionButtons = false,
        });
        RestoreBounds_();

        // ---------- Фон (картинка кастомной темы) ----------
        _root.Children.Add(_bgImage);
        _root.Children.Add(_bgDim);
        Theme.BackgroundChanged += ApplyBackground;
        ApplyBackground();

        // ---------- Масштабируемое содержимое ----------
        _scaled.LayoutTransform = _scale;
        _root.Children.Add(_scaled);
        _scaled.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(92) });
        _scaled.ColumnDefinitions.Add(new ColumnDefinition());
        _scaled.RowDefinitions.Add(new RowDefinition());
        _scaled.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        // Боковое меню
        var side = new Border { Background = Theme.B("Sidebar") };
        Grid.SetRowSpan(side, 2);
        var sideGrid = new Grid();
        sideGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        sideGrid.RowDefinitions.Add(new RowDefinition());
        var logo = Ui.Logo(34);
        logo.Margin = new Thickness(0, 20, 0, 18);
        logo.HorizontalAlignment = HorizontalAlignment.Center;
        logo.ToolTip = "Veylune " + Paths.Version;
        sideGrid.Children.Add(logo);
        var navScroll = new ScrollViewer { Content = _nav, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Focusable = false };
        Grid.SetRow(navScroll, 1);
        sideGrid.Children.Add(navScroll);
        side.Child = sideGrid;
        _scaled.Children.Add(side);

        // Правая часть: шапка, поиск, страница
        var content = new Grid();
        Grid.SetColumn(content, 1);
        content.RowDefinitions.Add(new RowDefinition { Height = new GridLength(44) });
        content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        content.RowDefinitions.Add(new RowDefinition());
        _scaled.Children.Add(content);

        var top = new Grid();
        _brand = new TextBlock { Text = "VEYLUNE", FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = Theme.B("TextFaint"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(26, 6, 0, 0) };
        top.Children.Add(_brand);
        var winBtns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 6, 8, 0) };
        var minBtn = WinButton(G.Min, L.T("Свернуть"), () => WindowState = WindowState.Minimized);
        _maxBtn = WinButton(G.Max, L.T("Развернуть"), ToggleMaximize);
        var closeBtn = WinButton(G.Close, L.T("Закрыть"), Close);
        closeBtn.Style = Ui.S("Btn.WindowClose");
        winBtns.Children.Add(minBtn); winBtns.Children.Add(_maxBtn); winBtns.Children.Add(closeBtn);
        top.Children.Add(winBtns);
        content.Children.Add(top);

        // Поиск
        _search = Ui.Input(L.T("Поиск музыки..."));
        _search.Height = 40;
        _search.FontSize = 13.5;
        _search.Padding = new Thickness(40, 0, 36, 0);
        _searchGrid = new Grid { Margin = new Thickness(22, 2, 22, 4) };
        var searchGrid = _searchGrid;
        searchGrid.Children.Add(_search);
        var sIcon = Ui.Icon(G.Search, 14, "TextDim");
        sIcon.HorizontalAlignment = HorizontalAlignment.Left; sIcon.Margin = new Thickness(15, 0, 0, 0); sIcon.IsHitTestVisible = false;
        searchGrid.Children.Add(sIcon);
        var clear = Ui.IconButton(G.Close, null, () => { _search.Text = ""; }, 30, 10, "TextDim");
        clear.HorizontalAlignment = HorizontalAlignment.Right; clear.Margin = new Thickness(0, 0, 10, 0);
        clear.Visibility = Visibility.Collapsed;
        searchGrid.Children.Add(clear);
        Grid.SetRow(searchGrid, 1);
        content.Children.Add(searchGrid);
        _searchTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(220), DispatcherPriority.Normal, (_, _) => { _searchTimer!.Stop(); DoSearch(); }, Dispatcher);
        _search.TextChanged += (_, _) =>
        {
            clear.Visibility = _search.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            _searchTimer.Stop(); _searchTimer.Start();
        };
        _search.PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { _search.Text = ""; Keyboard.ClearFocus(); e.Handled = true; } };

        _host.Margin = new Thickness(22, 4, 10, 0);
        Grid.SetRow(_host, 2);
        content.Children.Add(_host);

        // Зона «перетащите в плейлист»
        Grid.SetRow(_dropDock, 2);
        content.Children.Add(_dropDock);

        // Строка воспроизведения
        Grid.SetRow(_bar, 1);
        Grid.SetColumnSpan(_bar, 2);
        _scaled.Children.Add(_bar);

        // Уведомления и диалоги
        var toastLayer = new Grid { IsHitTestVisible = false };
        Grid.SetRowSpan(toastLayer, 2); Grid.SetColumnSpan(toastLayer, 2);
        _toasts.Margin = new Thickness(0, 0, 0, 24);
        toastLayer.Children.Add(_toasts);
        _scaled.Children.Add(toastLayer);

        Grid.SetRowSpan(_overlay, 2); Grid.SetColumnSpan(_overlay, 2);
        _scaled.Children.Add(_overlay);

        // Подсветка при перетаскивании файлов в окно
        _dropZone.Child = new Border
        {
            Margin = new Thickness(18), CornerRadius = new CornerRadius(24), BorderThickness = new Thickness(2), BorderBrush = Theme.B("Accent"),
            Background = Theme.B("AccentSoft"),
            Child = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center,
                Children = { Ui.Icon(G.Download, 44, "AccentFg"), Ui.Text(L.T("Отпустите, чтобы добавить музыку"), 18, "Text", FontWeights.SemiBold, margin: new Thickness(0, 14, 0, 0)) },
            },
        };
        _dropZone.IsHitTestVisible = false;
        Grid.SetRowSpan(_dropZone, 2); Grid.SetColumnSpan(_dropZone, 2);
        _scaled.Children.Add(_dropZone);

        Content = new Border { Background = Theme.B("Bg"), Child = _root };
        ((Border)Content).SetResourceReference(Border.BackgroundProperty, "B.Bg");

        BuildNav();
        _bar.Refresh();

        SizeChanged += (_, _) => UpdateScale();
        StateChanged += (_, _) => UpdateMaxButton();
        SourceInitialized += OnSourceInitialized;
        PreviewKeyDown += OnPreviewKeyDown;
        Closing += OnClosing;
        AllowDrop = true;
        DragEnter += OnFileDragEnter;
        DragLeave += (_, _) => _dropZone.Visibility = Visibility.Collapsed;
        Drop += OnFileDrop;

        Player.TrackChanged += () => { _bar.Refresh(); UpdateBarVisibility(); };
        Player.StateChanged += () => _bar.RefreshState();
        Player.ModeChanged += () => _bar.RefreshModes();
        Player.Toast += Toast;
        Library.Changed += () => { _current?.OnLibraryChanged(); };
        L.Changed += OnLanguageChanged;
        Theme.Changed += UpdateFrameColor;

        Navigate(new HomePage(), false);
        UpdateBarVisibility();
    }

    static Button WinButton(string glyph, string tip, Action click)
    {
        var b = new Button { Style = Ui.S("Btn.Window"), Content = glyph, ToolTip = tip };
        WindowChrome.SetIsHitTestVisibleInChrome(b, true);
        b.Click += (_, _) => click();
        return b;
    }

    // ---------------- Боковое меню ----------------

    static readonly (string Key, string Glyph, string Name)[] NavItems =
    [
        ("home", G.HomeSolid, "Главная"),
        ("songs", G.Disc, "Песни"),
        ("favorites", G.Heart, "Любимое"),
        ("eq", G.Eq, "Эквалайзер"),
        ("themes", G.Palette, "Темы"),
        ("downloads", G.Download, "Загрузки"),
        ("settings", G.Settings, "Настройки"),
    ];

    void BuildNav()
    {
        _nav.Children.Clear();
        _navButtons.Clear();
        foreach (var (key, glyph, name) in NavItems)
        {
            var sp = new StackPanel();
            var ic = new TextBlock { Text = glyph, FontFamily = Theme.Icons, FontSize = 19, HorizontalAlignment = HorizontalAlignment.Center };
            sp.Children.Add(ic);
            sp.Children.Add(new TextBlock { Text = L.T(name), FontSize = 11.5, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 5, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis });
            var rb = new RadioButton { Style = Ui.S("NavItem"), Content = sp, GroupName = "nav", Margin = new Thickness(0, 2, 0, 2) };
            rb.Click += (_, _) => GoRoot(key);
            // Иконка «сердце» заполняется в разделе «Любимое», «дом» — всегда заливкой (как на макете)
            rb.Checked += (_, _) => { if (key == "favorites") ic.Text = G.HeartFill; };
            rb.Unchecked += (_, _) => { if (key == "favorites") ic.Text = G.Heart; };
            _navButtons[key] = rb;
            _nav.Children.Add(rb);
        }
        HighlightNav();
    }

    void HighlightNav()
    {
        if (_current is null) return;
        foreach (var (k, b) in _navButtons) b.IsChecked = k == _current.Nav;
    }

    public static View CreateRoot(string key) => key switch
    {
        "songs" => new SongsPage(),
        "favorites" => new FavoritesPage(),
        "eq" => new EqualizerPage(),
        "themes" => new ThemesPage(),
        "downloads" => new DownloadsPage(),
        "settings" => new SettingsPage(),
        _ => new HomePage(),
    };

    public void GoRoot(string key)
    {
        if (_search.Text.Length > 0) _search.Text = "";
        _back.Clear();
        Navigate(CreateRoot(key), false);
    }

    // ---------------- Навигация ----------------

    public void Navigate(View v, bool push = true)
    {
        if (_current is not null)
        {
            _current.OnClosed();
            if (push) _back.Push(_current);
        }
        _current = v;
        v.Build();
        _host.Content = v;
        Ui.FadeIn(v, 240, 12);
        HighlightNav();
        _search.Tag = v.SearchHint;
        UpdateBarVisibility();
    }

    public void Back()
    {
        if (_back.Count == 0) { if (_current is not HomePage) GoRoot("home"); return; }
        var v = _back.Pop();
        _current?.OnClosed();
        _current = v;
        _host.Content = v;
        v.Rebuild(); // прокрутка прежней страницы сохраняется
        Ui.FadeIn(v, 200, -8);
        HighlightNav();
        _search.Tag = v.SearchHint;
        UpdateBarVisibility();
    }

    public void OpenNowPlaying()
    {
        if (Player.Current is null) return;
        if (_current is NowPlayingPage) return;
        Navigate(new NowPlayingPage());
    }

    void DoSearch()
    {
        var q = _search.Text.Trim();
        if (q.Length == 0)
        {
            if (_current is SearchPage) Back();
            else if (_current is SongsPage { Filter.Length: > 0 } sp0) { sp0.Filter = ""; sp0.Build(); }
            return;
        }
        if (_current is SearchPage sp) { sp.Query = q; sp.Build(); return; }
        // На странице «Песни» поиск фильтрует список, в остальных разделах — общий поиск
        if (_current is SongsPage songs) { songs.Filter = q; songs.Build(); return; }
        Navigate(new SearchPage(q));
    }

    public string SearchText => _search.Text;
    public void ClearSearch() => _search.Text = "";
    public void FocusSearch() { _search.Focus(); _search.SelectAll(); }

    void UpdateBarVisibility()
    {
        _searchGrid.Visibility = _current is { HidesPlayerBar: true } ? Visibility.Collapsed : Visibility.Visible;
        var show = Player.Current is not null && _current is not { HidesPlayerBar: true };
        if (show && _bar.Visibility != Visibility.Visible)
        {
            _bar.Visibility = Visibility.Visible;
            Ui.FadeIn(_bar, 260, 30);
        }
        else if (!show) _bar.Visibility = Visibility.Collapsed;
        if (Player.Current is null && _current is NowPlayingPage) Back();
    }

    void OnLanguageChanged()
    {
        BuildNav();
        _maxBtn.ToolTip = L.T("Развернуть");
        _search.Tag = _current?.SearchHint;
        _bar.Refresh();
        _current?.Rebuild();
        foreach (var t in Library.All) t.RefreshText();
    }

    // ---------------- Уведомления ----------------

    public void Toast(string glyph, string text)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal };
        sp.Children.Add(Ui.Icon(glyph, 13, "AccentFg"));
        sp.Children.Add(Ui.Text(text, 12.5, "Text", FontWeights.Medium, margin: new Thickness(9, 0, 0, 0)));
        var b = new Border
        {
            Background = Theme.B("Popup"), BorderBrush = Theme.B("AccentSoft2"), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12), Padding = new Thickness(13, 8, 15, 8), Margin = new Thickness(0, 6, 0, 0), Child = sp,
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        var toast = Ui.WithShadow(b, 18, 3, 0.4);
        _toasts.Margin = new Thickness(0, 0, 0, _bar.Visibility == Visibility.Visible ? _bar.ActualHeight + 16 : 24);
        while (_toasts.Children.Count >= 3) _toasts.Children.RemoveAt(0);
        _toasts.Children.Add(toast);
        FadeInCrisp(toast, 200, 14);
        // Уведомление само исчезает через 2,2 с
        var t = new DispatcherTimer(DispatcherPriority.Normal, Dispatcher) { Interval = TimeSpan.FromMilliseconds(2200) };
        t.Tick += (_, _) =>
        {
            t.Stop();
            var a = new DoubleAnimation(0, TimeSpan.FromMilliseconds(260));
            a.Completed += (_, _) => _toasts.Children.Remove(toast);
            toast.BeginAnimation(OpacityProperty, a);
        };
        t.Start();
    }

    // ---------------- Диалоги ----------------

    readonly Stack<FrameworkElement> _dialogs = new();

    /// <summary>Показать модальное окно поверх программы (по центру). Возвращает действие закрытия.</summary>
    public Action ShowDialog(FrameworkElement content, double width = 460, bool closeOnBackdrop = true, Action? onClose = null)
    {
        var layer = new Grid();
        var backdrop = new Border { Background = Theme.B("Overlay") };
        layer.Children.Add(backdrop);
        var card = new Border
        {
            Background = Theme.B("Popup"), BorderBrush = Theme.B("Border"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(24),
            Padding = new Thickness(20), Width = width * 0.9, MaxWidth = Math.Max(300, (ActualWidth / _scale.ScaleX) - 40),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Child = content,
            Margin = new Thickness(20, 30, 20, 30),
        };
        var box = Ui.WithShadow(card, 40, 6, 0.5);
        layer.Children.Add(box);
        var closed = false;
        void Close()
        {
            if (closed) return;
            closed = true;
            var a = new DoubleAnimation(0, TimeSpan.FromMilliseconds(150));
            a.Completed += (_, _) =>
            {
                _overlay.Children.Remove(layer);
                if (_overlay.Children.Count == 0) _overlay.Visibility = Visibility.Collapsed;
            };
            layer.BeginAnimation(OpacityProperty, a);
            _dialogs.TryPop(out _);
            onClose?.Invoke();
        }
        layer.Tag = (Action)Close;
        if (closeOnBackdrop) backdrop.MouseLeftButtonDown += (_, _) => Close();
        _overlay.Children.Add(layer);
        _overlay.Visibility = Visibility.Visible;
        _dialogs.Push(layer);
        layer.Opacity = 0;
        layer.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(170)));
        var st = new ScaleTransform(0.94, 0.94);
        box.RenderTransformOrigin = new Point(0.5, 0.5);
        box.RenderTransform = st;
        var ease = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.3 };
        var sx = new DoubleAnimation(1, TimeSpan.FromMilliseconds(240)) { EasingFunction = ease };
        // После анимации убираем масштаб совсем — текст встаёт ровно по пикселям и не мылится
        sx.Completed += (_, _) => box.RenderTransform = Transform.Identity;
        st.BeginAnimation(ScaleTransform.ScaleXProperty, sx);
        st.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(240)) { EasingFunction = ease });
        return Close;
    }

    /// <summary>Плавное появление со сдвигом; по окончании сдвиг снимается, чтобы текст был чётким.</summary>
    static void FadeInCrisp(UIElement el, double ms, double dy)
    {
        el.Opacity = 1;
        var tt = new TranslateTransform(0, dy);
        el.RenderTransform = tt;
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        var a = new DoubleAnimation(0, TimeSpan.FromMilliseconds(ms)) { EasingFunction = ease };
        a.Completed += (_, _) => el.RenderTransform = Transform.Identity;
        el.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(ms)) { EasingFunction = ease, FillBehavior = FillBehavior.Stop });
        tt.BeginAnimation(TranslateTransform.YProperty, a);
    }

    public bool CloseTopDialog()
    {
        if (_dialogs.Count == 0) return false;
        if (_dialogs.Peek().Tag is Action a) a();
        return true;
    }

    // ---------------- Перетаскивание песен в плейлисты ----------------

    public const string DragFormat = "Veylune.Tracks";

    public void StartTrackDrag(DependencyObject source, IList<Track> tracks)
    {
        if (tracks.Count == 0) return;
        BuildDropDock(tracks);
        _dropDock.Visibility = Visibility.Visible;
        Ui.FadeIn(_dropDock, 180, 0);
        try
        {
            var data = new DataObject(DragFormat, tracks.Select(t => t.Id).ToArray());
            DragDrop.DoDragDrop(source, data, DragDropEffects.Copy | DragDropEffects.Move);
        }
        finally { _dropDock.Visibility = Visibility.Collapsed; }
    }

    public static List<Track> DraggedTracks(IDataObject data) =>
        data.GetDataPresent(DragFormat) && data.GetData(DragFormat) is string[] ids ? ids.Select(Library.Get).Where(t => t is not null).Cast<Track>().ToList() : [];

    void BuildDropDock(IList<Track> tracks)
    {
        _dropDock.Children.Clear();
        var sp = new StackPanel();
        sp.Children.Add(Ui.Text(L.T("Перетащите в плейлист"), 14, "Text", FontWeights.SemiBold, margin: new Thickness(4, 0, 0, 4)));
        sp.Children.Add(Ui.Text(tracks.Count == 1 ? tracks[0].Title : L.Songs(tracks.Count), 12, "TextDim", margin: new Thickness(4, 0, 0, 10)));
        FrameworkElement Target(string glyph, string name, Action<List<Track>> drop)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.Children.Add(Ui.Icon(glyph, 15, "AccentFg"));
            var t = Ui.Text(name, 13.5, margin: new Thickness(10, 0, 0, 0));
            Grid.SetColumn(t, 1);
            g.Children.Add(t);
            var b = new Border { Background = Theme.B("Surface"), BorderBrush = Theme.B("Border"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Padding = new Thickness(12, 10, 12, 10), Margin = new Thickness(0, 0, 0, 6), Child = g, AllowDrop = true };
            b.DragEnter += (_, _) => { b.Background = Theme.B("AccentSoft2"); b.BorderBrush = Theme.B("Accent"); };
            b.DragLeave += (_, _) => { b.Background = Theme.B("Surface"); b.BorderBrush = Theme.B("Border"); };
            b.DragOver += (_, e) => { e.Effects = DragDropEffects.Copy; e.Handled = true; };
            b.Drop += (_, e) => { var list = DraggedTracks(e.Data); if (list.Count > 0) drop(list); e.Handled = true; };
            return b;
        }
        sp.Children.Add(Target(G.HeartFill, L.T("Любимое"), list =>
        {
            foreach (var t in list) if (!t.Favorite) Library.SetFavorite(t, true);
            Toast(G.HeartFill, L.T("Добавлено в любимое"));
        }));
        foreach (var p in Library.Playlists)
            sp.Children.Add(Target(G.List, p.Name, list =>
            {
                var n = Library.AddToPlaylist(p, list);
                Toast(G.Check, n > 0 ? L.F("Добавлено в «{0}»: {1}", p.Name, L.Songs(n)) : L.T("Эти песни уже есть в плейлисте"));
            }));
        sp.Children.Add(Target(G.Add, L.T("Новый плейлист…"), async list =>
        {
            var name = await Dialogs.Input(L.T("Новый плейлист"), L.T("Название плейлиста"), "");
            if (string.IsNullOrWhiteSpace(name)) return;
            var p = Library.CreatePlaylist(name);
            Library.AddToPlaylist(p, list);
            Toast(G.Check, L.F("Плейлист «{0}» создан", p.Name));
        }));
        var panel = new Border
        {
            Background = Theme.B("Popup"), BorderBrush = Theme.B("AccentSoft2"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(20), Padding = new Thickness(14),
            Child = new ScrollViewer { Content = sp, VerticalScrollBarVisibility = ScrollBarVisibility.Auto },
            VerticalAlignment = VerticalAlignment.Center,
        };
        _dropDock.Children.Add(Ui.WithShadow(panel, 30, 4, 0.5));
    }

    // ---------------- Файлы, перетащенные из проводника ----------------

    void OnFileDragEnter(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop)) _dropZone.Visibility = Visibility.Visible;
    }

    async void OnFileDrop(object sender, DragEventArgs e)
    {
        _dropZone.Visibility = Visibility.Collapsed;
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] items) return;
        var files = new List<string>();
        foreach (var i in items)
        {
            if (Directory.Exists(i))
                try { files.AddRange(Directory.EnumerateFiles(i, "*.*", SearchOption.AllDirectories).Where(Paths.IsAudio)); } catch { }
            else if (Paths.IsAudio(i)) files.Add(i);
        }
        await Import.AddWithProgress(files);
    }

    // ---------------- Клавиатура ----------------

    void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key == Key.F11) { ToggleFullscreen(); e.Handled = true; return; }
        if (key == Key.Escape)
        {
            if (CloseTopDialog()) { e.Handled = true; return; }
            if (_fullscreen) { ToggleFullscreen(); e.Handled = true; return; }
            if (_current is NowPlayingPage) { Back(); e.Handled = true; return; }
        }
        if (key == Key.F && Keyboard.Modifiers == ModifierKeys.Control) { FocusSearch(); e.Handled = true; return; }
        if (Hotkeys.CapturingKey) return;
        var typing = Keyboard.FocusedElement is TextBox;
        if (Hotkeys.HandleLocal(key, Keyboard.Modifiers, typing)) e.Handled = true;
    }

    // ---------------- Окно ----------------

    void RestoreBounds_()
    {
        var s = Settings.Current;
        var wa = SystemParameters.WorkArea;
        if (s.WindowWidth >= MinWidth && s.WindowHeight >= MinHeight && !double.IsNaN(s.WindowLeft) &&
            s.WindowLeft > SystemParameters.VirtualScreenLeft - 50 && s.WindowTop > SystemParameters.VirtualScreenTop - 50 &&
            s.WindowLeft < SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - 100)
        {
            Width = s.WindowWidth; Height = s.WindowHeight; Left = s.WindowLeft; Top = s.WindowTop;
            WindowStartupLocation = WindowStartupLocation.Manual;
            if (s.WindowMaximized) WindowState = WindowState.Maximized;
        }
        else
        {
            // Полуразвёрнутое вертикальное окно
            Height = Math.Round(Math.Min(wa.Height * 0.9, 1000));
            Width = Math.Round(Math.Max(MinWidth, Height * 0.66));
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }
    }

    void SaveBounds()
    {
        var s = Settings.Current;
        s.WindowMaximized = WindowState == WindowState.Maximized && !_fullscreen;
        var r = RestoreBounds;
        if (r.Width > 0 && r.Height > 0 && !double.IsInfinity(r.Width))
        {
            s.WindowWidth = r.Width; s.WindowHeight = r.Height; s.WindowLeft = r.Left; s.WindowTop = r.Top;
        }
        Settings.SaveNow();
    }

    /// <summary>Плавное масштабирование интерфейса под размер окна.</summary>
    void UpdateScale()
    {
        var w = ActualWidth; var h = ActualHeight;
        if (w <= 0 || h <= 0) return;
        var s = Math.Clamp(Math.Min(w / 720.0, h / 1060.0), 0.7, 1.15);
        // Для широких окон масштаб растёт мягче, чтобы помещалось больше карточек
        if (w > h * 1.1) s = Math.Clamp(Math.Min(h / 1000.0, w / 1300.0), 0.75, 1.15);
        // Базовый размер чуть крупнее компактного; пользователь может увеличить его в настройках
        s *= 1.166 * Math.Clamp(Settings.Current.UiZoom, 0.8, 1.8);
        _scale.ScaleX = _scale.ScaleY = s;
    }

    public double UiScale => _scale.ScaleX;

    /// <summary>Применить новый размер интерфейса (настройка «Размер интерфейса»).</summary>
    public void ApplyZoom() => UpdateScale();

    void ToggleMaximize()
    {
        if (_fullscreen) { ToggleFullscreen(); return; }
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    }

    public void ToggleFullscreen()
    {
        if (!_fullscreen)
        {
            _stateBeforeFull = WindowState;
            _fullscreen = true;
            if (WindowState == WindowState.Maximized) WindowState = WindowState.Normal;
            WindowState = WindowState.Maximized;
            Toast(G.FullScreen, L.T("Полноэкранный режим — F11 или Esc для выхода"));
        }
        else
        {
            _fullscreen = false;
            WindowState = WindowState.Normal;
            if (_stateBeforeFull == WindowState.Maximized) WindowState = WindowState.Maximized;
        }
        UpdateMaxButton();
    }

    void UpdateMaxButton()
    {
        _maxBtn.Content = WindowState == WindowState.Maximized ? G.Restore : G.Max;
        _maxBtn.ToolTip = WindowState == WindowState.Maximized ? L.T("Свернуть в окно") : L.T("Развернуть");
        UpdateFrameColor();
    }

    WinterDecor? _winter;

    void ApplyBackground()
    {
        if (Theme.IsWinter && _winter == null)
        {
            _winter = new WinterDecor();
            Grid.SetColumn(_winter, 1);
            _scaled.Children.Insert(0, _winter);
        }
        else if (!Theme.IsWinter && _winter != null)
        {
            _scaled.Children.Remove(_winter);
            _winter = null;
        }
        if (Theme.BackgroundImage is { } img)
        {
            _bgImage.Source = img;
            _bgImage.Effect = Theme.BackgroundBlur > 0 ? new System.Windows.Media.Effects.BlurEffect { Radius = Theme.BackgroundBlur, KernelType = System.Windows.Media.Effects.KernelType.Gaussian } : null;
            _bgImage.Margin = new Thickness(-Theme.BackgroundBlur * 2);
            _bgImage.Visibility = Visibility.Visible;
            _bgDim.Opacity = Theme.BackgroundDim;
            _bgDim.Visibility = Visibility.Visible;
        }
        else
        {
            _bgImage.Source = null;
            _bgImage.Visibility = Visibility.Collapsed;
            _bgDim.Visibility = Visibility.Collapsed;
        }
    }

    // ---------------- Win32: скругление, рамка, развёртывание ----------------

    IntPtr _hwnd;

    void OnSourceInitialized(object? sender, EventArgs e)
    {
        _hwnd = new WindowInteropHelper(this).Handle;
        HwndSource.FromHwnd(_hwnd)?.AddHook(WndProc);
        var round = 2; // DWMWCP_ROUND
        DwmSetWindowAttribute(_hwnd, 33, ref round, sizeof(int));
        UpdateFrameColor();
        UpdateScale();
    }

    void UpdateFrameColor()
    {
        if (_hwnd == IntPtr.Zero) return;
        var c = Theme.Current.Border;
        var dark = Theme.Current.Light ? 0 : 1;
        DwmSetWindowAttribute(_hwnd, 20, ref dark, sizeof(int));
        var colorref = c.R | (c.G << 8) | (c.B << 16);
        if (WindowState == WindowState.Maximized) colorref = unchecked((int)0xFFFFFFFE); // без рамки
        DwmSetWindowAttribute(_hwnd, 34, ref colorref, sizeof(int));
    }

    IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == 0x0024) // WM_GETMINMAXINFO: развёрнутое окно — по рабочей области (или весь экран в режиме F11)
        {
            var mon = MonitorFromWindow(hwnd, 2);
            if (mon != IntPtr.Zero)
            {
                var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
                if (GetMonitorInfo(mon, ref mi))
                {
                    var mmi = Marshal.PtrToStructure<MINMAXINFO>(lParam);
                    var area = _fullscreen ? mi.rcMonitor : mi.rcWork;
                    mmi.ptMaxPosition.X = area.Left - mi.rcMonitor.Left;
                    mmi.ptMaxPosition.Y = area.Top - mi.rcMonitor.Top;
                    mmi.ptMaxSize.X = area.Right - area.Left;
                    mmi.ptMaxSize.Y = area.Bottom - area.Top;
                    var src = PresentationSource.FromVisual(this);
                    var dpi = src?.CompositionTarget?.TransformToDevice.M11 ?? 1;
                    mmi.ptMinTrackSize.X = (int)(MinWidth * dpi);
                    mmi.ptMinTrackSize.Y = (int)(MinHeight * dpi);
                    Marshal.StructureToPtr(mmi, lParam, true);
                    handled = true;
                }
            }
        }
        return IntPtr.Zero;
    }

    // ---------------- Закрытие ----------------

    public bool ReallyClose { get; set; }

    void OnClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        SaveBounds();
        if (!ReallyClose && Settings.Current.BackgroundMode)
        {
            // Фоновый режим: окно прячется, музыка продолжает играть, программа остаётся в трее
            e.Cancel = true;
            Hide();
            Tray.ShowHint();
            return;
        }
        App.ExitApp();
    }

    public void ShowFromTray()
    {
        Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
        Topmost = true; Topmost = false;
        Focus();
    }

    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr hwnd, int flags);
    [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

    [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] struct MINMAXINFO { public POINT ptReserved, ptMaxSize, ptMaxPosition, ptMinTrackSize, ptMaxTrackSize; }
    [StructLayout(LayoutKind.Sequential)] struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public int dwFlags; }
}
