using System.Text.Json;
using System.Text.Json.Serialization;

namespace Veylune.Core;

public enum RepeatMode { Once = 0, All = 1, One = 2 }

public sealed class CustomTheme
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..10];
    public string Name { get; set; } = "";
    public string Image { get; set; } = "";
    public string Accent { get; set; } = "#8B5CF6";
    public double Blur { get; set; } = 24;
    public double Dim { get; set; } = 0.55;
}

public sealed class EqSettings
{
    public bool Enabled { get; set; } = true;
    public float[] Gains
    {
        get;
        set
        {
            // И редактор, и звуковой поток всегда читают десять полос.
            if (value is not { Length: 10 }) Array.Resize(ref value, 10);
            for (var i = 0; i < value.Length; i++)
                value[i] = float.IsFinite(value[i]) ? Math.Clamp(value[i], -12f, 12f) : 0;
            field = value;
        }
    } = new float[10];
    public float Preamp { get; set; }
    public float Bass { get; set; }
    public float Treble { get; set; }
    public float Balance { get; set; }
    public float Width { get; set; } = 1f;
    public string Preset { get; set; } = "flat";

    public EqSettings Clone() => new()
    {
        Enabled = Enabled, Gains = (float[])Gains.Clone(), Preamp = Preamp, Bass = Bass, Treble = Treble,
        Balance = Balance, Width = Width, Preset = Preset,
    };

    public bool IsNeutral => Gains.All(g => Math.Abs(g) < 0.01f) && Math.Abs(Preamp) < 0.01f && Math.Abs(Bass) < 0.01f
                             && Math.Abs(Treble) < 0.01f && Math.Abs(Balance) < 0.01f && Math.Abs(Width - 1) < 0.01f;
}

public sealed class Settings
{
    public string Language { get; set; } = "ru";
    public string Theme { get; set; } = "violet";
    public List<CustomTheme> CustomThemes { get; set; } = [];
    public double Volume { get; set; } = 0.8;
    public bool Muted { get; set; }
    public bool Shuffle { get; set; }
    public RepeatMode Repeat { get; set; } = RepeatMode.All;
    public EqSettings Eq { get; set; } = new();
    public Dictionary<string, string> Hotkeys { get; set; } = new() { ["Widget"] = "Ctrl+Alt+Space" };
    public bool WidgetEnabled { get; set; } = true;
    public bool WidgetAutoHide { get; set; }
    public bool IgnoreArticles { get; set; }
    public bool BackgroundMode { get; set; }
    public bool FadeOnPause { get; set; } = true;
    public bool ResumeLast { get; set; } = true;
    public int OutputDevice { get; set; } = -1;
    public string SongsSort { get; set; } = "added";
    public double WindowWidth { get; set; }
    public double WindowHeight { get; set; }
    public double WindowLeft { get; set; } = double.NaN;
    public double WindowTop { get; set; } = double.NaN;
    public bool WindowMaximized { get; set; }
    public string? LastTrack { get; set; }
    public double LastPosition { get; set; }
    public bool LanguageChosen { get; set; }
    /// <summary>Размер интерфейса (1 = базовый).</summary>
    public double UiZoom { get; set; } = 1.0;
    /// <summary>Размер виджета-островка (1 = базовый).</summary>
    public double WidgetZoom { get; set; } = 1.0;
    /// <summary>Подсветка вокруг виджета пульсирует в такт музыке.</summary>
    public bool WidgetGlow { get; set; } = true;
    /// <summary>Островок «Монохром Премиум» плавно подстраивает цвет под то, что на экране за ним.</summary>
    public bool WidgetAdaptiveInk { get; set; } = true;
    /// <summary>Обложка на экране песни «дышит» в такт музыке.</summary>
    public bool CoverMotion { get; set; } = true;
    /// <summary>Тема «Палитра цветов»: свой цвет акцента и светлый/тёмный фон.</summary>
    public string PickerAccent { get; set; } = "#8B5CF6";
    public bool PickerLight { get; set; }
    /// <summary>Куда сохраняются песни, перенесённые с телефона (null — «Музыка\Veylune»).</summary>
    public string? ImportFolder { get; set; }

    // «Музыка в микрофон»
    public bool MicMusic { get; set; }
    /// <summary>Устройство вывода — виртуальный кабель (null — найти «CABLE Input» автоматически).</summary>
    public string? MicDevice { get; set; }
    public bool MicVoice { get; set; } = true;
    /// <summary>Настоящий микрофон (null — микрофон Windows по умолчанию).</summary>
    public string? MicInput { get; set; }
    public double MicMusicVolume { get; set; } = 0.7;
    public double MicVoiceVolume { get; set; } = 1.0;

    [JsonIgnore] private static Settings? _current;
    public static Settings Current => _current ??= Load();

    static readonly JsonSerializerOptions Opts = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() }, NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals };

    public static Settings Load()
    {
        try
        {
            if (File.Exists(Paths.SettingsFile))
            {
                var settings = JsonSerializer.Deserialize<Settings>(File.ReadAllText(Paths.SettingsFile), Opts) ?? new();
                settings.Eq ??= new();
                settings.CustomThemes ??= [];
                settings.Hotkeys ??= new() { ["Widget"] = "Ctrl+Alt+Space" };
                return settings;
            }
        }
        catch (Exception ex) { Paths.Log(ex, "settings"); }
        return new();
    }

    private static DispatcherTimer? _saveTimer;

    /// <summary>Отложенное сохранение (несколько изменений подряд — одна запись на диск).</summary>
    public static void Save()
    {
        if (Application.Current?.Dispatcher is not { } d) { SaveNow(); return; }
        d.Invoke(() =>
        {
            _saveTimer ??= new DispatcherTimer(TimeSpan.FromMilliseconds(400), DispatcherPriority.Background, (_, _) => { _saveTimer!.Stop(); SaveNow(); }, d);
            _saveTimer.Stop();
            _saveTimer.Start();
        });
    }

    public static void SaveNow()
    {
        try
        {
            var tmp = Paths.SettingsFile + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(Current, Opts));
            File.Move(tmp, Paths.SettingsFile, true);
        }
        catch (Exception ex) { Paths.Log(ex, "settings save"); }
    }
}
