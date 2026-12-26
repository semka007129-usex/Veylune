using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace Veylune.Audio;

/// <summary>
/// Биквадратный фильтр двойной точности (формулы RBJ Audio EQ Cookbook).
/// Фильтры NAudio считают во float — на низких частотах (32–125 Гц) это даёт шум и «хрип» при усилении баса.
/// </summary>
public sealed class Biquad
{
    double _b0 = 1, _b1, _b2, _a1, _a2;
    double _x1, _x2, _y1, _y2;

    void Set(double b0, double b1, double b2, double a0, double a1, double a2)
    {
        _b0 = b0 / a0; _b1 = b1 / a0; _b2 = b2 / a0; _a1 = a1 / a0; _a2 = a2 / a0;
    }

    public void SetPeaking(double fs, double f, double q, double db)
    {
        var a = Math.Pow(10, db / 40);
        var w = 2 * Math.PI * f / fs;
        var cos = Math.Cos(w);
        var alpha = Math.Sin(w) / (2 * q);
        Set(1 + alpha * a, -2 * cos, 1 - alpha * a, 1 + alpha / a, -2 * cos, 1 - alpha / a);
    }

    public void SetLowShelf(double fs, double f, double db)
    {
        var a = Math.Pow(10, db / 40);
        var w = 2 * Math.PI * f / fs;
        var cos = Math.Cos(w);
        var alpha = Math.Sin(w) / 2 * Math.Sqrt(2); // наклон S = 1
        var sa = 2 * Math.Sqrt(a) * alpha;
        Set(a * ((a + 1) - (a - 1) * cos + sa), 2 * a * ((a - 1) - (a + 1) * cos), a * ((a + 1) - (a - 1) * cos - sa),
            (a + 1) + (a - 1) * cos + sa, -2 * ((a - 1) + (a + 1) * cos), (a + 1) + (a - 1) * cos - sa);
    }

    public void SetHighShelf(double fs, double f, double db)
    {
        var a = Math.Pow(10, db / 40);
        var w = 2 * Math.PI * f / fs;
        var cos = Math.Cos(w);
        var alpha = Math.Sin(w) / 2 * Math.Sqrt(2);
        var sa = 2 * Math.Sqrt(a) * alpha;
        Set(a * ((a + 1) + (a - 1) * cos + sa), -2 * a * ((a - 1) + (a + 1) * cos), a * ((a + 1) + (a - 1) * cos - sa),
            (a + 1) - (a - 1) * cos + sa, 2 * ((a - 1) - (a + 1) * cos), (a + 1) - (a - 1) * cos - sa);
    }

    public double Process(double x)
    {
        var y = _b0 * x + _b1 * _x1 + _b2 * _x2 - _a1 * _y1 - _a2 * _y2;
        if (y is > -1e-25 and < 1e-25) y = 0; // без денормализованных чисел (они сильно тормозят процессор)
        _x2 = _x1; _x1 = x; _y2 = _y1; _y1 = y;
        return y;
    }

    /// <summary>Усиление фильтра (дБ) на частоте f — по его настоящей АЧХ.</summary>
    public double GainDb(double fs, double f)
    {
        var w = 2 * Math.PI * f / fs;
        double c1 = Math.Cos(w), s1 = Math.Sin(w), c2 = Math.Cos(2 * w), s2 = Math.Sin(2 * w);
        double nr = _b0 + _b1 * c1 + _b2 * c2, ni = -(_b1 * s1 + _b2 * s2);
        double dr = 1 + _a1 * c1 + _a2 * c2, di = -(_a1 * s1 + _a2 * s2);
        return 10 * Math.Log10(Math.Max(1e-12, (nr * nr + ni * ni) / Math.Max(1e-12, dr * dr + di * di)));
    }
}

/// <summary>
/// Эквалайзер: 10 полос + предусиление, бас/верха (полки), баланс, ширина стерео.
/// Чтобы усиление не перегружало звук («хрип»), громкость заранее снижается на величину подъёма кривой,
/// а редкие пики мягко прижимает ограничитель (без резкого среза волны).
/// </summary>
public sealed class EqualizerProvider : ISampleProvider
{
    public static readonly float[] Freqs = [32, 64, 125, 250, 500, 1000, 2000, 4000, 8000, 16000];
    const double Q = 1.1;
    /// <summary>Порог ограничителя (≈ −0,3 дБ).</summary>
    const double Thr = 0.966;

    readonly ISampleProvider _src;
    readonly int _ch;
    readonly double _fs;
    readonly Biquad[,] _bands;
    readonly Biquad[] _bass, _treble;
    readonly bool[] _bandOn = new bool[Freqs.Length];
    EqSettings _pending = new();
    volatile bool _dirty = true;
    double _pre = 1, _balL = 1, _balR = 1, _width = 1;
    bool _active, _useBass, _useTreble, _useWidth;
    double _env;
    readonly double _release;

    public WaveFormat WaveFormat => _src.WaveFormat;

    public EqualizerProvider(ISampleProvider src)
    {
        _src = src;
        _ch = src.WaveFormat.Channels;
        _fs = src.WaveFormat.SampleRate;
        _bands = new Biquad[_ch, Freqs.Length];
        for (var c = 0; c < _ch; c++)
            for (var b = 0; b < Freqs.Length; b++) _bands[c, b] = new Biquad();
        _bass = Enumerable.Range(0, _ch).Select(_ => new Biquad()).ToArray();
        _treble = Enumerable.Range(0, _ch).Select(_ => new Biquad()).ToArray();
        _release = Math.Exp(-1.0 / (0.12 * _fs));
    }

    public void Update(EqSettings s)
    {
        _pending = s.Clone();
        _dirty = true;
    }

    /// <summary>Пересчёт коэффициентов (в звуковом потоке, между блоками — без «рваных» значений).</summary>
    void Rebuild()
    {
        _dirty = false;
        var s = _pending;
        var on = s.Enabled;
        var top = _fs * 0.45;
        for (var b = 0; b < Freqs.Length; b++)
        {
            var g = on ? s.Gains[b] : 0;
            _bandOn[b] = Math.Abs(g) > 0.01;
            for (var c = 0; c < _ch; c++) _bands[c, b].SetPeaking(_fs, Math.Min(Freqs[b], top), Q, g);
        }
        _useBass = on && Math.Abs(s.Bass) > 0.01;
        _useTreble = on && Math.Abs(s.Treble) > 0.01;
        for (var c = 0; c < _ch; c++)
        {
            _bass[c].SetLowShelf(_fs, 110, _useBass ? s.Bass : 0);
            _treble[c].SetHighShelf(_fs, Math.Min(7000, top), _useTreble ? s.Treble : 0);
        }

        // Запас громкости: насколько кривая поднимает сигнал (по настоящей АЧХ фильтров)
        double peak = 0;
        if (on)
            for (var i = 0; i <= 120; i++)
            {
                var f = 20 * Math.Pow(1000, i / 120.0);
                if (f >= _fs / 2) break;
                double db = 0;
                for (var b = 0; b < Freqs.Length; b++) if (_bandOn[b]) db += _bands[0, b].GainDb(_fs, f);
                if (_useBass) db += _bass[0].GainDb(_fs, f);
                if (_useTreble) db += _treble[0].GainDb(_fs, f);
                peak = Math.Max(peak, db);
            }
        var headroom = Math.Max(0, peak - 1.0);
        _pre = on ? Math.Pow(10, (s.Preamp - headroom) / 20) : 1;
        _balL = on && s.Balance > 0 ? 1 - s.Balance : 1;
        _balR = on && s.Balance < 0 ? 1 + s.Balance : 1;
        _width = on ? s.Width : 1;
        _useWidth = Math.Abs(_width - 1) > 0.01;
        _active = on && !s.IsNeutral;
    }

    public int Read(float[] buffer, int offset, int count)
    {
        var n = _src.Read(buffer, offset, count);
        if (_dirty) Rebuild();
        if (!_active || n == 0) { _env = 0; return n; }
        if (_ch != 2)
        {
            for (var i = 0; i < n; i++)
            {
                var c = i % _ch;
                double x = buffer[offset + i] * _pre;
                for (var b = 0; b < Freqs.Length; b++) if (_bandOn[b]) x = _bands[c, b].Process(x);
                if (_useBass) x = _bass[c].Process(x);
                if (_useTreble) x = _treble[c].Process(x);
                buffer[offset + i] = (float)Math.Clamp(x, -1, 1);
            }
            return n;
        }
        for (var i = offset; i + 1 < offset + n; i += 2)
        {
            double l = buffer[i] * _pre, r = buffer[i + 1] * _pre;
            for (var b = 0; b < Freqs.Length; b++)
            {
                if (!_bandOn[b]) continue;
                l = _bands[0, b].Process(l);
                r = _bands[1, b].Process(r);
            }
            if (_useBass) { l = _bass[0].Process(l); r = _bass[1].Process(r); }
            if (_useTreble) { l = _treble[0].Process(l); r = _treble[1].Process(r); }
            if (_useWidth)
            {
                double m = (l + r) * 0.5, sd = (l - r) * 0.5 * _width;
                l = m + sd; r = m - sd;
            }
            l *= _balL; r *= _balR;
            // Ограничитель пиков: мгновенная атака, плавное восстановление — волна не срезается
            var pk = Math.Max(Math.Abs(l), Math.Abs(r));
            _env = pk > _env ? pk : pk + (_env - pk) * _release;
            if (_env > Thr) { var g = Thr / _env; l *= g; r *= g; }
            buffer[i] = (float)l;
            buffer[i + 1] = (float)r;
        }
        return n;
    }
}

/// <summary>Измеритель уровня: общий уровень и энергия басов (для подсветки виджета в такт музыке).</summary>
public sealed class MeterProvider : ISampleProvider
{
    readonly ISampleProvider _src;
    float _lp, _lp2;
    readonly float _a;
    public WaveFormat WaveFormat => _src.WaveFormat;

    public volatile float Level;
    public volatile float Bass;

    public MeterProvider(ISampleProvider src)
    {
        _src = src;
        _a = (float)(1 - Math.Exp(-2 * Math.PI * 140 / src.WaveFormat.SampleRate));
    }

    public int Read(float[] buffer, int offset, int count)
    {
        var n = _src.Read(buffer, offset, count);
        var ch = WaveFormat.Channels;
        double sum = 0, bsum = 0;
        var frames = 0;
        for (var i = 0; i + ch - 1 < n; i += ch)
        {
            float m = 0;
            for (var c = 0; c < ch; c++) m += buffer[offset + i + c];
            m /= ch;
            _lp += _a * (m - _lp);
            _lp2 += _a * (_lp - _lp2);
            sum += m * m;
            bsum += _lp2 * _lp2;
            frames++;
        }
        if (frames > 0)
        {
            Level = (float)Math.Sqrt(sum / frames);
            Bass = (float)Math.Sqrt(bsum / frames);
        }
        return n;
    }
}

/// <summary>
/// Источник звука, в который «вставляется» текущая песня. Устройство вывода остаётся открытым между песнями —
/// новая песня начинает звучать сразу (раньше устройство закрывалось и открывалось заново, и Bluetooth/USB-наушники
/// «просыпались» по 1–2 секунды).
/// <para>
/// Песня декодируется заранее отдельным потоком в кольцевой буфер (запас ~2 с). Звуковой поток только копирует
/// готовые отсчёты — чтение файла с диска, декодер и перемотка больше не могут задержать его. Раньше всё это
/// выполнялось прямо в звуковом потоке при запасе вывода 120 мс, и любая заминка (диск, нагрузка, энергосбережение
/// Windows) давала короткий провал звука — «заикание».
/// </para>
/// </summary>
sealed class TrackSource : ISampleProvider, IDisposable
{
    /// <summary>Чтение файла и перемотка (поток декодирования; подмена песни ждёт, пока он закончит текущий кусок).</summary>
    readonly object _decodeLock = new();
    /// <summary>Кольцевой буфер и счётчики (короткие операции; берётся и звуковым потоком).</summary>
    readonly object _ringLock = new();
    readonly float[] _ring;
    readonly float[] _chunk;
    readonly int _prefill;
    int _head, _count;
    WaveStream? _reader;
    ISampleProvider? _src;
    long _seek = -1;
    bool _srcEnded = true, _ended = true;
    Exception? _error;
    int _gen;
    long _baseTicks, _consumed;
    readonly AutoResetEvent _wake = new(false);
    readonly Thread _pump;
    volatile bool _disposed;
    [ThreadStatic] static bool _boosted;

    public WaveFormat WaveFormat { get; }
    /// <summary>Песня закончилась (номер песни). Вызывается в звуковом потоке.</summary>
    public Action<int>? Ended;
    public Action<int, Exception>? Failed;

    public TrackSource(WaveFormat format)
    {
        WaveFormat = format;
        var perSecond = format.SampleRate * format.Channels;
        _ring = new float[perSecond * 2];                                   // запас 2 секунды
        _chunk = new float[Math.Max(2048, perSecond / 50 / format.Channels * format.Channels)]; // ~20 мс за раз
        _prefill = perSecond / 4;                                            // сразу при подстановке песни — 250 мс
        _pump = new Thread(Pump) { IsBackground = true, Priority = ThreadPriority.AboveNormal, Name = "Veylune decoder" };
        _pump.SetApartmentState(ApartmentState.MTA);
        _pump.Start();
    }

    /// <summary>Подставить новую песню; возвращает прежний файл (его нужно закрыть).</summary>
    public WaveStream? Set(WaveStream? reader, ISampleProvider? src, int gen)
    {
        WaveStream? old;
        lock (_decodeLock)
        {
            lock (_ringLock)
            {
                old = _reader;
                _reader = reader; _src = src; _gen = gen;
                SetAt = System.Diagnostics.Stopwatch.GetTimestamp(); FirstSoundAt = 0;
                _seek = -1;
                _head = 0; _count = 0; _baseTicks = 0; _consumed = 0;
                _srcEnded = _ended = reader is null;
                _error = null;
            }
        }
        _wake.Set();
        // Ждём, пока поток декодирования подготовит начало песни, — первый звук без задержки.
        // Сам файл здесь не читается: декодер Windows (Media Foundation) работает только в потоке,
        // где он начал читать, поэтому всё чтение — в потоке декодирования.
        if (src is not null)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < 150)
            {
                lock (_ringLock) if (_count >= _prefill || _srcEnded || !ReferenceEquals(src, _src)) break;
                Thread.Sleep(1);
            }
        }
        return old;
    }

    public void Seek(TimeSpan t)
    {
        lock (_ringLock)
        {
            if (_reader is null) return;
            _seek = Math.Max(0, t.Ticks);
            // Старый звук больше не нужен; позиция сразу показывает новое место
            _head = 0; _count = 0; _baseTicks = _seek; _consumed = 0;
            _srcEnded = false; _ended = false;
        }
        _wake.Set();
    }

    /// <summary>Позиция того, что уже отдано на вывод (с учётом ещё не выполненной перемотки).</summary>
    public TimeSpan Position
    {
        get
        {
            lock (_ringLock)
            {
                if (_reader is null) return TimeSpan.Zero;
                if (_seek >= 0) return TimeSpan.FromTicks(_seek);
                return TimeSpan.FromTicks(_baseTicks) + TimeSpan.FromSeconds((double)_consumed / (WaveFormat.SampleRate * WaveFormat.Channels));
            }
        }
    }

    /// <summary>Для проверки задержки старта: когда песня подставлена и когда звук впервые пошёл.</summary>
    public long SetAt, FirstSoundAt;
    /// <summary>Для проверки: сколько раз звуковому потоку не хватило готового звука.</summary>
    public int Underruns;

    /// <summary>Поток декодирования: держит буфер полным.</summary>
    void Pump()
    {
        while (!_disposed)
        {
            bool more;
            lock (_decodeLock) more = !_disposed && FillOnce();
            if (!more) _wake.WaitOne(25);
        }
    }

    /// <summary>
    /// Один шаг декодирования (под <see cref="_decodeLock"/>): выполнить перемотку или дописать кусок в буфер.
    /// false — делать нечего (буфер полон, песня кончилась или её нет).
    /// </summary>
    bool FillOnce()
    {
        var reader = _reader; var src = _src;
        if (reader is null || src is null) return false;
        long seek;
        lock (_ringLock)
        {
            seek = _seek;
            if (seek < 0 && (_srcEnded || _ring.Length - _count < _chunk.Length)) return false;
        }
        if (seek >= 0)
        {
            try
            {
                var t = TimeSpan.FromTicks(seek);
                var total = reader.TotalTime;
                if (t > total) t = total;
                reader.CurrentTime = t;
            }
            catch { }
            lock (_ringLock)
            {
                // Пока перематывали, могли попросить другое место — тогда перемотаем ещё раз
                if (_seek == seek) { _seek = -1; _head = 0; _count = 0; _baseTicks = seek; _consumed = 0; }
            }
            return true;
        }
        int n;
        Exception? err = null;
        try { n = src.Read(_chunk, 0, _chunk.Length); }
        catch (Exception ex) { n = 0; err = ex; }
        lock (_ringLock)
        {
            if (_seek >= 0 || !ReferenceEquals(src, _src)) return true; // кусок устарел (перемотка или другая песня)
            if (n <= 0) { _srcEnded = true; _error = err; return false; }
            var tail = (_head + _count) % _ring.Length;
            var first = Math.Min(n, _ring.Length - tail);
            Array.Copy(_chunk, 0, _ring, tail, first);
            if (n > first) Array.Copy(_chunk, first, _ring, 0, n - first);
            _count += n;
        }
        return true;
    }

    public int Read(float[] buffer, int offset, int count)
    {
        if (!_boosted)
        {
            // Звуковой поток — самый важный: высокий приоритет и служба мультимедиа Windows (MMCSS)
            _boosted = true;
            try { Thread.CurrentThread.Priority = ThreadPriority.Highest; } catch { }
            try { uint task = 0; AvSetMmThreadCharacteristics("Pro Audio", ref task); } catch { }
        }
        var n = 0;
        int endedGen = -1;
        Exception? error = null;
        lock (_ringLock)
        {
            if (!_ended && _seek < 0)
            {
                n = Math.Min(count, _count);
                // Поэлементно: NAudio передаёт сюда байтовый буфер под видом float[] (WaveBuffer),
                // Array.Copy/Array.Clear с таким «массивом» падают или считают длину в байтах
                var h = _head;
                for (var i = 0; i < n; i++)
                {
                    buffer[offset + i] = _ring[h];
                    if (++h == _ring.Length) h = 0;
                }
                _head = h;
                _count -= n;
                _consumed += n;
                if (n < count && _srcEnded) { _ended = true; endedGen = _gen; error = _error; }
                else if (n < count && FirstSoundAt != 0) Underruns++; // буфер опустел посреди песни — был бы провал звука
                if (n > 0 && FirstSoundAt == 0) FirstSoundAt = System.Diagnostics.Stopwatch.GetTimestamp();
            }
        }
        for (var i = n; i < count; i++) buffer[offset + i] = 0;
        _wake.Set();
        if (error is not null) Failed?.Invoke(endedGen, error);
        else if (endedGen >= 0) Ended?.Invoke(endedGen);
        return count;
    }

    /// <summary>Остановить поток декодирования. Файл после этого не читается (его закрывает движок).</summary>
    public void Dispose()
    {
        lock (_decodeLock)
        {
            _disposed = true;
            lock (_ringLock) { _reader = null; _src = null; _count = 0; _ended = true; }
        }
        _wake.Set();
    }

    [System.Runtime.InteropServices.DllImport("avrt.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    static extern IntPtr AvSetMmThreadCharacteristics(string taskName, ref uint taskIndex);
}

/// <summary>Звуковой движок на NAudio: песня → эквалайзер → измеритель → громкость → затухание → вывод.</summary>
public sealed class AudioEngine : IDisposable
{
    WaveOutEvent? _out;
    TrackSource? _source;
    EqualizerProvider? _eq;
    MeterProvider? _meter;
    VolumeSampleProvider? _vol;
    FadeInOutSampleProvider? _fade;
    WaveStream? _reader;
    int _outRate, _outDevice = int.MinValue, _gen;
    float _volume = 0.8f;
    EqSettings _eqSettings = new();

    /// <summary>Песня доиграла до конца (в UI-потоке).</summary>
    public event Action? Ended;
    public event Action<Exception>? Failed;

    public bool IsOpen => _reader is not null;
    /// <summary>Играет (во время плавной паузы — уже нет, чтобы кнопка сразу показывала «Играть»).</summary>
    public bool IsPlaying => _out?.PlaybackState == PlaybackState.Playing && _reader is not null && !_pausing;
    public float Level => _meter?.Level ?? 0;
    /// <summary>Сколько миллисекунд прошло от включения песни до первого звука (для проверки; -1 — ещё нет).</summary>
    public double StartLatencyMs => _source is { FirstSoundAt: > 0 } s ? (s.FirstSoundAt - s.SetAt) * 1000.0 / System.Diagnostics.Stopwatch.Frequency : -1;
    public float BassLevel => _meter?.Bass ?? 0;
    /// <summary>Для проверки: сколько раз звуку не хватило готовых данных (провалы).</summary>
    public int Underruns => _source?.Underruns ?? 0;

    public TimeSpan Position
    {
        get => _source?.Position ?? TimeSpan.Zero;
        set
        {
            if (_reader is null || _source is null) return;
            var v = value < TimeSpan.Zero ? TimeSpan.Zero : value;
            var d = Duration;
            if (d > TimeSpan.Zero && v > d) v = d - TimeSpan.FromMilliseconds(200);
            _source.Seek(v);
            if (IsPlaying) _fade?.BeginFadeIn(6);
        }
    }

    /// <summary>Длительность (запоминается при открытии: файл в это время читает поток декодирования).</summary>
    public TimeSpan Duration => _reader is null ? TimeSpan.Zero : _duration;
    TimeSpan _duration;

    public float Volume
    {
        get => _volume;
        set { _volume = Math.Clamp(value, 0, 1); if (_vol is not null) _vol.Volume = Curve(_volume); }
    }

    static float Curve(float v) => v * v;

    public void SetEq(EqSettings s)
    {
        _eqSettings = s.Clone();
        _eq?.Update(_eqSettings);
    }

    /// <summary>Открыть файл подходящим декодером (Vorbis, Opus, WAV/AIFF, остальное — Media Foundation Windows).</summary>
    public static WaveStream CreateReader(string path)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        if (ext is ".opus")
        {
            try { return new OpusReader(path); } catch { }
        }
        if (ext is ".ogg" or ".oga")
        {
            try { return new NAudio.Vorbis.VorbisWaveReader(path); } catch { }
            try { return new OpusReader(path); } catch { }
        }
        if (ext is ".wav" or ".aiff" or ".aif")
        {
            try { return new AudioFileReader(path); } catch { }
        }
        return new MediaFoundationReader(path);
    }

    static ISampleProvider ToStereo(WaveStream reader)
    {
        ISampleProvider sp = reader.ToSampleProvider();
        if (sp.WaveFormat.Channels == 1) sp = new MonoToStereoSampleProvider(sp);
        else if (sp.WaveFormat.Channels > 2)
        {
            var mux = new MultiplexingSampleProvider([sp], 2);
            mux.ConnectInputToOutput(0, 0);
            mux.ConnectInputToOutput(1, 1);
            sp = mux;
        }
        return sp;
    }

    /// <summary>
    /// Открыть песню. Если устройство уже открыто с той же частотой — песня просто подставляется (мгновенно),
    /// иначе устройство открывается заново.
    /// </summary>
    public void Open(string path, int device, bool play)
    {
        var reader = CreateReader(path);
        ISampleProvider sp;
        try { sp = ToStereo(reader); }
        catch { reader.Dispose(); throw; }
        var rate = sp.WaveFormat.SampleRate;
        TimeSpan duration;
        try { duration = reader.TotalTime; } catch { duration = TimeSpan.Zero; }
        if (_out is null || _source is null || rate != _outRate || device != _outDevice)
        {
            // Прежняя песня принадлежала старому устройству — закрываем её файл (раньше он оставался открытым)
            var prev = _reader;
            _reader = null;
            try { CreateOutput(rate, device); }
            catch
            {
                CloseOutput();
                reader.Dispose();
                throw;
            }
            finally { try { prev?.Dispose(); } catch { } }
        }
        else if (!play && _out.PlaybackState == PlaybackState.Playing)
        {
            _out.Pause();
            _pauseGen++; _pausing = false;
        }
        var old = _source!.Set(reader, sp, ++_gen);
        _reader = reader;
        _duration = duration;
        try { old?.Dispose(); } catch { }
        if (play) Play(false);
    }

    /// <summary>Убрать песню, не закрывая устройство.</summary>
    public void Eject()
    {
        try { _out?.Pause(); } catch { }
        _pauseGen++; _pausing = false;
        var old = _source?.Set(null, null, ++_gen);
        _reader = null;
        try { old?.Dispose(); } catch { }
    }

    void CreateOutput(int rate, int device)
    {
        CloseOutput();
        var fmt = WaveFormat.CreateIeeeFloatWaveFormat(rate, 2);
        var src = new TrackSource(fmt);
        src.Ended = g => Application.Current?.Dispatcher.BeginInvoke(() => { if (g == _gen && ReferenceEquals(src, _source)) Ended?.Invoke(); });
        src.Failed = (g, ex) => Application.Current?.Dispatcher.BeginInvoke(() => { if (g == _gen && ReferenceEquals(src, _source)) Failed?.Invoke(ex); });
        _source = src;
        _eq = new EqualizerProvider(src);
        _eq.Update(_eqSettings);
        _meter = new MeterProvider(_eq);
        // Копия звука (с эквалайзером, до громкости плеера) — для «Музыки в микрофон»
        MicRouter.AttachMusic(_meter.WaveFormat);
        var tee = new TeeSampleProvider(_meter);
        _vol = new VolumeSampleProvider(tee) { Volume = Curve(_volume) };
        _fade = new FadeInOutSampleProvider(_vol);
        // Запас вывода 200 мс (4 буфера по 50 мс). Было 120 мс (3 × 40): звуковому потоку хватало заминки в 80 мс,
        // чтобы звук на мгновение пропал. Песня теперь декодируется заранее, поэтому старт и перемотка не замедлились.
        _out = new WaveOutEvent { DesiredLatency = OutputLatencyMs, NumberOfBuffers = 4 };
        if (device >= 0 && device < WaveOut.DeviceCount) _out.DeviceNumber = device;
        _out.PlaybackStopped += OnStopped;
        _out.Init(_fade);
        _outRate = rate;
        _outDevice = device;
    }

    void OnStopped(object? sender, StoppedEventArgs e)
    {
        if (sender != _out) return;
        if (e.Exception is null) return;
        // Устройство пропало (например, отключили наушники) — при следующей песне откроем заново
        var ex = e.Exception;
        CloseOutput();
        _reader?.Dispose();
        _reader = null;
        Failed?.Invoke(ex);
    }

    const int OutputLatencyMs = 200;
    int _pauseGen;
    bool _pausing;

    public void Play(bool fade)
    {
        if (_out is null || _reader is null) return;
        _pauseGen++; // отменяет ещё не закончившуюся плавную паузу
        _pausing = false;
        _fade?.BeginFadeIn(fade ? 180 : 6);
        _out.Play();
    }

    /// <summary>
    /// Пауза с коротким затуханием (без щелчка). Устройство останавливается, когда затухание действительно
    /// прозвучало (с учётом запаса вывода). Если за это время нажали «Играть» — пауза отменяется.
    /// </summary>
    public async Task PauseAsync(bool fade)
    {
        if (_out is null || _out.PlaybackState != PlaybackState.Playing || _pausing) return;
        var gen = ++_pauseGen;
        if (fade && _fade is not null)
        {
            var o = _out;
            _pausing = true;
            _fade.BeginFadeOut(140);
            await Task.Delay(140 + OutputLatencyMs + 20);
            if (o != _out || gen != _pauseGen) return;
            _pausing = false;
        }
        _out?.Pause();
    }

    void CloseOutput()
    {
        if (_out is not null)
        {
            _out.PlaybackStopped -= OnStopped;
            try { _out.Stop(); } catch { }
            try { _out.Dispose(); } catch { }
            _out = null;
        }
        _source?.Dispose();
        _source = null;
        _pausing = false;
        _eq = null; _meter = null; _vol = null; _fade = null;
        _outRate = 0;
        _outDevice = int.MinValue;
    }

    /// <summary>Полностью закрыть: устройство и файл.</summary>
    public void Close()
    {
        CloseOutput();
        try { _reader?.Dispose(); } catch { }
        _reader = null;
    }

    public static IEnumerable<(int Id, string Name)> Devices()
    {
        yield return (-1, L.T("Устройство Windows по умолчанию"));
        for (var i = 0; i < WaveOut.DeviceCount; i++)
        {
            string name;
            try { name = WaveOut.GetCapabilities(i).ProductName; } catch { name = $"#{i}"; }
            yield return (i, name);
        }
    }

    public void Dispose() => Close();
}
