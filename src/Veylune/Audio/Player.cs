namespace Veylune.Audio;

/// <summary>Плеер: очередь, порядок (по порядку/случайно), повтор, таймер сна, громкость.</summary>
public static class Player
{
    static readonly AudioEngine Engine = new();
    static List<Track> _queue = [];
    static List<int> _shuffle = [];
    static int _index = -1, _shufflePos;
    static readonly Stack<Track> History = new();
    static DispatcherTimer? _tick;
    static bool _openedPaused;

    public static Track? Current { get; private set; }
    public static bool IsPlaying => Engine.IsPlaying;
    public static IReadOnlyList<Track> Queue => _queue;

    public static event Action? TrackChanged;
    public static event Action? StateChanged;
    public static event Action? ModeChanged;
    /// <summary>Сообщение для всплывающего уведомления.</summary>
    public static event Action<string, string>? Toast;

    public static float Level => Engine.Level;
    public static double StartLatencyMs => Engine.StartLatencyMs;
    public static float BassLevel => Engine.BassLevel;
    public static int Underruns => Engine.Underruns;

    public static double Position
    {
        get => Engine.Position.TotalSeconds;
        set { Engine.Position = TimeSpan.FromSeconds(value); StateChanged?.Invoke(); }
    }

    public static double Duration => Engine.IsOpen ? Engine.Duration.TotalSeconds : Current?.Duration ?? 0;

    public static bool Shuffle
    {
        get => Settings.Current.Shuffle;
        set
        {
            Settings.Current.Shuffle = value; Settings.Save();
            BuildShuffle();
            ModeChanged?.Invoke();
        }
    }

    public static RepeatMode Repeat
    {
        get => Settings.Current.Repeat;
        set { Settings.Current.Repeat = value; Settings.Save(); ModeChanged?.Invoke(); }
    }

    public static double Volume
    {
        get => Settings.Current.Volume;
        set
        {
            Settings.Current.Volume = Math.Clamp(value, 0, 1);
            if (value > 0) Settings.Current.Muted = false;
            Settings.Save();
            ApplyVolume();
            StateChanged?.Invoke();
        }
    }

    public static bool Muted
    {
        get => Settings.Current.Muted;
        set { Settings.Current.Muted = value; Settings.Save(); ApplyVolume(); StateChanged?.Invoke(); }
    }

    static void ApplyVolume() => Engine.Volume = Settings.Current.Muted ? 0 : (float)Settings.Current.Volume;

    public static void Init()
    {
        ApplyVolume();
        ApplyEq();
        Engine.Ended += OnEnded;
        Engine.Failed += ex => { Paths.Log(ex, "playback"); Engine.Eject(); Toast?.Invoke("", L.T("Ошибка воспроизведения")); StateChanged?.Invoke(); };
        _tick = new DispatcherTimer(TimeSpan.FromMilliseconds(250), DispatcherPriority.Normal, (_, _) => OnTick(), Application.Current.Dispatcher);
        _tick.Start();
    }

    /// <summary>Применить эквалайзер: свой у песни (если задан) или общий.</summary>
    public static void ApplyEq()
    {
        var eq = Current?.Eq ?? Settings.Current.Eq;
        Engine.SetEq(eq);
    }

    // ---------------- Управление ----------------

    /// <summary>Запустить песню; очередь — список, из которого её выбрали.</summary>
    public static void Play(Track t, IEnumerable<Track>? context = null)
    {
        var list = (context ?? Library.Visible).ToList();
        if (!list.Contains(t)) list.Insert(0, t);
        _queue = list;
        _index = _queue.IndexOf(t);
        BuildShuffle();
        Load(t, true);
    }

    public static void PlayAll(IEnumerable<Track> tracks, bool shuffle)
    {
        var list = tracks.ToList();
        if (list.Count == 0) return;
        if (shuffle != Shuffle) Shuffle = shuffle;
        var first = shuffle ? list[Random.Shared.Next(list.Count)] : list[0];
        Play(first, list);
    }

    public static void PlayRandom()
    {
        var all = Library.Visible.ToList();
        if (all.Count == 0) { Toast?.Invoke("", L.T("Библиотека пуста — добавьте музыку в «Загрузках»")); return; }
        var t = all[Random.Shared.Next(all.Count)];
        if (all.Count > 1 && t == Current) t = all[(all.IndexOf(t) + 1) % all.Count];
        Play(t, all);
    }

    /// <summary>Включить последнюю прослушанную песню.</summary>
    public static void PlayLast()
    {
        var recent = Library.Recent();
        var t = recent.FirstOrDefault(r => r != Current);
        if (t is null) { Toast?.Invoke("", L.T("Вы ещё ничего не слушали")); return; }
        Play(t, Library.Visible);
    }

    public static void PlayNext(Track t)
    {
        if (Current is null) { Play(t); return; }
        _queue.Remove(t);
        var at = Math.Min(_queue.IndexOf(Current) + 1, _queue.Count);
        _queue.Insert(at, t);
        _index = _queue.IndexOf(Current);
        BuildShuffle();
        if (Shuffle) { _shuffle.Remove(at); _shuffle.Insert(Math.Min(_shufflePos + 1, _shuffle.Count), at); }
        Toast?.Invoke("", L.T("Будет играть следующей"));
    }

    public static void AddToQueue(Track t)
    {
        if (Current is null) { Play(t); return; }
        if (!_queue.Contains(t)) { _queue.Add(t); BuildShuffle(); }
        Toast?.Invoke("", L.T("Добавлено в очередь"));
    }

    static void Load(Track t, bool autoplay, double startAt = 0)
    {
        if (Current is not null) { Current.IsCurrent = false; History.Push(Current); }
        Current = t;
        t.IsCurrent = true;
        _index = _queue.IndexOf(t);
        if (Shuffle) _shufflePos = Math.Max(0, _shuffle.IndexOf(_index));
        _sleepAfterTrack = _sleepAfterTrack && autoplay;
        try
        {
            if (!File.Exists(t.Path)) throw new FileNotFoundException(t.Path);
            // Эквалайзер песни — до старта звука, чтобы первые миллисекунды уже звучали с ним
            Engine.SetEq(t.Eq ?? Settings.Current.Eq);
            Engine.Open(t.Path, Settings.Current.OutputDevice, autoplay && startAt <= 0);
            if (startAt > 0) { Engine.Position = TimeSpan.FromSeconds(startAt); if (autoplay) Engine.Play(false); }
            if (autoplay) { Library.MarkPlayed(t); _openedPaused = false; }
            else _openedPaused = true;
            if (Engine.Duration.TotalSeconds > 0 && Math.Abs(t.Duration - Engine.Duration.TotalSeconds) > 1) { t.Duration = Engine.Duration.TotalSeconds; Library.Touch(false); }
        }
        catch (Exception ex)
        {
            Paths.Log(ex, "open " + t.Path);
            Engine.Eject();
            Toast?.Invoke("", File.Exists(t.Path) ? L.F("Не удалось воспроизвести «{0}»", t.Title) : L.F("Файл не найден: {0}", t.FileName));
            _failures++;
            if (autoplay && _failures < Math.Min(_queue.Count, 5))
            {
                Application.Current.Dispatcher.BeginInvoke(() =>
                {
                    if (Current == t && !Engine.IsOpen && _failures > 0) Next(true);
                }, DispatcherPriority.Background);
                return;
            }
        }
        _failures = 0;
        Settings.Current.LastTrack = t.Id;
        Settings.Save();
        TrackChanged?.Invoke();
        StateChanged?.Invoke();
    }

    static int _failures;

    public static void TogglePlay()
    {
        if (Current is null) { PlayLast(); return; }
        if (!Engine.IsOpen) { Load(Current, true); return; }
        if (Engine.IsPlaying) Pause();
        else Resume();
    }

    public static async void Pause()
    {
        var pausing = Engine.PauseAsync(Settings.Current.FadeOnPause);
        StateChanged?.Invoke(); // кнопка сразу показывает «Играть», пока звук плавно затихает
        await pausing;
        StateChanged?.Invoke();
    }

    public static void Resume()
    {
        if (Current is null) return;
        if (!Engine.IsOpen) { Load(Current, true); return; }
        if (_openedPaused) { _openedPaused = false; Library.MarkPlayed(Current); }
        Engine.Play(Settings.Current.FadeOnPause);
        StateChanged?.Invoke();
    }

    public static void Seek(double deltaSeconds)
    {
        if (!Engine.IsOpen) return;
        Position = Math.Clamp(Position + deltaSeconds, 0, Math.Max(0, Duration - 0.5));
    }

    public static void Next(bool auto = false)
    {
        if (_queue.Count == 0) { if (Current is not null) { Position = 0; } return; }
        var i = NextIndex(1);
        Load(_queue[i], true);
    }

    public static void Previous() => Previous(restartCurrent: true);

    public static void Previous(bool restartCurrent)
    {
        if (restartCurrent && Current is not null && Position > 3) { Position = 0; return; }
        if (_queue.Count == 0) return;
        while (Shuffle && History.Count > 0)
        {
            var prev = History.Pop();
            if (!restartCurrent && prev == Current) continue;
            if (_queue.Contains(prev)) { var cur = Current; Current = null; if (cur is not null) cur.IsCurrent = false; Load(prev, true); return; }
            if (restartCurrent) break;
        }
        Load(_queue[NextIndex(-1)], true);
    }

    static int NextIndex(int dir)
    {
        if (Shuffle && _shuffle.Count == _queue.Count && _queue.Count > 1)
        {
            _shufflePos += dir;
            if (_shufflePos >= _shuffle.Count) { BuildShuffle(); _shufflePos = 1; }
            if (_shufflePos < 0) _shufflePos = _shuffle.Count - 1;
            return _shuffle[Math.Clamp(_shufflePos, 0, _shuffle.Count - 1)];
        }
        var i = _index + dir;
        if (i >= _queue.Count) i = 0;
        if (i < 0) i = _queue.Count - 1;
        return i;
    }

    static void BuildShuffle()
    {
        _shuffle = Enumerable.Range(0, _queue.Count).OrderBy(_ => Random.Shared.Next()).ToList();
        if (_index >= 0) { _shuffle.Remove(_index); _shuffle.Insert(0, _index); }
        _shufflePos = 0;
    }

    static void OnEnded()
    {
        if (Current is null) return;
        if (_sleepAfterTrack) { _sleepAfterTrack = false; SleepFire(); return; }
        switch (Repeat)
        {
            case RepeatMode.One:
                try { Engine.Open(Current.Path, Settings.Current.OutputDevice, true); }
                catch (Exception ex) { Paths.Log(ex, "repeat"); Next(true); return; }
                Library.MarkPlayed(Current);
                StateChanged?.Invoke();
                break;
            case RepeatMode.Once:
                // «Воспроизвести один раз»: после окончания песни плеер останавливается
                Load(Current, false);
                History.TryPop(out _);
                break;
            default:
                Next(true);
                break;
        }
    }

    /// <summary>Закрыть плеер: остановить музыку и убрать строку воспроизведения.</summary>
    public static void Close()
    {
        Engine.Close();
        _failures = 0;
        if (Current is not null) Current.IsCurrent = false;
        Current = null;
        _queue = []; _index = -1;
        History.Clear();
        CancelSleep();
        Settings.Current.LastTrack = null;
        Settings.Save();
        TrackChanged?.Invoke();
        StateChanged?.Invoke();
    }

    public static void RemoveFromQueue(IEnumerable<Track> tracks)
    {
        var set = tracks.ToHashSet();
        if (Current is not null && set.Contains(Current)) Close();
        _queue.RemoveAll(set.Contains);
        _index = Current is null ? -1 : _queue.IndexOf(Current);
        BuildShuffle();
    }

    /// <summary>Восстановить последнюю песню при запуске (на паузе).</summary>
    public static void RestoreLast()
    {
        if (!Settings.Current.ResumeLast) return;
        var t = Library.Get(Settings.Current.LastTrack);
        if (t is null || t.Hidden || !File.Exists(t.Path)) return;
        _queue = Library.Visible.ToList();
        _index = _queue.IndexOf(t);
        BuildShuffle();
        Load(t, false, Settings.Current.LastPosition);
    }

    public static IEnumerable<Track> UpNext(int max = 50)
    {
        if (_queue.Count == 0 || Current is null) yield break;
        if (Shuffle && _shuffle.Count == _queue.Count)
        {
            for (var k = _shufflePos + 1; k < _shuffle.Count && max-- > 0; k++) yield return _queue[_shuffle[k]];
            yield break;
        }
        for (var k = 1; k < _queue.Count && max-- > 0; k++) yield return _queue[(_index + k) % _queue.Count];
    }

    // ---------------- Таймер сна ----------------

    static DateTime? _sleepAt;
    static bool _sleepAfterTrack;
    public static DateTime? SleepAt => _sleepAt;
    public static bool SleepAfterTrack => _sleepAfterTrack;
    public static bool SleepActive => _sleepAt is not null || _sleepAfterTrack;
    public static event Action? SleepChanged;

    public static void SetSleep(TimeSpan span)
    {
        _sleepAfterTrack = false;
        _sleepAt = DateTime.Now + span;
        SleepChanged?.Invoke();
        Toast?.Invoke("", L.F("Музыка выключится через {0}", L.Plural((int)span.TotalMinutes, "минуту", "минуты", "минут")));
    }

    public static void SetSleepAfterTrack()
    {
        _sleepAt = null;
        _sleepAfterTrack = true;
        SleepChanged?.Invoke();
        Toast?.Invoke("", L.T("Музыка выключится после этой песни"));
    }

    public static void CancelSleep()
    {
        if (!SleepActive) return;
        _sleepAt = null; _sleepAfterTrack = false;
        SleepChanged?.Invoke();
    }

    static void SleepFire()
    {
        _sleepAt = null; _sleepAfterTrack = false;
        Pause();
        SleepChanged?.Invoke();
        Toast?.Invoke("", L.T("Таймер сна: музыка остановлена"));
    }

    static void OnTick()
    {
        if (_sleepAt is { } at && DateTime.Now >= at) SleepFire();
        if (Current is not null && Engine.IsOpen)
        {
            Settings.Current.LastPosition = Position;
        }
    }

    public static void Shutdown()
    {
        if (Current is not null) Settings.Current.LastPosition = Position;
        Engine.Dispose();
    }

    public static void CycleRepeat()
    {
        Repeat = Repeat switch { RepeatMode.Once => RepeatMode.All, RepeatMode.All => RepeatMode.One, _ => RepeatMode.Once };
        Toast?.Invoke(Repeat == RepeatMode.One ? "" : "", RepeatName(Repeat));
    }

    public static void ToggleShuffle()
    {
        Shuffle = !Shuffle;
        Toast?.Invoke("", Shuffle ? L.T("Случайный порядок песен") : L.T("Песни по порядку"));
    }

    public static string RepeatName(RepeatMode m) => m switch
    {
        RepeatMode.Once => L.T("Воспроизвести один раз"),
        RepeatMode.One => L.T("Повтор текущего трека"),
        _ => L.T("Воспроизводить по порядку"),
    };

    public static void ToggleFavorite()
    {
        if (Current is null) return;
        Library.SetFavorite(Current, !Current.Favorite);
        Toast?.Invoke(Current.Favorite ? "" : "", Current.Favorite ? L.T("Добавлено в любимое") : L.T("Убрано из любимого"));
        StateChanged?.Invoke();
    }

    public static void ChangeVolume(double delta)
    {
        Volume = Math.Clamp(Volume + delta, 0, 1);
        Toast?.Invoke("", L.F("Громкость {0}%", (int)Math.Round(Volume * 100)));
    }

    public static void ReopenDevice()
    {
        if (Current is null || !Engine.IsOpen) return;
        var pos = Position; var playing = IsPlaying;
        try
        {
            Engine.Open(Current.Path, Settings.Current.OutputDevice, false);
            Engine.Position = TimeSpan.FromSeconds(pos);
            if (playing) Engine.Play(false);
        }
        catch (Exception ex) { Paths.Log(ex, "reopen device"); }
        StateChanged?.Invoke();
    }
}
