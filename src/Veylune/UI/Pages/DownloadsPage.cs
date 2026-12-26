namespace Veylune.UI.Pages;

/// <summary>Загрузки: «Добавить файл», «Сканировать файлы», папка, импорт с телефона, недавно добавленные.</summary>
public sealed class DownloadsPage : View
{
    public override string Nav => "downloads";

    static Button BigAction(string glyph, string title, string desc, Action click, bool primary)
    {
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition());
        var ic = new Border { Width = 42, Height = 42, CornerRadius = new CornerRadius(13), Background = primary ? Theme.AccentGrad : Theme.B("AccentSoft"), Child = Ui.Icon(glyph, 18, primary ? "AccentText" : "AccentFg") };
        g.Children.Add(ic);
        var sp = new StackPanel { Margin = new Thickness(16, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        sp.Children.Add(Ui.Text(title, 14.5, "Text", FontWeights.SemiBold));
        sp.Children.Add(Ui.Text(desc, 11.5, "TextDim", wrap: true, margin: new Thickness(0, 3, 0, 0)));
        Grid.SetColumn(sp, 1);
        g.Children.Add(sp);
        var border = new Border { Background = Theme.B("Surface"), BorderBrush = Theme.B("Border"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(16), Padding = new Thickness(14), Child = g };
        var b = new Button { Style = Ui.S("Btn.Bare"), Content = border };
        b.MouseEnter += (_, _) => { border.BorderBrush = Theme.B("Accent"); border.Background = Theme.B("SurfaceHi"); };
        b.MouseLeave += (_, _) => { border.BorderBrush = Theme.B("Border"); border.Background = Theme.B("Surface"); };
        b.Click += (_, _) => click();
        return b;
    }

    public override void Build()
    {
        Children.Clear();
        var title = Ui.PageTitle(L.T("Загрузки"), L.T("Добавляйте музыку с компьютера и телефона"));
        var top = new StackPanel();
        var grid = new AdaptiveGrid { MinItemWidth = 220, Spacing = 12, MinColumns = 1 };
        grid.Children.Add(BigAction(G.Add, L.T("Добавить файл"), L.T("MP3, FLAC, M4A, WAV, OGG, OPUS, WMA, AAC и другие"), Import.AddFilesDialog, true));
        grid.Children.Add(BigAction(G.Search, L.T("Сканировать файлы"), L.T("Найти музыку на компьютере и выбрать, что добавить"), Import.ScanDialog, true));
        grid.Children.Add(BigAction(G.FolderOpen, L.T("Добавить папку"), L.T("Вся музыка из выбранной папки"), Import.AddFolderDialog, false));
        grid.Children.Add(BigAction(G.Phone, L.T("Импорт с телефона"), L.T("Wi‑Fi, USB-кабель, Bluetooth, карта памяти"), () => Main.Navigate(new ImportPage()), false));
        top.Children.Add(grid);
        top.Children.Add(Ui.Text(L.T("Совет: файлы и папки можно просто перетащить в окно программы."), 12.5, "TextFaint", margin: new Thickness(4, 12, 0, 12)));
        top.Children.Add(ImportPage.ImportFolderPanel(Build));
        var recent = Library.Visible.OrderByDescending(t => t.Added).Take(50).ToList();
        if (recent.Count > 0) top.Children.Add(Ui.SectionHeader(L.T("Недавно добавленные"), () => { Settings.Current.SongsSort = "added"; Main.GoRoot("songs"); }, L.T("Все песни")));
        // Заголовок закреплён; кнопки и недавно добавленные песни прокручиваются вместе
        // (раньше кнопки занимали верх, и на невысоком окне для списка почти не оставалось места)
        if (recent.Count > 0)
        {
            var list = new TrackList { Header = top };
            list.SetTracks(recent);
            Children.Add(Ui.Pinned(title, list));
        }
        else Children.Add(Ui.PinnedScroll(title, top));
    }
}

/// <summary>Импорт музыки с телефона и других устройств.</summary>
public sealed class ImportPage : View
{
    public override string Nav => "settings";
    WifiTransfer? _wifi;
    StackPanel? _received;

    public override void OnLibraryChanged() { }

    public override void Build()
    {
        Children.Clear();
        var sp = new StackPanel();
        var head = TracksPage.BackRow(L.T("Импорт музыки"), L.T("Перенесите песни со своего телефона на компьютер"));
        sp.Children.Add(ImportFolderPanel(Build));

        // 1. Wi‑Fi
        sp.Children.Add(Method(G.Wifi, L.T("По Wi‑Fi — без проводов"), L.T("Телефон и компьютер должны быть в одной сети. Отсканируйте QR-код камерой телефона, откройте страницу и выберите песни — они сразу появятся здесь. Подходит для любого телефона (Android и iPhone)."), WifiBody()));

        // 2. USB
        sp.Children.Add(Method(G.Usb, L.T("По USB-кабелю"), L.T("Подключите телефон кабелем и выберите на телефоне режим «Передача файлов». Veylune сам найдёт музыку на телефоне (папки Music, Download, Telegram и др.), а вы выберете, что перенести. Также работает с флешками и картами памяти."), UsbBody()));

        // 3. Bluetooth
        var bt = new WrapPanel();
        var b1 = Ui.Ghost(L.T("Принять файлы по Bluetooth"), () => Shell.Open("fsquirt.exe"), G.Bluetooth); b1.Margin = new Thickness(0, 0, 8, 8);
        var b2 = Ui.Ghost(L.T("Добавить полученные файлы"), Import.AddFilesDialog, G.Add); b2.Margin = new Thickness(0, 0, 8, 8);
        bt.Children.Add(b1); bt.Children.Add(b2);
        sp.Children.Add(Method(G.Bluetooth, L.T("По Bluetooth"), L.T("Откроется мастер Windows «Получение файлов». На телефоне выберите песни → «Поделиться» → Bluetooth → ваш компьютер. После приёма нажмите «Добавить полученные файлы» (обычно они в папке «Документы» или в выбранной в мастере)."), bt));

        // 4. Папка / облако / мессенджер
        var fb = new WrapPanel();
        var f1 = Ui.Ghost(L.T("Выбрать папку"), Import.AddFolderDialog, G.FolderOpen); f1.Margin = new Thickness(0, 0, 8, 8);
        var tg = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads", "Telegram Desktop");
        fb.Children.Add(f1);
        if (Directory.Exists(tg))
        {
            var f2 = Ui.Ghost("Telegram Desktop", async () =>
            {
                var files = await Task.Run(() => Import.SafeEnum(tg, 0, skipShort: true).ToList());
                Import.ShowResults(L.T("Музыка из Telegram Desktop"), files.Where(f => !Library.Contains(f.Path)).ToList(), files.Count(f => Library.Contains(f.Path)));
            }, G.Mail);
            f2.Margin = new Thickness(0, 0, 8, 8);
            fb.Children.Add(f2);
        }
        sp.Children.Add(Method(G.Sync, L.T("Через облако или мессенджер"), L.T("Загрузите музыку с телефона в Google Drive, Яндекс Диск, OneDrive или отправьте себе в Telegram, затем выберите папку, куда она скачалась на компьютере."), fb));

        Children.Add(Ui.PinnedScroll(head, sp));
    }

    /// <summary>Блок выбора папки, куда сохраняются песни, перенесённые с телефона (Wi‑Fi, USB, карта памяти).</summary>
    public static FrameworkElement ImportFolderPanel(Action rebuild)
    {
        var custom = Settings.Current.ImportFolder is { Length: > 0 };
        var sp = new StackPanel();
        var head = new Grid();
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        head.ColumnDefinitions.Add(new ColumnDefinition());
        head.Children.Add(new Border { Width = 34, Height = 34, CornerRadius = new CornerRadius(10), Background = Theme.B("AccentSoft"), Child = Ui.Icon(G.Folder, 15, "AccentFg") });
        var tt = new StackPanel { Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        tt.Children.Add(Ui.Text(L.T("Папка для перенесённых песен"), 14, "Text", FontWeights.SemiBold));
        var path = Ui.Text(Paths.ImportedMusic, 12, "TextDim", wrap: true, margin: new Thickness(0, 2, 0, 0));
        path.ToolTip = Paths.ImportedMusic;
        tt.Children.Add(path);
        Grid.SetColumn(tt, 1);
        head.Children.Add(tt);
        sp.Children.Add(head);

        var btns = new WrapPanel { Margin = new Thickness(46, 10, 0, 0) };
        Button B(string text, string glyph, Action a) { var b = Ui.Ghost(text, a, glyph); b.Margin = new Thickness(0, 0, 8, 6); b.Padding = new Thickness(11, 5, 11, 5); btns.Children.Add(b); return b; }
        B(L.T("Изменить"), G.Edit, () =>
        {
            var dlg = new Microsoft.Win32.OpenFolderDialog { Title = L.T("Куда сохранять перенесённые песни"), InitialDirectory = Paths.ImportedMusic };
            if (dlg.ShowDialog() != true) return;
            if (!CanWrite(dlg.FolderName)) { MainWindow.Instance.Toast(G.Error, L.T("Нет доступа к этой папке — выберите другую")); return; }
            Settings.Current.ImportFolder = dlg.FolderName;
            Settings.Save();
            MainWindow.Instance.Toast(G.Folder, L.T("Папка для перенесённых песен изменена"));
            rebuild();
        });
        B(L.T("Открыть"), G.FolderOpen, () => Shell.Open(Paths.ImportedMusic));
        if (custom)
            B(L.T("По умолчанию"), G.Reset, () => { Settings.Current.ImportFolder = null; Settings.Save(); rebuild(); });
        sp.Children.Add(btns);
        sp.Children.Add(Ui.Text(L.T("Сюда копируются песни с телефона (Wi‑Fi, USB-кабель, карта памяти). Уже перенесённые песни остаются на старом месте."), 11.5, "TextFaint", wrap: true, margin: new Thickness(46, 2, 0, 0)));
        var p = Ui.Panel(sp, 14, 16);
        p.Margin = new Thickness(0, 0, 0, 14);
        return p;
    }

    static bool CanWrite(string dir)
    {
        try
        {
            var probe = Path.Combine(dir, ".veylune_probe");
            File.WriteAllText(probe, "1");
            File.Delete(probe);
            return true;
        }
        catch { return false; }
    }

    static FrameworkElement Method(string glyph, string title, string text, UIElement body)
    {
        var sp = new StackPanel();
        var head = new Grid();
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        head.ColumnDefinitions.Add(new ColumnDefinition());
        head.Children.Add(new Border { Width = 44, Height = 44, CornerRadius = new CornerRadius(14), Background = Theme.AccentGrad, Child = Ui.Icon(glyph, 19, "AccentText") });
        var t = Ui.Text(title, 17, "Text", FontWeights.SemiBold, margin: new Thickness(14, 0, 0, 0));
        t.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(t, 1);
        head.Children.Add(t);
        sp.Children.Add(head);
        sp.Children.Add(Ui.Text(text, 13.5, "TextDim", wrap: true, margin: new Thickness(0, 12, 0, 12)));
        sp.Children.Add(body);
        var p = Ui.Panel(sp, 18, 20);
        p.Margin = new Thickness(0, 0, 0, 14);
        return p;
    }

    /// <summary>Страница импорта, которая сейчас на экране (в неё дописываются принятые файлы).</summary>
    static ImportPage? _shown;

    /// <summary>
    /// Подписка на принятые файлы — одна на весь сеанс приёма. Раньше каждое нажатие «Включить приём»
    /// (и каждое новое открытие страницы) добавляло ещё один обработчик, и файл добавлялся и объявлялся по нескольку раз.
    /// </summary>
    static void Hook(WifiTransfer w)
    {
        if (w.Hooked) return;
        w.Hooked = true;
        w.Received += async f =>
        {
            await Library.AddFilesAsync([f]);
            _shown?._received?.Children.Insert(0, Ui.Text("✓  " + Path.GetFileName(f), 13, "Text", margin: new Thickness(0, 3, 0, 3)));
            MainWindow.Instance.Toast(G.Download, L.F("Получено: {0}", Path.GetFileName(f)));
        };
    }

    UIElement WifiBody()
    {
        _shown = this;
        var host = new StackPanel();
        void Render()
        {
            host.Children.Clear();
            // Приём мог остаться включённым с прошлого открытия страницы
            _wifi ??= WifiTransfer.Active;
            if (_wifi is null || !_wifi.Running)
            {
                var start = Ui.Primary(L.T("Включить приём по Wi‑Fi"), () =>
                {
                    try
                    {
                        _wifi = WifiTransfer.Active ?? new WifiTransfer();
                        if (!_wifi.Running) _wifi.Start();
                        Hook(_wifi);
                        Render();
                    }
                    catch (Exception ex) { Main.Toast(G.Error, ex.Message); }
                }, G.Wifi);
                start.HorizontalAlignment = HorizontalAlignment.Left;
                host.Children.Add(start);
                return;
            }
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            var qr = new Border { Background = Brushes.White, CornerRadius = new CornerRadius(14), Padding = new Thickness(8), Child = new Image { Source = WifiTransfer.Qr(_wifi.Url), Width = 170, Height = 170 } };
            g.Children.Add(qr);
            var info = new StackPanel { Margin = new Thickness(18, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            info.Children.Add(Ui.Text(L.T("Отсканируйте код камерой телефона или откройте адрес в браузере:"), 13.5, "TextDim", wrap: true));
            var url = new TextBox { Text = _wifi.Url, IsReadOnly = true, Style = Ui.S("Input"), Margin = new Thickness(0, 8, 0, 8), FontSize = 15 };
            info.Children.Add(url);
            var row = new WrapPanel();
            var copy = Ui.Ghost(L.T("Копировать"), () => { try { Clipboard.SetText(_wifi.Url); Main.Toast(G.Copy, L.T("Адрес скопирован")); } catch { } }, G.Copy);
            copy.Margin = new Thickness(0, 0, 8, 8);
            var stop = Ui.Ghost(L.T("Выключить"), () => { _wifi.Stop(); Render(); }, G.Power);
            stop.Margin = new Thickness(0, 0, 8, 8);
            row.Children.Add(copy); row.Children.Add(stop);
            info.Children.Add(row);
            info.Children.Add(Ui.Text(L.T("Если Windows спросит про доступ к сети — разрешите для частных сетей."), 12, "TextFaint", wrap: true));
            Grid.SetColumn(info, 1);
            g.Children.Add(info);
            host.Children.Add(g);
            _received = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
            host.Children.Add(_received);
        }
        Render();
        return host;
    }

    UIElement UsbBody()
    {
        var host = new StackPanel();
        var find = Ui.Primary(L.T("Найти телефон"), () => { }, G.Phone);
        find.HorizontalAlignment = HorizontalAlignment.Left;
        var list = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
        find.Click += async (_, _) =>
        {
            find.IsEnabled = false;
            list.Children.Clear();
            list.Children.Add(Ui.Text(L.T("Ищу устройства…"), 13, "TextDim"));
            List<PhoneUsb.Device> devs;
            try { devs = await PhoneUsb.FindAsync(); }
            catch (Exception ex) { devs = []; Paths.Log(ex, "usb find"); }
            find.IsEnabled = true;
            list.Children.Clear();
            if (devs.Count == 0)
            {
                list.Children.Add(Ui.Text(L.T("Устройства не найдены. Проверьте кабель, разблокируйте телефон и выберите в уведомлении USB режим «Передача файлов» (MTP), затем нажмите «Найти телефон» ещё раз."), 13, "TextDim", wrap: true));
                return;
            }
            foreach (var d in devs)
                list.Children.Add(Ui.SettingRow(d.DrivePath is null ? G.Phone : G.Usb, d.Name, d.Kind, null, () => ScanDevice(d)));
        };
        host.Children.Add(find);
        host.Children.Add(list);
        return host;
    }

    void ScanDevice(PhoneUsb.Device d)
    {
        var sp = new StackPanel();
        sp.Children.Add(Dialogs.Header(G.Search, L.F("Поиск музыки: {0}", d.Name), L.T("Просматриваю папки устройства. На телефоне с большим количеством файлов это может занять пару минут.")));
        var status = Ui.Text("", 12.5, "TextDim", margin: new Thickness(0, 14, 0, 0));
        sp.Children.Add(status);
        var cts = new CancellationTokenSource();
        Action close = () => { };
        sp.Children.Add(Dialogs.Buttons(Ui.Ghost(L.T("Отмена"), () => close())));
        close = Main.ShowDialog(sp, 480, false, () => cts.Cancel());
        var last = DateTime.MinValue;
        _ = Run();
        async Task Run()
        {
            List<FoundFile> files;
            try
            {
                files = await PhoneUsb.ScanAsync(d, s =>
                {
                    if ((DateTime.Now - last).TotalMilliseconds < 150) return;
                    last = DateTime.Now;
                    status.Dispatcher.BeginInvoke(() => status.Text = Ui.Clip(s, 70));
                }, cts.Token);
            }
            catch (Exception ex) { Paths.Log(ex, "usb scan"); files = []; }
            if (cts.IsCancellationRequested) return;
            close();
            // Файлы, которые уже перенесены раньше, не предлагаем
            var target = Path.Combine(Paths.ImportedMusic, string.Concat(d.Name.Split(Path.GetInvalidFileNameChars())).Trim());
            var fresh = files.Where(f => !File.Exists(Path.Combine(target, Path.GetFileName(f.Path))) && !Library.Contains(f.Path)).ToList();
            Import.ShowResults(L.F("Музыка на устройстве «{0}»", d.Name), fresh, files.Count - fresh.Count, async sel =>
            {
                var sp2 = new StackPanel();
                sp2.Children.Add(Dialogs.Header(G.Download, L.T("Копирование на компьютер"), L.F("Папка: {0}", target)));
                var bar = new ProgressBar { Height = 6, Margin = new Thickness(0, 18, 0, 8), Maximum = sel.Count, Foreground = Theme.AccentGrad, Background = Theme.B("SurfaceHi"), BorderThickness = new Thickness(0) };
                var txt = Ui.Text("", 13, "TextDim");
                sp2.Children.Add(bar); sp2.Children.Add(txt);
                var c2 = Main.ShowDialog(sp2, 460, false);
                var res = await PhoneUsb.CopyAsync(d, sel, (i, n) => bar.Dispatcher.BeginInvoke(() => { bar.Value = i; txt.Text = L.F("{0} из {1}", i, n); }));
                c2();
                return res;
            });
        }
    }
}
