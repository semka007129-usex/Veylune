using Veylune.UI.Pages;

namespace Veylune.UI;

/// <summary>
/// Только для разработки: при переменной окружения VEYLUNE_TOUR=&lt;папка&gt; программа сама обходит разделы
/// и сохраняет снимки окна в PNG (проверка интерфейса без ручных кликов). В обычной работе не используется.
/// </summary>
public static class DevTour
{
    public static async void Run(string dir, string steps)
    {
        Directory.CreateDirectory(dir);
        var w = MainWindow.Instance;
        var originalWidgetZoom = Settings.Current.WidgetZoom;
        Widget IslandWindow() => Application.Current.Windows.OfType<Widget>().Single();
        PremiumIsland Island() => FindAll<PremiumIsland>(IslandWindow()).Single();
        void PremiumCheck(string label, bool pass) => File.AppendAllText(Path.Combine(dir, "checks.txt"), $"premium {label}: {(pass ? "PASS" : "FAIL")}{Environment.NewLine}");
        T PremiumControl<T>(string name) where T : FrameworkElement =>
            FindAll<T>(Island()).Single(c => System.Windows.Automation.AutomationProperties.GetName(c) == name);
        void Click(ButtonBase button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

        async Task CheckWidgetZoom(string label)
        {
            var window = IslandWindow();
            var previousZoom = Settings.Current.WidgetZoom;
            var (previousWidth, center, _) = Widget.DevIslandBounds;
            var frames = new List<(double Width, double Center, double Window)>();
            EventHandler measure = (_, _) => frames.Add(Widget.DevIslandBounds);
            CompositionTarget.Rendering += measure;
            try
            {
                var targetZoom = previousZoom > 1.2 ? 0.8 : 1.4;
                for (var i = 1; i <= 8; i++)
                {
                    Settings.Current.WidgetZoom = previousZoom + (targetZoom - previousZoom) * i / 8;
                    Widget.ApplyZoom(true);
                }
                Widget.ApplyZoom(false);
                var coalesced = Math.Abs(Widget.DevIslandBounds.Width - previousWidth) < 1;
                await Task.Delay(1300);
                var target = previousWidth * targetZoom / previousZoom;
                var intermediateFrames = frames.Select(f => Math.Round(f.Width)).Distinct()
                    .Count(width => width > Math.Min(previousWidth, target) + 1 && width < Math.Max(previousWidth, target) - 1);
                PremiumCheck($"{label} smooth resize in same window", coalesced && intermediateFrames >= 3
                    && ReferenceEquals(window, IslandWindow()) && Math.Abs(Widget.DevIslandBounds.Width - target) < 1.5);
                var windowSizes = frames.Select(f => Math.Round(f.Window, 1)).Distinct().Count();
                PremiumCheck($"{label} window not resized while zooming (sizes: {windowSizes})", windowSizes == 1);
                var steps = frames.Zip(frames.Skip(1), (a, b) => b.Width - a.Width).Where(d => Math.Abs(d) > 0.01).ToList();
                PremiumCheck($"{label} zoom changes in one direction", steps.All(d => d > 0) || steps.All(d => d < 0));
                var centerDrift = frames.Select(f => Math.Abs(f.Center - center)).DefaultIfEmpty(double.PositiveInfinity).Max();
                PremiumCheck($"{label} resize keeps horizontal center", centerDrift < 1);
            }
            finally
            {
                CompositionTarget.Rendering -= measure;
                Settings.Current.WidgetZoom = previousZoom;
                Widget.ApplyZoom(false);
                await Task.Delay(750);
            }
        }

        await Task.Delay(1500);
        Task pending = Task.CompletedTask;
        Action WaitFor(Func<Task> work) => () => pending = work();
        var all = new (string Name, Action Do)[]
        {
            ("home", () => w.GoRoot("home")),
            ("songs", () => w.GoRoot("songs")),
            ("play", () => { if (Library.Visible.FirstOrDefault() is { } t) Player.Play(t, Library.Visible); }),
            ("nowplaying", () => w.OpenNowPlaying()),
            ("sleep", () => { w.Back(); }),
            ("favorites", () => w.GoRoot("favorites")),
            ("eq", () => w.GoRoot("eq")),
            ("themes", () => w.GoRoot("themes")),
            ("theme-red", () => { Theme.Apply("red"); }),
            ("theme-light", () => { Theme.Apply("light"); w.GoRoot("home"); }),
            ("theme-rainbow", () => { Theme.Apply("rainbow"); w.GoRoot("themes"); }),
            ("theme-violet", () => { Theme.Apply("violet"); w.GoRoot("downloads"); }),
            ("settings", () => w.GoRoot("settings")),
            ("hotkeys", () => w.Navigate(new HotkeysPage())),
            ("about", () => w.Navigate(new AboutPage())),
            ("import", () => w.Navigate(new ImportPage())),
            ("deleted", () => w.Navigate(new DeletedPage())),
            ("menu", () => { w.GoRoot("songs"); }),
            ("dialog", () => Import.ScanDialog()),
            ("albums", () => { w.GoRoot("home"); w.Navigate(new GridPage("artists")); }),
            ("english", () => { L.Set("en"); w.GoRoot("home"); }),
            ("english-settings", () => w.GoRoot("settings")),
            ("russian", () => { L.Set("ru"); w.GoRoot("home"); }),
            ("select", () => { w.GoRoot("songs"); if (w.Current is SongsPage sp) { sp.Selecting = true; sp.Build(); var tl = FindAll<TrackList>(sp).First(); foreach (var t in tl.Tracks.Take(3)) tl.SelectedItems.Add(t); } }),
            ("customtheme", () => { var c = Theme.CreateCustom(Path.Combine(dir, "..", "dl2", "cover.jpg")); Theme.Apply("custom:" + c.Id); w.GoRoot("themes"); w.Toast(G.Palette, "toast-test"); }),
            ("toast-gone", () => { }),
            ("toast-gone2", () => { }),
            ("checkfiles", () => { w.GoRoot("settings"); Import.CheckFiles(); }),
            ("checkfiles2", () => { }),
            ("mic", () =>
            {
                var outs = MicRouter.Outputs();
                File.WriteAllText(Path.Combine(dir, "mic-outputs.txt"), string.Join(Environment.NewLine, outs.Select(o => $"{o.Id}: {o.Name}")) + Environment.NewLine + "inputs:" + Environment.NewLine + string.Join(Environment.NewLine, MicRouter.Inputs().Select(o => $"{o.Id}: {o.Name}")));
                var dummy = outs.FirstOrDefault(o => o.Name.Contains("Dummy", StringComparison.OrdinalIgnoreCase));
                if (dummy.Name is not null) Settings.Current.MicDevice = dummy.Name;
                Settings.Current.MicMusic = true;
                var err = MicRouter.Apply();
                if (Library.Visible.FirstOrDefault() is { } t) Player.Play(t, Library.Visible);
                File.AppendAllText(Path.Combine(dir, "mic-outputs.txt"), $"{Environment.NewLine}apply error: {err ?? "нет"}; running={MicRouter.Running}");
                w.GoRoot("settings");
            }),
            ("mic2", () => File.AppendAllText(Path.Combine(dir, "mic-outputs.txt"), $"{Environment.NewLine}after 1s running={MicRouter.Running} playing={Player.IsPlaying} pos={Player.Position:0.0}")),
            ("settings-mic", () => { w.GoRoot("settings"); w.Dispatcher.BeginInvoke(() => { FindAll<TextBlock>(w.Current!).FirstOrDefault(t => t.Text.StartsWith(L.T("Музыка в микрофон").ToUpperInvariant()))?.BringIntoView(new Rect(0, 0, 10, 700)); }, DispatcherPriority.ApplicationIdle); }),
            ("songs-mid", () => { w.GoRoot("songs"); w.Dispatcher.BeginInvoke(() => { if ((w.Current is null ? null : FindAll<TrackList>(w.Current).FirstOrDefault()) is { } tl && VisualTreeHelper.GetChild(tl, 0) is ScrollViewer sv) sv.ScrollToVerticalOffset(3000); }, DispatcherPriority.Background); }),
            ("widget", () => Widget.Toggle()),
            // ---- проверки обновления ----
            ("input", () => { w.GoRoot("home"); _ = Dialogs.Input(L.T("Новый плейлист"), L.T("Название плейлиста"), ""); }),
            ("input2", () => { if (FindAll<TextBox>(w).LastOrDefault() is { } tb) { tb.Text = L.T("Название плейлиста"); tb.CaretIndex = 3; } }),
            ("input-close", () => w.CloseTopDialog()),
            ("jump", () =>
            {
                Settings.Current.Muted = true; Player.Muted = true;
                w.GoRoot("songs");
                w.Dispatcher.BeginInvoke(() =>
                {
                    if ((w.Current is null ? null : FindAll<TrackList>(w.Current).FirstOrDefault()) is not { } tl || VisualTreeHelper.GetChild(tl, 0) is not ScrollViewer sv) return;
                    sv.ScrollToVerticalOffset(1500);
                    w.Dispatcher.BeginInvoke(async () =>
                    {
                        var before = sv.VerticalOffset;
                        var t = tl.Tracks[Math.Min(40, tl.Tracks.Count - 1)];
                        var sw = System.Diagnostics.Stopwatch.StartNew();
                        Player.Play(t, tl.Tracks);
                        var call = sw.Elapsed.TotalMilliseconds;
                        await Task.Delay(900);
                        var cur = (w.Current is null ? null : FindAll<TrackList>(w.Current).FirstOrDefault());
                        var after = cur is not null && VisualTreeHelper.GetChild(cur, 0) is ScrollViewer sv2 ? sv2.VerticalOffset : -1;
                        File.AppendAllText(Path.Combine(dir, "checks.txt"), $"jump: offset before={before:0} after={after:0} sameList={ReferenceEquals(cur, tl)} playCallMs={call:0} firstSoundMs={Player.StartLatencyMs:0} playing={Player.IsPlaying}{Environment.NewLine}");
                    }, DispatcherPriority.ApplicationIdle);
                }, DispatcherPriority.ApplicationIdle);
            }),
            ("next-latency", () =>
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                Player.Next();
                var call = sw.Elapsed.TotalMilliseconds;
                w.Dispatcher.BeginInvoke(async () => { await Task.Delay(500); File.AppendAllText(Path.Combine(dir, "checks.txt"), $"next: callMs={call:0} firstSoundMs={Player.StartLatencyMs:0}{Environment.NewLine}"); });
            }),
            ("seek", () =>
            {
                Player.Position = 60;
                var p1 = Player.Position;
                w.Dispatcher.BeginInvoke(async () => { await Task.Delay(400); File.AppendAllText(Path.Combine(dir, "checks.txt"), $"seek: immediately={p1:0.0} after400ms={Player.Position:0.0}{Environment.NewLine}"); });
            }),
            ("mictest", WaitFor(async () =>
            {
                Settings.Current.MicDevice = null; Settings.Current.MicVoice = false; Settings.Current.MicMusic = true;
                var err = MicRouter.Apply();
                await Task.Delay(600);
                var level = await RecordCable(1200);
                var (ok, text) = await MicRouter.TestAsync();
                File.AppendAllText(Path.Combine(dir, "checks.txt"), $"mic: apply={err ?? "ok"} running={MicRouter.Running} playing={Player.IsPlaying} musicLevelInCableOutput={level:0.0000} test={ok} :: {text.Replace(Environment.NewLine, " ")}{Environment.NewLine}");
                Settings.Current.MicMusic = false; MicRouter.Apply();
            })),
            ("eqtest", () => File.AppendAllText(Path.Combine(dir, "checks.txt"), EqTest() + Environment.NewLine)),
            ("settings-new", () => w.GoRoot("settings")),
            ("settings-scroll", () =>
            {
                if ((w.Current is null ? null : FindAll<ScrollViewer>(w.Current).FirstOrDefault()) is not { } sv) return;
                sv.ScrollToVerticalOffset(700);
                w.Dispatcher.BeginInvoke(() =>
                {
                    var before = sv.VerticalOffset;
                    w.Current!.Rebuild();
                    var after = FindAll<ScrollViewer>(w.Current).FirstOrDefault()?.VerticalOffset ?? -1;
                    File.AppendAllText(Path.Combine(dir, "checks.txt"), $"settings rebuild: before={before:0} after={after:0}{Environment.NewLine}");
                }, DispatcherPriority.ApplicationIdle);
            }),
            ("themes-new", () => w.GoRoot("themes")),
            ("picker", () => { if (w.Current is ThemesPage tp) tp.PickerDialog(); }),
            ("picker-close", () => w.CloseTopDialog()),
            ("custom-tab", () => { if (w.Current is ThemesPage tp) FindAll<ToggleButton>(tp).Skip(1).First().RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); }),
            ("nowplaying-new", () => w.OpenNowPlaying()),
            ("bt", () => { if (Library.Visible.FirstOrDefault() is { } t) Veylune.Services.BluetoothSend.Send([t]); }),
            ("widget-new", () => { Widget.Toggle(); w.Dispatcher.BeginInvoke(Widget.DevShowTip, DispatcherPriority.ApplicationIdle); }),
            // ---- проверки доработки 3 ----
            ("artists-dump", () =>
            {
                var sb = new System.Text.StringBuilder();
                foreach (var a in Library.Artists().OrderByDescending(a => a.Tracks.Count))
                    sb.AppendLine($"{a.Tracks.Count}	{a.Name}	[{string.Join(" | ", a.Aliases)}]	keys={string.Join(" | ", a.Keys)}");
                File.WriteAllText(Path.Combine(dir, "artists.txt"), sb.ToString());
                var sa = new System.Text.StringBuilder();
                foreach (var a in Library.Albums().OrderByDescending(a => a.Tracks.Count))
                    sa.AppendLine($"{a.Tracks.Count}	{a.Name}	— {a.Artist}	[{string.Join(" | ", a.Tracks.Select(t => t.Album).Distinct())}]	key={a.Key}");
                File.WriteAllText(Path.Combine(dir, "albums.txt"), sa.ToString());
                var s2 = new System.Text.StringBuilder();
                foreach (var q in new[] { "Моргенштерн", "morgenshtern", "моргенш", "Молчат дома", "cvetok", "цой", "lady gaga" })
                    s2.AppendLine($"{q}: songs={Library.Search(q).Count} artist={Library.FindArtist(q)?.Name ?? "-"} ({Library.FindArtist(q)?.Tracks.Count ?? 0})");
                File.WriteAllText(Path.Combine(dir, "search.txt"), s2.ToString());
                if (Library.FindArtist("Моргенштерн") is { } m) w.Navigate(new CollectionPage(m));
            }),
            ("artist-scroll", () =>
            {
                w.GoRoot("home");
                if (Library.FindArtist("The Living Tombstone") is { } a) w.Navigate(new CollectionPage(a));
                w.Dispatcher.BeginInvoke(() => { if (w.Current is not null && FindAll<TrackList>(w.Current).FirstOrDefault() is { } tl && VisualTreeHelper.GetChild(tl, 0) is ScrollViewer sv) sv.ScrollToVerticalOffset(600); }, DispatcherPriority.ApplicationIdle);
            }),
            ("artists-grid", () => { w.Navigate(new GridPage("artists")); w.Dispatcher.BeginInvoke(() => { if (w.Current is not null && FindAll<ScrollViewer>(w.Current).FirstOrDefault() is { } sv) sv.ScrollToVerticalOffset(800); }, DispatcherPriority.ApplicationIdle); }),
            ("settings-mic3", () => { w.GoRoot("settings"); w.Dispatcher.BeginInvoke(() => { if (w.Current is not null && FindAll<ScrollViewer>(w.Current).FirstOrDefault() is { } sv) { var tb = FindAll<TextBlock>(w.Current).FirstOrDefault(t => t.Text == L.T("Экспериментальная функция")); if (tb is not null) sv.ScrollToVerticalOffset(Math.Max(0, tb.TranslatePoint(new Point(0, 0), (UIElement)sv.Content).Y - 120)); } }, DispatcherPriority.ApplicationIdle); }),
            ("stutter", WaitFor(async () =>
            {
                // 20 секунд воспроизведения под нагрузкой (сборка мусора, перестройка страниц): считаем провалы звука
                Player.Muted = true;
                if (Library.Visible.FirstOrDefault(t => t.Format == "MP3") is not { } t) return;
                Player.Play(t, Library.Visible);
                var u0 = Player.Underruns;
                var sw = System.Diagnostics.Stopwatch.StartNew();
                var junk = new List<byte[]>();
                while (sw.Elapsed.TotalSeconds < 20)
                {
                    for (var i = 0; i < 200; i++) junk.Add(new byte[100_000]);
                    if (junk.Count > 2000) junk.Clear();
                    GC.Collect();
                    w.GoRoot(sw.Elapsed.TotalSeconds % 4 < 2 ? "songs" : "home");
                    await Task.Delay(150);
                }
                File.AppendAllText(Path.Combine(dir, "checks.txt"), $"stutter: underruns={Player.Underruns - u0} playing={Player.IsPlaying} pos={Player.Position:0.0} firstSoundMs={Player.StartLatencyMs:0}{Environment.NewLine}");
            })),
            ("wifi", () => { var wt = new WifiTransfer(); wt.Received += f => File.AppendAllText(Path.Combine(dir, "wifi-received.txt"), f + Environment.NewLine); wt.Start(); File.WriteAllText(Path.Combine(dir, "wifi.txt"), wt.Url); w.Navigate(new ImportPage()); }),
            ("usb", () => { _ = PhoneUsb.FindAsync().ContinueWith(t => File.WriteAllText(Path.Combine(dir, "usb.txt"), t.IsFaulted ? t.Exception!.ToString() : string.Join(Environment.NewLine, t.Result.Select(d => d.Name + " | " + d.Kind)))); }),
            ("winter-theme", () =>
            {
                w.GoRoot("themes");
                w.UpdateLayout();
                Click(FindAll<ToggleButton>(w.Current!).Single(b => Equals(b.Content, L.T("Эксклюзивные темы"))));
                w.UpdateLayout();
                Click(FindAll<Button>(w.Current!).Single(b => System.Windows.Automation.AutomationProperties.GetName(b) == L.T("Снежная ночь")));
                Player.Muted = true;
                if (Library.Visible.FirstOrDefault() is { } track) Player.Play(track, Library.Visible);
                Settings.Current.WidgetZoom = 1;
                if (!Widget.IsShown) Widget.Toggle();
                Widget.ApplyZoom(false);
            }),
            ("winter-home", () => w.GoRoot("home")),
            ("winter-zoom", WaitFor(() => CheckWidgetZoom("winter"))),
            ("premium-theme", () =>
            {
                w.GoRoot("themes");
                w.UpdateLayout();
                Click(FindAll<ToggleButton>(w.Current!).Single(b => Equals(b.Content, L.T("Эксклюзивные темы"))));
                w.UpdateLayout();
                Click(FindAll<Button>(w.Current!).Single(b => System.Windows.Automation.AutomationProperties.GetName(b) == L.T("Монохром Премиум")));
                PremiumCheck("exclusive tab and theme", Theme.Active.Id == Theme.PremiumMonoId);
            }),
            ("premium-plain", () =>
            {
                Player.Muted = true;
                if (Library.Visible.FirstOrDefault(t => !t.HasCover) is { } track) Player.Play(track, Library.Visible);
                Settings.Current.WidgetZoom = 1;
                if (!Widget.IsShown) Widget.Toggle();
                Widget.ApplyZoom(false);
                PremiumCheck("fallback cover", Island().IsVisible && Player.Current is { HasCover: false });
                var window = IslandWindow();
                PremiumCheck("Veylune logo as fallback", FindAll<Border>(Island()).Any(b => b.IsVisible
                    && b.OpacityMask is ImageBrush { ImageSource: BitmapImage logo }
                    && logo.UriSource.OriginalString.EndsWith("/Assets/logo.png", StringComparison.OrdinalIgnoreCase)));
                window.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, Environment.TickCount) { RoutedEvent = Mouse.MouseEnterEvent });
                PremiumCheck("no close button in premium mode", !FindAll<Button>(window).Any(b => b.IsVisible && Equals(b.ToolTip, L.T("Скрыть виджет"))));
                PremiumCheck("compact base size", Math.Abs(Widget.DevIslandBounds.Width - 382.5) < 1);
            }),
            ("premium-menu", () =>
            {
                var island = Island();
                var menu = PremiumControl<ToggleButton>(L.T("Показать дополнительные кнопки"));
                var slider = PremiumControl<Slider>(L.T("Позиция воспроизведения"));
                bool Hits(FrameworkElement element, double x) =>
                    island.InputHitTest(element.TranslatePoint(new Point(x, element.ActualHeight / 2), island)) is DependencyObject hit
                        && ReferenceEquals(Dialogs.FindParent<Control>(hit), element);
                PremiumCheck("menu and seek hit targets", Hits(menu, menu.ActualWidth / 2) && Hits(menu, menu.ActualWidth - 1) && Hits(slider, 1));
                menu.IsChecked = true;
                PremiumCheck("drawer opens", PremiumControl<Button>(L.T("Предыдущая")).IsVisible);
            }),
            ("premium-seek", () =>
            {
                if (Player.Duration < 25) { PremiumCheck("playback fixture is at least 25 s", false); return; }
                var rail = PremiumControl<Slider>(L.T("Позиция воспроизведения"));
                rail.Value = 12;
                PremiumCheck("seek by progress", Math.Abs(Player.Position - 12) < 1);
                var first = Player.Current;
                Click(PremiumControl<Button>(L.T("Следующая")));
                PremiumCheck("next track", Player.Current is not null && Player.Current != first);
                rail.Value = 12;
                var beyondRestartThreshold = Player.Position > 3;
                Click(PremiumControl<Button>(L.T("Предыдущая")));
                PremiumCheck("previous track after three seconds", beyondRestartThreshold && Player.Current == first);
                var shuffled = Player.Shuffle;
                Click(PremiumControl<ToggleButton>(shuffled ? L.T("Случайный порядок песен") : L.T("Песни по порядку")));
                PremiumCheck("shuffle", Player.Shuffle != shuffled);
                Click(PremiumControl<Button>(L.T("Пауза")));
                PremiumCheck("pause", !Player.IsPlaying);
                Click(PremiumControl<Button>(L.T("Играть")));
                PremiumCheck("resume", Player.IsPlaying);
                if (!Player.Shuffle) Player.ToggleShuffle();
                if (first is not null)
                {
                    Player.Play(first, Library.Visible);
                    Player.Play(first, Library.Visible);
                    Click(PremiumControl<Button>(L.T("Предыдущая")));
                }
                PremiumCheck("previous skips current track in shuffle history", first is not null && Player.Current != first);
            }),
            ("premium-cover", () =>
            {
                if (Library.Visible.FirstOrDefault(t => t.HasCover) is { } track) Player.Play(track, Library.Visible);
                if (FindAll<ToggleButton>(Island()).FirstOrDefault(b => b.ToolTip as string == L.T("Скрыть дополнительные кнопки")) is { } drawer)
                    drawer.IsChecked = false;
            }),
            ("premium-zoom", WaitFor(async () =>
            {
                var cover = Player.Current?.Thumb;
                PremiumCheck("track cover retains original color", cover is not null && FindAll<Border>(Island())
                    .Any(b => b.Background is ImageBrush { ImageSource: { } image } && ReferenceEquals(image, cover)));
                await CheckWidgetZoom("exclusive");
            })),
            ("premium-ink", WaitFor(async () =>
            {
                // Белое и чёрное окно под островком: цвет должен перетечь в тёмный и обратно в светлый
                var (islandWidth, islandCenter, _) = Widget.DevIslandBounds;
                var island = IslandWindow();
                var backdrop = new Window
                {
                    WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, ShowActivated = false, Topmost = true,
                    Left = islandCenter - islandWidth / 2 - 40, Top = island.Top, Width = islandWidth + 80, Height = island.Height + 40, Background = Brushes.White,
                };
                backdrop.Show();
                try
                {
                    await Task.Delay(1800);
                    Save(island, Path.Combine(dir, "ink-White.png"), backdrop.Background);
                    var onWhite = Island().DevTitleInk;
                    PremiumCheck($"ink dark on white ({onWhite})", onWhite.R < 80 && onWhite.G < 80 && onWhite.B < 80);
                    backdrop.Background = new SolidColorBrush(Color.FromRgb(20, 70, 200));
                    await Task.Delay(1800);
                    Save(island, Path.Combine(dir, "ink-Blue.png"), backdrop.Background);
                    var onBlue = Island().DevTitleInk;
                    PremiumCheck("pause glyph dark on light disc", Island().DevPlayInk.R < 60);
                    PremiumCheck($"ink light on blue ({onBlue})", onBlue.R > 200 && onBlue.B > 200);
                    backdrop.Background = new SolidColorBrush(Color.FromRgb(255, 214, 60));
                    await Task.Delay(1800);
                    Save(island, Path.Combine(dir, "ink-Yellow.png"), backdrop.Background);
                    var onYellow = Island().DevTitleInk;
                    PremiumCheck($"ink tinted dark on yellow ({onYellow})", onYellow.R < 90 && onYellow.R > onYellow.B);
                    backdrop.Background = new SolidColorBrush(Color.FromRgb(126, 126, 126));
                    await Task.Delay(1800);
                    Save(island, Path.Combine(dir, "ink-Gray.png"), backdrop.Background);
                    var onGray = Island().DevTitleInk;
                    PremiumCheck("pause glyph light on dark disc", Island().DevPlayInk.R > 200);
                    PremiumCheck($"ink dark on gray ({onGray})", onGray.R < 80);
                }
                finally { backdrop.Close(); }
            })),
            ("premium-return", () =>
            {
                var window = IslandWindow();
                Settings.Current.WidgetZoom = originalWidgetZoom;
                Theme.Apply("violet");
                PremiumCheck("standard widget restored", !Island().IsVisible && Widget.IsShown && ReferenceEquals(window, IslandWindow()));
            }),
            ("premium-standard-zoom", WaitFor(async () =>
            {
                var window = IslandWindow();
                window.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, Environment.TickCount) { RoutedEvent = Mouse.MouseEnterEvent });
                PremiumCheck("standard close button still available", FindAll<Button>(window).Any(b => b.IsVisible && Equals(b.ToolTip, L.T("Скрыть виджет"))));
                try { await CheckWidgetZoom("standard"); }
                finally
                {
                    Settings.Current.WidgetZoom = originalWidgetZoom;
                    Widget.ApplyZoom(false);
                }
            })),
        };
        var only = steps.Split(',', StringSplitOptions.RemoveEmptyEntries);
        foreach (var (name, act) in all)
        {
            // Эти сценарии требуют отдельной библиотеки с двумя тестовыми треками.
            var islandStep = name.StartsWith("premium-", StringComparison.Ordinal) || name.StartsWith("winter-", StringComparison.Ordinal);
            if (islandStep && !only.Contains(name)) continue;
            if (only.Length > 0 && !only.Contains(name) && !only.Contains("all")) continue;
            try
            {
                pending = Task.CompletedTask;
                act();
                await pending;
            }
            catch (Exception ex)
            {
                Paths.Log(ex, "tour " + name);
                File.AppendAllText(Path.Combine(dir, "checks.txt"), $"{name}: FAIL {ex.Message}{Environment.NewLine}");
            }
            await Task.Delay(name.StartsWith("theme") ? 900 : 1100);
            Save(w, Path.Combine(dir, name + ".png"));
            if (name is "widget" or "widget-new")
                foreach (Window win in Application.Current.Windows)
                    if (win is Widget) Save(win, Path.Combine(dir, "widget-island.png"));
            if (islandStep && Widget.IsShown)
                Save(IslandWindow(), Path.Combine(dir, name + "-island.png"));
        }
        File.WriteAllText(Path.Combine(dir, "done.txt"), "ok");
    }

    static List<T> FindAll<T>(DependencyObject root) where T : DependencyObject
    {
        var list = new List<T>();
        void Walk(DependencyObject d)
        {
            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++)
            {
                var c = VisualTreeHelper.GetChild(d, i);
                if (c is T t) list.Add(t);
                Walk(c);
            }
        }
        Walk(root);
        return list;
    }

    /// <summary>Записать «CABLE Output» и вернуть средний уровень (RMS).</summary>
    static async Task<double> RecordCable(int ms)
    {
        var cap = -1;
        for (var i = 0; i < NAudio.Wave.WaveIn.DeviceCount; i++)
            if (NAudio.Wave.WaveIn.GetCapabilities(i).ProductName.StartsWith("CABLE Output", StringComparison.OrdinalIgnoreCase)) cap = i;
        if (cap < 0) return -1;
        double sum = 0; long n = 0;
        var gate = new object();
        using var rec = new NAudio.Wave.WaveInEvent { DeviceNumber = cap, WaveFormat = new NAudio.Wave.WaveFormat(48000, 16, 1), BufferMilliseconds = 40 };
        rec.DataAvailable += (_, e) => { lock (gate) for (var i = 0; i + 1 < e.BytesRecorded; i += 2) { var v = BitConverter.ToInt16(e.Buffer, i) / 32768.0; sum += v * v; n++; } };
        rec.StartRecording();
        await Task.Delay(ms);
        rec.StopRecording();
        lock (gate) return n > 0 ? Math.Sqrt(sum / n) : 0;
    }

    /// <summary>Эквалайзер на настоящей песне: нет ли перегрузки (значения за ±1) на пресетах с подъёмом.</summary>
    static string EqTest()
    {
        var t = Library.Visible.FirstOrDefault(x => x.Format == "MP3");
        if (t is null) return "eq: no mp3";
        var sb = new System.Text.StringBuilder("eq:");
        foreach (var id in new[] { "flat", "bass", "superbass", "rock", "electronic", "pop", "loudness" })
        {
            using var r = AudioEngine.CreateReader(t.Path);
            NAudio.Wave.ISampleProvider sp = NAudio.Wave.WaveExtensionMethods.ToSampleProvider(r);
            if (sp.WaveFormat.Channels == 1) sp = new NAudio.Wave.SampleProviders.MonoToStereoSampleProvider(sp);
            var eq = new EqualizerProvider(sp);
            eq.Update(new EqSettings { Gains = (float[])EqPresets.All.First(p => p.Id == id).Gains.Clone(), Preset = id });
            var buf = new float[8192];
            double max = 0; long over = 0, total = 0;
            for (var k = 0; k < 400; k++)
            {
                var n = eq.Read(buf, 0, buf.Length);
                if (n <= 0) break;
                for (var i = 0; i < n; i++) { var a = Math.Abs(buf[i]); if (a > max) max = a; if (a > 0.999) over++; }
                total += n;
            }
            sb.Append($" {id}: max={max:0.000} over1={over}/{total};");
        }
        return sb.ToString();
    }

    static void Save(Window w, string file, Brush? background = null)
    {
        try
        {
            if (w.Content is not FrameworkElement fe || fe.ActualWidth <= 0) return;
            var visual = w is Widget ? w : fe;
            var dpi = VisualTreeHelper.GetDpi(visual);
            var rtb = new RenderTargetBitmap((int)Math.Ceiling(visual.ActualWidth * dpi.DpiScaleX), (int)Math.Ceiling(visual.ActualHeight * dpi.DpiScaleY), dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
            if (background != null)
            {
                var layer = new DrawingVisual();
                using (var ctx = layer.RenderOpen()) ctx.DrawRectangle(background, null, new Rect(visual.RenderSize));
                rtb.Render(layer);
            }
            rtb.Render(visual);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(rtb));
            using var fs = File.Create(file);
            enc.Save(fs);
        }
        catch (Exception ex) { Paths.Log(ex, "shot"); }
    }
}
