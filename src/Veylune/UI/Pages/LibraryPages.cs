using System.Windows.Shapes;

namespace Veylune.UI.Pages;

/// <summary>Главная: приветствие, недавно прослушанные, плейлисты, альбомы, исполнители.</summary>
public sealed class HomePage : View
{
    public override string Nav => "home";

    public override void Build()
    {
        Children.Clear();
        var sp = new StackPanel();
        sp.Children.Add(Welcome());

        var all = Library.Visible.ToList();
        if (all.Count == 0)
        {
            sp.Children.Add(Cards.Empty(G.Note, L.T("Здесь пока тихо"),
                L.T("Добавьте свою музыку: выберите файлы, просканируйте компьютер или импортируйте песни с телефона."),
                Ui.Primary(L.T("Добавить музыку"), () => Main.GoRoot("downloads"), G.Add),
                Ui.Ghost(L.T("Импорт с телефона"), () => Main.Navigate(new ImportPage()), G.Phone)));
        }

        // Недавно прослушанные
        var recent = Library.Recent();
        if (recent.Count > 0)
        {
            sp.Children.Add(Ui.SectionHeader(L.T("Недавно прослушанные"), () => Main.Navigate(new TracksPage("recent"))));
            sp.Children.Add(Cards.Grid(recent.Take(12).Select(t => Cards.TrackCard(t, recent)), 1, 92));
        }

        // Мои плейлисты
        sp.Children.Add(Ui.SectionHeader(L.T("Мои плейлисты"), Library.Playlists.Count > 3 ? () => Main.Navigate(new GridPage("playlists")) : null));
        sp.Children.Add(Cards.Grid(new[] { Cards.CreateCard() }.Concat(Library.Playlists.Select(Cards.PlaylistCard)), 1, 92));

        // Альбомы и исполнители (собираются автоматически по тегам)
        var albums = Library.Albums();
        if (albums.Count > 0)
        {
            sp.Children.Add(Ui.SectionHeader(L.T("Альбомы"), () => Main.Navigate(new GridPage("albums"))));
            sp.Children.Add(Cards.Grid(albums.OrderByDescending(a => a.Tracks.Max(t => t.LastPlayed ?? t.Added)).Take(12).Select(Cards.AlbumCard), 1, 92));
        }
        var artists = Library.Artists();
        if (artists.Count > 0)
        {
            sp.Children.Add(Ui.SectionHeader(L.T("Исполнители"), () => Main.Navigate(new GridPage("artists"))));
            sp.Children.Add(Cards.Grid(artists.OrderByDescending(a => a.Tracks.Sum(t => t.PlayCount)).ThenByDescending(a => a.Tracks.Count).Take(12).Select(Cards.ArtistCard), 1, 78));
        }
        if (all.Count > 0)
        {
            sp.Children.Add(Ui.SectionHeader(L.T("Быстрый старт"), top: 30));
            var row = new WrapPanel();
            Button Q(string t, string g, Action a) { var b = Ui.Ghost(t, a, g); b.Margin = new Thickness(0, 0, 10, 10); return b; }
            row.Children.Add(Q(L.T("Перемешать всё"), G.Shuffle, () => Player.PlayAll(all, true)));
            row.Children.Add(Q(L.T("Случайная песня"), G.Sparkle, Player.PlayRandom));
            if (Library.Favorites().Count > 0) row.Children.Add(Q(L.T("Любимое"), G.HeartFill, () => Player.PlayAll(Library.Favorites(), Player.Shuffle)));
            row.Children.Add(Q(L.T("Часто слушаю"), G.History, () => Main.Navigate(new TracksPage("top"))));
            sp.Children.Add(row);
        }
        Children.Add(Ui.Scroll(sp));
    }

    FrameworkElement Welcome()
    {
        var g = new Grid { Margin = new Thickness(0, 14, 0, 4) };
        g.ColumnDefinitions.Add(new ColumnDefinition());
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var first = Library.All.Count == 0 && Library.Recent().Count == 0;
        sp.Children.Add(Ui.Text(L.T("Добро пожаловать"), 27, "Text", FontWeights.Bold, wrap: true));
        var t2 = new TextBlock { Text = first ? L.T("в Veylune!") : L.T("обратно!"), FontSize = 27, FontWeight = FontWeights.Bold, Foreground = Theme.AccentGrad, FontFamily = Theme.Font, TextWrapping = TextWrapping.Wrap };
        sp.Children.Add(t2);
        var sub = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(2, 12, 0, 0) };
        sub.Children.Add(Ui.Text(Greeting(), 14, "TextDim"));
        sub.Children.Add(Ui.Icon(G.Note, 13, "TextDim"));
        ((FrameworkElement)sub.Children[1]).Margin = new Thickness(10, 2, 0, 0);
        sp.Children.Add(sub);
        g.Children.Add(sp);
        var art = new Viewbox { Child = Art(), MaxWidth = 190, StretchDirection = StretchDirection.Both };
        // На узком окне картинка уменьшается, чтобы не теснить приветствие
        g.SizeChanged += (_, e) => art.Width = Math.Clamp(e.NewSize.Width * 0.28, 90, 150);
        Grid.SetColumn(art, 1);
        g.Children.Add(art);
        return g;
    }

    static string Greeting()
    {
        var h = DateTime.Now.Hour;
        return h switch
        {
            >= 5 and < 12 => L.T("Доброе утро — наслаждайтесь музыкой"),
            >= 12 and < 18 => L.T("Наслаждайтесь музыкой"),
            >= 18 and < 23 => L.T("Добрый вечер — наслаждайтесь музыкой"),
            _ => L.T("Ночная музыка — самая лучшая"),
        };
    }

    /// <summary>Логотип на орбите со звёздочками (мерцают).</summary>
    static FrameworkElement Art()
    {
        var c = new Grid { Width = 190, Height = 150, Margin = new Thickness(10, 0, 0, 0) };
        var glow = new Ellipse { Width = 150, Height = 120, Fill = Theme.GlowRadial };
        c.Children.Add(glow);
        var orbit = new Ellipse { Width = 200, Height = 64, Stroke = Theme.B("Accent"), StrokeThickness = 2.2, Opacity = 0.85, RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = new RotateTransform(-22) };
        c.Children.Add(orbit);
        var logo = Ui.Logo(108);
        c.Children.Add(logo);
        // Передняя половина орбиты поверх ноты
        var front = new Ellipse { Width = 200, Height = 64, Stroke = Theme.B("Accent"), StrokeThickness = 2.2, Opacity = 0.85, RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = new RotateTransform(-22), Clip = new RectangleGeometry(new Rect(0, 32, 200, 32)) };
        c.Children.Add(front);
        var rnd = new Random(7);
        foreach (var (x, y, s) in new[] { (150.0, 6.0, 22.0), (30.0, 34.0, 16.0), (160.0, 118.0, 18.0), (8.0, 110.0, 10.0) })
        {
            var sp = Ui.Sparkle(s, Theme.B("Accent2"));
            sp.HorizontalAlignment = HorizontalAlignment.Left; sp.VerticalAlignment = VerticalAlignment.Top;
            sp.Margin = new Thickness(x, y, 0, 0);
            var a = new DoubleAnimation(0.25, 1, TimeSpan.FromMilliseconds(900 + rnd.Next(900))) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, BeginTime = TimeSpan.FromMilliseconds(rnd.Next(800)) };
            Ui.Forever(c, sp, OpacityProperty, a);
            c.Children.Add(sp);
        }
        var tt = new TranslateTransform();
        logo.RenderTransform = tt;
        Ui.Forever(c, tt, TranslateTransform.YProperty, new DoubleAnimation(-4, 4, TimeSpan.FromSeconds(2.4)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase() });
        return c;
    }
}

/// <summary>Песни: все добавленные песни с обложками, сортировка, поиск.</summary>
public sealed class SongsPage : View
{
    public override string Nav => "songs";
    public override string SearchHint => L.T("Поиск песен...");
    public string Filter { get; set; } = "";
    TrackList? _list;
    bool _select, _scrolled;
    public bool Selecting { get => _select; set => _select = value; }

    public SongsPage() { Filter = MainWindow.Instance?.SearchText ?? ""; }

    static readonly (string Key, string Name)[] Sorts =
    [
        ("added", "С конца добавления"), ("oldest", "С начала добавления"),
        ("title", "По названию (А–Я)"), ("title_desc", "По названию (Я–А)"), ("artist", "По исполнителю"), ("album", "По альбому"),
        ("year", "По году (новые сверху)"), ("duration", "Сначала длинные"), ("duration_asc", "Сначала короткие"),
        ("plays", "Часто слушаемые"), ("recent", "Недавно прослушанные"),
    ];

    static string SortHint(string key) => key switch
    {
        "added" => L.T("последние добавленные — сверху"),
        "oldest" => L.T("первые добавленные — сверху"),
        _ => "",
    };

    public override void Build()
    {
        Children.Clear();
        var all = Library.Visible.ToList();
        var mode = Settings.Current.SongsSort;
        var tracks = Library.Sorted(Filter.Length > 0 ? Library.Search(Filter) : all, mode);

        var dock = new DockPanel();
        var sortName = L.T(Sorts.FirstOrDefault(s => s.Key == mode).Name ?? Sorts[0].Name);
        var sortBtn = Ui.Ghost(sortName, () => { }, null);
        sortBtn.ToolTip = L.T("Сортировка песен");
        var sp = new StackPanel { Orientation = Orientation.Horizontal };
        sp.Children.Add(new TextBlock { Text = G.Sort, FontFamily = Theme.Icons, FontSize = 13, Margin = new Thickness(0, 1, 9, 0), VerticalAlignment = VerticalAlignment.Center });
        sp.Children.Add(new TextBlock { Text = sortName, FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center });
        sp.Children.Add(new TextBlock { Text = G.ChevronDown, FontFamily = Theme.Icons, FontSize = 11, Margin = new Thickness(12, 2, 0, 0), VerticalAlignment = VerticalAlignment.Center });
        sortBtn.Content = sp;
        sortBtn.Click += (_, _) =>
        {
            var items = new List<object?>();
            foreach (var s in Sorts)
            {
                var hint = SortHint(s.Key);
                var it = Ui.Item(s.Key == mode ? G.Check : "", hint.Length > 0 ? $"{L.T(s.Name)}  ·  {hint}" : L.T(s.Name), () => { Settings.Current.SongsSort = s.Key; Settings.Save(); Build(); });
                items.Add(it);
                if (s.Key is "oldest" or "album" or "duration_asc") items.Add(new Separator());
            }
            Ui.ShowMenu(Ui.Menu(items.ToArray()), sortBtn);
        };
        var head = Ui.PageTitle(L.T("Песни"), Filter.Length > 0 ? L.F("Найдено: {0}", L.Songs(tracks.Count)) : $"{L.Songs(all.Count)} · {Fmt.Total(all)}", sortBtn);
        DockPanel.SetDock(head, Dock.Top);
        dock.Children.Add(head);

        if (all.Count == 0)
        {
            dock.Children.Add(Cards.Empty(G.Disc, L.T("Песен пока нет"), L.T("Добавьте музыку в разделе «Загрузки» или перетащите файлы прямо в окно."),
                Ui.Primary(L.T("Добавить музыку"), () => Main.GoRoot("downloads"), G.Add)));
            Children.Add(dock);
            return;
        }

        var actions = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
        Button A(string t, string g, Action a, bool primary = false) { var b = primary ? Ui.Primary(t, a, g) : Ui.Ghost(t, a, g); b.Margin = new Thickness(0, 0, 10, 4); return b; }
        actions.Children.Add(A(L.T("Слушать"), G.Play, () => Player.PlayAll(tracks, false), true));
        actions.Children.Add(A(L.T("Перемешать"), G.Shuffle, () => Player.PlayAll(tracks, true)));
        actions.Children.Add(A(_select ? L.T("Готово") : L.T("Выбрать"), _select ? G.Check : G.Edit, () => { _select = !_select; Rebuild(); }));
        if (Filter.Length > 0) actions.Children.Add(A(L.T("Сбросить поиск"), G.Clear, () => { Filter = ""; Main.ClearSearch(); Build(); }));
        DockPanel.SetDock(actions, Dock.Top);
        dock.Children.Add(actions);

        _list = new TrackList { SelectMode = _select };
        _list.SetTracks(tracks);
        Children.Add(TrackList.WithHeader(dock, _list));
        if (_select) Children.Add(SelectionBar(_list));
        else if (!_scrolled) _list.ScrollToCurrent();
        _scrolled = true;
    }

    /// <summary>Панель действий с выбранными песнями (режим «Выбрать»).</summary>
    FrameworkElement SelectionBar(TrackList list)
    {
        var count = Ui.Text("", 13, "Text", FontWeights.SemiBold, margin: new Thickness(4, 0, 8, 0));
        count.VerticalAlignment = VerticalAlignment.Center;
        var row = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
        List<Track> Sel() => list.Tracks.Where(list.SelectedItems.Contains).ToList();
        Button B(string text, string glyph, Action<List<Track>> act, bool danger = false)
        {
            var b = Ui.Ghost(text, () => { var s = Sel(); if (s.Count > 0) act(s); }, glyph);
            b.Margin = new Thickness(0, 3, 6, 3);
            b.Padding = new Thickness(10, 5, 10, 5);
            if (danger) b.Foreground = Theme.B("Danger");
            return b;
        }
        var all = Ui.Ghost(L.T("Выбрать все"), () => { }, G.Check);
        all.Margin = new Thickness(0, 3, 6, 3);
        all.Padding = new Thickness(10, 5, 10, 5);
        all.Click += (_, _) =>
        {
            if (Sel().Count == list.Tracks.Count) list.SelectedItems.Clear();
            else { list.SelectedItems.Clear(); foreach (var t in list.Tracks) list.SelectedItems.Add(t); }
        };
        row.Children.Add(all);
        var pl = B(L.T("В плейлист"), G.Add, _ => { });
        pl.Click += (_, _) => { var s = Sel(); if (s.Count > 0) Ui.ShowMenu(new ContextMenu { Items = { TrackActions.PlaylistSubmenu(s) } }, pl); };
        row.Children.Add(pl);
        row.Children.Add(B(L.T("Скрыть"), G.Hide, s => TrackActions.Hide(s)));
        row.Children.Add(B(L.T("Убрать из программы"), G.Clear, s => TrackActions.RemoveFromApp(s)));
        row.Children.Add(B(L.T("Удалить с устройства"), G.Delete, s => TrackActions.DeleteFromDevice(s), true));
        void Upd()
        {
            var n = Sel().Count;
            count.Text = L.F("Выбрано: {0}", n);
            ((TextBlock)((StackPanel)all.Content).Children[1]).Text = n == list.Tracks.Count && n > 0 ? L.T("Снять выделение") : L.T("Выбрать все");
            foreach (var c in row.Children.OfType<Button>().Skip(1)) c.IsEnabled = n > 0;
        }
        list.SelectionChanged += (_, _) => Upd();
        Upd();
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition());
        g.Children.Add(count);
        Grid.SetColumn(row, 1);
        g.Children.Add(row);
        var bar = new Border
        {
            Background = Theme.B("Popup"), BorderBrush = Theme.B("AccentSoft2"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(16),
            Padding = new Thickness(10, 6, 6, 6), Margin = new Thickness(0, 0, 14, 10), VerticalAlignment = VerticalAlignment.Bottom, Child = g,
        };
        var host = Ui.WithShadow(bar, 24, 3, 0.45);
        Ui.FadeIn(host, 200, 14);
        return host;
    }

    // Обновление библиотеки — перестроить список, сохранив прокрутку (без перескока к играющей песне)
    public override void OnLibraryChanged() => Rebuild();
}

/// <summary>Любимое: песни, отмеченные сердечком.</summary>
public sealed class FavoritesPage : View
{
    public override string Nav => "favorites";

    public override void Build()
    {
        Children.Clear();
        var tracks = Library.Favorites();
        var dock = new DockPanel();
        var head = Ui.PageTitle(L.T("Любимое"), tracks.Count > 0 ? $"{L.Songs(tracks.Count)} · {Fmt.Total(tracks)}" : null);
        DockPanel.SetDock(head, Dock.Top);
        dock.Children.Add(head);
        if (tracks.Count == 0)
        {
            dock.Children.Add(Cards.Empty(G.Heart, L.T("Пока пусто"), L.T("Нажмите ♡ на экране песни или выберите «В любимое» в меню песни — она появится здесь.")));
            Children.Add(dock);
            return;
        }
        var actions = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
        var p = Ui.Primary(L.T("Слушать"), () => Player.PlayAll(tracks, false), G.Play); p.Margin = new Thickness(0, 0, 10, 4);
        var s = Ui.Ghost(L.T("Перемешать"), () => Player.PlayAll(tracks, true), G.Shuffle); s.Margin = new Thickness(0, 0, 10, 4);
        var pl = Ui.Ghost(L.T("Сохранить как плейлист"), () => Cards.CreatePlaylist(tracks), G.List); pl.Margin = new Thickness(0, 0, 10, 4);
        actions.Children.Add(p); actions.Children.Add(s); actions.Children.Add(pl);
        DockPanel.SetDock(actions, Dock.Top);
        dock.Children.Add(actions);
        var list = new TrackList();
        list.SetTracks(tracks);
        Children.Add(TrackList.WithHeader(dock, list));
    }
}

/// <summary>Список песен: недавние / часто слушаемые / скрытые.</summary>
public sealed class TracksPage(string kind) : View
{
    public override string Nav => kind == "hidden" ? "settings" : "home";

    public override void Build()
    {
        Children.Clear();
        var tracks = kind switch
        {
            "recent" => Library.Recent(),
            "top" => Library.Visible.Where(t => t.PlayCount > 0).OrderByDescending(t => t.PlayCount).Take(100).ToList(),
            "hidden" => Library.Hidden(),
            _ => [],
        };
        var title = kind switch { "recent" => L.T("Недавно прослушанные"), "top" => L.T("Часто слушаю"), _ => L.T("Скрытые песни") };
        var dock = new DockPanel();
        var back = BackRow(title, tracks.Count > 0 ? L.Songs(tracks.Count) : null);
        DockPanel.SetDock(back, Dock.Top);
        dock.Children.Add(back);
        if (tracks.Count == 0)
        {
            dock.Children.Add(Cards.Empty(kind == "hidden" ? G.Hide : G.History, L.T("Пока пусто"),
                kind == "hidden" ? L.T("Скрытые песни не показываются в списках, но остаются в программе.") : L.T("Включите любую песню — она появится здесь.")));
            Children.Add(dock);
            return;
        }
        var actions = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
        if (kind == "hidden")
        {
            var u = Ui.Primary(L.T("Показать все"), () => Library.SetHidden(tracks, false), G.View);
            actions.Children.Add(u);
        }
        else
        {
            var p = Ui.Primary(L.T("Слушать"), () => Player.PlayAll(tracks, false), G.Play); p.Margin = new Thickness(0, 0, 10, 4);
            actions.Children.Add(p);
            if (kind == "recent")
                actions.Children.Add(Ui.Ghost(L.T("Очистить историю"), Library.ClearRecent, G.Clear));
        }
        DockPanel.SetDock(actions, Dock.Top);
        dock.Children.Add(actions);
        if (kind == "hidden")
        {
            var lb = new ListBox { Style = Ui.S("List") };
            foreach (var t in tracks)
            {
                var g = new Grid();
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                g.ColumnDefinitions.Add(new ColumnDefinition());
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                g.Children.Add(Ui.Cover(46, 10, t));
                var tt = new StackPanel { Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
                tt.Children.Add(Ui.Text(t.Title, 15)); tt.Children.Add(Ui.Text(t.ArtistText, 12.5, "TextDim"));
                Grid.SetColumn(tt, 1); g.Children.Add(tt);
                var show = Ui.Ghost(L.T("Показать"), () => Library.SetHidden([t], false), G.View);
                Grid.SetColumn(show, 2); g.Children.Add(show);
                lb.Items.Add(g);
            }
            dock.Children.Add(lb);
        }
        else
        {
            var list = new TrackList();
            list.SetTracks(tracks);
            Children.Add(TrackList.WithHeader(dock, list));
            return;
        }
        Children.Add(dock);
    }

    public static FrameworkElement BackRow(string title, string? subtitle)
    {
        var g = new Grid { Margin = new Thickness(0, 0, 0, 14) };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition());
        var back = Ui.IconButton(G.Back, L.T("Назад"), () => MainWindow.Instance.Back(), 34, 14);
        back.VerticalAlignment = VerticalAlignment.Center;
        g.Children.Add(back);
        var sp = new StackPanel { Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        sp.Children.Add(Ui.Text(title, 22, "Text", FontWeights.Bold));
        if (subtitle is not null) sp.Children.Add(Ui.Text(subtitle, 12.5, "TextDim"));
        Grid.SetColumn(sp, 1);
        g.Children.Add(sp);
        return g;
    }
}

/// <summary>Все плейлисты / альбомы / исполнители сеткой.</summary>
public sealed class GridPage(string kind) : View
{
    public override string Nav => "home";

    public override void Build()
    {
        Children.Clear();
        FrameworkElement head, grid;
        switch (kind)
        {
            case "playlists":
                head = TracksPage.BackRow(L.T("Мои плейлисты"), L.Plural(Library.Playlists.Count, "плейлист", "плейлиста", "плейлистов"));
                grid = Cards.Grid(new[] { Cards.CreateCard() }.Concat(Library.Playlists.Select(Cards.PlaylistCard)), 0, 120);
                break;
            case "albums":
                var albums = Library.Albums();
                head = TracksPage.BackRow(L.T("Альбомы"), L.Plural(albums.Count, "альбом", "альбома", "альбомов"));
                grid = Cards.Grid(albums.Select(Cards.AlbumCard), 0, 120);
                break;
            default:
                var artists = Library.Artists();
                head = TracksPage.BackRow(L.T("Исполнители"), L.Plural(artists.Count, "исполнитель", "исполнителя", "исполнителей"));
                grid = Cards.Grid(artists.Select(Cards.ArtistCard), 0, 100);
                break;
        }
        // Заголовок и «Назад» закреплены сверху, листается только сетка
        Children.Add(Ui.PinnedScroll(head, grid));
    }
}

/// <summary>Альбом, исполнитель или плейлист: шапка с обложкой и список песен.</summary>
public sealed class CollectionPage : View
{
    readonly AlbumInfo? _album;
    readonly ArtistInfo? _artist;
    public Playlist? Playlist { get; }

    public CollectionPage(AlbumInfo a) => _album = a;
    public CollectionPage(ArtistInfo a) => _artist = a;
    public CollectionPage(Playlist p) => Playlist = p;

    public override string Nav => "home";

    public override void Build()
    {
        Children.Clear();
        List<Track> tracks;
        string kind, name, meta;
        UIElement cover;
        if (Playlist is { } p)
        {
            if (!Library.Playlists.Contains(p)) { Dispatcher.BeginInvoke(() => Main.Back()); return; }
            tracks = Library.PlaylistTracks(p);
            kind = L.T("ПЛЕЙЛИСТ"); name = p.Name;
            meta = $"{L.Tracks(tracks.Count)} · {Fmt.Total(tracks)}";
            cover = Cards.PlaylistCover(p, 20);
        }
        else if (_album is { } a)
        {
            var fresh = Library.FindAlbum(a) ?? a;
            tracks = fresh.Tracks.Where(t => !t.Hidden && Library.Get(t.Id) is not null).ToList();
            kind = L.T("АЛЬБОМ"); name = fresh.Name;
            var year = tracks.Select(t => t.Year).Where(y => y > 0).DefaultIfEmpty().Max();
            meta = $"{fresh.Artist}{(year > 0 ? $" · {year}" : "")} · {L.Tracks(tracks.Count)} · {Fmt.Total(tracks)}";
            cover = fresh.CoverTrack is { } ct ? Ui.Cover(double.NaN, 20, ct) : Ui.Cover(double.NaN, 20, glyph: G.Album);
        }
        else
        {
            var fresh = Library.FindArtist(_artist!.Name) ?? _artist;
            tracks = Library.Sorted(fresh.Tracks.Where(t => !t.Hidden && Library.Get(t.Id) is not null), "album");
            kind = L.T("ИСПОЛНИТЕЛЬ"); name = fresh.Name;
            meta = $"{L.Tracks(tracks.Count)}{(fresh.AlbumCount > 0 ? " · " + L.Plural(fresh.AlbumCount, "альбом", "альбома", "альбомов") : "")} · {Fmt.Total(tracks)}";
            // Другие написания имени, собранные сюда (Morgenshtern, MORGENSHTERN…)
            if (fresh.Aliases.Count > 0) meta += Environment.NewLine + L.F("Также: {0}", string.Join(", ", fresh.Aliases.Take(4)));
            cover = fresh.CoverTrack is { } ct ? Ui.Cover(double.NaN, 20, ct, circle: true) : Ui.Cover(double.NaN, 20, glyph: G.Person, circle: true);
        }

        var dock = new DockPanel();
        var head = new Grid { Margin = new Thickness(0, 0, 0, 14) };
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        head.ColumnDefinitions.Add(new ColumnDefinition());
        var back = Ui.IconButton(G.Back, L.T("Назад"), Main.Back, 40, 16);
        back.VerticalAlignment = VerticalAlignment.Top;
        head.Children.Add(back);
        var cv = new Grid { Width = 118, Height = 118, Margin = new Thickness(6, 0, 16, 0) };
        cv.Children.Add(cover);
        Grid.SetColumn(cv, 1);
        head.Children.Add(cv);
        var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        info.Children.Add(Ui.Text(kind, 12, "AccentFg", FontWeights.SemiBold));
        var nm = Ui.Text(name, 22, "Text", FontWeights.Bold, wrap: true, margin: new Thickness(0, 3, 0, 0));
        nm.MaxHeight = 80;
        info.Children.Add(nm);
        info.Children.Add(Ui.Text(meta, 13.5, "TextDim", wrap: true, margin: new Thickness(0, 6, 0, 10)));
        var btns = new WrapPanel();
        Button B(Button b) { b.Margin = new Thickness(0, 0, 8, 6); btns.Children.Add(b); return b; }
        if (tracks.Count > 0)
        {
            B(Ui.Primary(L.T("Слушать"), () => Player.PlayAll(tracks, false), G.Play));
            B(Ui.Ghost(L.T("Перемешать"), () => Player.PlayAll(tracks, true), G.Shuffle));
        }
        if (Playlist is { } pl)
        {
            B(Ui.Ghost(L.T("Добавить песни"), () => Dialogs.PickTracks(L.F("Добавить в «{0}»", pl.Name),
                Library.Sorted(Library.Visible.Where(t => !pl.Tracks.Contains(t.Id)), "added"), L.T("Добавить"), sel =>
                {
                    var n = Library.AddToPlaylist(pl, sel);
                    Main.Toast(G.Check, L.F("Добавлено: {0}", L.Songs(n)));
                }), G.Add));
            var more = Ui.IconButton(G.More, L.T("Ещё"), () => { }, 40, 16);
            more.Click += (_, _) => Ui.ShowMenu(Cards.PlaylistMenu(pl), more);
            B(more);
        }
        info.Children.Add(btns);
        // Страница исполнителя: его альбомы (только по полю «Альбом» в тегах песен)
        if (_artist is not null)
        {
            var own = Library.Albums().Where(al => al.Tracks.Any(tracks.Contains)).ToList();
            if (own.Count > 0)
            {
                var row = new WrapPanel { Margin = new Thickness(0, 2, 0, 0) };
                foreach (var al in own.Take(12))
                {
                    var chip = Ui.Ghost($"{Ui.Clip(al.Name, 30)} · {al.Tracks.Count}", () => Main.Navigate(new CollectionPage(al)), G.Album);
                    chip.Margin = new Thickness(0, 0, 6, 6);
                    chip.Padding = new Thickness(10, 4, 10, 4);
                    chip.ToolTip = al.Name;
                    row.Children.Add(chip);
                }
                info.Children.Add(row);
            }
        }
        Grid.SetColumn(info, 2);
        head.Children.Add(info);
        DockPanel.SetDock(head, Dock.Top);
        dock.Children.Add(head);

        if (tracks.Count == 0)
        {
            dock.Children.Add(Cards.Empty(G.List, L.T("Плейлист пуст"), L.T("Нажмите «Добавить песни» или перетащите песни из списка на карточку плейлиста.")));
        }
        else
        {
            var list = new TrackList { Playlist = Playlist };
            list.SetTracks(tracks);
            if (Playlist is { } pp)
            {
                list.Reorder = (ids, index) => Library.MoveInPlaylist(pp, ids, index);
                var hint = Ui.Text(L.T("Перетаскивайте песни, чтобы менять порядок"), 12, "TextFaint", margin: new Thickness(4, 0, 0, 6));
                DockPanel.SetDock(hint, Dock.Top);
                dock.Children.Add(hint);
            }
            Children.Add(TrackList.WithHeader(dock, list));
            return;
        }
        Children.Add(dock);
    }
}

/// <summary>Результаты поиска: исполнители, альбомы, плейлисты и песни.</summary>
public sealed class SearchPage(string query) : View
{
    public string Query { get; set; } = query;

    public override string Nav => "";

    public override void Build()
    {
        Children.Clear();
        var q = Query;
        var tracks = Library.Search(q);
        var qk = Library.SearchKey(q);
        var artists = Library.Artists().Where(a => a.Name.Contains(q, StringComparison.OrdinalIgnoreCase) || a.Aliases.Any(x => x.Contains(q, StringComparison.OrdinalIgnoreCase))
                                                   || (qk.Length >= 3 && a.Keys.Any(k => k.Contains(qk, StringComparison.Ordinal)))).Take(8).ToList();
        var albums = Library.Albums().Where(a => a.Name.Contains(q, StringComparison.OrdinalIgnoreCase) || (qk.Length >= 3 && a.Key.Contains(qk, StringComparison.Ordinal))).Take(8).ToList();
        var playlists = Library.Playlists.Where(p => p.Name.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();

        var dock = new DockPanel();
        var top = new StackPanel();
        top.Children.Add(Ui.PageTitle(L.F("Поиск: «{0}»", q), L.F("Найдено: {0}", L.Songs(tracks.Count))));
        if (artists.Count + albums.Count + playlists.Count > 0)
        {
            var chips = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
            Button Chip(string glyph, string text, Action a) { var b = Ui.Ghost(Ui.Clip(text, 28), a, glyph); b.Margin = new Thickness(0, 0, 8, 8); b.Padding = new Thickness(12, 6, 12, 6); return b; }
            foreach (var a in artists) chips.Children.Add(Chip(G.Person, a.Name, () => Main.Navigate(new CollectionPage(a))));
            foreach (var a in albums) chips.Children.Add(Chip(G.Album, a.Name, () => Main.Navigate(new CollectionPage(a))));
            foreach (var p in playlists) chips.Children.Add(Chip(G.List, p.Name, () => Main.Navigate(new CollectionPage(p))));
            top.Children.Add(chips);
        }
        DockPanel.SetDock(top, Dock.Top);
        dock.Children.Add(top);
        if (tracks.Count == 0)
            dock.Children.Add(Cards.Empty(G.Search, L.T("Ничего не найдено"), L.T("Попробуйте другое название, исполнителя или альбом.")));
        else
        {
            var list = new TrackList();
            list.SetTracks(tracks);
            Children.Add(TrackList.WithHeader(dock, list));
            return;
        }
        Children.Add(dock);
    }
}
