using System.Windows.Shapes;
using SPath = System.Windows.Shapes.Path;

namespace Veylune.UI;

/// <summary>Кнопки управления: порядок, назад, играть/пауза, вперёд, повтор. Используются в строке, на экране песни и в виджете.</summary>
public sealed class TransportBar : StackPanel
{
    readonly Button _shuffle, _repeat, _play;
    readonly TextBlock _shuffleIcon, _repeatIcon;
    readonly Ellipse _shuffleDot, _repeatDot;
    readonly SPath _playIcon;
    readonly double _k;

    public TransportBar(double k = 1, bool showModes = true)
    {
        _k = k;
        Orientation = Orientation.Horizontal;
        HorizontalAlignment = HorizontalAlignment.Center;
        (_shuffle, _shuffleIcon, _shuffleDot) = ModeButton(G.Shuffle, Player.ToggleShuffle);
        (_repeat, _repeatIcon, _repeatDot) = ModeButton(G.Repeat, Player.CycleRepeat);

        var prev = Ui.PathButton(P.Prev, L.T("Предыдущая"), Player.Previous, 46 * k, 17 * k);
        var next = Ui.PathButton(P.Next, L.T("Следующая"), () => Player.Next(), 46 * k, 17 * k);

        _playIcon = Ui.PathIcon(P.Play, 20 * k, Theme.B("AccentText"));
        var circle = new Grid { Width = 62 * k, Height = 62 * k };
        circle.Children.Add(new Ellipse { Fill = Theme.AccentGrad, Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 22 * k, ShadowDepth = 0, Opacity = 0.55, Color = Theme.Current.Accent } });
        circle.Children.Add(_playIcon);
        _play = new Button { Style = Ui.S("Btn.Icon"), Width = 66 * k, Height = 66 * k, Content = circle, Margin = new Thickness(10 * k, 0, 10 * k, 0) };
        _play.Click += (_, _) => Player.TogglePlay();
        void OnTheme() { if (circle.Children[0] is Ellipse e && e.Effect is System.Windows.Media.Effects.DropShadowEffect d) d.Color = Theme.Current.Accent; }
        Ui.While(this, () => { Theme.Changed += OnTheme; OnTheme(); }, () => Theme.Changed -= OnTheme);

        if (showModes) Children.Add(_shuffle);
        Children.Add(prev);
        Children.Add(_play);
        Children.Add(next);
        if (showModes) Children.Add(_repeat);
        foreach (FrameworkElement c in Children) c.VerticalAlignment = VerticalAlignment.Center;
        _shuffle.Margin = new Thickness(0, 0, 8 * k, 0);
        _repeat.Margin = new Thickness(8 * k, 0, 0, 0);
        Refresh();
    }

    (Button, TextBlock, Ellipse) ModeButton(string glyph, Action click)
    {
        var g = new Grid { Width = 40 * _k, Height = 40 * _k };
        var ic = Ui.Icon(glyph, 18 * _k, "TextDim");
        var dot = new Ellipse { Width = 4.5 * _k, Height = 4.5 * _k, Fill = Theme.B("Accent"), VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 2 * _k), Visibility = Visibility.Hidden };
        g.Children.Add(ic); g.Children.Add(dot);
        var b = new Button { Style = Ui.S("Btn.Icon"), Width = 44 * _k, Height = 44 * _k, Content = g };
        b.Click += (_, _) => click();
        return (b, ic, dot);
    }

    public void Refresh()
    {
        var sh = Player.Shuffle;
        _shuffleIcon.Foreground = Theme.B(sh ? "AccentFg" : "TextDim");
        _shuffleDot.Visibility = sh ? Visibility.Visible : Visibility.Hidden;
        _shuffle.ToolTip = sh ? L.T("Случайный порядок песен") : L.T("Песни по порядку");

        var r = Player.Repeat;
        _repeatIcon.Text = r == RepeatMode.One ? G.RepeatOne : G.Repeat;
        _repeatIcon.Foreground = Theme.B(r == RepeatMode.Once ? "TextDim" : "AccentFg");
        _repeatDot.Visibility = r == RepeatMode.Once ? Visibility.Hidden : Visibility.Visible;
        _repeat.ToolTip = Player.RepeatName(r);
        RefreshPlay();
    }

    public void RefreshPlay()
    {
        _playIcon.Data = Geometry.Parse(Player.IsPlaying ? P.Pause : P.Play);
        _playIcon.Margin = Player.IsPlaying ? new Thickness(0) : new Thickness(3 * _k, 0, 0, 0);
        _play.ToolTip = Player.IsPlaying ? L.T("Пауза") : L.T("Играть");
    }
}

/// <summary>Строка с играющей песней внизу окна.</summary>
public sealed class PlayerBar : Border
{
    readonly Grid _cover = new() { Width = 58, Height = 58 };
    readonly TextBlock _title = Ui.Text("", 14, "Text", FontWeights.SemiBold);
    readonly TextBlock _artist = Ui.Text("", 12, "TextDim");
    readonly TextBlock _time = Ui.Text("", 11.5, "TextDim");
    readonly Slider _progress;
    readonly Slider _volume;
    readonly TextBlock _volIcon;
    readonly TransportBar _transport;
    readonly DispatcherTimer _timer;
    readonly SliderDrag _seek;
    bool _updating;

    public PlayerBar()
    {
        Margin = new Thickness(10, 2, 10, 10);
        Padding = new Thickness(12, 9, 12, 6);
        CornerRadius = new CornerRadius(18);
        Background = Theme.B("PlayerBar");
        BorderBrush = Theme.B("Border");
        BorderThickness = new Thickness(1);
        Visibility = Visibility.Collapsed;

        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition());
        g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        // Обложка + название (клик — открыть экран песни)
        var coverBtn = new Button { Style = Ui.S("Btn.Bare"), Content = _cover, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 2, 12, 0), ToolTip = L.T("Открыть плеер") };
        coverBtn.Click += (_, _) => MainWindow.Instance.OpenNowPlaying();
        g.Children.Add(coverBtn);

        var right = new Grid();
        Grid.SetColumn(right, 1);
        right.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        right.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        right.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        g.Children.Add(right);

        var head = new Grid();
        head.ColumnDefinitions.Add(new ColumnDefinition());
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var titles = new StackPanel { Margin = new Thickness(0, 0, 8, 0) };
        titles.Children.Add(_title);
        titles.Children.Add(_artist);
        _artist.Margin = new Thickness(0, 2, 0, 0);
        var titleBtn = new Button { Style = Ui.S("Btn.Bare"), Content = titles, HorizontalContentAlignment = HorizontalAlignment.Left };
        titleBtn.Click += (_, _) => MainWindow.Instance.OpenNowPlaying();
        head.Children.Add(titleBtn);
        var closeBtn = Ui.IconButton(G.Close, L.T("Закрыть плеер и выключить песню"), Player.Close, 26, 9, "TextDim");
        closeBtn.VerticalAlignment = VerticalAlignment.Top;
        closeBtn.Margin = new Thickness(0, -4, -4, 0);
        Grid.SetColumn(closeBtn, 1);
        head.Children.Add(closeBtn);
        right.Children.Add(head);

        // Прогресс
        var prog = new Grid { Margin = new Thickness(0, 4, 0, 0) };
        prog.ColumnDefinitions.Add(new ColumnDefinition());
        prog.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _progress = Ui.Slider(0, 1, 0);
        _seek = new SliderDrag(_progress, v => Player.Position = v, v => _time.Text = $"{Fmt.Time(v)} / {Fmt.Time(Player.Duration)}");
        prog.Children.Add(_progress);
        _time.Margin = new Thickness(10, 0, 2, 0);
        _time.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(_time, 1);
        prog.Children.Add(_time);
        Grid.SetRow(prog, 1);
        right.Children.Add(prog);

        // Кнопки
        var ctl = new Grid { Margin = new Thickness(0, 2, 0, 0) };
        ctl.ColumnDefinitions.Add(new ColumnDefinition());
        ctl.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        ctl.ColumnDefinitions.Add(new ColumnDefinition());
        _transport = new TransportBar(0.62);
        Grid.SetColumn(_transport, 1);
        ctl.Children.Add(_transport);

        var vol = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        _volIcon = Ui.Icon(G.Vol3, 13, "Text");
        var volBtn = new Button { Style = Ui.S("Btn.Icon"), Content = _volIcon, Width = 30, Height = 30, ToolTip = L.T("Без звука") };
        volBtn.Click += (_, _) => Player.Muted = !Player.Muted;
        _volume = Ui.Slider(0, 1, Player.Volume);
        _volume.Width = 74;
        _volume.ValueChanged += (_, e) => { if (!_updating) Player.Volume = e.NewValue; };
        _volume.MouseWheel += (_, e) => { Player.Volume = Math.Clamp(Player.Volume + Math.Sign(e.Delta) * 0.05, 0, 1); e.Handled = true; };
        var list = Ui.IconButton(G.List, L.T("К списку песен"), () => MainWindow.Instance.GoRoot("songs"), 30, 14);
        vol.Children.Add(volBtn); vol.Children.Add(_volume); vol.Children.Add(list);
        list.Margin = new Thickness(6, 0, 0, 0);
        Grid.SetColumn(vol, 2);
        ctl.Children.Add(vol);
        // Кнопки — по центру всей строки (под обложкой и названием)
        Grid.SetRow(ctl, 1);
        Grid.SetColumnSpan(ctl, 2);
        g.Children.Add(ctl);

        // На узком окне громкость прячется, чтобы не наезжать на кнопки
        SizeChanged += (_, _) => _volume.Visibility = ActualWidth < 500 ? Visibility.Collapsed : Visibility.Visible;

        Child = g;
        _timer = new DispatcherTimer(TimeSpan.FromMilliseconds(200), DispatcherPriority.Normal, (_, _) => Tick(), Dispatcher);
        _timer.Start();
    }

    public void Refresh()
    {
        var t = Player.Current;
        _cover.Children.Clear();
        if (t is null) return;
        _cover.Children.Add(Ui.Cover(58, 12, t));
        _title.Text = t.Title;
        _artist.Text = t.ArtistText;
        RefreshState();
        RefreshModes();
    }

    public void RefreshState()
    {
        _transport.RefreshPlay();
        _updating = true;
        _volume.Value = Player.Muted ? 0 : Player.Volume;
        _updating = false;
        var v = Player.Muted ? 0 : Player.Volume;
        _volIcon.Text = v <= 0 ? G.Mute : v < 0.34 ? G.Vol1 : v < 0.67 ? G.Vol2 : G.Vol3;
        Tick();
    }

    public void RefreshModes() => _transport.Refresh();

    void Tick()
    {
        if (Player.Current is null || _seek.IsDragging || !IsVisible) return;
        var d = Player.Duration;
        _progress.Maximum = Math.Max(1, d);
        _progress.Value = Math.Min(Player.Position, _progress.Maximum);
        _time.Text = $"{Fmt.Time(Player.Position)} / {Fmt.Time(d)}";
    }
}
