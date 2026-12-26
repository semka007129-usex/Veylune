using System.Windows.Shapes;

namespace Veylune.UI.Pages;

/// <summary>Экран песни: крупная обложка, избранное, эквалайзер песни, таймер, меню, перемотка.</summary>
public sealed class NowPlayingPage : View
{
    public override string Nav => "songs";
    public override bool HidesPlayerBar => true;

    Track? _track;
    TransportBar? _transport;
    Slider? _progress;
    TextBlock? _pos, _dur;
    Button? _fav, _timer;
    Grid? _coverBox;
    Border? _queuePanel;
    Grid? _queueHost;
    DispatcherTimer? _tick;
    SliderDrag? _seek;

    public NowPlayingPage()
    {
        Ui.While(this, () =>
        {
            Player.TrackChanged += OnTrack;
            Player.StateChanged += OnState;
            Player.ModeChanged += OnModes;
            Player.SleepChanged += OnSleep;
        }, () =>
        {
            Player.TrackChanged -= OnTrack;
            Player.StateChanged -= OnState;
            Player.ModeChanged -= OnModes;
            Player.SleepChanged -= OnSleep;
        });
    }

    void OnTrack() { if (Player.Current is null) return; Build(); }
    void OnState() { _transport?.RefreshPlay(); RefreshFav(); }
    void OnModes() => _transport?.Refresh();
    void OnSleep() => RefreshTimer();

    public override void OnLibraryChanged() { RefreshFav(); }

    public override void OnClosed() => _tick?.Stop();

    public override void Build()
    {
        Children.Clear();
        _track = Player.Current;
        if (_track is null) return;
        var t = _track;
        ClipToBounds = true;
        Margin = new Thickness(-26, -4, -12, 0);

        // Фон: размытая обложка
        var large = t.LoadLargeCover();
        if (large is not null)
            Children.Add(new Image { Source = large, Stretch = Stretch.UniformToFill, Opacity = 0.32, Margin = new Thickness(-80), Effect = new System.Windows.Media.Effects.BlurEffect { Radius = 70 } });
        Children.Add(new Border { Background = new LinearGradientBrush(Color.FromArgb(40, 0, 0, 0), Theme.B("Bg").Color, 90) { Opacity = 0.9 } });

        var root = new Grid { Margin = new Thickness(26, 0, 26, 14) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // шапка
        root.RowDefinitions.Add(new RowDefinition()); // обложка
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // название
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // кнопки
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // прогресс
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // транспорт
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // громкость

        // Шапка
        var head = new Grid();
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        head.ColumnDefinitions.Add(new ColumnDefinition());
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var back = Ui.IconButton(G.Back, L.T("Назад"), Main.Back, 36, 15);
        head.Children.Add(back);
        var ht = new StackPanel { Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        ht.Children.Add(Ui.Text(L.T("Сейчас играет"), 11, "AccentFg", FontWeights.SemiBold));
        ht.Children.Add(Ui.Text(string.IsNullOrWhiteSpace(t.Album) ? t.ArtistText : t.Album, 13, "TextDim"));
        Grid.SetColumn(ht, 1);
        head.Children.Add(ht);
        var queue = Ui.IconButton(G.Queue, L.T("Очередь воспроизведения"), ToggleQueue, 36, 16);
        Grid.SetColumn(queue, 2);
        head.Children.Add(queue);
        root.Children.Add(head);

        // Обложка (размер подстраивается под окно)
        _coverBox = new Grid { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 14, 0, 14) };
        var shadow = new Border { CornerRadius = new CornerRadius(26), Background = Theme.B("Accent"), Opacity = 0.4, Effect = new System.Windows.Media.Effects.BlurEffect { Radius = 60 }, Margin = new Thickness(18) };
        _coverBox.Children.Add(shadow);
        var cover = Ui.Cover(double.NaN, 24, image: large ?? t.Thumb, glyph: G.Note);
        _coverBox.Children.Add(cover);
        var coverHost = new Grid();
        coverHost.Children.Add(_coverBox);
        coverHost.SizeChanged += (_, e) =>
        {
            var s = Math.Max(120, Math.Min(Math.Min(e.NewSize.Width - 60, e.NewSize.Height - 28), 440));
            _coverBox.Width = _coverBox.Height = s;
        };
        // Пульсация обложки в такт басам
        var st = new ScaleTransform(1, 1);
        _coverBox.RenderTransformOrigin = new Point(0.5, 0.5);
        _coverBox.RenderTransform = st;
        Grid.SetRow(coverHost, 1);
        root.Children.Add(coverHost);

        // Название
        var names = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
        var title = Ui.Text(t.Title, 22, "Text", FontWeights.Bold);
        title.TextAlignment = TextAlignment.Center;
        names.Children.Add(title);
        var artistBtn = new Button { Style = Ui.S("Btn.Bare"), Content = Ui.Text(t.ArtistText, 15, "AccentFg"), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 3, 0, 0) };
        if (Library.SplitArtists(t.Artist).Any()) artistBtn.Click += (_, _) => { var a = Library.ArtistOf(t); if (a is not null) Main.Navigate(new CollectionPage(a)); };
        names.Children.Add(artistBtn);
        Grid.SetRow(names, 2);
        root.Children.Add(names);

        // Эквалайзер, любимое | таймер, меню
        var row = new Grid { Margin = new Thickness(0, 12, 0, 4) };
        var left = new StackPanel { Orientation = Orientation.Horizontal };
        var eqBtn = Ui.IconButton(G.Eq, L.T("Эквалайзер этой песни"), () => TrackEq(t), 38, 16, t.Eq is null ? "Text" : "AccentFg");
        _fav = Ui.IconButton(G.Heart, null, Player.ToggleFavorite, 38, 16);
        left.Children.Add(eqBtn); left.Children.Add(_fav);
        row.Children.Add(left);
        var right = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        _timer = Ui.IconButton(G.Timer, null, SleepDialog, 38, 16);
        var more = Ui.IconButton(G.More, L.T("Ещё"), () => { }, 38, 16);
        more.LayoutTransform = new RotateTransform(90);
        more.Click += (_, _) => Ui.ShowMenu(TrackActions.Menu([t], Player.Queue), more);
        right.Children.Add(_timer); right.Children.Add(more);
        row.Children.Add(right);
        Grid.SetRow(row, 3);
        root.Children.Add(row);

        // Прогресс + перемотка
        var prog = new Grid();
        prog.ColumnDefinitions.Add(new ColumnDefinition());
        prog.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var bar = new StackPanel();
        _progress = Ui.Slider(0, Math.Max(1, Player.Duration), Player.Position);
        _seek = new SliderDrag(_progress, v => Player.Position = v, v => { if (_pos is not null) _pos.Text = Fmt.Time(v); });
        bar.Children.Add(_progress);
        var times = new Grid { Margin = new Thickness(2, 2, 2, 0) };
        _pos = Ui.Text("0:00", 12, "TextDim");
        _dur = Ui.Text(Fmt.Time(Player.Duration), 12, "TextDim");
        _dur.HorizontalAlignment = HorizontalAlignment.Right;
        times.Children.Add(_pos); times.Children.Add(_dur);
        bar.Children.Add(times);
        prog.Children.Add(bar);
        var ff = new Button { Style = Ui.S("Btn.Bare"), ToolTip = L.T("Вперёд на 10 секунд (правый клик — назад)"), Margin = new Thickness(16, 0, 0, 14), VerticalAlignment = VerticalAlignment.Center };
        var ffBox = new Border { Width = 40, Height = 30, CornerRadius = new CornerRadius(9), BorderBrush = Theme.B("AccentFg"), BorderThickness = new Thickness(1.4), Background = Theme.B("Hover"), Child = Ui.Icon(G.Forward, 12, "AccentFg") };
        ff.Content = ffBox;
        ff.Click += (_, _) => Player.Seek(10);
        ff.MouseRightButtonUp += (_, e) => { Player.Seek(-10); e.Handled = true; };
        ff.MouseEnter += (_, _) => ffBox.Background = Theme.B("AccentSoft");
        ff.MouseLeave += (_, _) => ffBox.Background = Theme.B("Hover");
        Grid.SetColumn(ff, 1);
        prog.Children.Add(ff);
        Grid.SetRow(prog, 4);
        root.Children.Add(prog);

        // Управление
        _transport = new TransportBar(0.85) { Margin = new Thickness(0, 4, 0, 2) };
        Grid.SetRow(_transport, 5);
        root.Children.Add(_transport);

        // Громкость
        var vol = new Grid { Margin = new Thickness(40, 6, 40, 0), MaxWidth = 380 };
        vol.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        vol.ColumnDefinitions.Add(new ColumnDefinition());
        vol.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        vol.Children.Add(Ui.Icon(G.Vol1, 14, "TextDim"));
        var vs = Ui.Slider(0, 1, Player.Muted ? 0 : Player.Volume, v => Player.Volume = v);
        vs.Margin = new Thickness(10, 0, 10, 0);
        Grid.SetColumn(vs, 1);
        vol.Children.Add(vs);
        var v3 = Ui.Icon(G.Vol3, 14, "TextDim");
        Grid.SetColumn(v3, 2);
        vol.Children.Add(v3);
        Grid.SetRow(vol, 6);
        root.Children.Add(vol);

        Children.Add(root);

        // Очередь (выезжает справа)
        _queuePanel = new Border
        {
            Width = 330, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 110, 16, 16), CornerRadius = new CornerRadius(20),
            Background = Theme.B("Popup"), BorderBrush = Theme.B("Border"), BorderThickness = new Thickness(1), Padding = new Thickness(10),
            Visibility = Visibility.Collapsed,
        };
        _queueHost = Ui.WithShadow(_queuePanel, 30, 4, 0.5);
        Children.Add(_queueHost);

        RefreshFav();
        RefreshTimer();
        _tick?.Stop();
        _tick = new DispatcherTimer(TimeSpan.FromMilliseconds(33), DispatcherPriority.Render, (_, _) =>
        {
            if (!IsLoaded) return;
            if (_seek is { IsDragging: false } && _progress is not null)
            {
                _progress.Maximum = Math.Max(1, Player.Duration);
                _progress.Value = Math.Min(Player.Position, _progress.Maximum);
                _pos!.Text = Fmt.Time(Player.Position);
                _dur!.Text = Fmt.Time(Player.Duration);
            }
            // Обложка «дышит» в такт басам (можно выключить в настройках)
            var motion = Settings.Current.CoverMotion;
            var target = motion && Player.IsPlaying ? 1 + Math.Min(0.035, Player.BassLevel * 0.12) : 1;
            st.ScaleX = st.ScaleY = st.ScaleX + (target - st.ScaleX) * 0.25;
            shadow.Opacity = motion ? 0.3 + Math.Min(0.4, Player.BassLevel * 1.4) : 0.4;
        }, Dispatcher);
        _tick.Start();
    }

    void RefreshFav()
    {
        if (_fav is null || _track is null) return;
        _fav.Content = _track.Favorite ? G.HeartFill : G.Heart;
        _fav.Foreground = Theme.B(_track.Favorite ? "AccentFg" : "Text");
        _fav.ToolTip = _track.Favorite ? L.T("Убрать из любимого") : L.T("В любимое");
    }

    void RefreshTimer()
    {
        if (_timer is null) return;
        _timer.Foreground = Theme.B(Player.SleepActive ? "AccentFg" : "Text");
        _timer.ToolTip = Player.SleepAt is { } at ? L.F("Таймер сна: до {0:HH:mm}", at) : Player.SleepAfterTrack ? L.T("Таймер сна: после этой песни") : L.T("Таймер сна");
    }

    void ToggleQueue()
    {
        if (_queuePanel is null) return;
        if (_queueHost!.Visibility == Visibility.Visible) { _queueHost!.Visibility = Visibility.Collapsed; return; }
        var dock = new DockPanel();
        var h = new Grid { Margin = new Thickness(8, 4, 0, 8) };
        h.Children.Add(Ui.Text(L.T("Далее в очереди"), 16, "Text", FontWeights.SemiBold));
        var x = Ui.IconButton(G.Close, null, () => _queueHost!.Visibility = Visibility.Collapsed, 30, 10, "TextDim");
        x.HorizontalAlignment = HorizontalAlignment.Right;
        h.Children.Add(x);
        DockPanel.SetDock(h, Dock.Top);
        dock.Children.Add(h);
        var up = Player.UpNext(100).ToList();
        if (up.Count == 0) dock.Children.Add(Ui.Text(L.T("Очередь пуста"), 13.5, "TextDim", margin: new Thickness(8)));
        else
        {
            var list = new TrackList();
            list.SetTracks(up);
            // Клик по песне в очереди — играть её, не меняя очередь
            list.PreviewMouseLeftButtonUp += (_, e) =>
            {
                if (Dialogs.FindParent<ListBoxItem>(e.OriginalSource as DependencyObject)?.DataContext is Track tr && Dialogs.FindParent<Button>(e.OriginalSource as DependencyObject) is null)
                {
                    Player.Play(tr, Player.Queue);
                    e.Handled = true;
                }
            };
            dock.Children.Add(list);
        }
        _queuePanel.Child = dock;
        _queueHost!.Visibility = Visibility.Visible;
        Ui.FadeIn(_queueHost!, 200, 0);
    }

    // ---------------- Таймер сна ----------------

    void SleepDialog()
    {
        var sp = new StackPanel();
        sp.Children.Add(Dialogs.Header(G.Timer, L.T("Таймер сна"), L.T("Музыка плавно остановится через выбранное время.")));
        if (Player.SleepActive)
        {
            var info = Player.SleepAt is { } at ? L.F("Сейчас: выключится в {0:HH:mm} (через {1})", at, Fmt.Time(Math.Max(0, (at - DateTime.Now).TotalSeconds))) : L.T("Сейчас: выключится после этой песни");
            sp.Children.Add(Ui.Text(info, 13.5, "AccentFg", margin: new Thickness(0, 12, 0, 0)));
        }
        var wrap = new WrapPanel { Margin = new Thickness(0, 16, 0, 0) };
        Action close = () => { };
        void Opt(string text, Action a) { var b = Ui.Ghost(text, () => { a(); close(); }); b.Margin = new Thickness(0, 0, 8, 8); wrap.Children.Add(b); }
        foreach (var m in new[] { 5, 10, 15, 20, 30, 45, 60, 90, 120 })
            Opt(L.Plural(m, "минута", "минуты", "минут"), () => Player.SetSleep(TimeSpan.FromMinutes(m)));
        Opt(L.T("До конца песни"), Player.SetSleepAfterTrack);
        sp.Children.Add(wrap);

        // Свой интервал
        var custom = new Grid { Margin = new Thickness(0, 8, 0, 0) };
        custom.ColumnDefinitions.Add(new ColumnDefinition());
        custom.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var lbl = Ui.Text("", 13.5, "Text");
        var sl = Ui.Slider(1, 240, 25, v => lbl.Text = L.F("Своё время: {0}", L.Plural((int)v, "минута", "минуты", "минут")));
        lbl.Text = L.F("Своё время: {0}", L.Plural(25, "минута", "минуты", "минут"));
        var cs = new StackPanel();
        cs.Children.Add(lbl); cs.Children.Add(sl);
        custom.Children.Add(cs);
        var set = Ui.Primary(L.T("Запустить"), () => { Player.SetSleep(TimeSpan.FromMinutes((int)sl.Value)); close(); });
        set.Margin = new Thickness(12, 0, 0, 0);
        Grid.SetColumn(set, 1);
        custom.Children.Add(set);
        sp.Children.Add(custom);

        var btns = new List<Button>();
        if (Player.SleepActive) btns.Add(Ui.Ghost(L.T("Выключить таймер"), () => { Player.CancelSleep(); Main.Toast(G.Timer, L.T("Таймер сна выключен")); close(); }, G.Clear));
        btns.Add(Ui.Ghost(L.T("Закрыть"), () => close()));
        sp.Children.Add(Dialogs.Buttons(btns.ToArray()));
        close = Main.ShowDialog(sp, 500);
    }

    // ---------------- Эквалайзер песни ----------------

    static void TrackEq(Track t)
    {
        var sp = new StackPanel();
        sp.Children.Add(Dialogs.Header(G.Eq, L.T("Эквалайзер песни"), L.F("Свои настройки звука только для «{0}». Остальные песни используют общий эквалайзер.", t.Title)));
        var holder = new ContentControl { Margin = new Thickness(0, 14, 0, 0) };
        EqSettings working = (t.Eq ?? Settings.Current.Eq).Clone();
        working.Enabled = true;
        var toggle = Ui.Toggle(t.Eq is not null, on =>
        {
            t.Eq = on ? working.Clone() : null;
            holder.IsEnabled = on;
            holder.Opacity = on ? 1 : 0.45;
            Library.Touch(false);
            Player.ApplyEq();
        });
        var row = Ui.SettingRow(G.Eq, L.T("Свой эквалайзер для этой песни"), null, toggle);
        sp.Children.Add(row);
        holder.Content = new EqEditor(working, s =>
        {
            working = s;
            if (t.Eq is null) return;
            t.Eq = s.Clone();
            Library.Touch(false);
            if (Player.Current == t) Player.ApplyEq();
        }, compact: true);
        holder.IsEnabled = t.Eq is not null;
        holder.Opacity = t.Eq is not null ? 1 : 0.45;
        sp.Children.Add(holder);
        Action close = () => { };
        sp.Children.Add(Dialogs.Buttons(Ui.Primary(L.T("Готово"), () => close())));
        close = MainWindow.Instance.ShowDialog(Ui.Scroll(sp, new Thickness(0, 0, 6, 0)), 640);
    }
}
