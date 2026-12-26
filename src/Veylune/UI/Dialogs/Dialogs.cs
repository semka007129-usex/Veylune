using System.Collections.Specialized;
using Veylune.UI.Pages;

namespace Veylune.UI;

/// <summary>Стандартные окна поверх программы: подтверждение, ввод текста, сообщение.</summary>
public static class Dialogs
{
    static MainWindow W => MainWindow.Instance;

    public static FrameworkElement Header(string glyph, string title, string? text = null)
    {
        var sp = new StackPanel();
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(new Border { Width = 34, Height = 34, CornerRadius = new CornerRadius(10), Background = Theme.B("AccentSoft"), Child = Ui.Icon(glyph, 15, "AccentFg") });
        row.Children.Add(Ui.Text(title, 16, "Text", FontWeights.SemiBold, margin: new Thickness(12, 0, 0, 0)));
        ((TextBlock)row.Children[1]).VerticalAlignment = VerticalAlignment.Center;
        sp.Children.Add(row);
        if (text is not null) sp.Children.Add(Ui.Text(text, 12.5, "TextDim", wrap: true, margin: new Thickness(0, 12, 0, 0)));
        return sp;
    }

    public static StackPanel Buttons(params Button[] buttons)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 22, 0, 0) };
        foreach (var b in buttons) { b.Margin = new Thickness(10, 0, 0, 0); sp.Children.Add(b); }
        return sp;
    }

    public static Task<bool> Confirm(string title, string text, string ok, bool danger = false, string glyph = G.Warning)
    {
        var tcs = new TaskCompletionSource<bool>();
        var sp = new StackPanel();
        sp.Children.Add(Header(glyph, title, text));
        Action close = () => { };
        var okBtn = Ui.Primary(ok, () => { tcs.TrySetResult(true); close(); });
        if (danger) okBtn.Background = Theme.B("Danger");
        sp.Children.Add(Buttons(Ui.Ghost(L.T("Отмена"), () => close()), okBtn));
        close = W.ShowDialog(sp, 440, onClose: () => tcs.TrySetResult(false));
        return tcs.Task;
    }

    public static Task<string?> Input(string title, string placeholder, string initial, string? ok = null)
    {
        var tcs = new TaskCompletionSource<string?>();
        var sp = new StackPanel();
        sp.Children.Add(Header(G.Edit, title));
        var box = Ui.Input(placeholder, initial);
        box.Margin = new Thickness(0, 18, 0, 0);
        sp.Children.Add(box);
        Action close = () => { };
        void Done() { if (box.Text.Trim().Length == 0) return; tcs.TrySetResult(box.Text.Trim()); close(); }
        box.KeyDown += (_, e) => { if (e.Key == Key.Enter) Done(); };
        sp.Children.Add(Buttons(Ui.Ghost(L.T("Отмена"), () => close()), Ui.Primary(ok ?? L.T("Сохранить"), Done)));
        close = W.ShowDialog(sp, 440, onClose: () => tcs.TrySetResult(null));
        box.Loaded += (_, _) => { box.Focus(); box.SelectAll(); };
        return tcs.Task;
    }

    public static void Message(string glyph, string title, string text)
    {
        var sp = new StackPanel();
        sp.Children.Add(Header(glyph, title, text));
        Action close = () => { };
        sp.Children.Add(Buttons(Ui.Primary(L.T("Понятно"), () => close())));
        close = W.ShowDialog(sp, 440);
    }

    /// <summary>Выбор песен с флажками (добавить в плейлист и т.п.).</summary>
    public static void PickTracks(string title, IEnumerable<Track> source, string okText, Action<List<Track>> done)
    {
        var items = source.Select(t => new Pick(t)).ToList();
        var sp = new DockPanel { Height = Math.Min(620, W.ActualHeight / W.UiScale - 120) };
        var head = Header(G.Add, title);
        DockPanel.SetDock(head, Dock.Top);
        sp.Children.Add(head);
        var filter = Ui.Input(L.T("Поиск песен..."));
        filter.Margin = new Thickness(0, 14, 0, 8);
        DockPanel.SetDock(filter, Dock.Top);
        sp.Children.Add(filter);
        Action close = () => { };
        var count = Ui.Text("", 13, "TextDim");
        var okBtn = Ui.Primary(okText, () => { done(items.Where(i => i.Checked).Select(i => i.Track).ToList()); close(); });
        void Upd() { var n = items.Count(i => i.Checked); count.Text = L.F("Выбрано: {0}", n); okBtn.IsEnabled = n > 0; }
        foreach (var i in items) i.Changed = Upd;
        var bottom = new Grid { Margin = new Thickness(0, 10, 0, 0) };
        count.VerticalAlignment = VerticalAlignment.Center;
        bottom.Children.Add(count);
        var btns = Buttons(Ui.Ghost(L.T("Отмена"), () => close()), okBtn);
        btns.Margin = new Thickness(0);
        bottom.Children.Add(btns);
        DockPanel.SetDock(bottom, Dock.Bottom);
        sp.Children.Add(bottom);
        var list = new ListBox { Style = Ui.S("List"), ItemTemplate = (DataTemplate)Application.Current.Resources["PickRow"], ItemsSource = items };
        list.PreviewMouseLeftButtonUp += (_, e) =>
        {
            if (e.OriginalSource is DependencyObject d && FindParent<CheckBox>(d) is null && FindParent<ListBoxItem>(d)?.DataContext is Pick p) p.Checked = !p.Checked;
        };
        filter.TextChanged += (_, _) =>
        {
            var q = filter.Text.Trim();
            list.ItemsSource = q.Length == 0 ? items : items.Where(i => i.Track.Title.Contains(q, StringComparison.OrdinalIgnoreCase) || i.Track.Artist.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();
        };
        sp.Children.Add(list);
        Upd();
        close = W.ShowDialog(sp, 560);
    }

    public sealed class Pick(Track t) : Notify
    {
        public Track Track { get; } = t;
        bool _c;
        public bool Checked { get => _c; set { if (_c == value) return; _c = value; Raise(); Changed?.Invoke(); } }
        public Action? Changed;
    }

    public static T? FindParent<T>(DependencyObject? d) where T : DependencyObject
    {
        while (d is not null)
        {
            if (d is T t) return t;
            d = d is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
        }
        return null;
    }
}

/// <summary>Действия с песнями: меню «⋮», добавить в плейлист, подробнее, поделиться, удалить.</summary>
public static class TrackActions
{
    static MainWindow W => MainWindow.Instance;

    /// <summary>Меню песни. <paramref name="playlist"/> — если меню открыто внутри плейлиста.</summary>
    public static ContextMenu Menu(IList<Track> tracks, IEnumerable<Track>? context = null, Playlist? playlist = null)
    {
        var one = tracks.Count == 1 ? tracks[0] : null;
        var allFav = tracks.All(t => t.Favorite);
        var items = new List<object?>
        {
            Ui.Item(G.Play, L.T("Воспроизвести"), () => { if (one is not null) Player.Play(one, context); else Player.PlayAll(tracks, false); }),
            Ui.Item(G.PlayNext, L.T("Играть следующей"), () => { foreach (var t in tracks.Reverse()) Player.PlayNext(t); }),
            Ui.Item(G.Queue, L.T("Добавить в очередь"), () => { foreach (var t in tracks) Player.AddToQueue(t); }),
            new Separator(),
            Ui.Item(allFav ? G.HeartFill : G.Heart, allFav ? L.T("Убрать из любимого") : L.T("В любимое"), () =>
            {
                foreach (var t in tracks) Library.SetFavorite(t, !allFav);
                W.Toast(allFav ? G.Heart : G.HeartFill, allFav ? L.T("Убрано из любимого") : L.T("Добавлено в любимое"));
            }),
            PlaylistSubmenu(tracks),
        };
        if (playlist is not null)
            items.Add(Ui.Item(G.Clear, L.T("Убрать из плейлиста"), () => Library.RemoveFromPlaylist(playlist, tracks)));
        if (one is not null)
        {
            items.Add(new Separator());
            if (!string.IsNullOrWhiteSpace(one.Album))
                items.Add(Ui.Item(G.Album, L.T("Перейти к альбому"), () => { var a = Library.AlbumOf(one); if (a is not null) W.Navigate(new CollectionPage(a)); }));
            if (Library.SplitArtists(one.Artist).Any())
                items.Add(Ui.Item(G.Person, L.T("Перейти к исполнителю"), () => { var a = Library.ArtistOf(one); if (a is not null) W.Navigate(new CollectionPage(a)); }));
            items.Add(Ui.Item(G.Info, L.T("Подробнее о песне"), () => Details(one)));
        }
        items.Add(ShareSubmenu(tracks));
        items.Add(new Separator());
        items.Add(Ui.Item(G.Hide, L.T("Скрыть песню"), () => Hide(tracks)));
        items.Add(Ui.Item(G.Clear, L.T("Убрать из программы"), () => RemoveFromApp(tracks)));
        items.Add(Ui.Item(G.Delete, L.T("Удалить с устройства"), () => DeleteFromDevice(tracks)));
        return Ui.Menu(items.ToArray());
    }

    public static MenuItem PlaylistSubmenu(IList<Track> tracks)
    {
        var m = Ui.Item(G.Add, L.T("Добавить в плейлист"), null);
        m.Items.Add(Ui.Item(G.Add, L.T("Новый плейлист…"), async () =>
        {
            var name = await Dialogs.Input(L.T("Новый плейлист"), L.T("Название плейлиста"), "", L.T("Создать"));
            if (string.IsNullOrWhiteSpace(name)) return;
            var p = Library.CreatePlaylist(name);
            Library.AddToPlaylist(p, tracks);
            W.Toast(G.Check, L.F("Плейлист «{0}» создан", p.Name));
        }));
        if (Library.Playlists.Count > 0) m.Items.Add(new Separator());
        foreach (var p in Library.Playlists)
            m.Items.Add(Ui.Item(G.List, p.Name, () =>
            {
                var n = Library.AddToPlaylist(p, tracks);
                W.Toast(G.Check, n > 0 ? L.F("Добавлено в «{0}»: {1}", p.Name, L.Songs(n)) : L.T("Эти песни уже есть в плейлисте"));
            }));
        return m;
    }

    static MenuItem ShareSubmenu(IList<Track> tracks)
    {
        var m = Ui.Item(G.Share, L.T("Поделиться"), null);
        m.Items.Add(Ui.Item(G.Copy, L.T("Копировать файл (вставить в мессенджер или папку)"), () =>
        {
            var sc = new StringCollection();
            foreach (var t in tracks.Where(t => File.Exists(t.Path))) sc.Add(t.Path);
            if (sc.Count == 0) { W.Toast(G.Error, L.T("Файл не найден")); return; }
            try { Clipboard.SetFileDropList(sc); W.Toast(G.Copy, L.T("Файл скопирован — вставьте его в чат или папку (Ctrl+V)")); }
            catch { W.Toast(G.Error, L.T("Буфер обмена занят, попробуйте ещё раз")); }
        }));
        m.Items.Add(Ui.Item(G.Bluetooth, L.T("Отправить по Bluetooth"), () => Services.BluetoothSend.Send(tracks)));
        m.Items.Add(Ui.Item(G.Document, L.T("Копировать название"), () =>
        {
            try { Clipboard.SetText(string.Join(Environment.NewLine, tracks.Select(t => t.ShareText))); W.Toast(G.Copy, L.T("Название скопировано")); } catch { }
        }));
        m.Items.Add(Ui.Item(G.Globe, L.T("Найти в интернете"), () =>
        {
            var t = tracks[0];
            Shell.Open("https://www.google.com/search?q=" + Uri.EscapeDataString(t.ShareText));
        }));
        m.Items.Add(Ui.Item(G.FolderOpen, L.T("Показать в папке"), () => Shell.ShowInExplorer(tracks[0].Path)));
        return m;
    }

    public static void Hide(IList<Track> tracks)
    {
        Library.SetHidden(tracks, true);
        if (Player.Current is { } c && tracks.Contains(c)) { }
        W.Toast(G.Hide, tracks.Count == 1 ? L.T("Песня скрыта. Вернуть: Настройки → Скрытые песни") : L.F("Скрыто: {0}", L.Songs(tracks.Count)));
    }

    public static async void RemoveFromApp(IList<Track> tracks)
    {
        var ok = await Dialogs.Confirm(L.T("Убрать из программы?"),
            tracks.Count == 1 ? L.F("«{0}» исчезнет из Veylune, но файл останется на компьютере. Вернуть песню можно в Настройки → Удалённые песни.", tracks[0].Title)
                              : L.F("{0} исчезнут из Veylune, файлы останутся на компьютере. Вернуть их можно в Настройки → Удалённые песни.", L.Songs(tracks.Count)),
            L.T("Убрать"));
        if (!ok) return;
        Player.RemoveFromQueue(tracks);
        Library.Remove(tracks, false);
        W.Toast(G.Clear, L.T("Убрано из программы"));
    }

    public static async void DeleteFromDevice(IList<Track> tracks)
    {
        var ok = await Dialogs.Confirm(L.T("Удалить с устройства?"),
            tracks.Count == 1 ? L.F("Файл «{0}» будет перемещён в корзину Windows и удалён из программы.", tracks[0].FileName)
                              : L.F("{0} будут перемещены в корзину Windows и удалены из программы.", L.Songs(tracks.Count)),
            L.T("Удалить"), danger: true, glyph: G.Delete);
        if (!ok) return;
        Player.RemoveFromQueue(tracks);
        var failed = 0;
        foreach (var t in tracks)
        {
            try
            {
                if (File.Exists(t.Path))
                    Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(t.Path, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
            }
            catch { failed++; }
        }
        Library.Remove(tracks, true);
        W.Toast(G.Delete, failed == 0 ? L.T("Перемещено в корзину") : L.F("Не удалось удалить файлов: {0}", failed));
    }

    public static void Details(Track t)
    {
        var sp = new StackPanel();
        var top = new Grid();
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        top.ColumnDefinitions.Add(new ColumnDefinition());
        top.Children.Add(Ui.Cover(96, 16, t));
        var tt = new StackPanel { Margin = new Thickness(16, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        tt.Children.Add(Ui.Text(t.Title, 19, "Text", FontWeights.SemiBold, wrap: true));
        tt.Children.Add(Ui.Text(t.ArtistText, 14, "TextDim", wrap: true, margin: new Thickness(0, 4, 0, 0)));
        Grid.SetColumn(tt, 1);
        top.Children.Add(tt);
        sp.Children.Add(top);

        var grid = new Grid { Margin = new Thickness(0, 18, 0, 0) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        var rows = new (string, string)[]
        {
            (L.T("Альбом"), t.AlbumText),
            (L.T("Исполнитель альбома"), string.IsNullOrWhiteSpace(t.AlbumArtist) ? "—" : t.AlbumArtist),
            (L.T("Жанр"), string.IsNullOrWhiteSpace(t.Genre) ? "—" : t.Genre),
            (L.T("Год"), t.Year > 0 ? t.Year.ToString() : "—"),
            (L.T("Номер трека"), t.TrackNo > 0 ? t.TrackNo.ToString() : "—"),
            (L.T("Длительность"), t.DurationText),
            (L.T("Формат"), $"{t.Format}{(t.Bitrate > 0 ? $" · {t.Bitrate} kbps" : "")}{(t.SampleRate > 0 ? $" · {t.SampleRate / 1000.0:0.#} kHz" : "")}"),
            (L.T("Размер"), Fmt.Size(t.Size)),
            (L.T("Прослушиваний"), t.PlayCount.ToString()),
            (L.T("Добавлена"), t.Added.ToString("dd.MM.yyyy HH:mm")),
            (L.T("Файл"), t.Path),
        };
        for (var i = 0; i < rows.Length; i++)
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var k = Ui.Text(rows[i].Item1, 13, "TextFaint", margin: new Thickness(0, 5, 16, 5));
            var v = Ui.Text(rows[i].Item2, 13.5, "Text", wrap: true, margin: new Thickness(0, 5, 0, 5));
            Grid.SetRow(k, i); Grid.SetRow(v, i); Grid.SetColumn(v, 1);
            grid.Children.Add(k); grid.Children.Add(v);
        }
        sp.Children.Add(grid);
        Action close = () => { };
        sp.Children.Add(Dialogs.Buttons(
            Ui.Ghost(L.T("Обновить теги"), async () => { await Library.RereadAsync(t); W.Toast(G.Refresh, L.T("Сведения обновлены")); close(); }, G.Refresh),
            Ui.Ghost(L.T("Показать в папке"), () => Shell.ShowInExplorer(t.Path), G.FolderOpen),
            Ui.Primary(L.T("Закрыть"), () => close())));
        close = W.ShowDialog(Ui.Scroll(sp, new Thickness(0, 0, 6, 0)), 560);
    }
}

public static class Shell
{
    public static void Open(string target)
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(target) { UseShellExecute = true }); } catch { }
    }

    public static void ShowInExplorer(string file)
    {
        try
        {
            if (File.Exists(file)) System.Diagnostics.Process.Start("explorer.exe", $"/select,\"{file}\"");
            else if (Directory.Exists(Path.GetDirectoryName(file))) Open(Path.GetDirectoryName(file)!);
        }
        catch { }
    }
}
