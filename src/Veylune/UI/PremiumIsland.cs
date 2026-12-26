using System.Windows.Automation;
using System.Windows.Data;
using System.Windows.Shapes;
using static Veylune.UI.Theme.PremiumWidget;

namespace Veylune.UI;

/// <summary>Прозрачный вертикальный островок эксклюзивной монохромной темы.</summary>
internal sealed class PremiumIsland : Canvas
{
    internal const double IslandWidth = 450, IslandHeight = 148;
    const double ProgressWidth = 206;
    const double MenuTravel = 84;

    readonly TextBlock _title = Label(15, FontWeights.SemiBold);
    readonly TextBlock _artist = Label(11, FontWeights.Normal);
    readonly ImageBrush _art = new() { Stretch = Stretch.UniformToFill };
    readonly Button _cover, _play, _previous, _next;
    readonly ToggleButton _menu, _shuffle;
    readonly System.Windows.Shapes.Path _playGlyph = Ui.PathIcon(P.Play, 12, Brushes.Black);
    readonly Slider _progress = new()
    {
        Width = ProgressWidth + 18, Height = 26, HorizontalAlignment = HorizontalAlignment.Center,
        Cursor = Cursors.Hand, SmallChange = 5, LargeChange = 10, Maximum = 1,
        Template = ProgressTemplate(),
    };
    readonly SliderDrag _progressDrag;
    readonly Border _progressFill = new() { Height = 4, CornerRadius = new CornerRadius(2), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
    readonly Canvas _drawer = new() { Width = MenuTravel, Height = 30, ClipToBounds = true };
    readonly StackPanel _extras = new() { Orientation = Orientation.Horizontal, Opacity = 0 };
    readonly TranslateTransform _slide = new(MenuTravel, 0);
    readonly Spectrum _spectrum = new();
    bool _updatingProgress;

    // Цвет островка под фон экрана: полосы-градиенты для текста и полос, точки — для кнопок
    readonly ScreenInk _ink = new();
    readonly List<(LinearGradientBrush Brush, int Row, double Alpha)> _gradients = new();
    readonly List<Spot> _spots = new();

    sealed class Spot(double x, int row)
    {
        internal readonly double X = x;
        internal readonly int Row = row;
        internal readonly SolidColorBrush Ink = new(Color.FromRgb(250, 250, 250)), Hover = new(Color.FromRgb(218, 218, 218)), Contrast = new(Color.FromRgb(16, 16, 16));
    }

    internal PremiumIsland(Action openTrack)
    {
        Width = IslandWidth;
        Height = IslandHeight;

        // Берём фон именно на высоте элемента, в том числе у соседних строк текста.
        static int Row(double y) => (int)(y * ScreenInk.Rows / IslandHeight);
        var controls = Row(105);
        // Круглые кнопки могут попасть в собственный снимок. Берём свободную полосу над ними.
        var buttonRow = Row(83);
        var coverSpot = AddSpot(225, Row(57));
        var controlsSpot = AddSpot(99, controls);
        _title.Foreground = Gradient(70, Row(64), 1);
        _artist.Foreground = Gradient(70, Row(81), 0.92);
        _progressFill.Background = Gradient(122, controls, 1);
        _spectrum.Ink = Gradient(117, Row(131), 1);

        var picture = new Grid { Width = 42, Height = 42 };
        var logo = (Border)Ui.Logo(33);
        logo.Background = coverSpot.Ink;
        var logoStyle = new Style(typeof(FrameworkElement));
        logoStyle.Setters.Add(new Setter(VisibilityProperty, Visibility.Hidden));
        var missingCover = new DataTrigger { Binding = new Binding(nameof(ImageBrush.ImageSource)) { Source = _art }, Value = null };
        missingCover.Setters.Add(new Setter(VisibilityProperty, Visibility.Visible));
        logoStyle.Triggers.Add(missingCover);
        logo.Style = logoStyle;
        picture.Children.Add(logo);
        picture.Children.Add(new Border { CornerRadius = new CornerRadius(8), Background = _art });
        picture.Children.Add(new Border { CornerRadius = new CornerRadius(8), BorderBrush = coverSpot.Ink, BorderThickness = new Thickness(1) });
        _cover = new Button { Style = Ui.S("Btn.Bare"), Focusable = true, Width = 42, Height = 42, Content = picture };
        _cover.Click += (_, _) => openTrack();
        Place(_cover, 204, 8);
        Place(_title, 70, 54);
        Place(_artist, 70, 74);

        _extras.RenderTransform = _slide;
        _extras.IsHitTestVisible = false;
        _extras.Visibility = Visibility.Hidden;
        var previousSpot = AddSpot(16.5, buttonRow);
        var nextSpot = AddSpot(44.5, buttonRow);
        var shuffleSpot = AddSpot(72.5, buttonRow);
        _previous = Disc(new Button(), Ui.PathIcon(P.Prev, 11, previousSpot.Contrast), 23, previousSpot);
        _next = Disc(new Button(), Ui.PathIcon(P.Next, 11, nextSpot.Contrast), 23, nextSpot);
        _shuffle = Disc(new ToggleButton(), Glyph(G.Shuffle, 11, shuffleSpot.Contrast), 23, shuffleSpot);
        foreach (var button in new ButtonBase[] { _previous, _next, _shuffle })
        {
            button.Margin = new Thickness(3, 3, 2, 0);
            _extras.Children.Add(button);
        }
        _previous.Click += (_, _) => Player.Previous(false);
        _next.Click += (_, _) => Player.Next();
        _shuffle.Click += (_, _) => Player.ToggleShuffle();
        _drawer.Children.Add(_extras);
        Place(_drawer, 2, 91);

        var hamburger = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        for (var i = 0; i < 3; i++)
            hamburger.Children.Add(new Border { Width = 16, Height = 2, CornerRadius = new CornerRadius(1), Background = controlsSpot.Ink, Margin = new Thickness(0, 1.3, 0, 1.3) });
        _menu = new ToggleButton { Style = Ui.S("Btn.Icon"), Width = 27, Height = 28, Focusable = true, Background = HitArea, Content = hamburger };
        _menu.Checked += (_, _) => SetDrawer(true);
        _menu.Unchecked += (_, _) => SetDrawer(false);
        Place(_menu, 86, 91);

        var rail = new Grid { Width = ProgressWidth, Height = 26, IsHitTestVisible = false };
        rail.Children.Add(new Border { Height = 4, CornerRadius = new CornerRadius(2), Background = Gradient(122, controls, 0.3), VerticalAlignment = VerticalAlignment.Center });
        rail.Children.Add(_progressFill);
        Place(rail, 122, 92);
        _progressDrag = new SliderDrag(_progress, value => { if (Player.Duration > 0) Player.Position = value; }, _ => UpdateProgressFill());
        _progress.ValueChanged += (_, _) =>
        {
            UpdateProgressFill();
            if (!_updatingProgress && !_progressDrag.IsDragging && Player.Duration > 0) Player.Position = _progress.Value;
        };
        Place(_progress, 113, 92);

        var playSpot = AddSpot(358.5, buttonRow);
        _playGlyph.Fill = _playGlyph.Stroke = playSpot.Contrast;
        _play = Disc(new Button(), _playGlyph, 29, playSpot);
        _play.Click += (_, _) => Player.TogglePlay();
        Place(_play, 344, 90.5);
        Place(_spectrum, 117, 115);
    }

    Spot AddSpot(double x, int row)
    {
        var spot = new Spot(x, row);
        _spots.Add(spot);
        return spot;
    }

    /// <summary>
    /// Кисть-полоса во всю ширину островка в координатах элемента, который стоит на <paramref name="x"/>:
    /// каждая часть текста или полосы берёт цвет того места экрана, над которым находится.
    /// </summary>
    LinearGradientBrush Gradient(double x, int row, double alpha)
    {
        var stops = new GradientStopCollection();
        for (var i = 0; i < ScreenInk.Columns; i++)
            stops.Add(new GradientStop(Color.FromArgb((byte)Math.Round(alpha * 255), 250, 250, 250), (i + 0.5) / ScreenInk.Columns));
        var brush = new LinearGradientBrush(stops)
        {
            MappingMode = BrushMappingMode.Absolute, StartPoint = new Point(-x, 0), EndPoint = new Point(IslandWidth - x, 0),
        };
        _gradients.Add((brush, row, alpha));
        return brush;
    }

    void ApplyInk()
    {
        foreach (var (brush, row, alpha) in _gradients)
            for (var i = 0; i < ScreenInk.Columns; i++)
                brush.GradientStops[i].Color = _ink.Ink(row, i).ToColor(alpha);
        foreach (var spot in _spots)
        {
            var x = spot.X / IslandWidth;
            var ink = _ink.InkAt(spot.Row, x);
            var contrast = _ink.ContrastAt(spot.Row, x);
            spot.Ink.Color = ink.ToColor();
            spot.Contrast.Color = contrast.ToColor();
            spot.Hover.Color = ScreenInk.Rgb.Lerp(ink, contrast, 0.14).ToColor();
        }
    }

    /// <summary>Область островка на экране (физические пиксели) для снимка фона.</summary>
    Int32Rect? ScreenArea()
    {
        if (PresentationSource.FromVisual(this) is null) return null;
        try
        {
            var a = PointToScreen(new Point(0, 0));
            var b = PointToScreen(new Point(IslandWidth, IslandHeight));
            return new Int32Rect((int)Math.Round(Math.Min(a.X, b.X)), (int)Math.Round(Math.Min(a.Y, b.Y)),
                (int)Math.Round(Math.Abs(b.X - a.X)), (int)Math.Round(Math.Abs(b.Y - a.Y)));
        }
        catch { return null; }
    }

    static ControlTemplate ProgressTemplate()
    {
        var hitArea = new FrameworkElementFactory(typeof(Border));
        hitArea.SetValue(Border.BackgroundProperty, HitArea);
        return new ControlTemplate(typeof(Slider)) { VisualTree = hitArea };
    }

    void Place(FrameworkElement element, double x, double y)
    {
        SetLeft(element, x);
        SetTop(element, y);
        Children.Add(element);
    }

    static TextBlock Label(double size, FontWeight weight) => new()
    {
        Width = 310, FontSize = size, FontWeight = weight, TextAlignment = TextAlignment.Center,
        TextTrimming = TextTrimming.CharacterEllipsis, Background = HitArea,
    };

    static TextBlock Glyph(string glyph, double size, Brush brush) => new()
    {
        Text = glyph, FontFamily = Theme.Icons, FontSize = size, Foreground = brush,
        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
    };

    static T Disc<T>(T button, FrameworkElement icon, double size, Spot spot) where T : ButtonBase
    {
        var face = new Ellipse { Fill = spot.Ink };
        var content = new Grid { Width = size, Height = size };
        content.Children.Add(face);
        content.Children.Add(icon);
        button.Style = Ui.S("Btn.Icon");
        button.Focusable = true;
        button.Width = button.Height = size;
        button.Content = content;
        void RefreshFace() => face.Fill = button.IsMouseOver || button.IsKeyboardFocused ? spot.Hover : spot.Ink;
        button.MouseEnter += (_, _) => RefreshFace();
        button.MouseLeave += (_, _) => RefreshFace();
        button.IsKeyboardFocusedChanged += (_, _) => RefreshFace();
        return button;
    }

    void SetDrawer(bool open)
    {
        _extras.Visibility = Visibility.Visible;
        _extras.IsHitTestVisible = open;
        _extras.IsEnabled = open;
        var duration = TimeSpan.FromMilliseconds(SystemParameters.ClientAreaAnimation ? 245 : 0);
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        _slide.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(open ? 0 : MenuTravel, duration) { EasingFunction = ease });
        var opacity = new DoubleAnimation(open ? 1 : 0, duration) { EasingFunction = ease };
        opacity.Completed += (_, _) => { if (_menu.IsChecked != true) _extras.Visibility = Visibility.Hidden; };
        _extras.BeginAnimation(OpacityProperty, opacity);
        LabelControl(_menu, open ? L.T("Скрыть дополнительные кнопки") : L.T("Показать дополнительные кнопки"));
    }

    internal void ResetDrawer() => _menu.IsChecked = false;

    static void LabelControl(FrameworkElement element, string text)
    {
        element.ToolTip = text;
        AutomationProperties.SetName(element, text);
    }

    internal void RefreshTrack()
    {
        var track = Player.Current;
        BindingOperations.ClearBinding(_art, ImageBrush.ImageSourceProperty);
        if (track is not null)
            BindingOperations.SetBinding(_art, ImageBrush.ImageSourceProperty, new Binding(nameof(Track.Thumb)) { Source = track });
        _title.Text = track?.Title ?? L.T("Ничего не играет");
        _artist.Text = track?.ArtistText ?? "";
        _cover.IsEnabled = track is not null;
        LabelControl(_cover, L.T("Сейчас играет"));
        LabelControl(_previous, L.T("Предыдущая"));
        LabelControl(_next, L.T("Следующая"));
        LabelControl(_progress, L.T("Позиция воспроизведения"));
        LabelControl(_menu, _menu.IsChecked == true ? L.T("Скрыть дополнительные кнопки") : L.T("Показать дополнительные кнопки"));
        RefreshPlay();
        RefreshShuffle();
        UpdateProgress();
    }

    internal void RefreshPlay()
    {
        var playing = Player.IsPlaying;
        var label = playing ? L.T("Пауза") : L.T("Играть");
        if (_play.ToolTip as string == label) return;
        _playGlyph.Data = Geometry.Parse(playing ? P.Pause : P.Play);
        _playGlyph.Width = playing ? 10 : 12;
        _playGlyph.Margin = playing ? new Thickness(0) : new Thickness(2, 0, 0, 0);
        LabelControl(_play, label);
    }

    internal void RefreshShuffle()
    {
        _shuffle.IsChecked = Player.Shuffle;
        ((Grid)_shuffle.Content).Children[1].Opacity = Player.Shuffle ? 1 : 0.48;
        LabelControl(_shuffle, Player.Shuffle ? L.T("Случайный порядок песен") : L.T("Песни по порядку"));
    }

    void UpdateProgress()
    {
        if (_progressDrag.IsDragging) return;
        var duration = Player.Current is not null ? Player.Duration : 0;
        _updatingProgress = true;
        try
        {
            _progress.IsEnabled = duration > 0;
            _progress.Maximum = Math.Max(0, duration);
            _progress.Value = duration > 0 ? Math.Clamp(Player.Position, 0, duration) : 0;
            UpdateProgressFill();
        }
        finally { _updatingProgress = false; }
    }

    void UpdateProgressFill() =>
        _progressFill.Width = _progress.Maximum > 0 ? ProgressWidth * (_progress.Value / _progress.Maximum) : 0;

    /// <summary>Только для проверки: цвет середины названия песни.</summary>
    internal Color DevPlayInk => ((SolidColorBrush)_playGlyph.Fill).Color;
    internal Color DevTitleInk => ((LinearGradientBrush)_title.Foreground).GradientStops[ScreenInk.Columns / 2].Color;

    internal void RenderFrame(TimeSpan time, double frames)
    {
        UpdateProgress();
        if (_ink.Update(time, ScreenArea, Settings.Current.WidgetAdaptiveInk)) ApplyInk();
        var playing = Player.IsPlaying;
        _spectrum.Update(playing ? Player.Level : 0, playing ? Player.BassLevel : 0, frames);
    }

    sealed class Spectrum : FrameworkElement
    {
        const int Count = 29;
        readonly double[] _heights = Enumerable.Repeat(3.0, Count).ToArray();
        double _level, _bass;
        internal Brush Ink = Brushes.White;

        internal Spectrum()
        {
            Width = 216;
            Height = 31;
            IsHitTestVisible = false;
        }

        internal void Update(double level, double bass, double frames)
        {
            _level += (Math.Sqrt(Math.Clamp((level - 0.005) * 5, 0, 1)) - _level) * (1 - Math.Pow(0.72, frames));
            _bass += (Math.Sqrt(Math.Clamp((bass - 0.005) * 5, 0, 1)) - _bass) * (1 - Math.Pow(0.68, frames));
            var smoothing = 1 - Math.Pow(0.67, frames);
            var phase = Environment.TickCount64 * 0.012;
            var changed = false;
            for (var i = 0; i < Count; i++)
            {
                var offset = Math.Abs(i - 14) / 14.0;
                var envelope = 1 - offset * 0.74;
                var wave = Math.Sin(i * 1.61 - phase + offset * 2);
                var swing = 0.45 + 0.55 * wave * wave;
                var target = 3 + envelope * (5 * _level + 22 * swing * Math.Max(_level * 0.8, _bass));
                var delta = target - _heights[i];
                if (Math.Abs(delta) < 0.1) continue;
                _heights[i] += delta * smoothing;
                changed = true;
            }
            if (changed) InvalidateVisual();
        }

        protected override void OnRender(DrawingContext drawing)
        {
            for (var i = 0; i < Count; i++)
            {
                var h = _heights[i];
                drawing.DrawRoundedRectangle(Ink, null, new Rect(1 + i * 7.5, (Height - h) / 2, 3.5, h), 1.75, 1.75);
            }
        }
    }
}
