namespace Veylune.UI;

/// <summary>Найденный при сканировании файл.</summary>
public sealed class FoundFile(string path, long size) : Notify
{
    public string Path { get; } = path;
    public long Size { get; } = size;
    public string Name => System.IO.Path.GetFileName(Path);
    public string Folder => System.IO.Path.GetDirectoryName(Path) ?? "";
    public string SizeText => Fmt.Size(Size);
    bool _c = true;
    public bool Checked { get => _c; set { if (_c == value) return; _c = value; Raise(); Changed?.Invoke(); } }
    public Action? Changed;
    /// <summary>Объект оболочки Windows (для файлов на телефоне).</summary>
    public object? ShellItem { get; init; }
}

/// <summary>Добавление музыки: с прогрессом, сканирование компьютера, окно выбора найденных файлов.</summary>
public static class Import
{
    static MainWindow W => MainWindow.Instance;

    public static async Task<int> AddWithProgress(IList<string> files)
    {
        if (files.Count == 0) return 0;
        Action close = () => { };
        ProgressBar? bar = null;
        TextBlock? text = null;
        if (files.Count > 8)
        {
            var sp = new StackPanel();
            sp.Children.Add(Dialogs.Header(G.Download, L.T("Добавление музыки"), L.T("Читаю теги и обложки…")));
            bar = new ProgressBar { Height = 6, Margin = new Thickness(0, 18, 0, 8), Maximum = files.Count, Foreground = Theme.AccentGrad, Background = Theme.B("SurfaceHi"), BorderThickness = new Thickness(0) };
            text = Ui.Text("", 13, "TextDim");
            sp.Children.Add(bar); sp.Children.Add(text);
            close = W.ShowDialog(sp, 420, closeOnBackdrop: false);
        }
        var progress = new Progress<(int Done, int Total)>(p =>
        {
            if (bar is null) return;
            bar.Maximum = p.Total; bar.Value = p.Done;
            text!.Text = L.F("{0} из {1}", p.Done, p.Total);
        });
        int n;
        try { n = await Library.AddFilesAsync(files, progress); }
        finally { close(); }
        var skipped = files.Count - n;
        W.Toast(n > 0 ? G.Check : G.Info, n > 0
            ? L.F("Добавлено: {0}", L.Songs(n)) + (skipped > 0 ? " · " + L.F("уже были: {0}", skipped) : "")
            : L.T("Новых песен нет — все уже в программе"));
        return n;
    }

    public static async void AddFilesDialog()
    {
        var dlg = new Microsoft.Win32.OpenFileDialog { Multiselect = true, Filter = Paths.AudioFilter, Title = L.T("Выберите музыку") };
        if (dlg.ShowDialog() == true) await AddWithProgress(dlg.FileNames);
    }

    public static async void AddFolderDialog()
    {
        var dlg = new Microsoft.Win32.OpenFolderDialog { Title = L.T("Выберите папку с музыкой"), Multiselect = true };
        if (dlg.ShowDialog() != true) return;
        var folders = dlg.FolderNames;
        var files = await Task.Run(() => folders.SelectMany(f => SafeEnum(f, 0, skipShort: false)).Select(f => f.Path).ToList());
        if (files.Count == 0) { W.Toast(G.Info, L.T("В папке нет музыки")); return; }
        await AddWithProgress(files);
    }

    static long Size(string f) { try { return new FileInfo(f).Length; } catch { return 0; } }

    // ---------------- Сканирование ----------------

    static readonly HashSet<string> SkipDirs = new(StringComparer.OrdinalIgnoreCase)
    {
        "Windows", "Program Files", "Program Files (x86)", "ProgramData", "AppData", "$Recycle.Bin", "System Volume Information", "Recovery",
        "node_modules", ".git", ".vs", ".nuget", "obj", "steamapps", "SteamLibrary", "Epic Games", "Riot Games", "XboxGames", "WindowsApps",
        "$WinREAgent", "PerfLogs", "Config.Msi", "MSOCache", "Intel", "AMD", "NVIDIA", "OneDriveTemp", "Temp", "cache", "Cache",
    };

    public static IEnumerable<FoundFile> SafeEnum(string root, int depth, bool skipShort, CancellationToken ct = default, Action<string>? folder = null)
    {
        if (depth > 18 || ct.IsCancellationRequested) yield break;
        folder?.Invoke(root);
        string[] files = [], dirs = [];
        try { files = Directory.GetFiles(root); } catch { }
        foreach (var f in files)
        {
            if (ct.IsCancellationRequested) yield break;
            if (!Paths.IsAudio(f)) continue;
            var size = Size(f);
            // Короткие системные и игровые звуки пропускаем
            if (skipShort && (size < 250_000 || (f.EndsWith(".wav", StringComparison.OrdinalIgnoreCase) && size < 1_500_000))) continue;
            yield return new FoundFile(f, size);
        }
        try { dirs = Directory.GetDirectories(root); } catch { }
        foreach (var d in dirs)
        {
            if (ct.IsCancellationRequested) yield break;
            var name = Path.GetFileName(d);
            if (SkipDirs.Contains(name) || name.StartsWith('.') || name.StartsWith('$')) continue;
            try { if ((new DirectoryInfo(d).Attributes & (FileAttributes.ReparsePoint | FileAttributes.System)) != 0) continue; } catch { continue; }
            foreach (var f in SafeEnum(d, depth + 1, skipShort, ct, folder)) yield return f;
        }
    }

    static IEnumerable<string> QuickRoots()
    {
        var user = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var list = new List<string>
        {
            Environment.GetFolderPath(Environment.SpecialFolder.MyMusic),
            Path.Combine(user, "Downloads"),
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            Environment.GetFolderPath(Environment.SpecialFolder.MyVideos),
            Path.Combine(user, "OneDrive"),
            Path.Combine(user, "Yandex.Disk"),
            Path.Combine(user, "Google Drive"),
        };
        return list.Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase);
    }

    static IEnumerable<string> AllDrives() =>
        DriveInfo.GetDrives().Where(d => { try { return d.IsReady && d.DriveType is DriveType.Fixed or DriveType.Removable; } catch { return false; } }).Select(d => d.RootDirectory.FullName);

    /// <summary>Окно «Сканировать файлы»: поиск музыки на ПК, затем выбор, что добавить.</summary>
    public static void ScanDialog()
    {
        var sp = new StackPanel();
        sp.Children.Add(Dialogs.Header(G.Search, L.T("Сканировать файлы"), L.T("Veylune найдёт музыку на компьютере и покажет список. Ничего не добавится без вашего выбора.")));
        var quick = new ToggleButton { Style = Ui.S("Chip"), Content = L.T("Быстро: Музыка, Загрузки, Рабочий стол, Документы"), IsChecked = true, Margin = new Thickness(0, 16, 0, 8), HorizontalAlignment = HorizontalAlignment.Left };
        var full = new ToggleButton { Style = Ui.S("Chip"), Content = L.T("Полностью: все диски компьютера (дольше)"), HorizontalAlignment = HorizontalAlignment.Left };
        quick.Click += (_, _) => { quick.IsChecked = true; full.IsChecked = false; };
        full.Click += (_, _) => { full.IsChecked = true; quick.IsChecked = false; };
        sp.Children.Add(quick); sp.Children.Add(full);
        Action close = () => { };
        var status = Ui.Text("", 12.5, "TextDim", margin: new Thickness(0, 14, 0, 0));
        sp.Children.Add(status);
        var cts = new CancellationTokenSource();
        Button? start = null;
        start = Ui.Primary(L.T("Начать поиск"), async () =>
        {
            start!.IsEnabled = false; quick.IsEnabled = false; full.IsEnabled = false;
            var roots = full.IsChecked == true ? AllDrives().ToList() : QuickRoots().ToList();
            var count = 0;
            var last = DateTime.MinValue;
            var found = await Task.Run(() =>
            {
                var res = new List<FoundFile>();
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var r in roots)
                    foreach (var f in SafeEnum(r, 0, skipShort: true, cts.Token, d =>
                             {
                                 if ((DateTime.Now - last).TotalMilliseconds < 120) return;
                                 last = DateTime.Now;
                                 status.Dispatcher.BeginInvoke(() => status.Text = L.F("Найдено: {0} · {1}", count, Ui.Clip(d, 60)));
                             }))
                    {
                        if (cts.IsCancellationRequested) break;
                        if (!seen.Add(f.Path)) continue;
                        res.Add(f);
                        count++;
                    }
                return res;
            });
            if (cts.IsCancellationRequested) return;
            close();
            var fresh = found.Where(f => !Library.Contains(f.Path)).OrderBy(f => f.Folder).ThenBy(f => f.Name).ToList();
            ShowResults(L.T("Найденная музыка"), fresh, found.Count - fresh.Count);
        }, G.Search);
        sp.Children.Add(Dialogs.Buttons(Ui.Ghost(L.T("Закрыть"), () => close()), start));
        close = W.ShowDialog(sp, 520, onClose: () => cts.Cancel());
    }

    /// <summary>Окно со списком найденных файлов и флажками «добавить».</summary>
    public static void ShowResults(string title, List<FoundFile> files, int? already, Func<List<FoundFile>, Task<List<string>>>? prepare = null)
    {
        var dock = new DockPanel { Height = Math.Min(640, W.ActualHeight / W.UiScale - 110) };
        var sub = files.Count == 0 ? L.T("Новой музыки не найдено") : L.F("Новых файлов: {0}", files.Count) + (already > 0 ? " · " + L.F("уже в программе: {0}", already) : "");
        var head = Dialogs.Header(G.Note, title, sub);
        DockPanel.SetDock(head, Dock.Top);
        dock.Children.Add(head);
        Action close = () => { };
        var count = Ui.Text("", 13, "TextDim");
        var add = Ui.Primary(L.T("Добавить выбранные"), async () =>
        {
            var sel = files.Where(f => f.Checked).ToList();
            close();
            var paths = prepare is not null ? await prepare(sel) : sel.Select(f => f.Path).ToList();
            await AddWithProgress(paths);
        }, G.Add);
        void Upd() { var n = files.Count(f => f.Checked); count.Text = L.F("Выбрано: {0} из {1}", n, files.Count); add.IsEnabled = n > 0; }
        foreach (var f in files) f.Changed = Upd;

        if (files.Count > 0)
        {
            var tools = new Grid { Margin = new Thickness(0, 14, 0, 8) };
            tools.ColumnDefinitions.Add(new ColumnDefinition());
            tools.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var filter = Ui.Input(L.T("Фильтр по названию или папке"));
            tools.Children.Add(filter);
            var all = Ui.Ghost(L.T("Выбрать все"), () => { }, G.Check);
            var allOn = true;
            all.Click += (_, _) => { allOn = !allOn; foreach (var f in files) f.Checked = allOn; };
            all.Margin = new Thickness(8, 0, 0, 0);
            Grid.SetColumn(all, 1);
            tools.Children.Add(all);
            DockPanel.SetDock(tools, Dock.Top);
            dock.Children.Add(tools);
            var list = new ListBox { Style = Ui.S("List"), ItemTemplate = (DataTemplate)Application.Current.Resources["FileRow"], ItemsSource = files };
            list.PreviewMouseLeftButtonUp += (_, e) =>
            {
                if (e.OriginalSource is DependencyObject d && Dialogs.FindParent<CheckBox>(d) is null && Dialogs.FindParent<ListBoxItem>(d)?.DataContext is FoundFile f) f.Checked = !f.Checked;
            };
            filter.TextChanged += (_, _) =>
            {
                var q = filter.Text.Trim();
                list.ItemsSource = q.Length == 0 ? files : files.Where(f => f.Path.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();
            };
            var bottom = new Grid { Margin = new Thickness(0, 12, 0, 0) };
            count.VerticalAlignment = VerticalAlignment.Center;
            bottom.Children.Add(count);
            var btns = Dialogs.Buttons(Ui.Ghost(L.T("Закрыть"), () => close()), add);
            btns.Margin = new Thickness(0);
            bottom.Children.Add(btns);
            DockPanel.SetDock(bottom, Dock.Bottom);
            dock.Children.Add(bottom);
            dock.Children.Add(list);
        }
        else
        {
            var b = Dialogs.Buttons(Ui.Primary(L.T("Закрыть"), () => close()));
            DockPanel.SetDock(b, Dock.Bottom);
            dock.Children.Add(b);
            dock.Children.Add(new Border());
            dock.Height = double.NaN;
        }
        Upd();
        close = W.ShowDialog(dock, 640);
    }

    static readonly System.Text.RegularExpressions.Regex VoiceName = new(
        @"^(PTT|AUD|VN)-\d{8}-WA\d+|^audio_\d{4}-\d{2}-\d{2}|^voice[_-]|^Голосовое", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    /// <summary>Похоже на голосовое сообщение из мессенджера (WhatsApp PTT-…-WA…, Telegram audio_…).</summary>
    public static bool IsVoiceMessage(Track t) => VoiceName.IsMatch(Path.GetFileNameWithoutExtension(t.Path));

    /// <summary>Проверка файла: открывается ли он декодером и есть ли в нём звук.</summary>
    static string? Problem(Track t)
    {
        if (!File.Exists(t.Path)) return L.T("файл не найден");
        try
        {
            using var r = AudioEngine.CreateReader(t.Path);
            var buf = new byte[Math.Max(4096, r.WaveFormat.AverageBytesPerSecond / 4)];
            if (r.Read(buf, 0, buf.Length) <= 0) return L.T("в файле нет звука");
            return null;
        }
        catch { return L.T("файл повреждён или это не музыка"); }
    }

    /// <summary>Проверка библиотеки: битые и отсутствующие файлы, голосовые сообщения — с удалением одной кнопкой.</summary>
    public static void CheckFiles()
    {
        var tracks = Library.All.ToList();
        if (tracks.Count == 0) { Dialogs.Message(G.Info, L.T("Проверка файлов"), L.T("Библиотека пуста.")); return; }
        var sp = new StackPanel();
        sp.Children.Add(Dialogs.Header(G.Shield, L.T("Проверка файлов"), L.T("Veylune пробует открыть каждую песню и ищет битые, пропавшие и не музыкальные файлы.")));
        var bar = new ProgressBar { Height = 6, Margin = new Thickness(0, 18, 0, 8), Maximum = tracks.Count, Foreground = Theme.AccentGrad, Background = Theme.B("SurfaceHi"), BorderThickness = new Thickness(0) };
        var text = Ui.Text("", 12.5, "TextDim");
        sp.Children.Add(bar); sp.Children.Add(text);
        var cts = new CancellationTokenSource();
        Action close = () => { };
        sp.Children.Add(Dialogs.Buttons(Ui.Ghost(L.T("Отмена"), () => close())));
        close = W.ShowDialog(sp, 460, false, () => cts.Cancel());
        _ = Run();

        async Task Run()
        {
            var bad = new List<(Track T, string Why)>();
            var done = 0;
            await Task.Run(() => Parallel.ForEach(tracks, new ParallelOptions { MaxDegreeOfParallelism = 3, CancellationToken = cts.Token }, t =>
            {
                var why = Problem(t);
                if (why is null && IsVoiceMessage(t)) why = L.T("голосовое сообщение");
                if (why is not null) lock (bad) bad.Add((t, why));
                var n = Interlocked.Increment(ref done);
                if (n % 4 == 0 || n == tracks.Count)
                    bar.Dispatcher.BeginInvoke(() => { bar.Value = n; text.Text = L.F("{0} из {1}", n, tracks.Count); });
            })).ContinueWith(_ => { });
            if (cts.IsCancellationRequested) return;
            close();
            ShowBad(bad);
        }
    }

    static void ShowBad(List<(Track T, string Why)> bad)
    {
        if (bad.Count == 0) { Dialogs.Message(G.Check, L.T("Всё в порядке"), L.T("Битых и пропавших файлов не найдено — все песни открываются.")); return; }
        var dock = new DockPanel { Height = Math.Min(640, W.ActualHeight / W.UiScale - 110) };
        var voice = bad.Count(b => b.Why == L.T("голосовое сообщение"));
        var head = Dialogs.Header(G.Warning, L.T("Найдены проблемные файлы"),
            L.F("Не открываются или пропали: {0}. Голосовые сообщения: {1}. Отмеченные файлы можно убрать из программы или удалить с устройства в корзину.", bad.Count - voice, voice));
        DockPanel.SetDock(head, Dock.Top);
        dock.Children.Add(head);
        var picks = new List<(Dialogs.Pick P, string Why)>();
        var list = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
        foreach (var g in bad.GroupBy(b => b.Why))
        {
            list.Children.Add(Ui.Text($"{g.Key} · {g.Count()}", 13, "AccentFg", FontWeights.SemiBold, margin: new Thickness(4, 8, 0, 4)));
            foreach (var (t, why) in g.OrderBy(x => x.T.FileName))
            {
                var p = new Dialogs.Pick(t) { Checked = true };
                picks.Add((p, why));
                var cb = Ui.Check($"{t.FileName}", true, v => p.Checked = v);
                cb.ToolTip = t.Path;
                cb.Margin = new Thickness(4, 3, 0, 3);
                list.Children.Add(cb);
            }
        }
        Action close = () => { };
        List<Track> Sel() => picks.Where(x => x.P.Checked).Select(x => x.P.Track).ToList();
        var bottom = Dialogs.Buttons(
            Ui.Ghost(L.T("Закрыть"), () => close()),
            Ui.Ghost(L.T("Удалить с устройства"), () => { var s = Sel(); if (s.Count == 0) return; close(); TrackActions.DeleteFromDevice(s); }, G.Delete),
            Ui.Primary(L.T("Убрать из программы"), () =>
            {
                var s = Sel();
                if (s.Count == 0) return;
                Player.RemoveFromQueue(s);
                Library.Remove(s, false);
                W.Toast(G.Check, L.F("Убрано из программы: {0}", L.Songs(s.Count)));
                close();
            }, G.Clear));
        DockPanel.SetDock(bottom, Dock.Bottom);
        dock.Children.Add(bottom);
        dock.Children.Add(Ui.Scroll(list, new Thickness(0, 0, 8, 0)));
        close = W.ShowDialog(dock, 620);
    }

    /// <summary>Поиск повторяющихся песен и удаление повторов.</summary>
    public static void Duplicates()
    {
        var groups = Library.Duplicates();
        if (groups.Count == 0) { Dialogs.Message(G.Check, L.T("Повторов нет"), L.T("В библиотеке нет повторяющихся песен.")); return; }
        var dock = new DockPanel { Height = Math.Min(640, W.ActualHeight / W.UiScale - 110) };
        var head = Dialogs.Header(G.Duplicate, L.T("Повторяющиеся песни"), L.F("Найдено групп: {0}. Отмечены лишние копии (оставляем файл с лучшим качеством) — их можно убрать из программы.", groups.Count));
        DockPanel.SetDock(head, Dock.Top);
        dock.Children.Add(head);
        var picks = new List<Dialogs.Pick>();
        var sp = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
        foreach (var g in groups)
        {
            var box = new StackPanel();
            box.Children.Add(Ui.Text($"{g[0].Title} — {g[0].ArtistText}", 14.5, "Text", FontWeights.SemiBold, margin: new Thickness(4, 0, 0, 6)));
            for (var i = 0; i < g.Count; i++)
            {
                var t = g[i];
                var p = new Dialogs.Pick(t) { Checked = i > 0 };
                picks.Add(p);
                var cb = Ui.Check($"{t.FileName}  ·  {t.Format} {(t.Bitrate > 0 ? t.Bitrate + " kbps" : "")} · {t.DurationText} · {Fmt.Size(t.Size)}", p.Checked, v => p.Checked = v);
                cb.ToolTip = t.Path;
                cb.Margin = new Thickness(4, 3, 0, 3);
                box.Children.Add(cb);
            }
            sp.Children.Add(new Border { Background = Theme.B("Surface"), CornerRadius = new CornerRadius(14), Padding = new Thickness(12), Margin = new Thickness(0, 0, 0, 10), Child = box });
        }
        Action close = () => { };
        var bottom = Dialogs.Buttons(Ui.Ghost(L.T("Закрыть"), () => close()), Ui.Primary(L.T("Убрать отмеченные"), () =>
        {
            var sel = picks.Where(p => p.Checked).Select(p => p.Track).ToList();
            if (sel.Count == 0) return;
            Player.RemoveFromQueue(sel);
            Library.Remove(sel, false);
            W.Toast(G.Check, L.F("Убрано повторов: {0}", sel.Count));
            close();
        }, G.Clear));
        DockPanel.SetDock(bottom, Dock.Bottom);
        dock.Children.Add(bottom);
        dock.Children.Add(Ui.Scroll(sp, new Thickness(0, 0, 8, 0)));
        close = W.ShowDialog(dock, 640);
    }
}
