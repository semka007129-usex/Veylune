using System.Runtime.InteropServices;

namespace Veylune.UI;

/// <summary>
/// Цвет «чернил» островка «Монохром Премиум» под то, что на экране за ним. Область под островком
/// несколько раз в секунду снимается в маленькую сетку с отдельными рядами текста и кнопок, для каждой
/// клетки подбирается светлый или тёмный оттенок с цветом фона, а цвета плавно перетекают от кадра к кадру.
/// На некоторых конфигурациях в снимок попадает сам островок. Отсекаем его штрихи медианой.
/// </summary>
internal sealed class ScreenInk
{
    internal const int Columns = 16, Rows = 8;
    const int Side = 8, SampleWidth = Columns * Side, SampleHeight = Rows * Side;
    const long SampleEveryMs = 140;
    const double FlowSeconds = 0.32;

    internal readonly record struct Rgb(double R, double G, double B)
    {
        internal Color ToColor(double alpha = 1) => Color.FromArgb(Byte(alpha), Byte(R), Byte(G), Byte(B));
        static byte Byte(double v) => (byte)Math.Round(Math.Clamp(v, 0, 1) * 255);
        internal static Rgb Lerp(Rgb a, Rgb b, double t) => new(a.R + (b.R - a.R) * t, a.G + (b.G - a.G) * t, a.B + (b.B - a.B) * t);
    }

    // Исходные цвета темы: белые чернила, почти чёрные значки на белых кнопках
    static readonly Rgb DefaultInk = new(250 / 255.0, 250 / 255.0, 250 / 255.0), DefaultContrast = new(16 / 255.0, 16 / 255.0, 16 / 255.0);

    readonly Rgb[] _ink = Enumerable.Repeat(DefaultInk, Columns * Rows).ToArray();
    readonly Rgb[] _contrast = Enumerable.Repeat(DefaultContrast, Columns * Rows).ToArray();
    Rgb[] _inkTarget = Enumerable.Repeat(DefaultInk, Columns * Rows).ToArray();
    Rgb[] _contrastTarget = Enumerable.Repeat(DefaultContrast, Columns * Rows).ToArray();
    readonly bool[] _dark = new bool[Columns * Rows];
    (Rgb[] Ink, Rgb[] Contrast)? _arrived;
    readonly object _lock = new();
    volatile bool _busy;
    long _lastSample;
    TimeSpan? _lastFrame;

    /// <summary>Цвет чернил в клетке.</summary>
    internal Rgb Ink(int row, int column) => _ink[row * Columns + column];

    /// <summary>Цвет чернил в точке <paramref name="x"/> (0…1 по ширине островка).</summary>
    internal Rgb InkAt(int row, double x) => At(_ink, row, x);

    /// <summary>Цвет, контрастный чернилам (значки на кнопках).</summary>
    internal Rgb ContrastAt(int row, double x) => At(_contrast, row, x);

    static Rgb At(Rgb[] cells, int row, double x)
    {
        var p = Math.Clamp(x * Columns - 0.5, 0, Columns - 1);
        var i = (int)Math.Floor(p);
        var j = Math.Min(Columns - 1, i + 1);
        return Rgb.Lerp(cells[row * Columns + i], cells[row * Columns + j], p - i);
    }

    /// <summary>
    /// Раз в кадр: при необходимости запустить новый снимок и плавно сдвинуть цвета к цели.
    /// <paramref name="area"/> — область островка на экране в физических пикселях.
    /// Возвращает true, если цвета изменились и их нужно применить.
    /// </summary>
    internal bool Update(TimeSpan time, Func<Int32Rect?> area, bool enabled)
    {
        var dt = _lastFrame is { } last ? Math.Clamp((time - last).TotalSeconds, 0, 0.25) : 1.0 / 60;
        _lastFrame = time;

        if (!enabled)
        {
            Array.Fill(_inkTarget, DefaultInk);
            Array.Fill(_contrastTarget, DefaultContrast);
            lock (_lock) _arrived = null;
        }
        else
        {
            lock (_lock)
                if (_arrived is { } fresh) { (_inkTarget, _contrastTarget) = fresh; _arrived = null; }
            var now = Environment.TickCount64;
            if (!_busy && now - _lastSample >= SampleEveryMs && area() is { Width: > 2, Height: > 2 } rect)
            {
                _busy = true;
                _lastSample = now;
                Task.Run(() =>
                {
                    try
                    {
                        if (Capture(rect) is { } background)
                        {
                            var ink = new Rgb[background.Length];
                            var contrast = new Rgb[background.Length];
                            for (var i = 0; i < background.Length; i++) (ink[i], contrast[i]) = InkFor(background[i], ref _dark[i]);
                            lock (_lock) _arrived = (ink, contrast);
                        }
                    }
                    catch { }
                    finally { _busy = false; }
                });
            }
        }

        var k = 1 - Math.Exp(-dt / FlowSeconds);
        var changed = false;
        for (var i = 0; i < _ink.Length; i++)
        {
            changed |= Step(ref _ink[i], _inkTarget[i], k);
            changed |= Step(ref _contrast[i], _contrastTarget[i], k);
        }
        return changed;
    }

    static bool Step(ref Rgb current, Rgb target, double k)
    {
        var d = Math.Max(Math.Abs(target.R - current.R), Math.Max(Math.Abs(target.G - current.G), Math.Abs(target.B - current.B)));
        if (d < 0.0015) { if (d == 0) return false; current = target; return true; }
        current = Rgb.Lerp(current, target, k);
        return true;
    }

    /// <summary>
    /// Чернила под фон: на тёмном — почти белые с лёгким оттенком фона, на светлом — глубокий тон цвета фона
    /// (на белом — почти чёрный). Порог — по относительной яркости, где контраст белого и чёрного одинаков.
    /// </summary>
    static (Rgb Ink, Rgb Contrast) InkFor(Rgb bg, ref bool dark)
    {
        static double Linear(double c) => c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        var luminance = 0.2126 * Linear(bg.R) + 0.7152 * Linear(bg.G) + 0.0722 * Linear(bg.B);
        // Промежуточный серый сливался и с фоном, и со значком на кнопке.
        // Гистерезис предотвращает переключения у порога; сам переход сглаживает Step.
        dark = luminance > (dark ? 0.17 : 0.19);
        var (h, s, _) = ToHsl(bg);
        s = Math.Min(s, 0.7);
        return dark
            ? (FromHsl(h, s * 0.75, Math.Min(0.14, (luminance - 0.17) * 0.6)), FromHsl(h, s * 0.12, 0.98))
            : (FromHsl(h, s * 0.2, 0.99), FromHsl(h, s * 0.3, 0.065));
    }

    static (double H, double S, double L) ToHsl(Rgb c)
    {
        var max = Math.Max(c.R, Math.Max(c.G, c.B));
        var min = Math.Min(c.R, Math.Min(c.G, c.B));
        var l = (max + min) / 2;
        var d = max - min;
        if (d < 1e-6) return (0, 0, l);
        var s = d / (1 - Math.Abs(2 * l - 1));
        double h;
        if (max == c.R) h = (c.G - c.B) / d % 6;
        else if (max == c.G) h = (c.B - c.R) / d + 2;
        else h = (c.R - c.G) / d + 4;
        h *= 60;
        if (h < 0) h += 360;
        return (h, Math.Clamp(s, 0, 1), l);
    }

    static Rgb FromHsl(double h, double s, double l)
    {
        var c = (1 - Math.Abs(2 * l - 1)) * s;
        var x = c * (1 - Math.Abs(h / 60 % 2 - 1));
        var m = l - c / 2;
        var (r, g, b) = h switch
        {
            < 60 => (c, x, 0.0),
            < 120 => (x, c, 0.0),
            < 180 => (0.0, c, x),
            < 240 => (0.0, x, c),
            < 300 => (x, 0.0, c),
            _ => (c, 0.0, x),
        };
        return new Rgb(r + m, g + m, b + m);
    }

    // ---------------- Снимок экрана ----------------

    /// <summary>Медианные цвета области экрана в сетке Columns × Rows.</summary>
    static Rgb[]? Capture(Int32Rect area)
    {
        var screen = GetDC(IntPtr.Zero);
        if (screen == IntPtr.Zero) return null;
        var memory = CreateCompatibleDC(screen);
        var info = new BitmapInfoHeader
        {
            Size = Marshal.SizeOf<BitmapInfoHeader>(), Width = SampleWidth, Height = -SampleHeight, Planes = 1, BitCount = 32,
        };
        var dib = CreateDIBSection(screen, ref info, 0, out var bits, IntPtr.Zero, 0);
        var old = dib != IntPtr.Zero ? SelectObject(memory, dib) : IntPtr.Zero;
        try
        {
            if (dib == IntPtr.Zero || memory == IntPtr.Zero) return null;
            // Точечные пробы без смешивания фона с буквами и дорожкой.
            SetStretchBltMode(memory, 3); // COLORONCOLOR
            if (!StretchBlt(memory, 0, 0, SampleWidth, SampleHeight, screen, area.X, area.Y, area.Width, area.Height, 0x00CC0020)) return null;
            GdiFlush();
            var pixels = new byte[SampleWidth * SampleHeight * 4];
            Marshal.Copy(bits, pixels, 0, pixels.Length);
            var cells = new Rgb[Columns * Rows];
            Span<byte> red = stackalloc byte[Side * Side];
            Span<byte> green = stackalloc byte[Side * Side];
            Span<byte> blue = stackalloc byte[Side * Side];
            for (var row = 0; row < Rows; row++)
                for (var column = 0; column < Columns; column++)
                {
                    int n = 0;
                    for (var y = row * Side; y < (row + 1) * Side; y++)
                        for (var x = column * Side; x < (column + 1) * Side; x++)
                        {
                            var i = (y * SampleWidth + x) * 4;
                            blue[n] = pixels[i];
                            green[n] = pixels[i + 1];
                            red[n++] = pixels[i + 2];
                        }
                    cells[row * Columns + column] = new Rgb(Median(red), Median(green), Median(blue));
                }
            static double Median(Span<byte> values)
            {
                values.Sort();
                return values[values.Length / 2] / 255.0;
            }
            return cells;
        }
        finally
        {
            if (old != IntPtr.Zero) SelectObject(memory, old);
            if (dib != IntPtr.Zero) DeleteObject(dib);
            if (memory != IntPtr.Zero) DeleteDC(memory);
            ReleaseDC(IntPtr.Zero, screen);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct BitmapInfoHeader
    {
        public int Size, Width, Height;
        public short Planes, BitCount;
        public int Compression, SizeImage, XPelsPerMeter, YPelsPerMeter, ClrUsed, ClrImportant;
    }

    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc, ref BitmapInfoHeader info, uint usage, out IntPtr bits, IntPtr section, uint offset);
    [DllImport("gdi32.dll")] static extern int SetStretchBltMode(IntPtr dc, int mode);
    [DllImport("gdi32.dll")] static extern bool StretchBlt(IntPtr dst, int x, int y, int w, int h, IntPtr src, int sx, int sy, int sw, int sh, uint rop);
    [DllImport("gdi32.dll")] static extern bool GdiFlush();
}
