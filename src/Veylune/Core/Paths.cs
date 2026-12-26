namespace Veylune.Core;

public static class Paths
{
    /// <summary>Папка данных. Для тестов можно подменить переменной окружения VEYLUNE_DATA.</summary>
    public static string Data { get; } = Environment.GetEnvironmentVariable("VEYLUNE_DATA") is { Length: > 0 } d ? d
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Veylune");
    public static string Covers => Ensure(Path.Combine(Data, "covers"));
    public static string Themes => Ensure(Path.Combine(Data, "themes"));
    public static string PlaylistCovers => Ensure(Path.Combine(Data, "playlist-covers"));
    public static string SettingsFile => Path.Combine(Ensure(Data), "settings.json");
    public static string LibraryFile => Path.Combine(Ensure(Data), "library.json");
    public static string ErrorLog => Path.Combine(Ensure(Data), "errors.log");

    /// <summary>Папка, куда складывается музыка, импортированная с телефона.</summary>
    public static string ImportedMusic => Ensure(Settings.Current.ImportFolder is { Length: > 0 } f ? f : DefaultImportedMusic);

    public static string DefaultImportedMusic => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyMusic), "Veylune");

    public static string ExePath => Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "Veylune.exe");

    public static string Version => typeof(Paths).Assembly.GetName().Version?.ToString(3) ?? "1.1.0";

    public static string Ensure(string dir)
    {
        try { Directory.CreateDirectory(dir); } catch { }
        return dir;
    }

    public static readonly string[] AudioExtensions =
        [".mp3", ".m4a", ".m4b", ".aac", ".flac", ".wav", ".wma", ".ogg", ".oga", ".opus", ".aiff", ".aif", ".mp2", ".ac3", ".amr", ".3gp", ".mka", ".webm"];

    public static bool IsAudio(string path) =>
        AudioExtensions.Contains(Path.GetExtension(path).ToLowerInvariant());

    public static string AudioFilter =>
        L.T("Аудиофайлы") + "|" + string.Join(";", AudioExtensions.Select(e => "*" + e)) + "|" + L.T("Все файлы") + "|*.*";

    public static void Log(Exception ex, string where = "")
    {
        try { File.AppendAllText(ErrorLog, $"[{DateTime.Now:u}] {where} {ex}\n\n"); } catch { }
    }
}
