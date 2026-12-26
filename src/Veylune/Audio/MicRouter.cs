using NAudio.CoreAudioApi;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace Veylune.Audio;

/// <summary>
/// «Музыка в микрофон»: играющая песня и ваш настоящий микрофон смешиваются и выводятся
/// в виртуальный аудиокабель (VB-CABLE: «CABLE Input»). В игре или Discord микрофоном выбирается «CABLE Output» —
/// и собеседники слышат и вас, и музыку. Сам пользователь слышит музыку как обычно, через свои колонки/наушники.
/// </summary>
public static class MicRouter
{
    const int Rate = 48000;
    static readonly WaveFormat MixFormat = WaveFormat.CreateIeeeFloatWaveFormat(Rate, 2);
    static readonly object Gate = new();

    static volatile WaveOutEvent? _out;
    static MixingSampleProvider? _mix;
    static WaveInEvent? _in;
    static BufferedWaveProvider? _voiceBuf;
    static VolumeSampleProvider? _voiceVol;
    static volatile BufferedWaveProvider? _musicBuf;
    static VolumeSampleProvider? _musicVol;
    static WaveFormat? _musicFormat;
    [ThreadStatic] static byte[]? _bytes;

    public static bool Running => _out is not null;
    /// <summary>Музыка идёт, но ваш микрофон открыть не удалось (голос не передаётся).</summary>
    public static bool VoiceFailed { get; private set; }
    public static event Action? Changed;

    // ---------------- Устройства ----------------

    public static List<(int Id, string Name)> Outputs()
    {
        var list = new List<(int, string)>();
        for (var i = 0; i < WaveOut.DeviceCount; i++)
            try { list.Add((i, WaveOut.GetCapabilities(i).ProductName)); } catch { }
        return list;
    }

    public static List<(int Id, string Name)> Inputs()
    {
        var list = new List<(int, string)> { (-1, L.T("Микрофон Windows по умолчанию")) };
        for (var i = 0; i < WaveIn.DeviceCount; i++)
            try
            {
                var n = WaveIn.GetCapabilities(i).ProductName;
                if (!IsCableName(n)) list.Add((i, n)); // сам кабель как микрофон не берём — будет эхо
            }
            catch { }
        return list;
    }

    /// <summary>Читаемое имя устройства (старый звуковой API Windows обрезает имена до 31 символа).</summary>
    public static string Pretty(string n)
    {
        if (n.StartsWith("CABLE Input", StringComparison.OrdinalIgnoreCase)) return "CABLE Input (VB-Audio Virtual Cable)";
        if (n.StartsWith("CABLE Output", StringComparison.OrdinalIgnoreCase)) return "CABLE Output (VB-Audio Virtual Cable)";
        if (n.StartsWith("CABLE In 16ch", StringComparison.OrdinalIgnoreCase)) return "CABLE In 16ch (VB-Audio Virtual Cable)";
        return n.Length >= 31 && !n.EndsWith(')') ? n + "…" : n;
    }

    /// <summary>Похоже ли устройство на виртуальный кабель (VB-CABLE, VoiceMeeter).</summary>
    public static bool IsCable(string? n) => !string.IsNullOrEmpty(n) && IsCableName(n);

    static bool IsCableName(string n) =>
        n.Contains("CABLE", StringComparison.OrdinalIgnoreCase) || n.Contains("VB-Audio", StringComparison.OrdinalIgnoreCase) ||
        n.Contains("Voicemeeter", StringComparison.OrdinalIgnoreCase);

    /// <summary>Найденный виртуальный кабель (устройство вывода) или null.</summary>
    public static (int Id, string Name)? FindCable()
    {
        var outs = Outputs();
        foreach (var o in outs) if (o.Name.Contains("CABLE Input", StringComparison.OrdinalIgnoreCase)) return o;
        foreach (var o in outs) if (IsCableName(o.Name)) return o;
        return null;
    }

    static (int Id, string Name)? ResolveOutput()
    {
        var want = Settings.Current.MicDevice;
        if (string.IsNullOrEmpty(want)) return FindCable();
        foreach (var o in Outputs()) if (o.Name == want) return o;
        return null; // Не подменяем отключённое устройство другим кабелем.
    }

    static int? ResolveInput()
    {
        var want = Settings.Current.MicInput;
        if (!string.IsNullOrEmpty(want))
        {
            foreach (var i in Inputs()) if (i.Id >= 0 && i.Name == want) return i.Id;
            return null;
        }
        // WAVE_MAPPER (-1) может вернуть сам CABLE Output и создать петлю обратной связи.
        try
        {
            using var devices = new MMDeviceEnumerator();
            using var mic = devices.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Multimedia);
            var name = mic.FriendlyName;
            if (IsCableName(name)) return null;
            foreach (var i in Inputs())
                if (i.Id >= 0 && name.StartsWith(i.Name, StringComparison.OrdinalIgnoreCase)) return i.Id;
        }
        catch (Exception ex) { Paths.Log(ex, "default microphone"); }
        return null;
    }

    static string WrongDevice(string name) =>
        L.F("Выбрано устройство «{0}» — это не виртуальный кабель, звук уходит в него, а не в микрофон. Выберите «CABLE Input» в строке «Виртуальный кабель».", Pretty(name));

    // ---------------- Включение ----------------

    /// <summary>Запустить или остановить по настройкам. Возвращает текст ошибки или null.</summary>
    public static string? Apply()
    {
        Stop();
        var s = Settings.Current;
        if (!s.MicMusic) { Changed?.Invoke(); return null; }
        var output = ResolveOutput();
        if (output is null || !IsCable(output.Value.Name))
        {
            s.MicMusic = false;
            Settings.Save();
            Changed?.Invoke();
            return output.HasValue ? WrongDevice(output.Value.Name) : L.T("Не найден виртуальный кабель. Установите VB-CABLE и перезапустите Veylune.");
        }
        VoiceFailed = false;
        try
        {
            lock (Gate)
            {
                _mix = new MixingSampleProvider(MixFormat) { ReadFully = true };
                if (_musicFormat is { } f) AttachMusicLocked(f);
                // Запас 150 мс — меньше обрывов звука в кабеле при нагрузке на компьютер
                _out = new WaveOutEvent { DeviceNumber = output.Value.Id, DesiredLatency = 150, NumberOfBuffers = 3 };
                _out.PlaybackStopped += (sender, e) => Application.Current?.Dispatcher.BeginInvoke(() =>
                {
                    if (!ReferenceEquals(_out, sender)) return;
                    if (e.Exception is not null) Paths.Log(e.Exception, "mic output");
                    Stop();
                    s.MicMusic = false;
                    Settings.Save();
                    Changed?.Invoke();
                    UI.MainWindow.Instance?.Toast(UI.G.Error, L.T("Не удалось открыть устройство для микрофона"));
                });
                _out.Init(_mix);
                _out.Play();
            }
        }
        catch (Exception ex)
        {
            Paths.Log(ex, "mic router");
            Stop();
            s.MicMusic = false;
            Settings.Save();
            Changed?.Invoke();
            return L.T("Не удалось открыть устройство для микрофона");
        }
        // Голос — отдельно: если микрофон не открывается (занят, отключён, запрещён в «Конфиденциальности»),
        // музыка всё равно идёт в кабель. Раньше из-за этого выключалась вся функция.
        string? warn = null;
        if (s.MicVoice)
        {
            lock (Gate)
            {
                if (ResolveInput() is not int id || !TryStartVoiceLocked(id))
                {
                    VoiceFailed = true;
                    warn = L.T("Музыка идёт в микрофон, но ваш микрофон открыть не удалось — голос не передаётся. Проверьте его в настройках Windows (Конфиденциальность → Микрофон).");
                }
            }
        }
        Changed?.Invoke();
        return warn;
    }

    public static void Stop()
    {
        lock (Gate)
        {
            VoiceFailed = false;
            try { _in?.StopRecording(); } catch { }
            _in?.Dispose(); _in = null;
            try { _out?.Stop(); } catch { }
            _out?.Dispose(); _out = null;
            _mix = null; _musicBuf = null; _musicVol = null; _voiceBuf = null; _voiceVol = null;
        }
    }

    static bool TryStartVoiceLocked(int device)
    {
        if (_mix is null) return false;
        var fmt = new WaveFormat(Rate, 16, 1);
        var buf = new BufferedWaveProvider(fmt) { DiscardOnBufferOverflow = true, BufferDuration = TimeSpan.FromMilliseconds(500), ReadFully = true };
        var input = new WaveInEvent { DeviceNumber = device, WaveFormat = fmt, BufferMilliseconds = 20, NumberOfBuffers = 3 };
        input.DataAvailable += (_, e) =>
        {
            // Не даём голосу отставать: лишнее (если часы устройств расходятся) отбрасываем
            if (buf.BufferedDuration > TimeSpan.FromMilliseconds(120)) buf.ClearBuffer();
            buf.AddSamples(e.Buffer, 0, e.BytesRecorded);
        };
        input.RecordingStopped += (_, e) => Application.Current?.Dispatcher.BeginInvoke(() =>
        {
            if (_in != input) return;
            if (e.Exception is not null) Paths.Log(e.Exception, "mic capture");
            if (_voiceVol is not null) _mix?.RemoveMixerInput(_voiceVol);
            _in = null; _voiceBuf = null; _voiceVol = null;
            input.Dispose();
            VoiceFailed = true;
            Changed?.Invoke();
            UI.MainWindow.Instance?.Toast(UI.G.Warning, L.T("Музыка идёт в микрофон, но ваш микрофон открыть не удалось — голос не передаётся. Проверьте его в настройках Windows (Конфиденциальность → Микрофон)."));
        });
        try { input.StartRecording(); }
        catch (Exception ex)
        {
            Paths.Log(ex, "mic voice " + device);
            input.Dispose();
            return false;
        }
        _in = input;
        _voiceBuf = buf;
        _voiceVol = new VolumeSampleProvider(new MonoToStereoSampleProvider(buf.ToSampleProvider())) { Volume = (float)Settings.Current.MicVoiceVolume };
        _mix.AddMixerInput(_voiceVol);
        return true;
    }

    // ---------------- Музыка ----------------

    /// <summary>Вызывается движком при открытии новой песни (формат её звука).</summary>
    public static void AttachMusic(WaveFormat format)
    {
        _musicFormat = format;
        lock (Gate) { if (_mix is not null) AttachMusicLocked(format); }
    }

    static void AttachMusicLocked(WaveFormat format)
    {
        if (_musicVol is not null) _mix!.RemoveMixerInput(_musicVol);
        _musicBuf = new BufferedWaveProvider(format) { DiscardOnBufferOverflow = true, BufferDuration = TimeSpan.FromSeconds(1), ReadFully = true };
        ISampleProvider sp = _musicBuf.ToSampleProvider();
        if (sp.WaveFormat.Channels == 1) sp = new MonoToStereoSampleProvider(sp);
        if (sp.WaveFormat.SampleRate != Rate) sp = new WdlResamplingSampleProvider(sp, Rate);
        _musicVol = new VolumeSampleProvider(sp) { Volume = (float)Settings.Current.MicMusicVolume };
        _mix!.AddMixerInput(_musicVol);
    }

    /// <summary>Копия звука песни (вызывается из звукового потока).</summary>
    public static void Feed(float[] buffer, int offset, int count)
    {
        var b = _musicBuf;
        if (b is null || count <= 0) return;
        var len = count * 4;
        if (_bytes is null || _bytes.Length < len) _bytes = new byte[len];
        Buffer.BlockCopy(buffer, offset * 4, _bytes, 0, len);
        if (b.BufferedDuration > TimeSpan.FromMilliseconds(400)) b.ClearBuffer();
        b.AddSamples(_bytes, 0, len);
    }

    public static void SetVolumes()
    {
        if (_musicVol is { } m) m.Volume = (float)Settings.Current.MicMusicVolume;
        if (_voiceVol is { } v) v.Volume = (float)Settings.Current.MicVoiceVolume;
    }

    // ---------------- Проверка ----------------

    /// <summary>«Микрофон» на другом конце кабеля (CABLE Output) среди устройств записи.</summary>
    static int FindCableCapture()
    {
        var names = new List<(int Id, string Name)>();
        for (var i = 0; i < WaveIn.DeviceCount; i++)
            try { names.Add((i, WaveIn.GetCapabilities(i).ProductName)); } catch { }
        foreach (var n in names) if (n.Name.StartsWith("CABLE Output", StringComparison.OrdinalIgnoreCase)) return n.Id;
        foreach (var n in names) if (n.Name.Contains("CABLE", StringComparison.OrdinalIgnoreCase) && n.Name.Contains("Output", StringComparison.OrdinalIgnoreCase)) return n.Id;
        foreach (var n in names) if (IsCableName(n.Name)) return n.Id;
        return -1;
    }

    /// <summary>
    /// Проверка: в кабель отправляется короткий тихий сигнал (через тот же путь, что и музыка, если функция включена),
    /// а «CABLE Output» записывается и измеряется громкость. Возвращает (дошёл ли звук, текст для пользователя).
    /// </summary>
    public static async Task<(bool Ok, string Text)> TestAsync()
    {
        if (ResolveOutput() is not { } output)
            return (false, L.T("Не найден виртуальный кабель. Установите VB-CABLE и перезапустите Veylune."));
        if (!IsCable(output.Name)) return (false, WrongDevice(output.Name));
        var dev = output.Id;
        var cap = FindCableCapture();
        if (cap < 0) return (false, L.T("Не найден микрофон «CABLE Output». Переустановите VB-CABLE и перезагрузите компьютер."));

        ISampleProvider Tone(int hz) => new SignalGenerator(Rate, 2) { Frequency = hz, Gain = 0.2, Type = SignalGeneratorType.Sin }.Take(TimeSpan.FromMilliseconds(650));
        var tone = Tone(660).FollowedBy(Tone(880));
        WaveOutEvent? own = null;
        var viaMix = false;
        // Проверяем две частоты подряд в окнах по 100 мс, чтобы голос или шум
        // на другом входе не засчитывались как успешный тест.
        int n = 0, first = 0, second = 0;
        double x = 0, y = 0, u = 0, v = 0, total = 0;
        var gate = new object();
        WaveInEvent? rec = null;
        try
        {
            rec = new WaveInEvent { DeviceNumber = cap, WaveFormat = new WaveFormat(Rate, 16, 1), BufferMilliseconds = 40, NumberOfBuffers = 3 };
            rec.DataAvailable += (_, e) =>
            {
                lock (gate)
                    for (var i = 0; i + 1 < e.BytesRecorded; i += 2)
                    {
                        var sample = BitConverter.ToInt16(e.Buffer, i) / 32768.0;
                        var phase = 2 * Math.PI * n / Rate;
                        x += sample * Math.Cos(660 * phase); y += sample * Math.Sin(660 * phase);
                        u += sample * Math.Cos(880 * phase); v += sample * Math.Sin(880 * phase);
                        if (++n < Rate / 10) continue;
                        var a = Math.Sqrt(2 * (x*x + y*y)) / n;
                        var b = Math.Sqrt(2 * (u*u + v*v)) / n;
                        if (a >= 0.004 && a > 3*b && second == 0) { first++; total += a; }
                        if (b >= 0.004 && b > 3*a && first >= 3) { second++; total += b; }
                        n = 0; x = y = u = v = 0;
                    }
            };
            rec.StartRecording();
            lock (Gate) { if (_mix is not null) { _mix.AddMixerInput(tone); viaMix = true; } }
            if (!viaMix)
            {
                own = new WaveOutEvent { DeviceNumber = dev, DesiredLatency = 90, NumberOfBuffers = 3 };
                own.Init(tone);
                own.Play();
            }
            await Task.Delay(1800);
        }
        catch (Exception ex)
        {
            Paths.Log(ex, "mic test");
            return (false, L.F("Не удалось открыть устройство: {0}", ex.Message));
        }
        finally
        {
            try { rec?.StopRecording(); } catch { }
            rec?.Dispose();
            try { own?.Stop(); } catch { }
            own?.Dispose();
        }
        double pct;
        lock (gate)
        {
            if (second < 3)
                return (false, L.T("Проверочный сигнал не обнаружен. Проверьте выбор виртуального кабеля и громкость «CABLE Output» в Windows."));
            pct = Math.Min(100, total / (first + second) / 0.14 * 100);
        }
        var text = L.F("Сигнал дошёл до «CABLE Output» (уровень {0:0}%). Veylune работает правильно.", pct);
        text += Environment.NewLine + Environment.NewLine + (Running
            ? L.T("Теперь в Telegram, Discord или игре выберите микрофон «CABLE Output» и выключите там шумоподавление — иначе музыку вырежут как шум.")
            : L.T("Сейчас «Музыка в микрофон» выключена — включите её переключателем выше. В Telegram, Discord или игре выберите микрофон «CABLE Output» и выключите там шумоподавление."));
        return (true, text);
    }

    /// <summary>Горячая клавиша: включить/выключить музыку в микрофон.</summary>
    public static void Toggle()
    {
        Settings.Current.MicMusic = !Settings.Current.MicMusic;
        Settings.Save();
        var err = Apply();
        var w = UI.MainWindow.Instance;
        if (err is not null) w?.Toast(Running ? UI.G.Warning : UI.G.Error, err);
        else w?.Toast(UI.G.Mic, Running ? L.T("Музыка в микрофон включена") : L.T("Музыка в микрофон выключена"));
    }
}

/// <summary>Отвод копии звука песни в «микрофон» (не меняет основной звук).</summary>
public sealed class TeeSampleProvider(ISampleProvider source) : ISampleProvider
{
    public WaveFormat WaveFormat => source.WaveFormat;

    public int Read(float[] buffer, int offset, int count)
    {
        var n = source.Read(buffer, offset, count);
        if (n > 0 && MicRouter.Running) MicRouter.Feed(buffer, offset, n);
        return n;
    }
}
