using System.Windows.Shapes;

namespace Veylune.UI.Pages;

public static class EqPresets
{
    public static readonly (string Id, string Name, float[] Gains)[] All =
    [
        ("flat", "Без изменений", [0, 0, 0, 0, 0, 0, 0, 0, 0, 0]),
        ("bass", "Больше баса", [6, 5, 4, 2, 0, 0, 0, 0, 0, 0]),
        ("superbass", "Супербас", [9, 8, 6, 3, 0, -1, 0, 0, 0, 0]),
        ("phonk", "Фонк", [8, 7, 4, 1, -1, 0, 1, 2, 3, 2]),
        ("hiphop", "Хип-хоп", [6, 5, 2, 3, -1, -1, 1, -1, 2, 3]),
        ("electronic", "Электроника", [5, 4, 1, 0, -2, 2, 1, 1, 4, 5]),
        ("rock", "Рок", [5, 4, 3, 1, -1, -1, 1, 3, 4, 5]),
        ("pop", "Поп", [-1, 1, 3, 4, 3, 1, 0, -1, -1, -1]),
        ("jazz", "Джаз", [4, 3, 1, 2, -2, -2, 0, 1, 3, 4]),
        ("classical", "Классика", [5, 4, 3, 2, -1, -1, 0, 2, 3, 4]),
        ("acoustic", "Акустика", [4, 3, 2, 1, 1, 1, 2, 3, 3, 2]),
        ("vocal", "Вокал", [-2, -2, -1, 1, 4, 4, 3, 2, 0, -2]),
        ("treble", "Больше верхов", [0, 0, 0, 0, 0, 1, 3, 5, 6, 7]),
        ("loudness", "Громкость", [5, 3, 0, 0, -1, 0, 0, 0, 3, 5]),
        ("night", "Тихий вечер", [-1, -1, 0, 1, 2, 2, 1, 0, -2, -4]),
        ("headphones", "Наушники", [3, 2, 1, 0, -1, 0, 1, 2, 3, 3]),
    ];
}

/// <summary>Редактор эквалайзера: 10 полос, пресеты, предусиление, бас/верха, баланс, ширина стерео.</summary>
public sealed class EqEditor : StackPanel
{
    readonly EqSettings _s;
    readonly Action<EqSettings> _changed;
    readonly Slider[] _bands = new Slider[10];
    readonly TextBlock[] _vals = new TextBlock[10];
    readonly WrapPanel _presets = new();
    readonly Polyline _curve = new() { StrokeThickness = 2.5, StrokeLineJoin = PenLineJoin.Round };
    readonly Canvas _curveHost = new() { Height = 54, ClipToBounds = false };
    bool _updating;
    readonly List<(Slider S, Func<float> Get)> _extra = [];

    public EqEditor(EqSettings s, Action<EqSettings> changed, bool compact = false)
    {
        _s = s.Clone();
        _changed = changed;

        // Пресеты
        _presets.Margin = new Thickness(0, 0, 0, 10);
        foreach (var (id, name, gains) in EqPresets.All)
        {
            var b = new ToggleButton { Style = Ui.S("Chip"), Content = L.T(name), Margin = new Thickness(0, 0, 8, 8), Padding = new Thickness(10, 4, 10, 4), Tag = id, IsChecked = _s.Preset == id };
            b.Click += (_, _) => { ApplyPreset(id, gains); };
            _presets.Children.Add(b);
        }
        Children.Add(_presets);

        // Кривая АЧХ
        _curve.Stroke = Theme.AccentGrad;
        _curveHost.Children.Add(_curve);
        _curveHost.SizeChanged += (_, _) => DrawCurve();
        if (!compact) Children.Add(new Border { Child = _curveHost, Margin = new Thickness(18, 0, 18, 6) });

        // Полосы
        var bands = new Grid { Height = compact ? 190 : 210 };
        for (var i = 0; i < 10; i++)
        {
            bands.ColumnDefinitions.Add(new ColumnDefinition());
            var col = new Grid();
            col.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            col.RowDefinitions.Add(new RowDefinition());
            col.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var val = Ui.Text("0", 11.5, "TextDim");
            val.HorizontalAlignment = HorizontalAlignment.Center;
            col.Children.Add(val);
            var sl = new Slider { Style = Ui.S("SliderV"), Minimum = -12, Maximum = 12, Value = _s.Gains[i], SmallChange = 0.5, LargeChange = 1, TickFrequency = 0.5, IsSnapToTickEnabled = true, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 6, 0, 6) };
            var idx = i;
            sl.ValueChanged += (_, e) =>
            {
                val.Text = FormatDb(e.NewValue);
                if (_updating) return;
                _s.Gains[idx] = (float)Math.Round(e.NewValue * 2) / 2f;
                _s.Preset = "custom";
                MarkPreset();
                Changed();
            };
            sl.MouseDoubleClick += (_, _) => sl.Value = 0;
            sl.MouseWheel += (_, e) => { sl.Value = Math.Clamp(sl.Value + Math.Sign(e.Delta) * 0.5, -12, 12); e.Handled = true; };
            Grid.SetRow(sl, 1);
            col.Children.Add(sl);
            var f = EqualizerProvider.Freqs[i];
            var fl = Ui.Text(f >= 1000 ? $"{f / 1000:0.#}k" : $"{f:0}", 12, "TextFaint");
            fl.HorizontalAlignment = HorizontalAlignment.Center;
            Grid.SetRow(fl, 2);
            col.Children.Add(fl);
            Grid.SetColumn(col, i);
            bands.Children.Add(col);
            _bands[i] = sl; _vals[i] = val;
            val.Text = FormatDb(sl.Value);
        }
        Children.Add(Ui.Panel(bands, 14, 20));

        // Дополнительно
        var extra = new Grid { Margin = new Thickness(0, 14, 0, 0) };
        extra.ColumnDefinitions.Add(new ColumnDefinition());
        extra.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(18) });
        extra.ColumnDefinitions.Add(new ColumnDefinition());
        var k = 0;
        void Knob(string title, double min, double max, Func<float> get, Action<float> set, Func<double, string> fmt)
        {
            var sp = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
            var head = new Grid();
            head.Children.Add(Ui.Text(title, 13.5, "Text"));
            var v = Ui.Text(fmt(get()), 13, "TextDim");
            v.HorizontalAlignment = HorizontalAlignment.Right;
            head.Children.Add(v);
            sp.Children.Add(head);
            var sl = Ui.Slider(min, max, get());
            sl.ValueChanged += (_, e) =>
            {
                v.Text = fmt(e.NewValue);
                if (_updating) return;
                set((float)e.NewValue);
                Changed();
            };
            sl.MouseDoubleClick += (_, _) => sl.Value = title == L.T("Ширина стерео") ? 1 : 0;
            sp.Children.Add(sl);
            _extra.Add((sl, get));
            if (extra.RowDefinitions.Count <= k / 2) extra.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Grid.SetRow(sp, k / 2);
            Grid.SetColumn(sp, k % 2 == 0 ? 0 : 2);
            extra.Children.Add(sp);
            k++;
        }
        Knob(L.T("Предусиление"), -12, 12, () => _s.Preamp, x => _s.Preamp = x, FormatDb);
        Knob(L.T("Усиление баса"), 0, 12, () => _s.Bass, x => _s.Bass = x, FormatDb);
        Knob(L.T("Верхние частоты"), -8, 8, () => _s.Treble, x => _s.Treble = x, FormatDb);
        Knob(L.T("Баланс"), -1, 1, () => _s.Balance, x => _s.Balance = x, v => Math.Abs(v) < 0.02 ? L.T("центр") : v < 0 ? L.F("левее {0}%", (int)(-v * 100)) : L.F("правее {0}%", (int)(v * 100)));
        Knob(L.T("Ширина стерео"), 0, 2, () => _s.Width, x => _s.Width = x, v => v < 0.02 ? L.T("моно") : $"{v * 100:0}%");
        Children.Add(extra);

        var reset = Ui.Ghost(L.T("Сбросить"), Reset, G.Reset);
        reset.HorizontalAlignment = HorizontalAlignment.Left;
        reset.Margin = new Thickness(0, 4, 0, 0);
        Children.Add(reset);
        DrawCurve();
    }

    static string FormatDb(double v) => Math.Abs(v) < 0.05 ? "0" : $"{(v > 0 ? "+" : "")}{v:0.#}";

    void ApplyPreset(string id, float[] gains)
    {
        _updating = true;
        for (var i = 0; i < 10; i++) { _s.Gains[i] = gains[i]; _bands[i].Value = gains[i]; }
        _updating = false;
        _s.Preset = id;
        MarkPreset();
        Changed();
    }

    void MarkPreset()
    {
        foreach (ToggleButton b in _presets.Children) b.IsChecked = (string)b.Tag == _s.Preset;
    }

    public void Reset()
    {
        _updating = true;
        for (var i = 0; i < 10; i++) { _s.Gains[i] = 0; _bands[i].Value = 0; }
        _s.Preamp = 0; _s.Bass = 0; _s.Treble = 0; _s.Balance = 0; _s.Width = 1;
        foreach (var (sl, get) in _extra) sl.Value = get();
        _updating = false;
        _s.Preset = "flat";
        MarkPreset();
        Changed();
    }

    void Changed()
    {
        DrawCurve();
        _changed(_s.Clone());
    }

    void DrawCurve()
    {
        var w = _curveHost.ActualWidth; var h = _curveHost.Height;
        if (w <= 0) return;
        var pts = new PointCollection();
        for (var x = 0; x <= 60; x++)
        {
            // Приблизительная АЧХ: сумма колоколов полос на логарифмической шкале
            var pos = x / 60.0 * 9;
            double g = _s.Bass * (1 / (1 + Math.Exp((pos - 2.0) * 2.2))) + _s.Treble * (1 / (1 + Math.Exp(-(pos - 7.6) * 2.2)));
            for (var i = 0; i < 10; i++) g += _s.Gains[i] * Math.Exp(-Math.Pow(pos - i, 2) / 0.9);
            g = Math.Clamp(g + _s.Preamp * 0.5, -14, 14);
            pts.Add(new Point(x / 60.0 * w, h / 2 - g / 14 * (h / 2 - 4)));
        }
        _curve.Points = pts;
    }
}

/// <summary>Общий эквалайзер для всех песен.</summary>
public sealed class EqualizerPage : View
{
    public override string Nav => "eq";

    public override void Build()
    {
        Children.Clear();
        var sp = new StackPanel();
        var eq = Settings.Current.Eq;
        var toggle = Ui.Toggle(eq.Enabled, on =>
        {
            Settings.Current.Eq.Enabled = on; Settings.Save(); Player.ApplyEq();
            Main.Toast(G.Eq, on ? L.T("Эквалайзер включён") : L.T("Эквалайзер выключен"));
        });
        var head = Ui.PageTitle(L.T("Эквалайзер"), L.T("Общая настройка звучания всех песен"), toggle);
        if (Player.Current?.Eq is not null)
            sp.Children.Add(Ui.Panel(Ui.SettingRow(G.Info, L.T("У текущей песни свой эквалайзер"), L.T("Его можно изменить или отключить на экране песни (кнопка эквалайзера)."), null), 2));
        var editor = new EqEditor(eq, s =>
        {
            s.Enabled = Settings.Current.Eq.Enabled;
            Settings.Current.Eq = s;
            Settings.Save();
            Player.ApplyEq();
        });
        editor.Margin = new Thickness(0, 10, 0, 0);
        sp.Children.Add(editor);
        sp.Children.Add(Ui.Text(L.T("Подсказка: двойной клик по ползунку возвращает его в ноль, колесо мыши — точная настройка."), 12.5, "TextFaint", wrap: true, margin: new Thickness(4, 14, 0, 0)));
        Children.Add(Ui.PinnedScroll(head, sp));
    }
}
