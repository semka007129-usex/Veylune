using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;

namespace Veylune.Core;

public abstract class Notify : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    protected void Raise([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

/// <summary>Песня в библиотеке.</summary>
public sealed class Track : Notify
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Path { get; set; } = "";
    public string Title { get; set; } = "";
    public string Artist { get; set; } = "";
    public string Album { get; set; } = "";
    public string AlbumArtist { get; set; } = "";
    public string Genre { get; set; } = "";
    public int Year { get; set; }
    public int TrackNo { get; set; }
    public double Duration { get; set; }
    public long Size { get; set; }
    public int Bitrate { get; set; }
    public int SampleRate { get; set; }
    public int Channels { get; set; }
    public DateTime Added { get; set; } = DateTime.Now;
    public DateTime? LastPlayed { get; set; }
    public int PlayCount { get; set; }
    public DateTime? FavoritedAt { get; set; }
    public bool HasCover { get; set; }
    public EqSettings? Eq { get; set; }

    private bool _favorite;
    public bool Favorite { get => _favorite; set { if (_favorite == value) return; _favorite = value; Raise(); } }

    private bool _hidden;
    public bool Hidden { get => _hidden; set { if (_hidden == value) return; _hidden = value; Raise(); } }

    // ---------- Отображение ----------

    [JsonIgnore] public string ArtistText => string.IsNullOrWhiteSpace(Artist) ? L.T("Неизвестный исполнитель") : Artist;
    [JsonIgnore] public string AlbumText => string.IsNullOrWhiteSpace(Album) ? L.T("Без альбома") : Album;
    [JsonIgnore] public string DurationText => Fmt.Time(Duration);
    [JsonIgnore] public string SubText => $"{ArtistText}  •  {DurationText}";
    [JsonIgnore] public string FileName => System.IO.Path.GetFileName(Path);
    [JsonIgnore] public string Folder => System.IO.Path.GetDirectoryName(Path) ?? "";
    [JsonIgnore] public string Format => System.IO.Path.GetExtension(Path).TrimStart('.').ToUpperInvariant();
    [JsonIgnore] public string CoverFile => System.IO.Path.Combine(Paths.Covers, Id + ".jpg");

    private bool _isCurrent;
    [JsonIgnore] public bool IsCurrent { get => _isCurrent; set { if (_isCurrent == value) return; _isCurrent = value; Raise(); } }

    private ImageSource? _thumb;
    private bool _thumbLoading;

    /// <summary>
    /// Миниатюра обложки (загружается в фоне при первом обращении). В памяти держится ограниченное число
    /// миниатюр (<see cref="ThumbLoader"/>), иначе на больших библиотеках память росла без конца.
    /// </summary>
    [JsonIgnore]
    public ImageSource? Thumb
    {
        get
        {
            if (_thumb is null && HasCover && !_thumbLoading)
            {
                _thumbLoading = true;
                ThumbLoader.Request(this);
            }
            else if (_thumb is not null) ThumbLoader.Used(this);
            return _thumb;
        }
    }

    /// <summary>Миниатюра загружена (UI-поток).</summary>
    internal void SetThumb(ImageSource? img)
    {
        _thumbLoading = false;
        _thumb = img;
        if (img is null) { HasCover = false; return; }
        ThumbLoader.Used(this);
        Raise(nameof(Thumb));
    }

    /// <summary>Выгрузить миниатюру из памяти (при следующем показе загрузится снова).</summary>
    internal void DropThumb() { _thumb = null; _thumbLoading = false; }

    /// <summary>Сброс кэша обложки (после смены картинки).</summary>
    public void InvalidateCover()
    {
        _thumb = null;
        _thumbLoading = false;
        Raise(nameof(Thumb));
    }

    public void RefreshText()
    {
        Raise(nameof(ArtistText));
        Raise(nameof(SubText));
        Raise(nameof(Title));
    }

    public ImageSource? LoadLargeCover() => HasCover ? Covers.Load(CoverFile, 700) : null;

    public string ShareText => string.IsNullOrWhiteSpace(Artist) ? Title : $"{Artist} — {Title}";
}

public sealed class Playlist
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..12];
    public string Name { get; set; } = "";
    public DateTime Created { get; set; } = DateTime.Now;
    public List<string> Tracks { get; set; } = [];
    public string? Cover { get; set; }
}

public sealed class DeletedEntry
{
    public string Path { get; set; } = "";
    public string Title { get; set; } = "";
    public string Artist { get; set; } = "";
    public string Album { get; set; } = "";
    public double Duration { get; set; }
    public DateTime DeletedAt { get; set; } = DateTime.Now;
    public bool FromDevice { get; set; }

    [JsonIgnore] public bool Exists => File.Exists(Path);
}

public sealed class AlbumInfo
{
    public string Name { get; init; } = "";
    /// <summary>Ключ: название в общем написании + исполнители (см. Library.Albums).</summary>
    public string Key { get; init; } = "";
    public string Artist { get; init; } = "";
    public List<Track> Tracks { get; init; } = [];
    public Track? CoverTrack => Tracks.FirstOrDefault(t => t.HasCover);
}

public sealed class ArtistInfo
{
    public string Name { get; init; } = "";
    /// <summary>Ключ имени (одинаковый для «Моргенштерн» и «Morgenshtern»), см. <see cref="Library.ArtistKey"/>.</summary>
    public string Key { get; init; } = "";
    /// <summary>Все ключи, собранные в этого исполнителя (например, «В. Цой» и «Виктор Цой»).</summary>
    public HashSet<string> Keys { get; init; } = [];
    /// <summary>Другие написания имени в тегах песен.</summary>
    public List<string> Aliases { get; init; } = [];
    public List<Track> Tracks { get; init; } = [];
    public Track? CoverTrack => Tracks.FirstOrDefault(t => t.HasCover);
    public int AlbumCount => Tracks.Where(t => !string.IsNullOrWhiteSpace(t.Album)).Select(t => t.Album).Distinct(StringComparer.OrdinalIgnoreCase).Count();
}

public static class Fmt
{
    public static string Time(double seconds)
    {
        if (double.IsNaN(seconds) || seconds < 0) seconds = 0;
        var t = TimeSpan.FromSeconds(seconds);
        return t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{t.Minutes}:{t.Seconds:00}";
    }

    public static string Size(long bytes)
    {
        string[] u = [L.T("Б"), L.T("КБ"), L.T("МБ"), L.T("ГБ")];
        double v = bytes; var i = 0;
        while (v >= 1024 && i < u.Length - 1) { v /= 1024; i++; }
        return $"{v:0.#} {u[i]}";
    }

    public static string Total(IEnumerable<Track> tracks)
    {
        var sec = tracks.Sum(t => t.Duration);
        var ts = TimeSpan.FromSeconds(sec);
        return ts.TotalHours >= 1
            ? L.F("{0} ч {1} мин", (int)ts.TotalHours, ts.Minutes)
            : L.F("{0} мин", Math.Max(1, (int)Math.Round(ts.TotalMinutes)));
    }
}
