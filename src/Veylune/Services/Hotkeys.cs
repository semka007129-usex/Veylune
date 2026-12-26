using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace Veylune.UI;

/// <summary>
/// Горячие клавиши регистрируются в Windows. Виджет и сочетания, которые Windows
/// не зарегистрировала, также обрабатывает низкоуровневый хук клавиатуры.
/// </summary>
public static class Hotkeys
{
    public sealed record Action_(string Id, string Name, string Glyph, Action Run);

    public static readonly Action_[] Actions =
    [
        new("PlayPause", "Пауза / играть", G.Play, Player.TogglePlay),
        new("Next", "Следующая песня", G.Next, () => Player.Next()),
        new("Prev", "Предыдущая песня", G.Prev, Player.Previous),
        new("SeekForward", "Перемотка вперёд", G.Forward, () => Player.Seek(10)),
        new("SeekBack", "Перемотка назад", G.Rewind, () => Player.Seek(-10)),
        new("Random", "Случайная песня", G.Sparkle, Player.PlayRandom),
        new("Last", "Последняя песня", G.History, Player.PlayLast),
        new("Widget", "Виджет", G.Widget, Widget.ToggleFromHotkey),
        new("VolUp", "Громкость +", G.Vol3, () => Player.ChangeVolume(0.05)),
        new("VolDown", "Громкость −", G.Vol1, () => Player.ChangeVolume(-0.05)),
        new("Mute", "Без звука", G.Mute, () => Player.Muted = !Player.Muted),
        new("Shuffle", "Порядок песен", G.Shuffle, Player.ToggleShuffle),
        new("Repeat", "Режим повтора", G.Repeat, Player.CycleRepeat),
        new("Favorite", "Отметить", G.HeartFill, Player.ToggleFavorite),
        new("Sleep15", "Таймер сна 15м", G.Timer, () => Player.SetSleep(TimeSpan.FromMinutes(15))),
        new("NowPlaying", "Экран песни", G.Note, () => { App.ShowMain(); MainWindow.Instance.OpenNowPlaying(); }),
        new("ShowWindow", "Окно Veylune", G.Home, App.ToggleMain),
        new("ClosePlayer", "Закрыть плеер", G.Close, Player.Close),
        new("MicMusic", "Музыка в микрофон", G.Mic, MicRouter.Toggle),
    ];

    public static Dictionary<string, string> Map => Settings.Current.Hotkeys;

    public static bool CapturingKey { get; set; }

    static HwndSource? _src;
    static readonly Dictionary<int, string> Registered = new();
    static readonly HashSet<string> Failed = new();

    /// <summary>Сочетание не удалось ни зарегистрировать, ни перехватить (почти не бывает).</summary>
    public static bool IsFailed(string id) => Failed.Contains(id) && _hook == IntPtr.Zero;

    // ---------- Запасной перехват клавиатуры ----------
    // Виджет можно открыть или скрыть через хук до доставки WM_HOTKEY.
    // Если хук не обработал событие, системная регистрация остаётся в силе.

    delegate IntPtr HookProc(int code, IntPtr wParam, IntPtr lParam);
    static IntPtr _hook;
    static HookProc? _hookProc;
    static readonly List<(string Id, ModifierKeys Mods, int Vk)> Hooked = [];
    static readonly HashSet<int> WatchedVks = [];
    static readonly HashSet<int> DownVks = [];
    static readonly HashSet<int> ConsumedVks = [];
    static int _registrationGeneration;

    static readonly bool DebugLog = Environment.GetEnvironmentVariable("VEYLUNE_HOTKEY_DEBUG") == "1";
    public static void Dbg(string s) { if (DebugLog) try { File.AppendAllText(Path.Combine(Paths.Data, "hotkeys-debug.log"), $"{DateTime.Now:HH:mm:ss.fff} {s}\n"); } catch { } }

    static void InstallHook()
    {
        Dbg($"registered=[{string.Join(",", Registered.Values)}] hooked=[{string.Join(",", Hooked.Select(h => $"{h.Id}:{h.Mods}:{h.Vk}"))}]");
        if (_hook != IntPtr.Zero || Hooked.Count == 0) return;
        WatchedVks.UnionWith(Hooked.Select(h => h.Vk));
        foreach (var vk in WatchedVks)
            if (GetAsyncKeyState(vk) < 0) DownVks.Add(vk);

        _hookProc = HookCallback;
        _hook = SetWindowsHookEx(13, _hookProc, GetModuleHandle(null), 0); // WH_KEYBOARD_LL
        var error = Marshal.GetLastWin32Error();
        Dbg($"hook={_hook}");
        if (_hook == IntPtr.Zero) Paths.Log(new System.ComponentModel.Win32Exception(error), "keyboard hook");
    }

    static void RemoveHook()
    {
        if (_hook != IntPtr.Zero) UnhookWindowsHookEx(_hook);
        _hook = IntPtr.Zero;
        Hooked.Clear();
        WatchedVks.Clear();
        DownVks.Clear();
        ConsumedVks.Clear();
        _registrationGeneration++;
    }

    static ModifierKeys CurrentMods()
    {
        var m = ModifierKeys.None;
        if (GetAsyncKeyState(0x11) < 0) m |= ModifierKeys.Control;
        if (GetAsyncKeyState(0x12) < 0) m |= ModifierKeys.Alt;
        if (GetAsyncKeyState(0x10) < 0) m |= ModifierKeys.Shift;
        if (GetAsyncKeyState(0x5B) < 0 || GetAsyncKeyState(0x5C) < 0) m |= ModifierKeys.Windows;
        return m;
    }

    static IntPtr HookCallback(int code, IntPtr wParam, IntPtr lParam)
    {
        if (code == 0 && !CapturingKey)
        {
            var msg = wParam.ToInt32();
            var vk = Marshal.ReadInt32(lParam); // KBDLLHOOKSTRUCT.vkCode
            if (WatchedVks.Contains(vk))
            {
                if (msg is 0x0101 or 0x0105) // KEYUP / SYSKEYUP
                {
                    DownVks.Remove(vk);
                    if (ConsumedVks.Remove(vk)) return new IntPtr(1);
                }
                else if (msg is 0x0100 or 0x0104) // KEYDOWN / SYSKEYDOWN
                {
                    // В хуке состояние текущей клавиши ещё не обновлено. Модификаторы
                    // читаем отдельно, чтобы пропущенное отпускание не оставляло их зажатыми.
                    if (DownVks.Add(vk))
                    {
                        var mods = CurrentMods();
                        foreach (var (id, m, v) in Hooked)
                        {
                            if (v != vk || m != mods) continue;
                            ConsumedVks.Add(vk);
                            var generation = _registrationGeneration;
                            _src?.Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
                            {
                                if (generation == _registrationGeneration && !CapturingKey) Run(id);
                            });
                            return new IntPtr(1);
                        }
                    }
                    else if (ConsumedVks.Contains(vk)) return new IntPtr(1);
                }
            }
        }
        return CallNextHookEx(_hook, code, wParam, lParam);
    }

    [DllImport("user32.dll", SetLastError = true)] static extern IntPtr SetWindowsHookEx(int idHook, HookProc fn, IntPtr hMod, uint threadId);
    [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr hhk);
    [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr hhk, int code, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string? name);

    public static void Init()
    {
        var p = new HwndSourceParameters("VeyluneHotkeys") { ParentWindow = new IntPtr(-3), WindowStyle = 0 };
        _src = new HwndSource(p);
        _src.AddHook(WndProc);
        RegisterAll();
    }

    static IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == 0x0312 && Registered.TryGetValue(wParam.ToInt32(), out var id)) // WM_HOTKEY
        {
            if (!CapturingKey) Run(id);
            handled = true;
        }
        return IntPtr.Zero;
    }

    static void Run(string id)
    {
        var a = Actions.FirstOrDefault(x => x.Id == id);
        Dbg($"run {id}");
        if (a is null) return;
        try { a.Run(); } catch (Exception ex) { Paths.Log(ex, "hotkey " + id); }
        // Смена песни клавишей вне окна программы — островок ненадолго показывает новую песню
        if (id is "Next" or "Prev" or "Random" or "Last" && !MainWindow.Instance.IsActive) Widget.Peek();
    }

    public static void RegisterAll()
    {
        UnregisterAll();
        if (_src is null || CapturingKey) return;
        var n = 1;
        foreach (var (id, combo) in Map)
        {
            if (!TryParse(combo, out var mods, out var key) || !IsGlobal(mods, key)) continue;
            var vk = KeyInterop.VirtualKeyFromKey(key);
            uint m = 0x4000; // MOD_NOREPEAT
            if (mods.HasFlag(ModifierKeys.Alt)) m |= 1;
            if (mods.HasFlag(ModifierKeys.Control)) m |= 2;
            if (mods.HasFlag(ModifierKeys.Shift)) m |= 4;
            if (mods.HasFlag(ModifierKeys.Windows)) m |= 8;
            var registered = RegisterHotKey(_src.Handle, n, m, (uint)vk);
            if (registered) Registered[n] = id; else Failed.Add(id);
            if (!registered || id == "Widget") Hooked.Add((id, mods, vk));
            n++;
        }
        InstallHook();
    }

    public static void UnregisterAll()
    {
        if (_src is not null)
            foreach (var k in Registered.Keys) UnregisterHotKey(_src.Handle, k);
        Registered.Clear();
        Failed.Clear();
        RemoveHook();
    }

    /// <summary>Все назначенные сочетания работают везде — и в окне программы, и вне его (рабочий стол, другие программы, игры).</summary>
    public static bool IsGlobal(ModifierKeys mods, Key key) => key != Key.None;

    /// <summary>Клавиша без Ctrl/Alt/Win, которой обычно печатают (буква, цифра, пробел, знак) — перестанет печататься в других программах.</summary>
    public static bool BlocksTyping(ModifierKeys mods, Key key) =>
        (mods & (ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Windows)) == 0 &&
        (key is >= Key.A and <= Key.Z or >= Key.D0 and <= Key.D9 or Key.Space or Key.Return or Key.Back or Key.Tab
             or >= Key.Oem1 and <= Key.Oem102);

    /// <summary>Клавиши, нажатые в окне программы.</summary>
    public static bool HandleLocal(Key key, ModifierKeys mods, bool typing)
    {
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin) return false;
        if (typing && (mods & (ModifierKeys.Control | ModifierKeys.Alt)) == 0) return false;
        var combo = Format(mods, key);
        foreach (var (id, c) in Map)
        {
            if (!string.Equals(c, combo, StringComparison.OrdinalIgnoreCase)) continue;
            // Глобальные сочетания и так придут через Windows или перехват клавиатуры
            if (Registered.ContainsValue(id) || (_hook != IntPtr.Zero && Hooked.Any(h => h.Id == id))) return true;
            Run(id);
            return true;
        }
        return false;
    }

    public static string Format(ModifierKeys mods, Key key)
    {
        var parts = new List<string>();
        if (mods.HasFlag(ModifierKeys.Control)) parts.Add("Ctrl");
        if (mods.HasFlag(ModifierKeys.Alt)) parts.Add("Alt");
        if (mods.HasFlag(ModifierKeys.Shift)) parts.Add("Shift");
        if (mods.HasFlag(ModifierKeys.Windows)) parts.Add("Win");
        parts.Add(key.ToString());
        return string.Join("+", parts);
    }

    public static bool TryParse(string? combo, out ModifierKeys mods, out Key key)
    {
        mods = ModifierKeys.None; key = Key.None;
        if (string.IsNullOrWhiteSpace(combo)) return false;
        foreach (var p in combo.Split('+'))
        {
            switch (p.Trim().ToLowerInvariant())
            {
                case "ctrl": mods |= ModifierKeys.Control; break;
                case "alt": mods |= ModifierKeys.Alt; break;
                case "shift": mods |= ModifierKeys.Shift; break;
                case "win": mods |= ModifierKeys.Windows; break;
                default: if (!Enum.TryParse(p.Trim(), true, out key)) return false; break;
            }
        }
        return key != Key.None;
    }

    /// <summary>Сочетание в читаемом виде (Ctrl + Alt + Пробел).</summary>
    public static string Display(string? combo)
    {
        if (!TryParse(combo, out var mods, out var key)) return L.T("Не назначено");
        var parts = new List<string>();
        if (mods.HasFlag(ModifierKeys.Control)) parts.Add("Ctrl");
        if (mods.HasFlag(ModifierKeys.Alt)) parts.Add("Alt");
        if (mods.HasFlag(ModifierKeys.Shift)) parts.Add("Shift");
        if (mods.HasFlag(ModifierKeys.Windows)) parts.Add("Win");
        parts.Add(KeyName(key));
        return string.Join(" + ", parts);
    }

    static string KeyName(Key k) => k switch
    {
        >= Key.D0 and <= Key.D9 => ((int)(k - Key.D0)).ToString(),
        >= Key.NumPad0 and <= Key.NumPad9 => "Num " + (int)(k - Key.NumPad0),
        Key.Space => L.T("Пробел"),
        Key.Left => "←", Key.Right => "→", Key.Up => "↑", Key.Down => "↓",
        Key.Return => "Enter", Key.Back => "Backspace", Key.Escape => "Esc",
        Key.PageUp => "PgUp", Key.Next => "PgDn",
        Key.OemPlus => "=", Key.OemMinus => "-", Key.OemComma => ",", Key.OemPeriod => ".", Key.Oem2 => "/", Key.Oem1 => ";",
        Key.Oem3 => "`", Key.Oem4 => "[", Key.Oem6 => "]", Key.Oem5 => "\\", Key.Oem7 => "'",
        Key.Add => "Num +", Key.Subtract => "Num -", Key.Multiply => "Num *", Key.Divide => "Num /",
        Key.MediaPlayPause => "Play/Pause", Key.MediaNextTrack => "Next Track", Key.MediaPreviousTrack => "Prev Track", Key.MediaStop => "Stop",
        Key.VolumeUp => "Volume +", Key.VolumeDown => "Volume −", Key.VolumeMute => "Mute",
        _ => k.ToString(),
    };

    public static void Set(string id, string? combo)
    {
        if (combo is null) Map.Remove(id);
        else
        {
            // Одно сочетание — одно действие
            foreach (var k in Map.Where(kv => kv.Key != id && string.Equals(kv.Value, combo, StringComparison.OrdinalIgnoreCase)).Select(kv => kv.Key).ToList())
                Map.Remove(k);
            Map[id] = combo;
        }
        Settings.Save();
        RegisterAll();
    }

    public static void ResetAll()
    {
        Map.Clear();
        Map["Widget"] = "Ctrl+Alt+Space";
        Settings.Save();
        RegisterAll();
    }

    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hWnd, int id);
}
