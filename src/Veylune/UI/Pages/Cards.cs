using System.Windows.Shapes;

namespace Veylune.UI.Pages;

/// <summary>Карточки для сеток: песня, плейлист, альбом, исполнитель, «создать».</summary>
public static class Cards
{
    static MainWindow W => MainWindow.Instance;

    /// <summary>Квадрат, высота которого равна ширине.</summary>
    static Grid Square() => new SquareGrid();

    static Button PlayBubble(Action play)
    {
        var circle = new Grid { Width = 32, Height = 32 };
        circle.Children.Add(new Ellipse { Fill = new SolidColorBrush(Color.FromArgb(170, 10, 8, 18)) });
        circle.Children.Add(new Ellipse { Fill = Theme.AccentGrad, Opacity = 0, Name = "hl" });
        var ic = Ui.PathIcon(P.Play, 10, Brushes.White);
        ic.Margin = new Thickness(3, 0, 0, 0);
        circle.Children.Add(ic);
        var b = new Button { Style = Ui.S("Btn.Bare"), Content = circle, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 7, 7), ToolTip = L.T("Играть") };
        b.MouseEnter += (_, _) => circle.Children[1].BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(150)));
        b.MouseLeave += (_, _) => circle.Children[1].BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(150)));
        b.Click += (_, e) => { play(); e.Handled = true; };
        return b;
    }

    /// <summary>Общая основа карточки: обложка + подписи, наведение — лёгкое увеличение.</summary>
    static Button Card(UIElement cover, string title, string subtitle, Action open, Action? play, bool center = false, Func<ContextMenu?>? menu = null)
    {
        var sp = new StackPanel();
        var sq = Square();
        sq.Children.Add(cover);
        var shade = new Border { CornerRadius = new CornerRadius(16), Background = Brushes.Black, Opacity = 0, IsHitTestVisible = false };
        if (!center) sq.Children.Add(shade);
        if (play is not null) sq.Children.Add(PlayBubble(play));
        sp.Children.Add(sq);
        var t = Ui.Text(title, 13, "Text", FontWeights.Medium, margin: new Thickness(2, 7, 2, 0));
        var s = Ui.Text(subtitle, 11.5, "TextDim", margin: new Thickness(2, 2, 2, 0));
        if (center) { t.TextAlignment = TextAlignment.Center; s.TextAlignment = TextAlignment.Center; }
        sp.Children.Add(t);
        sp.Children.Add(s);
        var b = new Button { Style = Ui.S("Btn.Bare"), Content = sp, VerticalContentAlignment = VerticalAlignment.Top };
        var st = new ScaleTransform(1, 1);
        sq.RenderTransformOrigin = new Point(0.5, 0.5);
        sq.RenderTransform = st;
        void Anim(double to)
        {
            var a = new DoubleAnimation(to, TimeSpan.FromMilliseconds(160)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
            st.BeginAnimation(ScaleTransform.ScaleXProperty, a);
            st.BeginAnimation(ScaleTransform.ScaleYProperty, a);
        }
        b.MouseEnter += (_, _) => { Anim(1.03); shade.Opacity = 0.12; };
        b.MouseLeave += (_, _) => { Anim(1); shade.Opacity = 0; };
        b.Click += (_, _) => open();
        if (menu is not null)
            b.MouseRightButtonUp += (_, e) => { if (menu() is { } cm) { cm.Placement = PlacementMode.MousePoint; cm.IsOpen = true; e.Handled = true; } };
        return b;
    }

    public static FrameworkElement TrackCard(Track t, IList<Track> context)
    {
        var b = Card(Ui.Cover(double.NaN, 16, t), t.Title, t.ArtistText, () =>
        {
            if (Player.Current == t) W.OpenNowPlaying(); else Player.Play(t, context);
        }, () => Player.Play(t, context), menu: () => TrackActions.Menu([t], context));
        // Перетаскивание карточки песни в плейлист
        Point down = default; var pressed = false;
        b.PreviewMouseLeftButtonDown += (_, e) => { down = e.GetPosition(b); pressed = true; };
        b.PreviewMouseLeftButtonUp += (_, _) => pressed = false;
        b.PreviewMouseMove += (_, e) =>
        {
            if (!pressed || e.LeftButton != MouseButtonState.Pressed) return;
            var p = e.GetPosition(b);
            if (Math.Abs(p.X - down.X) + Math.Abs(p.Y - down.Y) < 10) return;
            pressed = false;
            W.StartTrackDrag(b, [t]);
        };
        return b;
    }

    public static UIElement PlaylistCover(Playlist p, double radius = 16)
    {
        if (p.Cover is not null && File.Exists(p.Cover))
            return Ui.Cover(double.NaN, radius, image: Covers.Load(p.Cover, 400), glyph: G.List);
        var tracks = Library.PlaylistTracks(p).Where(t => t.HasCover).Take(4).ToList();
        if (tracks.Count >= 4)
        {
            // Мозаика из четырёх обложек
            var g = new Grid { ClipToBounds = true };
            g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition());
            g.RowDefinitions.Add(new RowDefinition()); g.RowDefinitions.Add(new RowDefinition());
            for (var i = 0; i < 4; i++)
            {
                var c = Ui.Cover(double.NaN, 0, tracks[i]);
                System.Windows.Controls.Grid.SetColumn(c, i % 2); System.Windows.Controls.Grid.SetRow(c, i / 2);
                g.Children.Add(c);
            }
            Ui.RoundClip(g, radius);
            return g;
        }
        return tracks.Count > 0 ? Ui.Cover(double.NaN, radius, tracks[0]) : Ui.Cover(double.NaN, radius, glyph: G.List);
    }

    public static FrameworkElement PlaylistCard(Playlist p)
    {
        var tracks = Library.PlaylistTracks(p);
        var b = Card(PlaylistCover(p), p.Name, L.Tracks(tracks.Count), () => W.Navigate(new CollectionPage(p)),
            tracks.Count > 0 ? () => Player.PlayAll(tracks, Player.Shuffle) : null,
            menu: () => PlaylistMenu(p));
        // Сюда можно перетащить песни
        b.AllowDrop = true;
        b.DragOver += (_, e) => { e.Effects = e.Data.GetDataPresent(MainWindow.DragFormat) ? DragDropEffects.Copy : DragDropEffects.None; e.Handled = true; };
        b.DragEnter += (_, _) => b.Opacity = 0.7;
        b.DragLeave += (_, _) => b.Opacity = 1;
        b.Drop += (_, e) =>
        {
            b.Opacity = 1;
            var list = MainWindow.DraggedTracks(e.Data);
            if (list.Count == 0) return;
            var n = Library.AddToPlaylist(p, list);
            W.Toast(G.Check, n > 0 ? L.F("Добавлено в «{0}»: {1}", p.Name, L.Songs(n)) : L.T("Эти песни уже есть в плейлисте"));
            e.Handled = true;
        };
        return b;
    }

    public static ContextMenu PlaylistMenu(Playlist p) => Ui.Menu(
        Ui.Item(G.Play, L.T("Воспроизвести"), () => Player.PlayAll(Library.PlaylistTracks(p), false)),
        Ui.Item(G.Shuffle, L.T("Перемешать"), () => Player.PlayAll(Library.PlaylistTracks(p), true)),
        new Separator(),
        Ui.Item(G.Edit, L.T("Переименовать"), () => RenamePlaylist(p)),
        Ui.Item(G.Picture, L.T("Сменить обложку"), () => ChangeCover(p)),
        Ui.Item(G.Delete, L.T("Удалить плейлист"), () => DeletePlaylist(p)));

    public static async void RenamePlaylist(Playlist p)
    {
        var name = await Dialogs.Input(L.T("Переименовать плейлист"), L.T("Название плейлиста"), p.Name);
        if (!string.IsNullOrWhiteSpace(name)) Library.RenamePlaylist(p, name);
    }

    public static void ChangeCover(Playlist p)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog { Filter = L.T("Изображения") + "|*.jpg;*.jpeg;*.png;*.bmp;*.gif;*.webp" };
        if (dlg.ShowDialog() == true) Library.SetPlaylistCover(p, dlg.FileName);
    }

    public static async void DeletePlaylist(Playlist p)
    {
        if (!await Dialogs.Confirm(L.T("Удалить плейлист?"), L.F("Плейлист «{0}» будет удалён. Сами песни останутся в программе.", p.Name), L.T("Удалить"), true, G.Delete)) return;
        Library.DeletePlaylist(p);
        if (W.Current is CollectionPage cp && cp.Playlist == p) W.Back();
    }

    public static async void CreatePlaylist(IList<Track>? add = null)
    {
        var name = await Dialogs.Input(L.T("Новый плейлист"), L.T("Название плейлиста"), "", L.T("Создать"));
        if (string.IsNullOrWhiteSpace(name)) return;
        var p = Library.CreatePlaylist(name);
        if (add is not null) Library.AddToPlaylist(p, add);
        W.Toast(G.Check, L.F("Плейлист «{0}» создан", p.Name));
    }

    public static FrameworkElement CreateCard()
    {
        var sq = Square();
        sq.Children.Add(new Border { CornerRadius = new CornerRadius(16), Background = Theme.B("SurfaceHi"), BorderBrush = Theme.B("Border"), BorderThickness = new Thickness(1) });
        sq.Children.Add(Ui.Icon(G.Add, 28, "AccentFg"));
        var sp = new StackPanel();
        sp.Children.Add(sq);
        var t = Ui.Text(L.T("Создать плейлист"), 13, "Text", FontWeights.Medium, wrap: true, margin: new Thickness(2, 7, 2, 0));
        t.TextAlignment = TextAlignment.Center;
        sp.Children.Add(t);
        var b = new Button { Style = Ui.S("Btn.Bare"), Content = sp, VerticalContentAlignment = VerticalAlignment.Top };
        b.Click += (_, _) => CreatePlaylist();
        b.MouseEnter += (_, _) => ((Border)sq.Children[0]).BorderBrush = Theme.B("Accent");
        b.MouseLeave += (_, _) => ((Border)sq.Children[0]).BorderBrush = Theme.B("Border");
        // Перетащить песни сюда — создать плейлист с ними
        b.AllowDrop = true;
        b.DragOver += (_, e) => { e.Effects = DragDropEffects.Copy; e.Handled = true; };
        b.Drop += (_, e) => { var l = MainWindow.DraggedTracks(e.Data); if (l.Count > 0) CreatePlaylist(l); e.Handled = true; };
        return b;
    }

    public static FrameworkElement AlbumCard(AlbumInfo a) =>
        Card(a.CoverTrack is { } ct ? Ui.Cover(double.NaN, 16, ct) : Ui.Cover(double.NaN, 16, glyph: G.Album), a.Name, a.Artist,
            () => W.Navigate(new CollectionPage(a)), () => Player.PlayAll(a.Tracks, false));

    public static FrameworkElement ArtistCard(ArtistInfo a) =>
        Card(a.CoverTrack is { } ct ? Ui.Cover(double.NaN, 16, ct, circle: true) : Ui.Cover(double.NaN, 16, glyph: G.Person, circle: true),
            a.Name, L.Tracks(a.Tracks.Count), () => W.Navigate(new CollectionPage(a)), null, center: true);

    public static AdaptiveGrid Grid(IEnumerable<FrameworkElement> items, int maxRows = 0, double min = 150)
    {
        var g = new AdaptiveGrid { MaxRows = maxRows, MinItemWidth = min, Spacing = 14 };
        foreach (var i in items) g.Children.Add(i);
        return g;
    }

    public static FrameworkElement Empty(string glyph, string title, string text, params Button[] actions)
    {
        var sp = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(20, 40, 20, 40), MaxWidth = 420 };
        var ic = new Border { Width = 64, Height = 64, CornerRadius = new CornerRadius(32), Background = Theme.B("AccentSoft"), Child = Ui.Icon(glyph, 26, "AccentFg") };
        sp.Children.Add(ic);
        var t = Ui.Text(title, 17, "Text", FontWeights.SemiBold, wrap: true, margin: new Thickness(0, 14, 0, 0)); t.TextAlignment = TextAlignment.Center;
        var s = Ui.Text(text, 12.5, "TextDim", wrap: true, margin: new Thickness(0, 6, 0, 0)); s.TextAlignment = TextAlignment.Center;
        sp.Children.Add(t); sp.Children.Add(s);
        var row = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 18, 0, 0) };
        foreach (var a in actions) { a.Margin = new Thickness(5); row.Children.Add(a); }
        sp.Children.Add(row);
        return sp;
    }
}
