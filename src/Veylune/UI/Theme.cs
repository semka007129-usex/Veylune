namespace Veylune.UI;

public enum ThemeKind { Dark, Light, Mono, Animated, Custom }

public sealed record ThemeDef(string Id, string Name, Color Accent, Color? Accent2 = null, ThemeKind Kind = ThemeKind.Dark)
{
    public CustomTheme? Custom { get; init; }
}

/// <summary>Набор цветов интерфейса.</summary>
public sealed class Palette
{
    public Color Bg, Sidebar, Surface, SurfaceHi, Border, Text, TextDim, TextFaint, Accent, Accent2;
    public bool Light;
    public bool StrictMonochrome;
    public double Glass;

    public static Palette From(Color accent, Color? accent2 = null, bool light = false, bool mono = false, double glass = 0)
    {
        var (h, s, _) = Hsl.From(accent);
        var tint = mono ? 0 : Math.Min(s, 0.9) * 0.32;
        var p = new Palette { Accent = accent, Accent2 = accent2 ?? Hsl.Shift(accent, 0, 0.0, 0.12), Light = light, Glass = glass };
        if (light)
        {
            p.Bg = Hsl.To(h, tint * 1.2, 0.955);
            p.Sidebar = Hsl.To(h, tint * 1.3, 0.925);
            p.Surface = Hsl.To(h, tint, 0.99);
            p.SurfaceHi = Hsl.To(h, tint * 1.3, 0.90);
            p.Border = Hsl.To(h, tint * 1.2, 0.85);
            p.Text = Hsl.To(h, tint * 0.8, 0.12);
            p.TextDim = Hsl.To(h, tint * 0.5, 0.38);
            p.TextFaint = Hsl.To(h, tint * 0.4, 0.46);
        }
        else
        {
            p.Bg = Hsl.To(h, tint, 0.075);
            p.Sidebar = Hsl.To(h, tint, 0.095);
            p.Surface = Hsl.To(h, tint * 0.95, 0.13);
            p.SurfaceHi = Hsl.To(h, tint * 0.95, 0.18);
            p.Border = Hsl.To(h, tint * 0.9, 0.21);
            p.Text = Hsl.To(h, tint * 0.6, 0.96);
            p.TextDim = Hsl.To(h, tint * 0.45, 0.76);
            p.TextFaint = Hsl.To(h, tint * 0.35, 0.60);
        }
        return p;
    }

    public static Palette Lerp(Palette a, Palette b, double t) => new()
    {
        Bg = L(a.Bg, b.Bg, t), Sidebar = L(a.Sidebar, b.Sidebar, t), Surface = L(a.Surface, b.Surface, t), SurfaceHi = L(a.SurfaceHi, b.SurfaceHi, t),
        Border = L(a.Border, b.Border, t), Text = L(a.Text, b.Text, t), TextDim = L(a.TextDim, b.TextDim, t), TextFaint = L(a.TextFaint, b.TextFaint, t),
        Accent = L(a.Accent, b.Accent, t), Accent2 = L(a.Accent2, b.Accent2, t), Light = t < 0.5 ? a.Light : b.Light,
        StrictMonochrome = t < 0.5 ? a.StrictMonochrome : b.StrictMonochrome, Glass = a.Glass + (b.Glass - a.Glass) * t,
    };

    static Color L(Color a, Color b, double t) => Color.FromArgb(
        (byte)(a.A + (b.A - a.A) * t), (byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));

    static Color A(Color c, double alpha) => Color.FromArgb((byte)Math.Clamp(alpha * 255, 0, 255), c.R, c.G, c.B);

    /// <summary>Все однотонные кисти темы.</summary>
    public Dictionary<string, Color> Solids()
    {
        double g = Glass;
        double a(double low) => 1 - (1 - low) * g;
        var accentLum = (0.299 * Accent.R + 0.587 * Accent.G + 0.114 * Accent.B) / 255;
        return new()
        {
            ["Bg"] = A(Bg, a(0.30)),
            ["Sidebar"] = A(Sidebar, a(0.42)),
            ["Surface"] = A(Surface, a(0.55)),
            ["SurfaceHi"] = A(SurfaceHi, a(0.65)),
            ["Border"] = A(Border, a(0.55)),
            ["Text"] = Text,
            ["TextDim"] = TextDim,
            ["TextFaint"] = TextFaint,
            ["Accent"] = Accent,
            ["Accent2"] = Accent2,
            ["AccentSoft"] = A(Accent, Light ? 0.16 : 0.20),
            ["AccentSoft2"] = A(Accent, Light ? 0.28 : 0.34),
            ["AccentText"] = accentLum > 0.68 ? (StrictMonochrome ? Bg : Color.FromRgb(20, 18, 28)) : Colors.White,
            ["AccentFg"] = Light ? Hsl.Shift(Accent, 0, 0, -0.12) : Hsl.Shift(Accent, 0, 0, 0.08),
            ["Glow"] = A(Accent, 0.55),
            ["Hover"] = A(Text, Light ? 0.06 : 0.065),
            ["Pressed"] = A(Text, Light ? 0.11 : 0.11),
            ["Overlay"] = Color.FromArgb(Light ? (byte)90 : (byte)150, 0, 0, 0),
            ["PlayerBar"] = A(Light ? Surface : Hsl.Shift(Surface, 0, 0, 0.01), a(0.72)),
            ["Popup"] = Light ? Surface : Hsl.Shift(Surface, 0, 0, 0.03),
            ["Danger"] = StrictMonochrome ? Colors.White : Light ? Color.FromRgb(220, 38, 38) : Color.FromRgb(248, 113, 113),
            ["WindowCloseHover"] = StrictMonochrome ? Border : Color.FromRgb(229, 72, 77),
        };
    }
}

/// <summary>
/// Темы оформления. Все кисти — общие изменяемые экземпляры в ресурсах приложения, поэтому смена темы
/// мгновенно (с плавным переходом цветов) меняет и главное окно, и виджет — без перезапуска.
/// </summary>
public static class Theme
{
    public static readonly Dictionary<string, SolidColorBrush> Brushes = new();
    /// <summary>
    /// Источники цветов. Цвет каждой кисти привязан к источнику: такую кисть WPF не может «заморозить»
    /// в ресурсах приложения, поэтому смена темы меняет цвета везде сразу.
    /// </summary>
    static readonly Dictionary<string, ColorBox> Boxes = new();

    sealed class ColorBox : DependencyObject
    {
        public static readonly DependencyProperty ColorProperty = DependencyProperty.Register(nameof(Color), typeof(Color), typeof(ColorBox));
        public Color Color { get => (Color)GetValue(ColorProperty); set => SetValue(ColorProperty, value); }
    }

    static ColorBox Box(string key)
    {
        if (!Boxes.TryGetValue(key, out var b)) Boxes[key] = b = new ColorBox();
        return b;
    }

    static void Bind(DependencyObject target, DependencyProperty prop, string key) =>
        System.Windows.Data.BindingOperations.SetBinding(target, prop, new System.Windows.Data.Binding(nameof(ColorBox.Color)) { Source = Box(key) });
    public static readonly LinearGradientBrush AccentGrad = new() { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
    public static readonly RadialGradientBrush GlowRadial = new();
    public static readonly LinearGradientBrush BgGrad = new() { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };

    public static Palette Current { get; private set; } = Palette.From(Color.FromRgb(139, 92, 246));
    public static ThemeDef Active { get; private set; } = null!;

    public static ImageSource? BackgroundImage { get; private set; }
    public static double BackgroundBlur { get; private set; }
    public static double BackgroundDim { get; private set; }
    public static event Action? BackgroundChanged;
    public static event Action? Changed;

    public static readonly FontFamily Font = new("Segoe UI Variable Text, Segoe UI");
    public static readonly FontFamily Icons = new("Segoe Fluent Icons, Segoe MDL2 Assets");

    static DispatcherTimer? _anim, _rainbow;
    static double _hue = 260;

    static Color C(string hex) => (Color)ColorConverter.ConvertFromString(hex);

    public static readonly ThemeDef[] Presets =
    [
        new("violet", "Фиолетовая", C("#8B5CF6"), C("#A78BFA")),
        new("rainbow", "Переливающаяся", C("#8B5CF6"), C("#EC4899"), ThemeKind.Animated),
        new("indigo", "Индиго", C("#6366F1"), C("#818CF8")),
        new("blue", "Синяя", C("#3B82F6"), C("#60A5FA")),
        new("cyan", "Голубая", C("#22D3EE"), C("#67E8F9")),
        new("teal", "Бирюзовая", C("#14B8A6"), C("#2DD4BF")),
        new("green", "Зелёная", C("#22C55E"), C("#4ADE80")),
        new("lime", "Лаймовая", C("#84CC16"), C("#A3E635")),
        new("yellow", "Жёлтая", C("#FACC15"), C("#FDE047")),
        new("orange", "Оранжевая", C("#F97316"), C("#FB923C")),
        new("red", "Красная", C("#EF4444"), C("#F87171")),
        new("crimson", "Бордовая", C("#BE123C"), C("#E11D48")),
        new("pink", "Розовая", C("#EC4899"), C("#F472B6")),
        new("magenta", "Пурпурная", C("#D946EF"), C("#E879F9")),
        new("neon", "Неон", C("#F472B6"), C("#22D3EE")),
        new("sunset", "Закат", C("#F97316"), C("#EC4899")),
        new("ocean", "Океан", C("#06B6D4"), C("#6366F1")),
        new("aurora", "Северное сияние", C("#10B981"), C("#8B5CF6")),
        new("gold", "Золото", C("#EAB308"), C("#F59E0B")),
        new("mono", "Монохром", C("#E4E4E7"), C("#A1A1AA"), ThemeKind.Mono),
        new("light", "Светлая", C("#7C3AED"), C("#A78BFA"), ThemeKind.Light),
        new("lightrose", "Светлая розовая", C("#DB2777"), C("#F472B6"), ThemeKind.Light),
    ];

    public const string WinterId = "winter";
    public static bool IsWinter => Active.Id == WinterId;
    public const string PremiumMonoId = "premium-mono";
    public static readonly ThemeDef[] ExclusivePresets =
    [
        new(PremiumMonoId, "Монохром Премиум", C("#F5F5F5"), C("#D4D4D4"), ThemeKind.Mono),
        new(WinterId, "Снежная ночь", C("#72E1FF"), C("#529AFF"), ThemeKind.Dark),
    ];

    public static void Init()
    {
        var res = Application.Current.Resources;
        foreach (var k in Palette.From(Colors.Purple).Solids().Keys)
        {
            var b = new SolidColorBrush();
            Bind(b, SolidColorBrush.ColorProperty, k);
            Brushes[k] = b;
            res["B." + k] = b;
        }
        GradientStop Stop(string key, double offset) { var g = new GradientStop { Offset = offset }; Bind(g, GradientStop.ColorProperty, key); return g; }
        AccentGrad.GradientStops.Add(Stop("Accent", 0));
        AccentGrad.GradientStops.Add(Stop("Accent2", 1));
        GlowRadial.GradientStops.Add(Stop("GlowCenter", 0));
        GlowRadial.GradientStops.Add(new GradientStop(Colors.Transparent, 1));
        BgGrad.GradientStops.Add(Stop("Bg", 0));
        BgGrad.GradientStops.Add(Stop("Sidebar", 1));
        res["B.AccentGrad"] = AccentGrad;
        res["B.GlowRadial"] = GlowRadial;
        res["B.BgGrad"] = BgGrad;
        res["F.Main"] = Font;
        res["F.Icons"] = Icons;
        Apply(Settings.Current.Theme, false);
    }

    public static SolidColorBrush B(string key) => Brushes[key];

    public static IEnumerable<ThemeDef> CustomDefs() => Settings.Current.CustomThemes.Select(ToDef);

    public static ThemeDef ToDef(CustomTheme c) =>
        new("custom:" + c.Id, c.Name, Parse(c.Accent), Hsl.Shift(Parse(c.Accent), 35, 0, 0.08), ThemeKind.Custom) { Custom = c };

    public static Color Parse(string hex) { try { return C(hex); } catch { return C("#8B5CF6"); } }

    public static ThemeDef Find(string id) =>
        id == PickerId ? PickerDef() : Presets.FirstOrDefault(p => p.Id == id) ?? ExclusivePresets.FirstOrDefault(p => p.Id == id)
            ?? CustomDefs().FirstOrDefault(c => c.Id == id) ?? Presets[0];

    /// <summary>Тема «Палитра цветов» — свой цвет из круга палитры.</summary>
    public const string PickerId = "picker";

    public static ThemeDef PickerDef()
    {
        var a = Parse(Settings.Current.PickerAccent);
        return new(PickerId, "Палитра цветов", a, Hsl.Shift(a, 28, 0, 0.06), Settings.Current.PickerLight ? ThemeKind.Light : ThemeKind.Dark);
    }

    public static Palette PaletteOf(ThemeDef d) => d.Kind switch
    {
        ThemeKind.Dark when d.Id == WinterId => new Palette
        {
            Bg = C("#06152F"), Sidebar = C("#0A2244"), Surface = C("#10305A"), SurfaceHi = C("#194477"),
            Border = C("#285283"), Text = C("#F2FCFF"), TextDim = C("#BFDAF6"), TextFaint = C("#93B8DB"),
            Accent = d.Accent, Accent2 = d.Accent2 ?? d.Accent,
        },
        ThemeKind.Light => Palette.From(d.Accent, d.Accent2, light: true),
        ThemeKind.Mono when d.Id == PremiumMonoId => PremiumPalette(d),
        ThemeKind.Mono => Palette.From(d.Accent, d.Accent2, mono: true),
        ThemeKind.Custom => Palette.From(d.Accent, d.Accent2, glass: 1),
        ThemeKind.Animated => Palette.From(Hsl.To(_hue, 0.82, 0.64), Hsl.To(_hue + 55, 0.85, 0.62)),
        _ => Palette.From(d.Accent, d.Accent2),
    };

    static Palette PremiumPalette(ThemeDef d) => new()
    {
        Bg = C("#0A0A0A"), Sidebar = C("#121212"), Surface = C("#1B1B1B"), SurfaceHi = C("#282828"),
        Border = C("#404040"), Text = C("#FAFAFA"), TextDim = C("#BFBFBF"), TextFaint = C("#969696"),
        Accent = d.Accent, Accent2 = d.Accent2 ?? d.Accent, StrictMonochrome = true,
    };

    internal static class PremiumWidget
    {
        // Остальные цвета островка подбираются под фон экрана (UI/ScreenInk.cs)
        internal static readonly SolidColorBrush HitArea = Gray(1, 0);

        static SolidColorBrush Gray(byte alpha, byte value)
        {
            var b = new SolidColorBrush(Color.FromArgb(alpha, value, value, value));
            b.Freeze();
            return b;
        }
    }

    /// <summary>Применить тему (сразу, без перезапуска).</summary>
    public static void Apply(string id, bool animate = true)
    {
        var def = Find(id);
        Active = def;
        Settings.Current.Theme = def.Id;
        Settings.Save();

        _rainbow?.Stop();
        _anim?.Stop();
        var target = PaletteOf(def);

        // Фон-картинка кастомной темы
        if (def.Kind == ThemeKind.Custom && def.Custom is { } c && File.Exists(c.Image))
        {
            BackgroundImage = Covers.Load(c.Image, 1600);
            BackgroundBlur = c.Blur;
            BackgroundDim = c.Dim;
        }
        else BackgroundImage = null;
        BackgroundChanged?.Invoke();

        if (!animate) { Write(target); Current = target; AfterApply(def); return; }

        var from = Current;
        var elapsed = System.Diagnostics.Stopwatch.StartNew();
        _anim = new DispatcherTimer(TimeSpan.FromMilliseconds(15), DispatcherPriority.Render, (_, _) =>
        {
            var t = Math.Min(1, elapsed.Elapsed.TotalMilliseconds / 420.0);
            var e = 1 - Math.Pow(1 - t, 3);
            var p = Palette.Lerp(from, def.Kind == ThemeKind.Animated ? PaletteOf(def) : target, e);
            Write(p);
            Current = p;
            if (t >= 1) { _anim!.Stop(); AfterApply(def); }
        }, Application.Current.Dispatcher);
        _anim.Start();
    }

    static void AfterApply(ThemeDef def)
    {
        if (def.Kind == ThemeKind.Animated)
        {
            _rainbow ??= new DispatcherTimer(TimeSpan.FromMilliseconds(40), DispatcherPriority.Render, (_, _) =>
            {
                _hue = (_hue + 0.9) % 360;
                var p = PaletteOf(Active);
                Write(p);
                Current = p;
            }, Application.Current.Dispatcher);
            _rainbow.Start();
        }
        Changed?.Invoke();
    }

    /// <summary>Текущий оттенок переливающейся темы (для превью).</summary>
    public static double RainbowHue => _hue;

    static void Write(Palette p)
    {
        foreach (var (k, c) in p.Solids()) Box(k).Color = c;
        Box("GlowCenter").Color = Color.FromArgb(p.Light ? (byte)70 : (byte)110, p.Accent.R, p.Accent.G, p.Accent.B);
    }

    // ---------------- Кастомные темы ----------------

    /// <summary>Создать тему из картинки: цвет акцента подбирается по самому яркому насыщенному цвету изображения.</summary>
    public static CustomTheme CreateCustom(string imagePath)
    {
        var c = new CustomTheme { Name = Path.GetFileNameWithoutExtension(imagePath) };
        var target = Path.Combine(Paths.Themes, c.Id + ".jpg");
        if (!Covers.SaveFromFile(imagePath, target, 2200)) throw new InvalidDataException(L.T("Не удалось открыть изображение"));
        c.Image = target;
        var accent = ExtractAccent(target);
        c.Accent = $"#{accent.R:X2}{accent.G:X2}{accent.B:X2}";
        c.Dim = EstimateDim(target);
        if (c.Name.Length > 24) c.Name = c.Name[..24];
        Settings.Current.CustomThemes.Add(c);
        Settings.Save();
        return c;
    }

    public static void DeleteCustom(CustomTheme c)
    {
        Settings.Current.CustomThemes.Remove(c);
        try { File.Delete(c.Image); } catch { }
        if (Active.Id == "custom:" + c.Id) Apply("violet");
        Settings.Save();
    }

    static byte[] Pixels(string file, int w, out int width, out int height)
    {
        var bmp = (BitmapSource)Covers.Load(file, w)!;
        var conv = new FormatConvertedBitmap(bmp, PixelFormats.Bgra32, null, 0);
        width = conv.PixelWidth; height = conv.PixelHeight;
        var px = new byte[width * height * 4];
        conv.CopyPixels(px, width * 4, 0);
        return px;
    }

    public static Color ExtractAccent(string file)
    {
        try
        {
            var px = Pixels(file, 80, out _, out _);
            var bins = new double[36]; var r = new double[36]; var g = new double[36]; var b = new double[36];
            double total = 0;
            for (var i = 0; i < px.Length; i += 4)
            {
                var col = Color.FromRgb(px[i + 2], px[i + 1], px[i]);
                var (h, s, l) = Hsl.From(col);
                var w = s * (1 - Math.Abs(l - 0.55) * 1.6);
                if (w <= 0.05) continue;
                var k = (int)(h / 10) % 36;
                bins[k] += w; r[k] += col.R * w; g[k] += col.G * w; b[k] += col.B * w;
                total += w;
            }
            if (total < 40) return C("#E4E4E7");
            // Сглаживаем соседние оттенки и берём самый «весомый»
            var best = Enumerable.Range(0, 36).OrderByDescending(k => bins[k] + 0.5 * (bins[(k + 35) % 36] + bins[(k + 1) % 36])).First();
            var avg = Color.FromRgb((byte)(r[best] / bins[best]), (byte)(g[best] / bins[best]), (byte)(b[best] / bins[best]));
            var (hh, ss, ll) = Hsl.From(avg);
            return Hsl.To(hh, Math.Max(ss, 0.62), Math.Clamp(ll, 0.58, 0.70));
        }
        catch { return C("#8B5CF6"); }
    }

    static double EstimateDim(string file)
    {
        try
        {
            var px = Pixels(file, 40, out _, out _);
            double sum = 0;
            for (var i = 0; i < px.Length; i += 4) sum += 0.299 * px[i + 2] + 0.587 * px[i + 1] + 0.114 * px[i];
            var lum = sum / (px.Length / 4) / 255;
            return Math.Round(Math.Clamp(0.35 + lum * 0.45, 0.35, 0.8), 2);
        }
        catch { return 0.55; }
    }
}

/// <summary>HSL-преобразования.</summary>
public static class Hsl
{
    public static (double H, double S, double L) From(Color c)
    {
        double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
        double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
        double h = 0, s, l = (max + min) / 2;
        var d = max - min;
        if (d < 1e-6) s = 0;
        else
        {
            s = l > 0.5 ? d / (2 - max - min) : d / (max + min);
            if (max == r) h = (g - b) / d + (g < b ? 6 : 0);
            else if (max == g) h = (b - r) / d + 2;
            else h = (r - g) / d + 4;
            h *= 60;
        }
        return (h, s, l);
    }

    public static Color To(double h, double s, double l, byte a = 255)
    {
        h = ((h % 360) + 360) % 360 / 360; s = Math.Clamp(s, 0, 1); l = Math.Clamp(l, 0, 1);
        double r, g, b;
        if (s < 1e-6) r = g = b = l;
        else
        {
            var q = l < 0.5 ? l * (1 + s) : l + s - l * s;
            var p = 2 * l - q;
            r = Hue(p, q, h + 1 / 3.0); g = Hue(p, q, h); b = Hue(p, q, h - 1 / 3.0);
        }
        return Color.FromArgb(a, (byte)Math.Round(r * 255), (byte)Math.Round(g * 255), (byte)Math.Round(b * 255));
    }

    static double Hue(double p, double q, double t)
    {
        if (t < 0) t += 1; if (t > 1) t -= 1;
        if (t < 1 / 6.0) return p + (q - p) * 6 * t;
        if (t < 1 / 2.0) return q;
        if (t < 2 / 3.0) return p + (q - p) * (2 / 3.0 - t) * 6;
        return p;
    }

    public static Color Shift(Color c, double dh, double ds, double dl)
    {
        var (h, s, l) = From(c);
        return To(h + dh, s + ds, l + dl, c.A);
    }
}
