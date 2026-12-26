using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace Veylune.UI;

/// <summary>
/// Виджет-островок: появляется сверху по центру экрана поверх всех окон (в том числе игр в оконном
/// и безрамочном режимах), не забирает фокус. Подсветка пульсирует в такт музыке в цветах темы.
/// </summary>
public sealed class Widget : Window
{
    static Widget? _instance;
    public static bool IsShown => _instance is { _visible: true };

    readonly Grid _cover = new() { Width = 38, Height = 38 };
    readonly TextBlock _title = Ui.Text("", 12.5, "Text", FontWeights.SemiBold);
    readonly TextBlock _artist = Ui.Text("", 10.5, "TextDim");
    readonly TransportBar _transport = new(0.5);
    readonly Border _glow, _pill, _ring;
    readonly ScaleTransform _glowScale = new(1, 1);
    readonly ScaleTransform _zoom = new(1, 1);
    readonly Grid _root = new();
    // Окно-рамка постоянного размера (под наибольший масштаб): островок внутри масштабируется RenderTransform.
    // Окно при изменении размера островка не двигается и не меняется — иначе островок дёргался.
    readonly Canvas _frame = new();
    readonly Grid _standard = new();
    readonly Button _close;
    readonly Button _list;
    readonly Grid _prog;
    WinterIsland? _tree;
    bool _winter;
    PremiumIsland? _premium;
    bool _usePremium;
    double? _zoomTarget;
    TimeSpan? _zoomFrame;

    // Полоса воспроизведения: клик/перетаскивание — перемотка
    readonly Border _progress = new() { Height = 3, CornerRadius = new CornerRadius(2), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Background = Theme.AccentGrad };
    readonly Border _progressBack = new() { Height = 3, CornerRadius = new CornerRadius(2), VerticalAlignment = VerticalAlignment.Center, Background = Theme.B("Border") };
    readonly Grid _progressHost = new() { Height = 14, Background = Brushes.Transparent, Cursor = Cursors.Hand };
    readonly TranslateTransform _knobOffset = new();
    readonly Border _knob = new()
    {
        Width = 7, Height = 7, CornerRadius = new CornerRadius(4), Background = Theme.B("Text"),
        HorizontalAlignment = HorizontalAlignment.Left, IsHitTestVisible = false, Visibility = Visibility.Collapsed
    };
    readonly TextBlock _pos = Ui.Text("0:00", 9.5, "TextDim");
    readonly TextBlock _dur = Ui.Text("0:00", 9.5, "TextDim");
    bool _seeking;
    double _seekValue;

    // Подсказка под кнопкой (обычные всплывающие подсказки уходили под островок и обрезались)
    readonly Canvas _tipLayer = new() { IsHitTestVisible = false, ClipToBounds = false };
    readonly Border _tip = new() { CornerRadius = new CornerRadius(7), Padding = new Thickness(8, 2, 8, 3), Background = Theme.B("Popup"), BorderBrush = Theme.B("Border"), BorderThickness = new Thickness(1), Visibility = Visibility.Collapsed };
    readonly TextBlock _tipText = Ui.Text("", 10.5, "Text");
    FrameworkElement? _tipTarget;

    readonly DispatcherTimer _topmost, _autoHide;
    bool _visible;
    double _pulse, _avg = 0.05;
    TimeSpan? _lastRender;
    readonly Image _bg = new() { Stretch = Stretch.UniformToFill, Opacity = 0.35 };

    // Вытянутая по горизонтали карточка, углы скруглены как у панелей программы (раньше — круглые концы «пилюли»)
    const double W = 450, H = 118, TipSpace = 26, R = 20;
    const double PremiumBaseZoom = 0.85;

    Widget()
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        ResizeMode = ResizeMode.NoResize;
        FontFamily = Theme.Font;
        Title = "Veylune Widget";

        _root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(H) });
        _root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(TipSpace) });
        var island = _standard;
        _root.Children.Add(island);

        // Свечение под островком
        _glow = new Border
        {
            Margin = new Thickness(46, 26, 46, 22), CornerRadius = new CornerRadius(R), Background = Theme.AccentGrad,
            Effect = new System.Windows.Media.Effects.BlurEffect { Radius = 24 }, Opacity = 0.5,
            RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = _glowScale,
        };
        island.Children.Add(_glow);

        _pill = new Border
        {
            Margin = new Thickness(30, 22, 30, 20), CornerRadius = new CornerRadius(R), Background = Theme.B("Popup"),
            BorderBrush = Theme.B("AccentSoft2"), BorderThickness = new Thickness(1.2), ClipToBounds = true,
        };
        var inner = new Grid();
        Ui.RoundClip(inner, R - 1);
        inner.RowDefinitions.Add(new RowDefinition()); // обложка, название, кнопки
        inner.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // время
        Grid.SetRowSpan(_bg, 2);
        inner.Children.Add(_bg);
        _ring = new Border { CornerRadius = new CornerRadius(R), BorderThickness = new Thickness(1.6), BorderBrush = Theme.AccentGrad, Opacity = 0 };
        var content = new Grid { Margin = new Thickness(12, 4, 10, 0) };
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        content.ColumnDefinitions.Add(new ColumnDefinition());
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _cover.VerticalAlignment = VerticalAlignment.Center;
        _cover.Cursor = Cursors.Hand;
        content.Children.Add(_cover);
        var names = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(9, 0, 6, 0) };
        names.Children.Add(_title); names.Children.Add(_artist);
        Grid.SetColumn(names, 1);
        content.Children.Add(names);
        Grid.SetColumn(_transport, 2);
        content.Children.Add(_transport);
        var list = _list = Ui.IconButton(G.List, L.T("Открыть список песен"), () => { App.ShowMain(); MainWindow.Instance.GoRoot("songs"); }, 26, 12);
        list.VerticalAlignment = VerticalAlignment.Center;
        list.Margin = new Thickness(2, 0, 0, 0);
        Grid.SetColumn(list, 3);
        content.Children.Add(list);
        inner.Children.Add(content);

        // Время и полоса воспроизведения
        var prog = _prog = new Grid { Margin = new Thickness(16, 0, 16, 4) };
        prog.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        prog.ColumnDefinitions.Add(new ColumnDefinition());
        prog.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _pos.VerticalAlignment = _dur.VerticalAlignment = VerticalAlignment.Center;
        _pos.Margin = new Thickness(0, 0, 7, 1);
        _dur.Margin = new Thickness(7, 0, 0, 1);
        prog.Children.Add(_pos);
        _progressHost.Children.Add(_progressBack);
        _progressHost.Children.Add(_progress);
        _knob.RenderTransform = _knobOffset;
        _progressHost.Children.Add(_knob);
        Grid.SetColumn(_progressHost, 1);
        prog.Children.Add(_progressHost);
        Grid.SetColumn(_dur, 2);
        prog.Children.Add(_dur);
        Grid.SetRow(prog, 1);
        inner.Children.Add(prog);
        _progressHost.MouseEnter += (_, _) => _progress.Height = _progressBack.Height = 5;
        _progressHost.MouseLeave += (_, _) => { if (!_seeking) _progress.Height = _progressBack.Height = 3; };
        _progressHost.MouseLeftButtonDown += (_, e) =>
        {
            if (Player.Current is null || Player.Duration <= 0 || !_progressHost.CaptureMouse()) return;
            _seeking = true;
            SeekPreview(e);
            e.Handled = true;
        };
        _progressHost.MouseMove += (_, e) => { if (_seeking) SeekPreview(e); };
        _progressHost.MouseLeftButtonUp += (_, e) =>
        {
            if (!_seeking) return;
            SeekPreview(e);
            EndSeek();
            e.Handled = true;
        };
        _progressHost.LostMouseCapture += (_, _) => EndSeek();

        _pill.Child = inner;
        island.Children.Add(_pill);
        island.Children.Add(new Border { Margin = _pill.Margin, Child = _ring, IsHitTestVisible = false });

        // Скрыть виджет — маленький крестик при наведении
        _close = Ui.IconButton(G.Close, L.T("Скрыть виджет"), () => HideWidget(), 20, 7, "TextDim");
        _close.Background = Theme.B("Popup");
        _close.HorizontalAlignment = HorizontalAlignment.Right; _close.VerticalAlignment = VerticalAlignment.Top;
        _close.Margin = new Thickness(0, 14, 22, 0);
        _close.Visibility = Visibility.Hidden;
        island.Children.Add(_close);
        MouseEnter += (_, _) => { if (!_winter) _close.Visibility = Visibility.Visible; _autoHide!.Stop(); };
        MouseLeave += (_, _) => { _close.Visibility = Visibility.Hidden; HideTip(); RestartAutoHide(); };

        // Подсказки
        _tip.Child = _tipText;
        _tipLayer.Children.Add(_tip);
        Grid.SetRowSpan(_tipLayer, 2);
        _root.Children.Add(_tipLayer);
        _root.AddHandler(ToolTipOpeningEvent, new ToolTipEventHandler(OnTipOpening));

        // Перетаскивание островка мышью; двойной клик — вернуть в центр
        island.MouseLeftButtonDown += (_, e) =>
        {
            if (Dialogs.FindParent<ButtonBase>(e.OriginalSource as DependencyObject) is not null || _cover.IsMouseOver || _progressHost.IsMouseOver) return;
            if (e.ClickCount == 2) { PlaceDefault(); return; }
            try { DragMove(); } catch { }
        };
        _cover.MouseLeftButtonUp += (_, _) => { App.ShowMain(); MainWindow.Instance.OpenNowPlaying(); };

        DisableSystemTips(_root);
        _root.Width = W;
        _root.Height = H + TipSpace;
        _root.RenderTransform = _zoom;
        _root.RenderTransformOrigin = new Point(0.5, 0);
        _frame.Children.Add(_root);
        Content = _frame;
        Opacity = 0;
        SetZoom(Settings.Current.WidgetZoom);

        _topmost = new DispatcherTimer(TimeSpan.FromSeconds(1.5), DispatcherPriority.Background, (_, _) => KeepOnTop(), Dispatcher);
        _autoHide = new DispatcherTimer(TimeSpan.FromSeconds(6), DispatcherPriority.Normal, (_, _) => { _autoHide!.Stop(); if (!IsMouseOver) HideWidget(); }, Dispatcher);

        SourceInitialized += (_, _) =>
        {
            var h = new WindowInteropHelper(this).Handle;
            var ex = GetWindowLong(h, -20);
            SetWindowLong(h, -20, ex | 0x08000000 | 0x80); // WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW
        };
        RefreshBg();
        Refresh();
        Player.TrackChanged += Refresh;
        Player.StateChanged += OnState;
        Player.ModeChanged += OnModes;
        Theme.BackgroundChanged += RefreshBg;
        L.Changed += Refresh;
        Closed += (_, _) =>
        {
            Player.TrackChanged -= Refresh;
            Player.StateChanged -= OnState;
            Player.ModeChanged -= OnModes;
            Theme.BackgroundChanged -= RefreshBg;
            L.Changed -= Refresh;
            CompositionTarget.Rendering -= OnRender;
            _topmost.Stop(); _autoHide.Stop();
        };
    }

    void OnState()
    {
        _transport.RefreshPlay();
        if (_usePremium) _premium!.RefreshPlay();
    }

    void OnModes()
    {
        _transport.Refresh();
        if (_usePremium) _premium!.RefreshShuffle();
    }

    double BaseWidth => _usePremium ? PremiumIsland.IslandWidth : W;
    double BaseHeight => _usePremium ? PremiumIsland.IslandHeight : H;

    /// <summary>Итоговый масштаб островка с учётом базового размера премиального островка и размера экрана.</summary>
    double ClampZoom(double z)
    {
        z = Math.Clamp(z, 0.8, 2);
        if (_usePremium) z *= PremiumBaseZoom;
        var wa = SystemParameters.WorkArea;
        return Math.Min(z, Math.Min(wa.Width / BaseWidth, wa.Height / (BaseHeight + TipSpace)));
    }

    void SetZoom(double z, bool smooth = false)
    {
        z = ClampZoom(z);
        var frame = ClampZoom(2);
        if (double.IsNaN(Width) || Math.Abs(Width - BaseWidth * frame) > 0.5 || Math.Abs(Height - (BaseHeight + TipSpace) * frame) > 0.5) ResizeFrame(frame);
        if (smooth && _visible)
        {
            if (_zoomTarget is null)
            {
                if (Math.Abs(_zoom.ScaleX - z) < 0.0005) return;
                _zoomFrame = null;
                TextOptions.SetTextHintingMode(_root, TextHintingMode.Animated);
            }
            _zoomTarget = z;
            return;
        }

        _zoomTarget = null;
        _zoom.ScaleX = _zoom.ScaleY = z;
        TextOptions.SetTextHintingMode(_root, TextHintingMode.Auto);
    }

    /// <summary>
    /// Размер окна-рамки под масштаб <paramref name="zoom"/>; центр островка на экране не сдвигается.
    /// Вызывается только при создании и смене вида островка (обычный / премиальный), не во время изменения размера.
    /// </summary>
    void ResizeFrame(double zoom)
    {
        var width = BaseWidth * zoom;
        var height = (BaseHeight + TipSpace) * zoom;
        var center = Left + Width / 2;
        Width = width;
        Height = height;
        Canvas.SetLeft(_root, (width - BaseWidth) / 2);
        if (!double.IsNaN(center) && IsVisible) Left = center - width / 2;
    }

    void AnimateZoom(TimeSpan renderingTime)
    {
        if (_zoomTarget is not { } target || _zoomFrame == renderingTime) return;
        var elapsed = _zoomFrame is { } previous ? Math.Clamp((renderingTime - previous).TotalSeconds, 0, 0.1) : 1.0 / 60;
        _zoomFrame = renderingTime;
        // События мыши только обновляют цель; масштаб плавно догоняет её один раз за кадр.
        var next = target + (_zoom.ScaleX - target) * Math.Exp(-elapsed / 0.06);
        if (Math.Abs(target - next) < 0.0005)
        {
            next = target;
            _zoomTarget = null;
            TextOptions.SetTextHintingMode(_root, TextHintingMode.Auto);
        }
        _zoom.ScaleX = _zoom.ScaleY = next;
    }

    /// <summary>Только для проверки: видимая ширина островка и его центр на экране (логические единицы).</summary>
    internal static (double Width, double Center, double WindowWidth) DevIslandBounds =>
        _instance is { } w ? (w.BaseWidth * w._zoom.ScaleX, w.Left + Canvas.GetLeft(w._root) + w.BaseWidth / 2, w.Width) : default;

    // ---------------- Перемотка ----------------

    double FracAt(MouseEventArgs e) => _progressHost.ActualWidth > 0 ? Math.Clamp(e.GetPosition(_progressHost).X / _progressHost.ActualWidth, 0, 1) : 0;

    void SeekPreview(MouseEventArgs e)
    {
        _seekValue = FracAt(e) * Player.Duration;
        _pos.Text = Fmt.Time(_seekValue);
    }

    void EndSeek()
    {
        if (!_seeking) return;
        _seeking = false;
        if (_progressHost.IsMouseCaptured) _progressHost.ReleaseMouseCapture();
        if (!_progressHost.IsMouseOver) _progress.Height = _progressBack.Height = 3;
        Player.Position = _seekValue;
    }

    // ---------------- Подсказки ----------------

    // Системные подсказки в виджете отключены совсем (они открывались под островком и обрезались),
    // вместо них — своя подпись под кнопкой: какая кнопка под мышью, проверяется на каждом кадре.
    void OnTipOpening(object sender, ToolTipEventArgs e) => e.Handled = true;

    static void DisableSystemTips(DependencyObject root)
    {
        if (root is FrameworkElement fe) ToolTipService.SetIsEnabled(fe, false);
        foreach (var c in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>()) DisableSystemTips(c);
    }

    FrameworkElement? _hover;
    long _hoverSince;

    void TrackHover()
    {
        if (_tipForced) { UpdateTip(); return; }
        FrameworkElement? fe = null;
        if (IsMouseOver)
            for (var d = Mouse.DirectlyOver as DependencyObject; d is not null; d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d))
                if (d is FrameworkElement f && f.ToolTip is string) { fe = f; break; }
        if (fe is not null && Window.GetWindow(fe) != this) fe = null;
        if (fe != _hover)
        {
            _hover = fe;
            _hoverSince = Environment.TickCount64;
            if (fe is null) { HideTip(); return; }
            // Подсказка уже видна — сразу переносим её на новую кнопку
            if (_tipTarget is not null) { _tipTarget = fe; UpdateTip(); }
            return;
        }
        if (fe is not null && _tipTarget != fe && Environment.TickCount64 - _hoverSince > 350) _tipTarget = fe;
        if (_tipTarget is not null) UpdateTip();
    }

    bool _tipForced; // только для проверки (DevTour)

    /// <summary>Только для проверки: показать подсказку кнопки «играть/пауза» без наведения мыши.</summary>
    internal static void DevShowTip()
    {
        if (_instance is null) return;
        var play = _instance._transport.Children.OfType<Button>().FirstOrDefault(b => b.ToolTip is string t && t == L.T("Следующая"));
        if (play is null) return;
        _instance._tipForced = true;
        _instance._tipTarget = play;
        _instance.UpdateTip();
    }

    void UpdateTip()
    {
        if (_tipTarget is not { } fe || (!fe.IsMouseOver && !_tipForced) || fe.ToolTip is not string text) { HideTip(); return; }
        if (_tipText.Text != text) _tipText.Text = text;
        _tip.Visibility = Visibility.Visible;
        _tip.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var w = _tip.DesiredSize.Width;
        Point p;
        try { p = fe.TranslatePoint(new Point(fe.ActualWidth / 2, fe.ActualHeight), _root); } catch { HideTip(); return; }
        // Под кнопкой (ниже островка), не выходя за края окна
        var top = Math.Max(p.Y + 4, _usePremium ? BaseHeight : BaseHeight - 20);
        Canvas.SetLeft(_tip, Math.Clamp(p.X - w / 2, 4, Math.Max(4, BaseWidth - w - 4)));
        Canvas.SetTop(_tip, Math.Min(top, BaseHeight + TipSpace - _tip.DesiredSize.Height - 1));
    }

    void HideTip()
    {
        _tipForced = false;
        _tipTarget = null;
        _tip.Visibility = Visibility.Collapsed;
    }

    void RefreshBg()
    {
        if (_winter != Theme.IsWinter) SetWinter(Theme.IsWinter);
        _bg.Source = Theme.BackgroundImage;
        _bg.Effect = Theme.BackgroundImage is null ? null : new System.Windows.Media.Effects.BlurEffect { Radius = 18 };
        var exclusive = Theme.Active.Id == Theme.PremiumMonoId;
        if (exclusive == _usePremium) return;

        if (exclusive && _premium is null)
        {
            _premium = new PremiumIsland(() => { App.ShowMain(); MainWindow.Instance.OpenNowPlaying(); });
            _premium.MouseLeftButtonDown += (_, e) =>
            {
                var source = e.OriginalSource as DependencyObject;
                if (Dialogs.FindParent<ButtonBase>(source) is not null || Dialogs.FindParent<Slider>(source) is not null) return;
                if (e.ClickCount == 2) { PlaceDefault(); return; }
                try { DragMove(); } catch { }
            };
            DisableSystemTips(_premium);
            _root.Children.Insert(1, _premium);
        }

        _usePremium = exclusive;
        _standard.Visibility = exclusive ? Visibility.Collapsed : Visibility.Visible;
        _premium!.Visibility = exclusive ? Visibility.Visible : Visibility.Collapsed;
        _premium.ResetDrawer();
        if (exclusive) _premium.RefreshTrack();
        _root.RowDefinitions[0].Height = new GridLength(BaseHeight);
        _root.Width = BaseWidth;
        _root.Height = BaseHeight + TipSpace;
        _hover = null;
        HideTip();
        SetZoom(Settings.Current.WidgetZoom);
    }

    // У ёлки тот же плеер, события и ползунок. Полоса короче, чтобы оставить место для верхушки.
    void SetWinter(bool winter)
    {
        _winter = winter;
        if (_tree is null) _standard.Children.Insert(1, _tree = new WinterIsland());
        _tree.Visibility = winter ? Visibility.Visible : Visibility.Collapsed;
        _close.Visibility = !winter && IsMouseOver ? Visibility.Visible : Visibility.Hidden;
        _pill.Background = winter ? null : Theme.B("Popup");
        _pill.BorderBrush = winter ? null : Theme.B("AccentSoft2");
        _pill.Margin = winter ? new Thickness(56, 30, 63, 31) : new Thickness(30, 22, 30, 20);
        _prog.Margin = winter ? new Thickness(16, 0, 171, 4) : new Thickness(16, 0, 16, 4);
        _transport.RenderTransform = _list.RenderTransform = winter ? new TranslateTransform(0, 7) : Transform.Identity;
        _ring.Visibility = _bg.Visibility = winter ? Visibility.Collapsed : Visibility.Visible;
        _knob.Visibility = winter ? Visibility.Visible : Visibility.Collapsed;
        _progressBack.Background = Theme.B(winter ? "AccentSoft2" : "Border");
        HideTip();
    }

    void Refresh()
    {
        var t = Player.Current;
        _cover.Children.Clear();
        if (t is null)
        {
            _cover.Children.Add(Ui.Cover(38, 10, glyph: G.Note));
            _title.Text = L.T("Ничего не играет");
            _artist.Text = L.T("Нажмите ▶, чтобы включить последнюю песню");
        }
        else
        {
            _cover.Children.Add(Ui.Cover(38, 10, t));
            _title.Text = t.Title;
            _artist.Text = t.ArtistText;
        }
        _transport.Refresh();
        _list.ToolTip = L.T("Открыть список песен");
        _close.ToolTip = L.T("Скрыть виджет");
        System.Windows.Automation.AutomationProperties.SetName(_close, (string)_close.ToolTip);
        if (_usePremium) _premium!.RefreshTrack();
        if (Settings.Current.WidgetAutoHide && _visible) RestartAutoHide();
    }

    void PlaceDefault()
    {
        var wa = SystemParameters.WorkArea;
        Left = wa.Left + (wa.Width - Width) / 2;
        Top = 0;
    }

    void KeepOnTop()
    {
        var h = new WindowInteropHelper(this).Handle;
        if (h != IntPtr.Zero) SetWindowPos(h, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010); // HWND_TOPMOST, NOSIZE|NOMOVE|NOACTIVATE
    }

    void OnRender(object? sender, EventArgs e)
    {
        if (e is not RenderingEventArgs frame || _lastRender == frame.RenderingTime) return;
        var time = frame.RenderingTime;
        var frames = _lastRender is { } last ? Math.Clamp((time - last).TotalSeconds * 60, 0, 6) : 1;
        _lastRender = time;
        AnimateZoom(time);
        TrackHover();
        if (_usePremium)
        {
            _premium!.RenderFrame(time, frames);
            return;
        }

        // Свет «дышит» в такт басам: сравниваем текущую энергию со средней (можно выключить в настройках)
        if (Settings.Current.WidgetGlow)
        {
            _glow.Visibility = _winter ? Visibility.Collapsed : Visibility.Visible;
            var bass = Player.IsPlaying ? Player.BassLevel : 0;
            _avg += (bass - _avg) * (1 - Math.Pow(0.98, frames));
            var beat = Math.Clamp((bass - _avg * 1.05) / Math.Max(0.02, _avg), 0, 1.6);
            var target = Player.IsPlaying ? 0.35 + Math.Min(0.6, bass * 2.2) + beat * 0.25 : 0.25;
            _pulse += (target - _pulse) * (1 - Math.Pow(target > _pulse ? 0.55 : 0.88, frames));
            _glow.Opacity = Math.Clamp(_pulse, 0.15, 1);
            var s = 1 + Math.Clamp(_pulse - 0.35, 0, 0.8) * 0.12;
            _glowScale.ScaleX = s; _glowScale.ScaleY = 1 + (s - 1) * 1.6;
            _ring.Opacity = Math.Clamp((_pulse - 0.45) * 1.4, 0, 0.9);
            if (_winter) _tree!.Illuminate(time.TotalSeconds, _ring.Opacity);
        }
        else
        {
            if (_glow.Visibility != Visibility.Collapsed) _glow.Visibility = Visibility.Collapsed;
            _ring.Opacity = 0;
            if (_winter) _tree!.Illuminate(0, 0);
        }

        var d = Player.Duration;
        var pos = _seeking ? _seekValue : Player.Position;
        _progress.Width = d > 0 && _progressHost.ActualWidth > 0 ? _progressHost.ActualWidth * Math.Clamp(pos / d, 0, 1) : 0;
        if (_winter) _knobOffset.X = _progress.Width - _knob.Width / 2;
        if (!_seeking)
        {
            var pt = Player.Current is null ? "0:00" : Fmt.Time(pos);
            if (_pos.Text != pt) _pos.Text = pt;
        }
        var dt = Player.Current is null ? "0:00" : Fmt.Time(d);
        if (_dur.Text != dt) _dur.Text = dt;
    }

    void ShowWidget()
    {
        if (_visible) return;
        _visible = true;
        if (!IsVisible)
        {
            if (_zoomTarget is not null) SetZoom(Settings.Current.WidgetZoom);
            PlaceDefault();
            Show();
        }
        var targetTop = Top < 0 ? 0 : Top;
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        BeginAnimation(TopProperty, new DoubleAnimation(targetTop - 40, targetTop, TimeSpan.FromMilliseconds(320)) { EasingFunction = ease, FillBehavior = FillBehavior.Stop });
        Top = targetTop;
        BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(260)));
        CompositionTarget.Rendering -= OnRender;
        CompositionTarget.Rendering += OnRender;
        _topmost.Start();
        KeepOnTop();
        RestartAutoHide();
    }

    void HideWidget(bool immediately = false)
    {
        if (!_visible) return;
        _visible = false;
        _premium?.ResetDrawer();
        HideTip();
        _topmost.Stop(); _autoHide.Stop();
        if (immediately)
        {
            BeginAnimation(OpacityProperty, null);
            FinishHide();
            return;
        }
        var a = new DoubleAnimation(0, TimeSpan.FromMilliseconds(220));
        a.Completed += (_, _) => FinishHide();
        BeginAnimation(OpacityProperty, a);
    }

    void FinishHide()
    {
        if (_visible) return;
        CompositionTarget.Rendering -= OnRender;
        Hide();
    }

    void RestartAutoHide()
    {
        _autoHide.Stop();
        if (Settings.Current.WidgetAutoHide && _visible) _autoHide.Start();
    }

    public static void Toggle() => Toggle(hideImmediately: false);

    /// <summary>Глобальная горячая клавиша скрывает окно сразу, даже поверх полноэкранной игры.</summary>
    public static void ToggleFromHotkey() => Toggle(hideImmediately: true);

    static void Toggle(bool hideImmediately)
    {
        if (_instance is { _visible: true } widget)
        {
            widget.HideWidget(hideImmediately);
            return;
        }
        if (!Settings.Current.WidgetEnabled)
        {
            if (MainWindow.Instance.IsVisible) MainWindow.Instance.Toast(G.Widget, L.T("Виджет выключен в настройках"));
            return;
        }
        _instance ??= new Widget();
        _instance.ShowWidget();
    }

    /// <summary>При смене песни горячей клавишей в режиме автоскрытия островок ненадолго появляется.</summary>
    public static void Peek()
    {
        if (!Settings.Current.WidgetEnabled || !Settings.Current.WidgetAutoHide) return;
        _instance ??= new Widget();
        _instance.ShowWidget();
    }

    /// <summary>
    /// Новый размер виджета применяется без пересоздания окна. <paramref name="show"/> — показать островок,
    /// чтобы было видно, как меняется размер (пока двигают ползунок в настройках).
    /// </summary>
    public static void ApplyZoom(bool show)
    {
        if (_instance is null && (!show || !Settings.Current.WidgetEnabled)) return;
        _instance ??= new Widget();
        _instance.SetZoom(Settings.Current.WidgetZoom, smooth: true);
        if (show && Settings.Current.WidgetEnabled)
        {
            if (!_instance._visible) _instance.ShowWidget();
            else _instance.RestartAutoHide();
        }
    }

    /// <summary>Пересоздать виджет с новым размером (если он был на экране — показать снова).</summary>
    public static void Resize()
    {
        var shown = IsShown;
        Close_();
        if (shown) Toggle();
    }

    public static void Close_()
    {
        if (_instance is null) return;
        _instance._visible = false;
        CompositionTarget.Rendering -= _instance.OnRender;
        _instance.Close();
        _instance = null;
    }

    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
    [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out NativeRect rect);

    [StructLayout(LayoutKind.Sequential)]
    struct NativeRect
    {
        public int Left, Top, Right, Bottom;
    }
}
