namespace Veylune.UI.Pages;

/// <summary>Настройки: Общее, Воспроизведение, Прочее.</summary>
public sealed class SettingsPage : View
{
    public SettingsPage()
    {
        Loaded += (_, _) => MicRouter.Changed += Rebuild;
        Unloaded += (_, _) => MicRouter.Changed -= Rebuild;
    }

    public override string Nav => "settings";
    public override void OnLibraryChanged() { }

    public override void Build()
    {
        Children.Clear();
        var s = Settings.Current;
        var sp = new StackPanel();
        var head = Ui.PageTitle(L.T("Настройки"), "Veylune " + Paths.Version);

        // ---------- Общее ----------
        var langValue = Ui.Text(L.IsEnglish ? "English" : L.RussianName, 13.5, "TextDim");
        var langRight = new StackPanel { Orientation = Orientation.Horizontal };
        langRight.Children.Add(langValue);
        langRight.Children.Add(new TextBlock { Text = G.ChevronDown, FontFamily = Theme.Icons, FontSize = 10, Foreground = Theme.B("TextDim"), Margin = new Thickness(8, 2, 0, 0), VerticalAlignment = VerticalAlignment.Center });
        FrameworkElement? langRow = null;
        langRow = Ui.SettingRow(G.Globe, L.T("Язык"), L.T("Язык интерфейса программы"), langRight, () =>
        {
            var cm = Ui.Menu(
                Ui.Item(L.IsEnglish ? "" : G.Check, L.RussianName, () => SetLang("ru")),
                Ui.Item(L.IsEnglish ? G.Check : "", "English", () => SetLang("en")));
            Ui.ShowMenu(cm, langRow!);
        });

        sp.Children.Add(Ui.Group(L.T("Общее"),
            langRow,
            Ui.SettingRow(G.Keyboard, L.T("Горячие клавиши"), L.T("Управление музыкой с клавиатуры"), null, () => Main.Navigate(new HotkeysPage())),
            Ui.SettingRow(G.Duplicate, L.T("Найти повторяющиеся песни"), L.T("Поиск копий одной и той же песни"), null, Import.Duplicates),
            Ui.SettingRow(G.Shield, L.T("Проверить файлы"), L.T("Найти битые, пропавшие и не музыкальные файлы, а также голосовые сообщения — и убрать их"), null, Import.CheckFiles),
            Ui.SettingRow(G.Delete, L.T("Удалённые песни"), L.T("Вернуть убранные песни или очистить список"), null, () => Main.Navigate(new DeletedPage())),
            Ui.SettingRow(G.Hide, L.T("Скрытые песни"), L.F("Скрыто: {0}", Library.Hidden().Count), null, () => Main.Navigate(new TracksPage("hidden"))),
            Ui.SettingRow(G.Sort, L.T("Игнорировать начальные артикли"), L.T("The, A, An не учитываются при сортировке песен и исполнителей"),
                Ui.Toggle(s.IgnoreArticles, v => { s.IgnoreArticles = v; Settings.Save(); Library.Touch(); })),
            Ui.SettingRow(G.Power, L.T("Проигрывание в фоне"), L.T("Программа будет запускаться вместе с Windows и работать в фоне (значок в трее), не открывая окно. Песни и виджет можно включать горячими клавишами без открытия программы. Закрытие окна не останавливает музыку."),
                Ui.Toggle(s.BackgroundMode, v => { s.BackgroundMode = v; Settings.Save(); Autostart.Set(v); Tray.Update(); Main.Toast(G.Power, v ? L.T("Фоновый режим включён") : L.T("Фоновый режим выключен")); }))));

        // ---------- Оформление ----------
        sp.Children.Add(Ui.Group(L.T("Оформление"),
            ZoomRow(),
            Ui.SettingRow(G.Album, L.T("Движение обложки"), L.T("Обложка на экране песни плавно двигается в такт музыке"),
                Ui.Toggle(s.CoverMotion, v => { s.CoverMotion = v; Settings.Save(); }))));

        // ---------- Виджет ----------
        sp.Children.Add(Ui.Group(L.T("Виджет"),
            Ui.SettingRow(G.Widget, L.T("Виджет"), L.F("Островок сверху экрана поверх всех окон и игр. Вызов: {0}", Hotkeys.Display(Hotkeys.Map.GetValueOrDefault("Widget"))),
                Ui.Toggle(s.WidgetEnabled, v => { s.WidgetEnabled = v; Settings.Save(); if (!v && Widget.IsShown) Widget.Toggle(); })),
            WidgetZoomRow(),
            Ui.SettingRow(G.Sparkle, L.T("Подсветка вокруг виджета"), L.T("Свет вокруг островка пульсирует в такт музыке"),
                Ui.Toggle(s.WidgetGlow, v => { s.WidgetGlow = v; Settings.Save(); })),
            Ui.SettingRow(G.Sparkle, L.T("Цвет островка под фон"), L.T("Для темы «Монохром Премиум»: островок плавно меняет цвет под яркость и цвета экрана за ним — тёмный на светлом, светлый на тёмном"),
                Ui.Toggle(s.WidgetAdaptiveInk, v => { s.WidgetAdaptiveInk = v; Settings.Save(); })),
            Ui.SettingRow(G.Timer, L.T("Автоскрытие виджета"), L.T("Островок прячется через 6 секунд и ненадолго появляется при смене песни клавишами"),
                Ui.Toggle(s.WidgetAutoHide, v => { s.WidgetAutoHide = v; Settings.Save(); }))));

        // ---------- Воспроизведение ----------
        var devName = AudioEngine.Devices().FirstOrDefault(d => d.Id == s.OutputDevice).Name ?? L.T("Устройство Windows по умолчанию");
        FrameworkElement? devRow = null;
        devRow = Ui.SettingRow(G.Speaker, L.T("Устройство вывода звука"), devName, null, () =>
        {
            var cm = Ui.Menu(AudioEngine.Devices().Select(d => (object?)Ui.Item(d.Id == s.OutputDevice ? G.Check : "", d.Name, () =>
            {
                s.OutputDevice = d.Id; Settings.Save(); Player.ReopenDevice(); Rebuild();
            })).ToArray());
            Ui.ShowMenu(cm, devRow!);
        });
        sp.Children.Add(Ui.Group(L.T("Воспроизведение"),
            devRow,
            Ui.SettingRow(G.Vol2, L.T("Плавная пауза"), L.T("Мягкое затухание звука при паузе и продолжении"),
                Ui.Toggle(s.FadeOnPause, v => { s.FadeOnPause = v; Settings.Save(); })),
            Ui.SettingRow(G.History, L.T("Продолжать с места остановки"), L.T("При запуске программы вернуть последнюю песню (на паузе)"),
                Ui.Toggle(s.ResumeLast, v => { s.ResumeLast = v; Settings.Save(); })),
            Ui.SettingRow(G.Eq, L.T("Эквалайзер"), L.T("Общая настройка звучания"), null, () => Main.GoRoot("eq"))));

        // ---------- Музыка в микрофон ----------
        sp.Children.Add(MicGroup());

        // ---------- Прочее ----------
        var rows = new List<FrameworkElement>
        {
            Ui.SettingRow(G.Import, L.T("Импорт музыки"), L.T("С телефона по Wi‑Fi, USB-кабелю, Bluetooth или из облака"), null, () => Main.Navigate(new ImportPage())),
            Ui.SettingRow(G.FolderOpen, L.T("Папка с данными программы"), Paths.Data, null, () => Shell.Open(Paths.Data)),
            Ui.SettingRow(G.Clear, L.T("Очистить историю прослушиваний"), L.T("Раздел «Недавно прослушанные» станет пустым"), null, async () =>
            {
                if (await Dialogs.Confirm(L.T("Очистить историю?"), L.T("Список недавно прослушанных песен будет очищен."), L.T("Очистить"))) { Library.ClearRecent(); Main.Toast(G.Check, L.T("История очищена")); }
            }),
            Ui.SettingRow(G.Info, L.T("О программе"), L.T("Версия, лицензия, автор и контакты"), null, () => Main.Navigate(new AboutPage())),
        };
        if (Setup.Installer.Installed() is not null)
            rows.Add(Ui.SettingRow(G.Delete, L.T("Удалить Veylune с компьютера"), L.T("Открыть мастер удаления"), null, Setup.Installer.LaunchUninstall));
        sp.Children.Add(Ui.Group(L.T("Прочее"), rows.ToArray()));
        Children.Add(Ui.PinnedScroll(head, sp));
    }

    /// <summary>«Музыка в микрофон»: песни звучат в микрофоне через виртуальный кабель.</summary>
    FrameworkElement MicGroup()
    {
        var s = Settings.Current;
        void ApplyMicSettings()
        {
            Settings.Save();
            if (!s.MicMusic) { Rebuild(); return; }
            var err = MicRouter.Apply();
            if (err is not null) Main.Toast(MicRouter.Running ? G.Warning : G.Error, err);
        }
        var cable = MicRouter.FindCable();
        var rows = new List<FrameworkElement>();

        // Предупреждение: функция экспериментальная
        var exp = new Border
        {
            Background = Theme.B("AccentSoft"), BorderBrush = Theme.B("AccentSoft2"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12),
            Padding = new Thickness(12, 8, 12, 9), Margin = new Thickness(8, 8, 8, 4),
        };
        var expRow = new Grid();
        expRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        expRow.ColumnDefinitions.Add(new ColumnDefinition());
        var expIcon = Ui.Icon(G.Warning, 14, "AccentFg");
        expIcon.VerticalAlignment = VerticalAlignment.Top;
        expIcon.Margin = new Thickness(0, 2, 10, 0);
        expRow.Children.Add(expIcon);
        var expText = new StackPanel();
        expText.Children.Add(Ui.Text(L.T("Экспериментальная функция"), 13, "Text", FontWeights.SemiBold));
        expText.Children.Add(Ui.Text(L.T("«Музыка в микрофон» ещё дорабатывается и может работать некорректно: звук в микрофоне может прерываться, отставать или не доходить до собеседников в некоторых программах."), 11.5, "TextDim", wrap: true, margin: new Thickness(0, 2, 0, 0)));
        Grid.SetColumn(expText, 1);
        expRow.Children.Add(expText);
        exp.Child = expRow;
        rows.Add(exp);

        rows.Add(Ui.SettingRow(G.Mic, L.T("Музыка в микрофон"),
            L.T("Играющая песня звучит в вашем микрофоне — её слышат в играх, Discord и других программах. Вы слышите музыку как обычно."),
            Ui.Toggle(s.MicMusic && MicRouter.Running, v =>
            {
                s.MicMusic = v; Settings.Save();
                var err = MicRouter.Apply();
                if (err is not null) Main.Toast(MicRouter.Running ? G.Warning : G.Error, err);
                else Main.Toast(G.Mic, v ? L.T("Музыка в микрофон включена") : L.T("Музыка в микрофон выключена"));
            })));

        if (cable is null && string.IsNullOrEmpty(s.MicDevice))
        {
            // Без виртуального кабеля «влить» звук в микрофон нельзя — объясняем, что поставить
            var box = new StackPanel { Margin = new Thickness(56, 0, 12, 10) };
            box.Children.Add(Ui.Text(L.T("Нужен бесплатный виртуальный кабель VB-CABLE (VB-Audio). Он создаёт устройство «CABLE Input», куда Veylune отправляет музыку и ваш голос, и микрофон «CABLE Output», который вы выбираете в игре или Discord."), 12, "TextDim", wrap: true));
            var btns = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
            var dl = Ui.Primary(L.T("Установить VB-CABLE"), () => CableInstaller.Run(Rebuild), G.Download); dl.Margin = new Thickness(0, 0, 8, 6);
            var rf = Ui.Ghost(L.T("Проверить снова"), Rebuild, G.Refresh); rf.Margin = new Thickness(0, 0, 8, 6);
            var site = Ui.Ghost(L.T("Сайт VB-Audio"), () => Shell.Open("https://vb-audio.com/Cable/"), G.Globe); site.Margin = new Thickness(0, 0, 8, 6);
            btns.Children.Add(dl); btns.Children.Add(rf); btns.Children.Add(site);
            box.Children.Add(btns);
            box.Children.Add(Ui.Text(L.T("Veylune скачает официальный драйвер с vb-audio.com и установит его — Windows попросит права администратора. VB-CABLE бесплатен (donationware), автор — VB-Audio Software."), 11.5, "TextFaint", wrap: true, margin: new Thickness(0, 4, 0, 0)));
            var holder = new StackPanel();
            holder.Children.Add(Ui.SettingRow(G.Warning, L.T("Виртуальный кабель не найден"), null, null));
            holder.Children.Add(box);
            rows.Add(holder);
        }
        else
        {
            // Устройство вывода (кабель)
            var outName = !string.IsNullOrEmpty(s.MicDevice) ? s.MicDevice : cable?.Name ?? "";
            var outDesc = MicRouter.Pretty(outName) + "  ·  " + (MicRouter.IsCable(outName)
                ? L.T("в игре, Discord или Telegram выберите микрофон «CABLE Output»")
                : L.T("это не виртуальный кабель: музыка пойдёт в эти колонки, а не в микрофон. Выберите «CABLE Input»"));
            FrameworkElement? outRow = null;
            outRow = Ui.SettingRow(MicRouter.IsCable(outName) ? G.Speaker : G.Warning, L.T("Виртуальный кабель"), outDesc, null, () =>
            {
                // Сначала виртуальные кабели — именно они передают звук в «микрофон»
                var items = MicRouter.Outputs().Where(o => MicRouter.IsCable(o.Name)).Select(o => (object?)Ui.Item(o.Name == s.MicDevice ? G.Check : G.Mic, MicRouter.Pretty(o.Name), () =>
                {
                    s.MicDevice = o.Name; ApplyMicSettings();
                })).ToList();
                items.Insert(0, Ui.Item(string.IsNullOrEmpty(s.MicDevice) ? G.Check : "", L.T("Автоматически (CABLE Input)"), () => { s.MicDevice = null; ApplyMicSettings(); }));
                Ui.ShowMenu(Ui.Menu(items.ToArray()), outRow!);
            });
            rows.Add(outRow);

            // Голос
            rows.Add(Ui.SettingRow(G.Mic, L.T("Передавать мой голос"), L.T("Ваш настоящий микрофон смешивается с музыкой, чтобы вас тоже было слышно"),
                Ui.Toggle(s.MicVoice, v => { s.MicVoice = v; ApplyMicSettings(); })));
            if (s.MicVoice)
            {
                var inName = !string.IsNullOrEmpty(s.MicInput) ? s.MicInput : L.T("Микрофон Windows по умолчанию");
                FrameworkElement? inRow = null;
                inRow = Ui.SettingRow(MicRouter.VoiceFailed ? G.Warning : G.Mic, L.T("Мой микрофон"), MicRouter.VoiceFailed ? inName + "  ·  " + L.T("не удалось открыть — голос не передаётся, музыка идёт") : inName, null, () =>
                {
                    var items = MicRouter.Inputs().Select(i => (object?)Ui.Item(i.Name == inName ? G.Check : "", i.Name, () =>
                    {
                        s.MicInput = i.Id < 0 ? null : i.Name; ApplyMicSettings();
                    })).ToArray();
                    Ui.ShowMenu(Ui.Menu(items), inRow!);
                });
                rows.Add(inRow);
            }

            // Громкости
            FrameworkElement Vol(string title, double value, Action<double> set)
            {
                var g = new Grid { Margin = new Thickness(56, 4, 14, 8) };
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
                g.ColumnDefinitions.Add(new ColumnDefinition());
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(44) });
                g.Children.Add(Ui.Text(title, 13, "Text"));
                var pct = Ui.Text($"{value * 100:0}%", 12.5, "TextDim");
                pct.HorizontalAlignment = HorizontalAlignment.Right;
                Grid.SetColumn(pct, 2);
                var sl = Ui.Slider(0, 1.5, value, v => { set(v); pct.Text = $"{v * 100:0}%"; Settings.Save(); MicRouter.SetVolumes(); });
                sl.Margin = new Thickness(8, 0, 8, 0);
                Grid.SetColumn(sl, 1);
                g.Children.Add(sl); g.Children.Add(pct);
                return g;
            }
            rows.Add(Vol(L.T("Музыка в микрофоне"), s.MicMusicVolume, v => s.MicMusicVolume = v));
            if (s.MicVoice) rows.Add(Vol(L.T("Мой голос"), s.MicVoiceVolume, v => s.MicVoiceVolume = v));

            // Проверка: доходит ли звук до «CABLE Output»
            rows.Add(Ui.SettingRow(G.Check, L.T("Проверить «Музыку в микрофон»"), L.T("Veylune отправит в кабель короткий тихий сигнал и послушает «CABLE Output» — так видно, доходит ли звук до микрофона"), null, MicTest));
            var tips = new StackPanel { Margin = new Thickness(56, 2, 14, 12) };
            tips.Children.Add(Ui.Text(L.T("Если собеседники не слышат музыку:"), 12, "Text", FontWeights.SemiBold));
            tips.Children.Add(Ui.Text(L.T("1. В Telegram (Настройки → Звонки), Discord (Голос и видео) или игре выберите микрофон «CABLE Output (VB-Audio Virtual Cable)»."), 12, "TextDim", wrap: true, margin: new Thickness(0, 4, 0, 0)));
            tips.Children.Add(Ui.Text(L.T("2. Выключите там шумоподавление (в Discord — Krisp), эхоподавление и автоматическую регулировку громкости: они вырезают музыку как «шум»."), 12, "TextDim", wrap: true, margin: new Thickness(0, 3, 0, 0)));
            tips.Children.Add(Ui.Text(L.T("3. Музыка звучит в микрофоне, только пока песня играет в Veylune. Если программа была запущена до установки VB-CABLE — перезапустите её."), 12, "TextDim", wrap: true, margin: new Thickness(0, 3, 0, 0)));
            rows.Add(tips);
        }
        return Ui.Group(L.T("Музыка в микрофон") + " · " + L.T("эксперимент"), rows.ToArray());
    }

    bool _testingMic;
    async void MicTest()
    {
        if (_testingMic) return;
        _testingMic = true;
        try
        {
            Main.Toast(G.Mic, L.T("Проверка… (около 2 секунд)"));
            var (ok, text) = await MicRouter.TestAsync();
            if (!IsLoaded) return;
            Dialogs.Message(ok ? G.Check : G.Warning, ok ? L.T("Звук доходит до микрофона") : L.T("Звук не доходит до микрофона"), text);
        }
        finally { _testingMic = false; }
    }

    /// <summary>Строка с ползунком размера: значение меняется сразу, пока ползунок тянут.</summary>
    static FrameworkElement SizeSlider(string glyph, string title, string desc, double min, double max, double value, Action<double> live, Action<double> done, bool precisePreview = false)
    {
        var pct = Ui.Text($"{value * 100:0}%", 13, "AccentFg", FontWeights.SemiBold);
        var g = new StackPanel();
        g.Children.Add(Ui.SettingRow(glyph, title, desc, pct));
        var row = new Grid { Margin = new Thickness(56, -2, 14, 10) };
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var sl = Ui.Slider(min, max, value);
        sl.SmallChange = 0.01;
        void Live(double v) { pct.Text = $"{v * 100:0}%"; live(precisePreview ? v : Math.Round(v, 2)); }
        _ = new SliderDrag(sl, v => { Live(v); done(Math.Round(v, 2)); }, Live);
        row.Children.Add(sl);
        var reset = new Button { Style = Ui.S("Btn.Link"), Content = L.T("100% (базовый)"), Margin = new Thickness(10, 0, 0, 0), Padding = new Thickness(8, 3, 8, 3), FontSize = 12 };
        reset.Click += (_, _) => { sl.Value = 1; Live(1); done(1); };
        Grid.SetColumn(reset, 1);
        row.Children.Add(reset);
        g.Children.Add(row);
        return g;
    }

    /// <summary>Размер шрифтов и значков: 100% — базовый.</summary>
    FrameworkElement ZoomRow() => SizeSlider(G.FullScreen, L.T("Размер интерфейса"), L.T("Увеличение шрифта и значков в окне программы (виджет не меняется)"),
        0.8, 1.8, Math.Clamp(Settings.Current.UiZoom, 0.8, 1.8),
        v => { Settings.Current.UiZoom = v; Main.ApplyZoom(); },
        v => { Settings.Current.UiZoom = v; Settings.Save(); Main.ApplyZoom(); });

    /// <summary>Размер виджета-островка (отдельно от размера окна). Пока ползунок тянут, виджет показан.</summary>
    FrameworkElement WidgetZoomRow() => SizeSlider(G.Widget, L.T("Размер виджета"), L.T("Увеличение островка на экране — виджет показывается, пока вы двигаете ползунок"),
        0.8, 2.0, Math.Clamp(Settings.Current.WidgetZoom, 0.8, 2.0),
        v => { Settings.Current.WidgetZoom = v; Widget.ApplyZoom(true); },
        v => { Settings.Current.WidgetZoom = v; Settings.Save(); Widget.ApplyZoom(false); }, precisePreview: true);

    void SetLang(string lang)
    {
        Settings.Current.Language = lang;
        Settings.Current.LanguageChosen = true;
        Settings.Save();
        L.Set(lang);
    }
}

/// <summary>Горячие клавиши: назначение сочетаний.</summary>
public sealed class HotkeysPage : View
{
    public override string Nav => "settings";
    public override void OnLibraryChanged() { }

    public override void Build()
    {
        Children.Clear();
        var sp = new StackPanel();
        var head = TracksPage.BackRow(L.T("Горячие клавиши"), L.T("Нажмите на кнопку справа и затем нужное сочетание клавиш"));
        sp.Children.Add(Ui.Panel(Ui.SettingRow(G.Info, L.T("Как это работает"),
            L.T("Все назначенные клавиши работают, пока Veylune запущен — на рабочем столе, в других программах, когда окно свёрнуто или в фоне, и в играх. Удобнее всего клавиши цифровой панели (Num 0–9), F1–F12 и сочетания с Ctrl или Alt. Обычные буквы и цифры без Ctrl/Alt тоже можно назначить, но тогда они перестанут печататься в других программах. Esc — отмена, Backspace — убрать сочетание. F11 — полноэкранный режим, Ctrl+F — поиск."), null), 4));
        sp.Children.Add(Ui.Spacer(10));
        var rows = new List<FrameworkElement>();
        foreach (var a in Hotkeys.Actions)
        {
            var combo = Hotkeys.Map.GetValueOrDefault(a.Id);
            var btn = new Button { Style = Ui.S("Btn.Ghost"), MinWidth = 150, Padding = new Thickness(14, 7, 14, 7) };
            void Show()
            {
                var c = Hotkeys.Map.GetValueOrDefault(a.Id);
                btn.Content = new TextBlock { Text = Hotkeys.Display(c), FontSize = 13.5, Foreground = Theme.B(c is null ? "TextFaint" : "Text") };
                btn.ToolTip = Hotkeys.IsFailed(a.Id) ? L.T("Это сочетание уже занято другой программой") : null;
                if (Hotkeys.IsFailed(a.Id)) btn.BorderBrush = Theme.B("Danger");
            }
            Show();
            btn.Click += (_, _) => Capture(btn, a.Id, Show);
            var right = new StackPanel { Orientation = Orientation.Horizontal };
            right.Children.Add(btn);
            if (combo is not null)
            {
                var clr = Ui.IconButton(G.Close, L.T("Убрать сочетание"), () => { Hotkeys.Set(a.Id, null); Rebuild(); }, 32, 10, "TextDim");
                clr.Margin = new Thickness(4, 0, 0, 0);
                right.Children.Add(clr);
            }
            else right.Children.Add(new Border { Width = 36 });
            rows.Add(Ui.SettingRow(a.Glyph, L.T(a.Name), Hotkeys.IsFailed(a.Id) ? L.T("Занято другой программой — выберите другое сочетание") : null, right));
        }
        sp.Children.Add(Ui.Group(L.T("Действия"), rows.ToArray()));
        var reset = Ui.Ghost(L.T("Сбросить все сочетания"), async () =>
        {
            if (await Dialogs.Confirm(L.T("Сбросить горячие клавиши?"), L.T("Все сочетания будут убраны, кроме вызова виджета (Ctrl + Alt + Пробел)."), L.T("Сбросить"))) { Hotkeys.ResetAll(); Rebuild(); }
        }, G.Reset);
        reset.HorizontalAlignment = HorizontalAlignment.Left;
        sp.Children.Add(reset);
        Children.Add(Ui.PinnedScroll(head, sp));
    }

    void Capture(Button btn, string id, Action show)
    {
        Hotkeys.CapturingKey = true;
        Hotkeys.UnregisterAll();
        btn.Content = new TextBlock { Text = L.T("Нажмите сочетание…"), FontSize = 13.5, Foreground = Theme.B("AccentFg") };
        btn.BorderBrush = Theme.B("Accent");
        void Done()
        {
            Main.PreviewKeyDown -= OnKey;
            Main.Deactivated -= OnLost;
            Hotkeys.CapturingKey = false;
            Hotkeys.RegisterAll();
            Rebuild();
        }
        void OnLost(object? s, EventArgs e) => Done();
        void OnKey(object s, KeyEventArgs e)
        {
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            e.Handled = true;
            if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin) return;
            if (key == Key.Escape) { Done(); return; }
            if (key == Key.Back && Keyboard.Modifiers == ModifierKeys.None) { Hotkeys.Set(id, null); Done(); return; }
            if (key is Key.F11) { Main.Toast(G.Info, L.T("F11 занята под полноэкранный режим")); return; }
            var mods = Keyboard.Modifiers;
            Hotkeys.Set(id, Hotkeys.Format(mods, key));
            Done();
            if (Hotkeys.BlocksTyping(mods, key)) Main.Toast(G.Warning, L.T("Эта клавиша перестанет печататься в других программах, пока Veylune запущен"));
            if (Hotkeys.IsFailed(id)) Main.Toast(G.Warning, L.T("Это сочетание уже занято другой программой"));
        }
        Main.PreviewKeyDown += OnKey;
        Main.Deactivated += OnLost;
    }
}

/// <summary>Удалённые из программы песни: вернуть (если файл есть) или удалить запись.</summary>
public sealed class DeletedPage : View
{
    public override string Nav => "settings";

    public override void Build()
    {
        Children.Clear();
        var items = Library.Deleted.ToList();
        var dock = new DockPanel();
        var head = TracksPage.BackRow(L.T("Удалённые песни"), items.Count > 0 ? L.Songs(items.Count) : null);
        DockPanel.SetDock(head, Dock.Top);
        dock.Children.Add(head);
        if (items.Count == 0)
        {
            dock.Children.Add(Cards.Empty(G.Delete, L.T("Список пуст"), L.T("Здесь появятся песни, которые вы убрали из программы или удалили с устройства.")));
            Children.Add(dock);
            return;
        }
        var actions = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
        var restorable = items.Where(i => i.Exists).ToList();
        if (restorable.Count > 0)
        {
            var all = Ui.Primary(L.F("Вернуть все доступные ({0})", restorable.Count), async () =>
            {
                var n = 0;
                foreach (var e in restorable) if (await Library.RestoreAsync(e)) n++;
                Main.Toast(G.Check, L.F("Возвращено: {0}", L.Songs(n)));
            }, G.Restart);
            all.Margin = new Thickness(0, 0, 10, 4);
            actions.Children.Add(all);
        }
        var clear = Ui.Ghost(L.T("Очистить список"), async () =>
        {
            if (await Dialogs.Confirm(L.T("Очистить список?"), L.T("Сведения об удалённых песнях будут стёрты. Файлы на компьютере не затрагиваются."), L.T("Очистить"))) Library.Forget(items);
        }, G.Clear);
        actions.Children.Add(clear);
        DockPanel.SetDock(actions, Dock.Top);
        dock.Children.Add(actions);

        var lb = new ListBox { Style = Ui.S("List") };
        foreach (var e in items)
        {
            var g = new Grid { Height = 56 };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var ic = new Border { Width = 46, Height = 46, CornerRadius = new CornerRadius(10), Background = Theme.B("SurfaceHi"), Child = Ui.Icon(e.FromDevice ? G.Delete : G.Note, 17, "TextDim") };
            g.Children.Add(ic);
            var tt = new StackPanel { Margin = new Thickness(12, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
            tt.Children.Add(Ui.Text(e.Title, 15));
            var status = e.Exists ? L.T("файл на месте") : e.FromDevice ? L.T("удалена с устройства") : L.T("файл не найден");
            tt.Children.Add(Ui.Text($"{(string.IsNullOrWhiteSpace(e.Artist) ? L.T("Неизвестный исполнитель") : e.Artist)}  •  {e.DeletedAt:dd.MM.yyyy}  •  {status}", 12.5, e.Exists ? "TextDim" : "TextFaint"));
            tt.ToolTip = e.Path;
            Grid.SetColumn(tt, 1);
            g.Children.Add(tt);
            var btns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            if (e.Exists)
            {
                var r = Ui.Ghost(L.T("Вернуть"), async () => { if (await Library.RestoreAsync(e)) Main.Toast(G.Check, L.F("«{0}» снова в программе", e.Title)); }, G.Restart);
                r.Padding = new Thickness(12, 6, 12, 6);
                btns.Children.Add(r);
            }
            var x = Ui.IconButton(G.Close, L.T("Удалить запись"), () => Library.Forget([e]), 34, 11, "TextDim");
            x.Margin = new Thickness(6, 0, 0, 0);
            btns.Children.Add(x);
            Grid.SetColumn(btns, 2);
            g.Children.Add(btns);
            lb.Items.Add(g);
        }
        dock.Children.Add(lb);
        Children.Add(dock);
    }
}

/// <summary>О программе: версия, описание, автор, лицензия, сторонние компоненты.</summary>
public sealed class AboutPage : View
{
    public override string Nav => "settings";
    public override void OnLibraryChanged() { }

    public override void Build()
    {
        Children.Clear();
        var sp = new StackPanel();
        var top = TracksPage.BackRow(L.T("О программе"), null);

        var head = new Grid { Margin = new Thickness(0, 0, 0, 16) };
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        head.ColumnDefinitions.Add(new ColumnDefinition());
        var logoBox = new Grid { Width = 96, Height = 96 };
        logoBox.Children.Add(new Border { CornerRadius = new CornerRadius(26), Background = Theme.B("SurfaceHi") });
        logoBox.Children.Add(new System.Windows.Shapes.Ellipse { Fill = Theme.GlowRadial, Margin = new Thickness(-10) });
        var lg = Ui.Logo(66);
        logoBox.Children.Add(lg);
        head.Children.Add(logoBox);
        var ht = new StackPanel { Margin = new Thickness(18, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        ht.Children.Add(Ui.Text("Veylune", 30, "Text", FontWeights.Bold));
        ht.Children.Add(Ui.Text(L.F("Версия {0}", Paths.Version), 14, "AccentFg", FontWeights.SemiBold, margin: new Thickness(0, 2, 0, 0)));
        ht.Children.Add(Ui.Text("© 2026 mrsemkaz", 13, "TextDim", margin: new Thickness(0, 4, 0, 0)));
        Grid.SetColumn(ht, 1);
        head.Children.Add(ht);
        sp.Children.Add(head);

        void Section(string title, string text)
        {
            var s = new StackPanel();
            s.Children.Add(Ui.Text(title, 16, "Text", FontWeights.SemiBold));
            s.Children.Add(Ui.Text(text, 13.5, "TextDim", wrap: true, margin: new Thickness(0, 6, 0, 0)));
            var p = Ui.Panel(s, 18, 18);
            p.Margin = new Thickness(0, 0, 0, 12);
            sp.Children.Add(p);
        }
        Section("Veylune", L.T("Музыкальный плеер для вашей музыки на компьютере: библиотека с обложками, плейлисты, альбомы и исполнители, эквалайзер, темы оформления, виджет поверх игр, горячие клавиши и перенос песен с телефона."));
        Section(L.T("Конфиденциальность"), L.T("Программа работает локально и не собирает, не отправляет и не продаёт ваши данные. Библиотека, настройки и темы хранятся только на вашем компьютере (%APPDATA%\\Veylune). Приём файлов по Wi‑Fi работает только внутри вашей домашней сети и только пока он включён."));
        Section(L.T("Автор и правообладатель"), L.T("© 2026 mrsemkaz. Все права защищены.") + "\nTelegram: @mrsemkaz · Discord: mrsemkaz · E-mail: semka007129@gmail.com");

        var contacts = new WrapPanel { Margin = new Thickness(0, 0, 0, 12) };
        Button C(string t, string g, string url) { var b = Ui.Ghost(t, () => Shell.Open(url), g); b.Margin = new Thickness(0, 0, 8, 8); return b; }
        contacts.Children.Add(C("Telegram", G.Mail, "https://t.me/mrsemkaz"));
        contacts.Children.Add(C("E-mail", G.Mail, "mailto:semka007129@gmail.com"));
        var copyDiscord = Ui.Ghost("Discord: mrsemkaz", () => { try { Clipboard.SetText("mrsemkaz"); Main.Toast(G.Copy, L.T("Ник скопирован")); } catch { } }, G.Copy);
        copyDiscord.Margin = new Thickness(0, 0, 8, 8);
        contacts.Children.Add(copyDiscord);
        sp.Children.Add(contacts);

        // Лицензия
        var lic = new StackPanel();
        lic.Children.Add(Ui.Text(L.T("Лицензионное соглашение"), 16, "Text", FontWeights.SemiBold));
        lic.Children.Add(Ui.Text(LicenseText.Copyright, 13, "AccentFg", margin: new Thickness(0, 8, 0, 0)));
        foreach (var (title, paras) in LicenseText.Sections)
        {
            lic.Children.Add(Ui.Text(title, 13.5, "Text", FontWeights.SemiBold, wrap: true, margin: new Thickness(0, 12, 0, 0)));
            foreach (var p in paras) lic.Children.Add(Ui.Text(p, 13, "TextDim", wrap: true, margin: new Thickness(0, 4, 0, 0)));
        }
        lic.Children.Add(Ui.Text(LicenseText.Acceptance, 13, "Text", wrap: true, margin: new Thickness(0, 14, 0, 0)));
        var lp = Ui.Panel(lic, 18, 18);
        lp.Margin = new Thickness(0, 0, 0, 12);
        sp.Children.Add(lp);

        Section(L.T("Сторонние компоненты"), L.T("Платформа .NET (Microsoft, лицензия MIT) · NAudio (Mark Heath, лицензия MIT) · NAudio.Vorbis и NVorbis (лицензия MIT) · Concentus — декодер Opus (лицензия MIT) · TagLib# (лицензия LGPL 2.1) · QRCoder (лицензия MIT) · шрифты Segoe UI и значки Segoe Fluent Icons (Microsoft, входят в Windows). Microsoft, Windows и другие названия — товарные знаки их владельцев."));
        sp.Children.Add(Ui.Text(L.T("Программа разрабатывается с помощью инструментов искусственного интеллекта по заданию и под руководством mrsemkaz."), 12.5, "TextFaint", wrap: true, margin: new Thickness(4, 4, 0, 10)));
        Children.Add(Ui.PinnedScroll(top, sp));
    }
}
