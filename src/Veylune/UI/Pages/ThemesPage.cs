using System.Windows.Shapes;

namespace Veylune.UI.Pages;

/// <summary>Миниатюра интерфейса в цветах темы (выглядит как снимок программы).</summary>
public sealed class ThemePreview : Viewbox
{
    readonly SolidColorBrush _bg = new(), _side = new(), _surf = new(), _surfHi = new(), _text = new(), _dim = new(), _accent = new(), _soft = new(), _bar = new();
    readonly LinearGradientBrush _grad = new() { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
    DispatcherTimer? _anim;

    public ThemePreview(ThemeDef def)
    {
        Stretch = Stretch.Uniform;
        _grad.GradientStops.Add(new GradientStop());
        _grad.GradientStops.Add(new GradientStop());
        Set(Theme.PaletteOf(def));

        var root = new Grid { Width = 200, Height = 140 };
        var frame = new Border { CornerRadius = new CornerRadius(14), Background = _bg, ClipToBounds = true };
        var c = new Grid();
        frame.Child = c;
        Ui.RoundClip(c, 14);
        if (def.Kind == ThemeKind.Custom && def.Custom is { } ct && File.Exists(ct.Image))
        {
            c.Children.Add(new Image { Source = Covers.Load(ct.Image, 360), Stretch = Stretch.UniformToFill, Effect = new System.Windows.Media.Effects.BlurEffect { Radius = ct.Blur / 6 } });
            c.Children.Add(new Border { Background = Brushes.Black, Opacity = ct.Dim });
            c.Children.Add(new Border { Background = _bg });
        }
        var cv = new Canvas();
        c.Children.Add(cv);
        void R(double x, double y, double w, double h, Brush b, double r = 3) { var e = new Rectangle { Width = w, Height = h, Fill = b, RadiusX = r, RadiusY = r }; Canvas.SetLeft(e, x); Canvas.SetTop(e, y); cv.Children.Add(e); }
        // Боковое меню
        R(0, 0, 30, 140, _side, 0);
        R(9, 8, 12, 12, _grad, 4);
        R(5, 28, 20, 16, _soft, 5);
        R(0, 30, 2.5, 12, _accent, 1);
        R(10.5, 32, 9, 8, _text, 2);
        for (var i = 0; i < 4; i++) R(11, 54 + i * 15, 8, 7, _dim, 2);
        // Поиск и заголовок
        R(38, 9, 154, 11, _surf, 5);
        R(40, 28, 74, 8, _text, 2);
        R(40, 39, 52, 8, _grad, 2);
        // Обложки
        for (var i = 0; i < 4; i++) R(40 + i * 38.5, 54, 33, 33, i % 2 == 0 ? _grad : _surfHi, 6);
        for (var i = 0; i < 4; i++) R(40 + i * 38.5, 90, 24, 4, _dim, 2);
        // Строка воспроизведения
        R(6, 104, 188, 30, _bar, 8);
        R(10, 108, 22, 22, _grad, 5);
        R(37, 110, 46, 5, _text, 2);
        R(37, 119, 120, 3, _surfHi, 1.5);
        R(37, 119, 64, 3, _accent, 1.5);
        var play = new Ellipse { Width = 14, Height = 14, Fill = _grad };
        Canvas.SetLeft(play, 172); Canvas.SetTop(play, 112);
        cv.Children.Add(play);
        if (def.Id == Theme.WinterId) c.Children.Add(WinterDecor.Preview());
        root.Children.Add(frame);
        root.Children.Add(new Border { CornerRadius = new CornerRadius(14), BorderBrush = _surfHi, BorderThickness = new Thickness(1) });
        Child = root;

        if (def.Kind == ThemeKind.Animated)
        {
            var hue = Theme.RainbowHue;
            _anim = new DispatcherTimer(TimeSpan.FromMilliseconds(50), DispatcherPriority.Background, (_, _) =>
            {
                hue = (hue + 2) % 360;
                Set(Palette.From(Hsl.To(hue, 0.82, 0.64), Hsl.To(hue + 55, 0.85, 0.62)));
            }, Dispatcher);
            Loaded += (_, _) => _anim.Start();
            Unloaded += (_, _) => _anim.Stop();
        }
    }

    void Set(Palette p)
    {
        var s = p.Solids();
        _bg.Color = s["Bg"]; _side.Color = s["Sidebar"]; _surf.Color = s["Surface"]; _surfHi.Color = s["SurfaceHi"];
        _text.Color = s["Text"]; _dim.Color = s["TextFaint"]; _accent.Color = s["Accent"]; _soft.Color = s["AccentSoft2"]; _bar.Color = s["PlayerBar"];
        _grad.GradientStops[0].Color = p.Accent; _grad.GradientStops[1].Color = p.Accent2;
    }
}

/// <summary>Готовые, кастомные и эксклюзивные темы. Оформление меняется сразу, без перезапуска.</summary>
public sealed class ThemesPage : View
{
    enum Tab { Presets, Custom, Exclusive }

    public override string Nav => "themes";
    static Tab _tab;

    public override void Build()
    {
        Children.Clear();
        var sp = new StackPanel();
        // Заголовок и вкладки закреплены сверху, листаются только темы
        var head = new StackPanel();
        head.Children.Add(Ui.PageTitle(L.T("Темы"), L.T("Оформление меняется сразу — и в программе, и в виджете")));
        var tabs = new WrapPanel { Margin = new Thickness(0, 0, 0, 12) };
        AddTab(Tab.Presets, L.T("Выбор темы"));
        AddTab(Tab.Custom, L.T("Кастомные темы"));
        AddTab(Tab.Exclusive, L.T("Эксклюзивные темы"));
        head.Children.Add(tabs);

        void AddTab(Tab tab, string label)
        {
            var button = new ToggleButton { Style = Ui.S("Chip"), Content = label, IsChecked = _tab == tab, Focusable = true, Margin = new Thickness(0, 0, 10, 6) };
            button.Click += (_, _) => { _tab = tab; Rebuild(); };
            tabs.Children.Add(button);
        }

        if (_tab == Tab.Presets)
            sp.Children.Add(Cards.Grid(new[] { PickerButton() }.Concat(Theme.Presets.Select(ThemeButton)), 0, 118));
        else if (_tab == Tab.Exclusive)
            sp.Children.Add(Cards.Grid(Theme.ExclusivePresets.Select(ThemeButton), 0, 118));
        else
        {
            sp.Children.Add(Ui.Text(L.T("Загрузите любое изображение — Veylune размоет его под фон, подберёт цвет акцента и создаст тему. Созданные темы появляются здесь кнопками."), 14, "TextDim", wrap: true, margin: new Thickness(2, 0, 0, 16)));
            var items = new List<FrameworkElement> { AddButton() };
            items.AddRange(Theme.CustomDefs().Select(ThemeButton));
            sp.Children.Add(Cards.Grid(items, 0, 118));
        }
        Children.Add(Ui.PinnedScroll(head, sp));
    }

    FrameworkElement ThemeButton(ThemeDef d)
    {
        var active = Theme.Active.Id == d.Id;
        var sp = new StackPanel();
        var box = new Grid();
        var frame = new Border { CornerRadius = new CornerRadius(18), BorderThickness = new Thickness(2.5), BorderBrush = active ? Theme.B("Accent") : Brushes.Transparent, Padding = new Thickness(4) };
        frame.Child = new ThemePreview(d);
        box.Children.Add(frame);
        if (active)
        {
            var check = new Border { Width = 26, Height = 26, CornerRadius = new CornerRadius(13), Background = Theme.AccentGrad, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 7, 7, 0), Child = Ui.Icon(G.Check, 12, "AccentText") };
            box.Children.Add(check);
        }
        sp.Children.Add(box);
        var name = Ui.Text(d.Kind == ThemeKind.Custom ? d.Name : L.T(d.Name), 12.5, active ? "AccentFg" : "Text", active ? FontWeights.SemiBold : FontWeights.Normal, margin: new Thickness(0, 8, 0, 0));
        name.TextAlignment = TextAlignment.Center;
        name.TextWrapping = TextWrapping.Wrap;
        sp.Children.Add(name);
        var b = new Button { Style = Ui.S("Btn.Bare"), Content = sp, VerticalContentAlignment = VerticalAlignment.Top, Focusable = true };
        System.Windows.Automation.AutomationProperties.SetName(b, name.Text);
        b.MouseEnter += (_, _) => { if (!active) frame.BorderBrush = Theme.B("AccentSoft2"); };
        b.MouseLeave += (_, _) => { if (!active) frame.BorderBrush = Brushes.Transparent; };
        b.Click += (_, _) => { Theme.Apply(d.Id); Rebuild(); };
        if (d.Custom is { } c)
        {
            b.MouseRightButtonUp += (_, e) =>
            {
                var cm = Ui.Menu(Ui.Item(G.Check, L.T("Применить"), () => { Theme.Apply(d.Id); Rebuild(); }),
                    Ui.Item(G.Edit, L.T("Настроить"), () => Edit(c)),
                    Ui.Item(G.Delete, L.T("Удалить тему"), () => { Theme.DeleteCustom(c); Rebuild(); }));
                cm.Placement = PlacementMode.MousePoint; cm.IsOpen = true; e.Handled = true;
            };
            var edit = Ui.IconButton(G.Edit, L.T("Настроить"), () => Edit(c), 30, 12);
            edit.Background = Theme.B("Popup");
            edit.HorizontalAlignment = HorizontalAlignment.Left; edit.VerticalAlignment = VerticalAlignment.Top; edit.Margin = new Thickness(10, 10, 0, 0);
            var del = Ui.IconButton(G.Delete, L.T("Удалить тему"), async () =>
            {
                if (await Dialogs.Confirm(L.T("Удалить тему?"), L.F("Тема «{0}» будет удалена.", c.Name), L.T("Удалить"), true, G.Delete)) { Theme.DeleteCustom(c); Rebuild(); }
            }, 30, 12);
            del.Background = Theme.B("Popup");
            del.HorizontalAlignment = HorizontalAlignment.Left; del.VerticalAlignment = VerticalAlignment.Top; del.Margin = new Thickness(44, 10, 0, 0);
            edit.Visibility = del.Visibility = Visibility.Hidden;
            box.Children.Add(edit); box.Children.Add(del);
            b.MouseEnter += (_, _) => edit.Visibility = del.Visibility = Visibility.Visible;
            b.MouseLeave += (_, _) => edit.Visibility = del.Visibility = Visibility.Hidden;
        }
        return b;
    }

    // ---------------- Палитра цветов ----------------

    /// <summary>Первая кнопка во «Выборе темы»: свой цвет из круга палитры.</summary>
    FrameworkElement PickerButton()
    {
        var active = Theme.Active.Id == Theme.PickerId;
        var sp = new StackPanel();
        var box = new Grid();
        var frame = new Border { CornerRadius = new CornerRadius(18), BorderThickness = new Thickness(2.5), BorderBrush = active ? Theme.B("Accent") : Brushes.Transparent, Padding = new Thickness(4) };
        var sq = new SquareGrid { Ratio = 0.7 };
        sq.Children.Add(new Border { CornerRadius = new CornerRadius(14), Background = Theme.B("Surface"), BorderBrush = Theme.B("Border"), BorderThickness = new Thickness(1) });
        sq.Children.Add(new Image { Source = ColorWheel.Bitmap(160), Stretch = Stretch.Uniform, Margin = new Thickness(14) });
        sq.Children.Add(new Ellipse { Width = 18, Height = 18, Fill = Theme.AccentGrad, Stroke = Brushes.White, StrokeThickness = 2 });
        frame.Child = sq;
        box.Children.Add(frame);
        if (active)
            box.Children.Add(new Border { Width = 26, Height = 26, CornerRadius = new CornerRadius(13), Background = Theme.AccentGrad, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 7, 7, 0), Child = Ui.Icon(G.Check, 12, "AccentText") });
        sp.Children.Add(box);
        var name = Ui.Text(L.T("Палитра цветов"), 12.5, active ? "AccentFg" : "Text", active ? FontWeights.SemiBold : FontWeights.Normal, margin: new Thickness(0, 8, 0, 0));
        name.TextAlignment = TextAlignment.Center;
        sp.Children.Add(name);
        var b = new Button { Style = Ui.S("Btn.Bare"), Content = sp, VerticalContentAlignment = VerticalAlignment.Top, ToolTip = L.T("Подобрать свой цвет оформления") };
        b.MouseEnter += (_, _) => { if (!active) frame.BorderBrush = Theme.B("AccentSoft2"); };
        b.MouseLeave += (_, _) => { if (!active) frame.BorderBrush = Brushes.Transparent; };
        b.Click += (_, _) => PickerDialog();
        return b;
    }

    /// <summary>Окно с кругом палитры: тёмная/светлая тема и цвет. Всё применяется сразу.</summary>
    public void PickerDialog()
    {
        var s = Settings.Current;
        // Если сейчас другая тема — начинаем с её цвета, чтобы оформление не «прыгнуло»
        if (Theme.Active.Id != Theme.PickerId)
        {
            var a = Theme.Current.Accent;
            s.PickerAccent = $"#{a.R:X2}{a.G:X2}{a.B:X2}";
            s.PickerLight = Theme.Current.Light;
        }
        var (h0, s0, v0) = ColorWheel.ToHsv(Theme.Parse(s.PickerAccent));
        double hue = h0, sat = s0, val = Math.Max(0.35, v0);

        var sp = new StackPanel();
        sp.Children.Add(Dialogs.Header(G.Palette, L.T("Палитра цветов"), L.T("Выберите оформление и цвет — программа меняется сразу.")));

        // Тёмная / светлая
        var modes = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 16, 0, 14) };
        var dark = new ToggleButton { Style = Ui.S("Chip"), Content = L.T("Тёмная тема"), IsChecked = !s.PickerLight, Padding = new Thickness(16, 6, 16, 6) };
        var light = new ToggleButton { Style = Ui.S("Chip"), Content = L.T("Светлая тема"), IsChecked = s.PickerLight, Padding = new Thickness(16, 6, 16, 6), Margin = new Thickness(10, 0, 0, 0) };
        modes.Children.Add(dark); modes.Children.Add(light);
        sp.Children.Add(modes);

        // Круг палитры
        const double D = 230;
        var wheelHost = new Grid { Width = D, Height = D, HorizontalAlignment = HorizontalAlignment.Center, Cursor = Cursors.Cross, Background = Brushes.Transparent };
        var shade = new Ellipse { Width = D, Height = D, Fill = Brushes.Black, IsHitTestVisible = false };
        var marker = new Ellipse { Width = 22, Height = 22, Stroke = Brushes.White, StrokeThickness = 3, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false };
        var markerRing = new Ellipse { Width = 26, Height = 26, Stroke = new SolidColorBrush(Color.FromArgb(120, 0, 0, 0)), StrokeThickness = 1.5, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false };
        wheelHost.Children.Add(new Image { Source = ColorWheel.Bitmap(300), Width = D, Height = D });
        wheelHost.Children.Add(shade); wheelHost.Children.Add(markerRing); wheelHost.Children.Add(marker);
        sp.Children.Add(wheelHost);

        // Яркость
        var briRow = new Grid { Margin = new Thickness(0, 16, 0, 0) };
        briRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        briRow.ColumnDefinitions.Add(new ColumnDefinition());
        var briLbl = Ui.Text(L.T("Яркость"), 13, "Text", margin: new Thickness(0, 0, 12, 0));
        briLbl.VerticalAlignment = VerticalAlignment.Center;
        briRow.Children.Add(briLbl);
        var bri = Ui.Slider(0.35, 1, val);
        Grid.SetColumn(bri, 1);
        briRow.Children.Add(bri);
        sp.Children.Add(briRow);

        // Образец и код цвета
        var info = new Grid { Margin = new Thickness(0, 14, 0, 0) };
        info.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        info.ColumnDefinitions.Add(new ColumnDefinition());
        info.Children.Add(new Border { Width = 40, Height = 40, CornerRadius = new CornerRadius(12), Background = Theme.AccentGrad, BorderBrush = Theme.B("Border"), BorderThickness = new Thickness(1) });
        var hex = Ui.Input(L.T("Код цвета, например #8B5CF6"), s.PickerAccent);
        hex.Margin = new Thickness(12, 0, 0, 0);
        Grid.SetColumn(hex, 1);
        info.Children.Add(hex);
        sp.Children.Add(info);

        var updatingHex = false;
        void PlaceMarker()
        {
            var r = sat * (D / 2 - 2);
            var ang = hue * Math.PI / 180;
            var x = D / 2 + Math.Cos(ang) * r; var y = D / 2 - Math.Sin(ang) * r;
            marker.Margin = new Thickness(x - 11, y - 11, 0, 0);
            markerRing.Margin = new Thickness(x - 13, y - 13, 0, 0);
            marker.Fill = new SolidColorBrush(ColorWheel.FromHsv(hue, sat, val));
            shade.Opacity = 1 - val;
        }
        void Apply(bool fromHex = false)
        {
            var c = ColorWheel.FromHsv(hue, sat, val);
            s.PickerAccent = $"#{c.R:X2}{c.G:X2}{c.B:X2}";
            s.PickerLight = light.IsChecked == true;
            Settings.Save();
            Theme.Apply(Theme.PickerId, false);
            PlaceMarker();
            if (!fromHex) { updatingHex = true; hex.Text = s.PickerAccent; updatingHex = false; }
        }
        void PickAt(Point p)
        {
            var dx = p.X - D / 2; var dy = D / 2 - p.Y;
            hue = (Math.Atan2(dy, dx) * 180 / Math.PI + 360) % 360;
            sat = Math.Clamp(Math.Sqrt(dx * dx + dy * dy) / (D / 2 - 2), 0, 1);
            Apply();
        }
        var picking = false;
        wheelHost.MouseLeftButtonDown += (_, e) => { picking = true; wheelHost.CaptureMouse(); PickAt(e.GetPosition(wheelHost)); e.Handled = true; };
        wheelHost.MouseMove += (_, e) => { if (picking && e.LeftButton == MouseButtonState.Pressed) PickAt(e.GetPosition(wheelHost)); };
        wheelHost.MouseLeftButtonUp += (_, _) => { picking = false; wheelHost.ReleaseMouseCapture(); };
        wheelHost.LostMouseCapture += (_, _) => picking = false;
        bri.ValueChanged += (_, e) => { val = e.NewValue; Apply(); };
        dark.Click += (_, _) => { dark.IsChecked = true; light.IsChecked = false; Apply(); };
        light.Click += (_, _) => { light.IsChecked = true; dark.IsChecked = false; Apply(); };
        hex.TextChanged += (_, _) =>
        {
            if (updatingHex) return;
            var t = hex.Text.Trim();
            if (!t.StartsWith('#')) t = "#" + t;
            if (!System.Text.RegularExpressions.Regex.IsMatch(t, "^#[0-9a-fA-F]{6}$")) return;
            (hue, sat, val) = ColorWheel.ToHsv(Theme.Parse(t));
            val = Math.Max(0.35, val);
            updatingHex = true; bri.Value = val; updatingHex = false;
            Apply(true);
        };

        Action close = () => { };
        sp.Children.Add(Dialogs.Buttons(Ui.Primary(L.T("Готово"), () => close())));
        Apply();
        close = Main.ShowDialog(sp, 420, onClose: Rebuild);
    }

    FrameworkElement AddButton()
    {
        var sp = new StackPanel();
        var box = new SquareGrid { Ratio = 0.74 };
        box.Children.Add(new Rectangle { RadiusX = 16, RadiusY = 16, Stroke = Theme.B("Accent"), StrokeThickness = 2, StrokeDashArray = [5, 4], Fill = Theme.B("AccentSoft"), Margin = new Thickness(4) });
        var inner = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        inner.Children.Add(Ui.Icon(G.Picture, 26, "AccentFg"));
        // Мелкий текст с переносом — не касается рамки кнопки
        var load = Ui.Text(L.T("Загрузить изображение"), 11, "Text", wrap: true, margin: new Thickness(14, 6, 14, 0));
        load.TextAlignment = TextAlignment.Center;
        inner.Children.Add(load);
        box.Children.Add(inner);
        sp.Children.Add(box);
        var name = Ui.Text(L.T("Новая тема"), 14, "Text", margin: new Thickness(0, 8, 0, 0));
        name.TextAlignment = TextAlignment.Center;
        sp.Children.Add(name);
        var b = new Button { Style = Ui.S("Btn.Bare"), Content = sp, VerticalContentAlignment = VerticalAlignment.Top };
        b.Click += (_, _) => AddCustom();
        b.AllowDrop = true;
        b.Drop += (_, e) =>
        {
            if (e.Data.GetData(DataFormats.FileDrop) is string[] f && f.Length > 0) { e.Handled = true; Create(f[0]); }
        };
        return b;
    }

    void AddCustom()
    {
        var dlg = new Microsoft.Win32.OpenFileDialog { Filter = L.T("Изображения") + "|*.jpg;*.jpeg;*.png;*.bmp;*.gif;*.webp;*.tif;*.tiff", Title = L.T("Выберите изображение для темы") };
        if (dlg.ShowDialog() == true) Create(dlg.FileName);
    }

    void Create(string file)
    {
        try
        {
            var c = Theme.CreateCustom(file);
            Theme.Apply("custom:" + c.Id);
            _tab = Tab.Custom;
            Rebuild();
            Main.Toast(G.Palette, L.T("Тема создана и применена"));
        }
        catch (Exception ex)
        {
            Main.Toast(G.Error, ex.Message);
        }
    }

    /// <summary>Настройка кастомной темы: название, размытие, затемнение, цвет акцента.</summary>
    void Edit(CustomTheme c)
    {
        var sp = new StackPanel();
        sp.Children.Add(Dialogs.Header(G.Palette, L.T("Настройка темы")));
        var name = Ui.Input(L.T("Название"), c.Name);
        name.Margin = new Thickness(0, 16, 0, 12);
        sp.Children.Add(name);
        var id = "custom:" + c.Id;
        void Live() { Settings.Save(); if (Theme.Active.Id == id) Theme.Apply(id, false); }
        sp.Children.Add(Ui.Text(L.T("Размытие фона"), 13.5));
        sp.Children.Add(Ui.Slider(0, 60, c.Blur, v => { c.Blur = Math.Round(v); Live(); }));
        sp.Children.Add(Ui.Text(L.T("Затемнение фона"), 13.5, margin: new Thickness(0, 10, 0, 0)));
        sp.Children.Add(Ui.Slider(0, 0.9, c.Dim, v => { c.Dim = Math.Round(v, 2); Live(); }));
        sp.Children.Add(Ui.Text(L.T("Цвет акцента"), 13.5, margin: new Thickness(0, 12, 0, 8)));
        var sw = new WrapPanel();
        var auto = Theme.ExtractAccent(c.Image);
        var colors = new List<Color> { auto };
        for (var h = 0; h < 360; h += 30) colors.Add(Hsl.To(h, 0.8, 0.62));
        colors.Add(Color.FromRgb(228, 228, 231));
        foreach (var col in colors)
        {
            var hex = $"#{col.R:X2}{col.G:X2}{col.B:X2}";
            var e = new Button { Style = Ui.S("Btn.Bare"), Margin = new Thickness(0, 0, 8, 8), ToolTip = col == auto ? L.T("Из картинки") : hex };
            var dot = new Grid { Width = 30, Height = 30 };
            dot.Children.Add(new Ellipse { Fill = new SolidColorBrush(col), Stroke = string.Equals(c.Accent, hex, StringComparison.OrdinalIgnoreCase) ? Theme.B("Text") : Brushes.Transparent, StrokeThickness = 2.5 });
            if (col == auto) dot.Children.Add(Ui.Icon(G.Picture, 11, "AccentText"));
            e.Content = dot;
            e.Click += (_, _) =>
            {
                c.Accent = hex; Live();
                foreach (Button o in sw.Children) ((Ellipse)((Grid)o.Content).Children[0]).Stroke = Brushes.Transparent;
                ((Ellipse)dot.Children[0]).Stroke = Theme.B("Text");
            };
            sw.Children.Add(e);
        }
        sp.Children.Add(sw);
        Action close = () => { };
        sp.Children.Add(Dialogs.Buttons(
            Ui.Ghost(L.T("Применить"), () => Theme.Apply(id)),
            Ui.Primary(L.T("Готово"), () => { if (name.Text.Trim().Length > 0) c.Name = name.Text.Trim(); Settings.Save(); close(); })));
        close = Main.ShowDialog(sp, 480, onClose: () => { if (name.Text.Trim().Length > 0) c.Name = name.Text.Trim(); Settings.Save(); Rebuild(); });
    }
}

/// <summary>Круг палитры: оттенок по кругу, насыщенность от центра к краю.</summary>
public static class ColorWheel
{
    static readonly Dictionary<int, BitmapSource> Cache = new();

    public static BitmapSource Bitmap(int size)
    {
        if (Cache.TryGetValue(size, out var b)) return b;
        var px = new byte[size * size * 4];
        double r = size / 2.0;
        for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
            {
                double dx = x + 0.5 - r, dy = r - (y + 0.5);
                var d = Math.Sqrt(dx * dx + dy * dy);
                var a = Math.Clamp(r - d, 0, 1); // сглаженный край
                if (a <= 0) continue;
                var h = (Math.Atan2(dy, dx) * 180 / Math.PI + 360) % 360;
                var c = FromHsv(h, Math.Min(1, d / (r - 1)), 1);
                var i = (y * size + x) * 4;
                px[i] = (byte)(c.B * a); px[i + 1] = (byte)(c.G * a); px[i + 2] = (byte)(c.R * a); px[i + 3] = (byte)(255 * a);
            }
        var bmp = BitmapSource.Create(size, size, 96, 96, PixelFormats.Pbgra32, null, px, size * 4);
        bmp.Freeze();
        Cache[size] = bmp;
        return bmp;
    }

    public static Color FromHsv(double h, double s, double v)
    {
        h = ((h % 360) + 360) % 360 / 60;
        var i = (int)Math.Floor(h) % 6;
        var f = h - Math.Floor(h);
        double p = v * (1 - s), q = v * (1 - f * s), t = v * (1 - (1 - f) * s);
        var (r, g, b) = i switch { 0 => (v, t, p), 1 => (q, v, p), 2 => (p, v, t), 3 => (p, q, v), 4 => (t, p, v), _ => (v, p, q) };
        return Color.FromRgb((byte)Math.Round(r * 255), (byte)Math.Round(g * 255), (byte)Math.Round(b * 255));
    }

    public static (double H, double S, double V) ToHsv(Color c)
    {
        double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
        double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), d = max - min;
        double h = 0;
        if (d > 1e-6)
        {
            if (max == r) h = 60 * (((g - b) / d) % 6);
            else if (max == g) h = 60 * ((b - r) / d + 2);
            else h = 60 * ((r - g) / d + 4);
        }
        if (h < 0) h += 360;
        return (h, max <= 0 ? 0 : d / max, max);
    }
}
