using System.Text.Json;
using System.Text.RegularExpressions;

namespace Veylune.Core;

/// <summary>Библиотека: песни, плейлисты, недавние, удалённые. Хранится в %AppData%\Veylune\library.json.</summary>
public static class Library
{
    sealed class Data
    {
        public List<Track> Tracks { get; set; } = [];
        public List<Playlist> Playlists { get; set; } = [];
        public List<DeletedEntry> Deleted { get; set; } = [];
        public List<string> Recent { get; set; } = [];
    }

    static Data _d = new();
    static readonly Dictionary<string, Track> ById = new();
    static readonly HashSet<string> ByPath = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Библиотека изменилась (вызывается в UI-потоке, с небольшой задержкой).</summary>
    public static event Action? Changed;

    public static IReadOnlyList<Track> All => _d.Tracks;
    public static IEnumerable<Track> Visible => _d.Tracks.Where(t => !t.Hidden);
    public static IReadOnlyList<Playlist> Playlists => _d.Playlists;
    public static IReadOnlyList<DeletedEntry> Deleted => _d.Deleted;

    static readonly JsonSerializerOptions Opts = new() { WriteIndented = false };

    public static void Load()
    {
        try
        {
            if (File.Exists(Paths.LibraryFile))
                _d = JsonSerializer.Deserialize<Data>(File.ReadAllText(Paths.LibraryFile), Opts) ?? new();
        }
        catch (Exception ex)
        {
            Paths.Log(ex, "library load");
            try { File.Copy(Paths.LibraryFile, Paths.LibraryFile + ".broken", true); } catch { }
            _d = new();
        }
        Reindex();
        // Исправляем кракозябры в уже добавленных песнях
        var fixedAny = false;
        foreach (var t in _d.Tracks) fixedAny |= RepairText(t);
        if (fixedAny) Touch(false);
    }

    static void Reindex()
    {
        ById.Clear(); ByPath.Clear();
        foreach (var t in _d.Tracks) { ById[t.Id] = t; ByPath.Add(t.Path); }
    }

    static DispatcherTimer? _saveTimer, _changedTimer;

    /// <summary>Отметить изменение: сохранение на диск и обновление интерфейса (с задержкой).</summary>
    public static void Touch(bool notify = true)
    {
        Interlocked.Increment(ref _version); // списки альбомов и исполнителей пересчитаются при следующем обращении
        ScheduleSave(notify);
    }

    static void ScheduleSave(bool notify)
    {
        var d = Application.Current.Dispatcher;
        d.Invoke(() =>
        {
            _saveTimer ??= new DispatcherTimer(TimeSpan.FromMilliseconds(1200), DispatcherPriority.Background, (_, _) => { _saveTimer!.Stop(); SaveInBackground(); }, d);
            _saveTimer.Stop(); _saveTimer.Start();
            if (!notify) return;
            _changedTimer ??= new DispatcherTimer(TimeSpan.FromMilliseconds(60), DispatcherPriority.Normal, (_, _) => { _changedTimer!.Stop(); Changed?.Invoke(); }, d);
            _changedTimer.Stop(); _changedTimer.Start();
        });
    }

    static readonly object WriteGate = new();
    static long _saveRevision, _writtenRevision;

    /// <summary>Сохранить сразу (при выходе из программы).</summary>
    public static void SaveNow()
    {
        var revision = Interlocked.Increment(ref _saveRevision);
        try { Write(revision, JsonSerializer.SerializeToUtf8Bytes(_d, Opts)); }
        catch (Exception ex) { Paths.Log(ex, "library save"); }
    }

    /// <summary>
    /// Обычное сохранение: снимок данных делается в UI-потоке (данные меняются только в нём),
    /// а запись на диск — в фоне, чтобы большая библиотека не подвешивала интерфейс.
    /// </summary>
    static void SaveInBackground()
    {
        var revision = Interlocked.Increment(ref _saveRevision);
        byte[] bytes;
        try { bytes = JsonSerializer.SerializeToUtf8Bytes(_d, Opts); }
        catch (Exception ex) { Paths.Log(ex, "library save"); return; }
        Task.Run(() => { try { Write(revision, bytes); } catch (Exception ex) { Paths.Log(ex, "library save"); } });
    }

    static void Write(long revision, byte[] bytes)
    {
        lock (WriteGate)
        {
            // Потоки записи могут завершаться в ином порядке, чем снимки сделаны в UI-потоке.
            if (revision <= _writtenRevision) return;
            var tmp = Paths.LibraryFile + ".tmp";
            File.WriteAllBytes(tmp, bytes);
            File.Move(tmp, Paths.LibraryFile, true);
            _writtenRevision = revision;
        }
    }

    public static Track? Get(string? id) => id is not null && ById.TryGetValue(id, out var t) ? t : null;
    public static bool Contains(string path) => ByPath.Contains(Path.GetFullPath(path));

    // ---------------- Добавление ----------------

    /// <summary>Добавляет файлы (теги и обложки читаются в фоне). Возвращает число добавленных песен.</summary>
    public static async Task<int> AddFilesAsync(IEnumerable<string> files, IProgress<(int Done, int Total)>? progress = null)
    {
        var list = files.Where(f => Paths.IsAudio(f)).Select(f => { try { return Path.GetFullPath(f); } catch { return f; } })
            .Distinct(StringComparer.OrdinalIgnoreCase).Where(f => !ByPath.Contains(f) && File.Exists(f)).ToList();
        if (list.Count == 0) return 0;
        var added = new List<Track>();
        var done = 0;
        await Task.Run(() =>
        {
            Parallel.ForEach(list, new ParallelOptions { MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount / 2, 1, 4) }, f =>
            {
                var t = ReadTrack(f);
                lock (added) { if (t is not null) added.Add(t); }
                var n = Interlocked.Increment(ref done);
                if (n % 5 == 0 || n == list.Count) progress?.Report((n, list.Count));
            });
        });
        // Порядок добавления — как у файлов
        var order = list.Select((p, i) => (p, i)).ToDictionary(x => x.p, x => x.i, StringComparer.OrdinalIgnoreCase);
        var now = DateTime.Now;
        var imported = 0;
        foreach (var t in added.OrderBy(t => order[t.Path]))
        {
            if (ByPath.Contains(t.Path))
            {
                // Другой импорт уже добавил песню. Удаляем только обложку этой копии.
                try { File.Delete(t.CoverFile); }
                catch (Exception ex) { Paths.Log(ex, "discard duplicate import cover"); }
                continue;
            }
            t.Added = now; now = now.AddMilliseconds(-1);
            _d.Tracks.Add(t);
            ById[t.Id] = t; ByPath.Add(t.Path);
            _d.Deleted.RemoveAll(x => string.Equals(x.Path, t.Path, StringComparison.OrdinalIgnoreCase));
            imported++;
        }
        if (imported > 0) Touch();
        return imported;
    }

    static readonly Regex SiteJunk = new(@"\s*[\(\[\{|]?\s*(www\.)?[\p{L}0-9-]+\.(ru|net|com|org|me|cc|fm|su|biz|info|pro|io|club|top|site|online)\s*[\)\]\}]?\s*$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>Адрес сайта в скобках в начале строки: «[muzmo.ru] Radiohead».</summary>
    static readonly Regex LeadJunk = new(@"^\s*[\(\[\{]\s*(www\.)?[\p{L}0-9-]+\.(ru|net|com|org|me|cc|fm|su|biz|info|pro|io|club|top|site|online)\s*[\)\]\}]\s*", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    static string Clean(string s)
    {
        s = (s ?? "").Trim();
        s = LeadJunk.Replace(s, "");
        for (var i = 0; i < 2; i++) s = SiteJunk.Replace(s, "").Trim(' ', '-', '_', '|');
        return s.Trim();
    }

    /// <summary>Чтение тегов (TagLib#), длительности и обложки.</summary>
    public static Track? ReadTrack(string path)
    {
        var t = new Track { Path = path };
        try { t.Size = new FileInfo(path).Length; } catch { return null; }
        TagLib.File? tf = null;
        try
        {
            tf = TagLib.File.Create(path);
            var tag = tf.Tag;
            t.Title = Clean(tag.Title ?? "");
            t.Artist = Clean(string.Join(", ", (tag.Performers ?? []).Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p.Trim())));
            t.AlbumArtist = Clean(string.Join(", ", (tag.AlbumArtists ?? []).Where(p => !string.IsNullOrWhiteSpace(p))));
            t.Album = Clean(tag.Album ?? "");
            t.Genre = string.Join(", ", tag.Genres ?? []);
            t.Year = (int)tag.Year;
            t.TrackNo = (int)tag.Track;
            if (tf.Properties is { } p)
            {
                t.Duration = p.Duration.TotalSeconds;
                t.Bitrate = p.AudioBitrate;
                t.SampleRate = p.AudioSampleRate;
                t.Channels = p.AudioChannels;
            }
        }
        catch { }

        RepairText(t);

        if (t.Duration <= 0)
        {
            try
            {
                using var r = AudioEngine.CreateReader(path);
                t.Duration = r.TotalTime.TotalSeconds;
            }
            catch
            {
                // Ни теги, ни декодер не узнали файл — это не музыка (например, документ с чужим расширением)
                if (tf is null) return null;
            }
        }
        t.HasCover = Covers.Extract(tf, path, t.CoverFile);
        tf?.Dispose();
        return t;
    }

    /// <summary>Исполнитель и название из имени файла «Исполнитель - Название».</summary>
    static (string Artist, string Title) NameParts(string path)
    {
        var name = Clean(Path.GetFileNameWithoutExtension(path).Replace('_', ' '));
        var parts = name.Split([" - ", " – ", " — "], 2, StringSplitOptions.TrimEntries);
        return parts.Length == 2 ? (parts[0], parts[1]) : ("", name);
    }

    /// <summary>Исправить кракозябры в тегах и заполнить пустые поля из имени файла.</summary>
    static bool RepairText(Track t)
    {
        var (na, nt) = NameParts(t.Path);
        // Имя файла берём вместо испорченного тега, только если в нём есть русские буквы (иначе восстанавливаем тег)
        bool Good(string s) => s.Length > 0 && !TagText.IsBroken(s) && TagText.HasCyrillic(s);
        var before = (t.Title, t.Artist, t.Album, t.AlbumArtist);
        // «[muzmo.ru] Radiohead» → «Radiohead»; «Неизвестен» и т.п. — исполнитель не указан
        t.Title = LeadJunk.Replace(t.Title ?? "", "");
        t.Artist = LeadJunk.Replace(t.Artist ?? "", "");
        if (IsPlaceholderArtist(t.Artist)) t.Artist = "";
        if (TagText.IsBroken(t.Title)) t.Title = Good(nt) ? nt : TagText.Fix(t.Title);
        if (TagText.IsBroken(t.Artist)) t.Artist = Good(na) ? na : TagText.Fix(t.Artist);
        if (TagText.IsBroken(t.Album)) t.Album = TagText.Fix(t.Album);
        if (TagText.IsBroken(t.AlbumArtist)) t.AlbumArtist = TagText.Fix(t.AlbumArtist);
        if (string.IsNullOrWhiteSpace(t.Artist) && na.Length > 0) t.Artist = na;
        if (string.IsNullOrWhiteSpace(t.Title)) t.Title = nt.Length > 0 ? nt : Path.GetFileNameWithoutExtension(t.Path);
        return before != (t.Title, t.Artist, t.Album, t.AlbumArtist);
    }

    /// <summary>Перечитать теги и обложку уже добавленной песни.</summary>
    public static async Task RereadAsync(Track t)
    {
        var fresh = await Task.Run(() => File.Exists(t.Path) ? ReadTrack(t.Path) : null);
        if (fresh is null) return;
        try { if (File.Exists(fresh.CoverFile)) File.Copy(fresh.CoverFile, t.CoverFile, true); File.Delete(fresh.CoverFile); } catch { }
        t.Title = fresh.Title; t.Artist = fresh.Artist; t.Album = fresh.Album; t.AlbumArtist = fresh.AlbumArtist;
        t.Genre = fresh.Genre; t.Year = fresh.Year; t.TrackNo = fresh.TrackNo; t.Duration = fresh.Duration;
        t.Bitrate = fresh.Bitrate; t.SampleRate = fresh.SampleRate; t.Size = fresh.Size; t.HasCover = fresh.HasCover;
        t.InvalidateCover(); t.RefreshText();
        Touch();
    }

    // ---------------- Удаление ----------------

    public static void Remove(IEnumerable<Track> tracks, bool fromDevice)
    {
        foreach (var t in tracks.ToList())
        {
            _d.Tracks.Remove(t);
            ById.Remove(t.Id); ByPath.Remove(t.Path);
            _d.Recent.Remove(t.Id);
            foreach (var p in _d.Playlists) p.Tracks.Remove(t.Id);
            _d.Deleted.RemoveAll(x => string.Equals(x.Path, t.Path, StringComparison.OrdinalIgnoreCase));
            _d.Deleted.Insert(0, new DeletedEntry
            {
                Path = t.Path, Title = t.Title, Artist = t.Artist, Album = t.Album, Duration = t.Duration, FromDevice = fromDevice,
            });
            try { if (File.Exists(t.CoverFile)) File.Delete(t.CoverFile); } catch { }
        }
        Touch();
    }

    public static async Task<bool> RestoreAsync(DeletedEntry e)
    {
        if (!e.Exists) return false;
        var n = await AddFilesAsync([e.Path]);
        _d.Deleted.Remove(e);
        Touch();
        return n > 0 || Contains(e.Path);
    }

    public static void Forget(IEnumerable<DeletedEntry> entries)
    {
        foreach (var e in entries.ToList()) _d.Deleted.Remove(e);
        Touch();
    }

    // ---------------- Состояние песен ----------------

    public static void SetFavorite(Track t, bool fav)
    {
        t.Favorite = fav;
        t.FavoritedAt = fav ? DateTime.Now : null;
        Touch();
    }

    public static void SetHidden(IEnumerable<Track> tracks, bool hidden)
    {
        foreach (var t in tracks) t.Hidden = hidden;
        Touch();
    }

    /// <summary>
    /// Отметить прослушивание. Только сохранение — без перестройки страниц: иначе список песен
    /// пересобирался при каждом включении песни (прыжки прокрутки и подвисания на больших библиотеках).
    /// </summary>
    public static void MarkPlayed(Track t)
    {
        t.PlayCount++;
        t.LastPlayed = DateTime.Now;
        _d.Recent.Remove(t.Id);
        _d.Recent.Insert(0, t.Id);
        if (_d.Recent.Count > 100) _d.Recent.RemoveRange(100, _d.Recent.Count - 100);
        ScheduleSave(false);
    }

    public static List<Track> Recent() => _d.Recent.Select(Get).Where(t => t is { Hidden: false }).Cast<Track>().ToList();
    public static void ClearRecent() { _d.Recent.Clear(); Touch(); }

    public static List<Track> Favorites() => Visible.Where(t => t.Favorite).OrderByDescending(t => t.FavoritedAt ?? DateTime.MinValue).ToList();
    public static List<Track> Hidden() => _d.Tracks.Where(t => t.Hidden).ToList();

    // ---------------- Сортировка и группировка ----------------

    static readonly string[] Articles = ["the ", "a ", "an "];

    public static string SortKey(string s)
    {
        s = (s ?? "").Trim();
        if (Settings.Current.IgnoreArticles)
            foreach (var a in Articles)
                if (s.Length > a.Length && s.StartsWith(a, StringComparison.OrdinalIgnoreCase)) { s = s[a.Length..]; break; }
        return s;
    }

    static readonly StringComparer Cmp = StringComparer.Create(System.Globalization.CultureInfo.GetCultureInfo("ru-RU"), true);

    public static List<Track> Sorted(IEnumerable<Track> tracks, string mode) => mode switch
    {
        "title" => tracks.OrderBy(t => SortKey(t.Title), Cmp).ToList(),
        "artist" => tracks.OrderBy(t => SortKey(t.ArtistText), Cmp).ThenBy(t => t.Album, Cmp).ThenBy(t => t.TrackNo).ThenBy(t => t.Title, Cmp).ToList(),
        "album" => tracks.OrderBy(t => SortKey(t.Album), Cmp).ThenBy(t => t.TrackNo).ThenBy(t => t.Title, Cmp).ToList(),
        "duration" => tracks.OrderByDescending(t => t.Duration).ToList(),
        "title_desc" => tracks.OrderByDescending(t => SortKey(t.Title), Cmp).ToList(),
        "year" => tracks.OrderByDescending(t => t.Year).ThenBy(t => SortKey(t.Album), Cmp).ThenBy(t => t.TrackNo).ToList(),
        "duration_asc" => tracks.OrderBy(t => t.Duration).ToList(),
        "plays" => tracks.OrderByDescending(t => t.PlayCount).ThenByDescending(t => t.LastPlayed ?? DateTime.MinValue).ToList(),
        "recent" => tracks.OrderByDescending(t => t.LastPlayed ?? DateTime.MinValue).ToList(),
        // Порядок добавления: время добавления, при равном — порядок в библиотеке
        "oldest" => tracks.Select((t, i) => (t, i)).OrderBy(x => x.t.Added).ThenBy(x => x.i).Select(x => x.t).ToList(),
        _ => tracks.Select((t, i) => (t, i)).OrderByDescending(x => x.t.Added).ThenByDescending(x => x.i).Select(x => x.t).ToList(),
    };

    // ---------------- Исполнители: одно имя в разных написаниях ----------------

    static int _version;

    /// <summary>
    /// Надёжные разделители нескольких исполнителей: запятая, «;», «feat.», «ft.», «при участии», «/»
    /// (но не внутри коротких названий вроде «AC/DC»). «feat» ищется целым словом — раньше «Feather» разрезалось на «her».
    /// </summary>
    static readonly Regex StrongSep = new(@"\s*(?:,|;|(?<!\b\w{1,2})/|/(?!\w{1,2}\b)|\bfeat\b\.?|\bft\b\.?|\bfeaturing\b|\bпри\s+участии\b|\bп\.\s?у\.)\s*", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    /// <summary>Разделители, которые бывают и внутри названия группы («Angus &amp; Julia Stone», «She and Him»).</summary>
    static readonly Regex WeakSep = new(@"\s*&\s*|\s+(?:and|и|x|х|×|vs\.?|with|\+)\s+", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static IEnumerable<string> SplitArtists(string artist)
    {
        if (string.IsNullOrWhiteSpace(artist)) yield break;
        foreach (var a in StrongSep.Split(artist))
        {
            var s = Regex.Replace(a, @"\s+", " ").Trim().Trim('(', ')', '[', ']', '-', '–', '—', '.', ' ', '«', '»', '"', '“', '”', '„').Trim();
            if (s.Length > 0 && !IsPlaceholderArtist(s)) yield return s;
        }
    }

    static readonly HashSet<string> Placeholders = new(StringComparer.OrdinalIgnoreCase)
    {
        "неизвестен", "неизвестно", "неизвестный", "неизвестный исполнитель", "неизвестный артист", "без исполнителя", "исполнитель", // не текст интерфейса
        "unknown", "unknown artist", "<unknown>", "[unknown]", "artist", "various", "various artists", "va", "n/a", "-",
    };

    /// <summary>«Неизвестен», «Unknown Artist» и т.п. — исполнитель на самом деле не указан.</summary>
    public static bool IsPlaceholderArtist(string? s) => s is not null && Placeholders.Contains(s.Trim().Trim('.', ' '));

    static readonly Dictionary<char, string> Translit = new()
    {
        ['а'] = "a", ['б'] = "b", ['в'] = "v", ['г'] = "g", ['д'] = "d", ['е'] = "e", ['ё'] = "e", ['ж'] = "zh", ['з'] = "z",
        ['и'] = "i", ['й'] = "i", ['к'] = "k", ['л'] = "l", ['м'] = "m", ['н'] = "n", ['о'] = "o", ['п'] = "p", ['р'] = "r",
        ['с'] = "s", ['т'] = "t", ['у'] = "u", ['ф'] = "f", ['х'] = "h", ['ц'] = "c", ['ч'] = "ch", ['ш'] = "sh", ['щ'] = "sh",
        ['ъ'] = "", ['ы'] = "i", ['ь'] = "", ['э'] = "e", ['ю'] = "iu", ['я'] = "ia", ['і'] = "i", ['ї'] = "i", ['є'] = "e", ['ґ'] = "g",
    };

    /// <summary>Разные латинские записи одного звука сводятся к одной (Morgenshtern / Моргенштерн / MORGENSHTERN).</summary>
    static readonly (string From, string To)[] Fold =
    [
        ("shch", "sh"), ("tsch", "ch"), ("sch", "sh"), ("tch", "ch"), ("kh", "h"), ("ts", "c"), ("tz", "c"),
        ("ph", "f"), ("ck", "k"), ("x", "ks"), ("q", "k"), ("w", "v"), ("y", "i"), ("j", "i"), ("ie", "e"),
    ];

    /// <summary>Слова в начале имени, которые не учитываются: the, by, группа, гр., ансамбль (в уже сведённом виде: by → bi, группа → grupa).</summary>
    static readonly HashSet<string> LeadWords = ["the", "bi", "grupa", "gr", "ansambl"];
    static readonly Regex Brackets = new(@"\([^)]*\)|\[[^\]]*\]|\{[^}]*\}", RegexOptions.Compiled);
    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, string[]> TokenCache = new();

    /// <summary>
    /// Слова имени в «общем» написании: строчные, без ударений и знаков, кириллица переведена в латиницу,
    /// похожие сочетания букв сведены к одному виду, двойные буквы — к одной. «The», «группа» в начале убираются.
    /// </summary>
    static string[] NameTokens(string s, bool dropBrackets) => TokenCache.GetOrAdd((dropBrackets ? "1" : "0") + s, _ =>
    {
        if (dropBrackets) s = Brackets.Replace(s, " ");
        var d = s.ToLowerInvariant().Normalize(System.Text.NormalizationForm.FormD);
        var words = new List<string>();
        var sb = new System.Text.StringBuilder();
        void Flush()
        {
            if (sb.Length == 0) return;
            var w = sb.ToString();
            sb.Clear();
            foreach (var (from, to) in Fold) w = w.Replace(from, to);
            var c = new System.Text.StringBuilder(w.Length);
            foreach (var ch in w) if (c.Length == 0 || c[^1] != ch) c.Append(ch);
            if (c.Length > 0) words.Add(c.ToString());
        }
        foreach (var ch in d)
        {
            if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(ch) == System.Globalization.UnicodeCategory.NonSpacingMark) continue;
            if (Translit.TryGetValue(ch, out var lat)) sb.Append(lat);
            else if (char.IsLetterOrDigit(ch)) sb.Append(ch);
            else if (ch is '\'' or '’' or '`' or '´') continue; // «Fool's» = «Fools»
            else Flush();
        }
        Flush();
        while (words.Count > 1 && LeadWords.Contains(words[0])) words.RemoveAt(0);
        return words.ToArray();
    });

    /// <summary>Ключ исполнителя: одинаковый у «Моргенштерн», «Morgenshtern» и «MORGENSHTERN», у «Kakizaki Yuta» и «yuta kakizaki».</summary>
    public static string ArtistKey(string name) => string.Join(" ", NameTokens(name, true).Order(StringComparer.Ordinal));

    /// <summary>Ключ для поиска и сравнения названий (порядок слов сохраняется).</summary>
    public static string SearchKey(string s, bool dropBrackets = false) => string.Join(" ", NameTokens(s, dropBrackets));

    sealed class ArtistGroup
    {
        public readonly HashSet<string> Keys = [];
        public string[] Tokens = [];
        public readonly Dictionary<string, int> Variants = new(StringComparer.Ordinal);
        public readonly List<Track> Tracks = [];
        public readonly HashSet<Track> Seen = [];
        public void Add(Track t) { if (Seen.Add(t)) Tracks.Add(t); }
    }

    static List<ArtistInfo>? _artists;
    static (int Ver, string Lang, bool Articles) _artistsStamp;

    /// <summary>
    /// Исполнители по тегам песен. Одно имя в разных написаниях (регистр, кириллица/латиница, «The», скобки,
    /// порядок слов, «В. Цой» / «Виктор Цой») считается одним исполнителем.
    /// «A &amp; B», «A и B», «A x B» делятся на двух исполнителей, только если хотя бы один из них встречается отдельно —
    /// так «Nick Cave &amp; The Bad Seeds» остаётся одной группой.
    /// </summary>
    public static List<ArtistInfo> Artists()
    {
        var stamp = (_version, L.Lang, Settings.Current.IgnoreArticles);
        if (_artists is not null && _artistsStamp == stamp) return _artists;

        var tracks = Visible.ToList();
        var split = tracks.Select(t => (T: t, Names: SplitArtists(t.Artist).ToList())).ToList();
        var known = new HashSet<string>(split.SelectMany(x => x.Names).Select(ArtistKey).Where(k => k.Length > 0));

        var groups = new Dictionary<string, ArtistGroup>();
        foreach (var (t, names) in split)
            foreach (var whole in names)
            {
                var parts = WeakSep.Split(whole).Select(p => p.Trim()).Where(p => p.Length > 0).ToList();
                var wholeKey = ArtistKey(whole);
                if (parts.Count < 2 || !parts.Any(p => ArtistKey(p) is { Length: > 0 } k && k != wholeKey && known.Contains(k))) parts = [whole];
                foreach (var name in parts)
                {
                    if (IsPlaceholderArtist(name)) continue;
                    var key = ArtistKey(name);
                    if (key.Length == 0) continue;
                    if (!groups.TryGetValue(key, out var g)) groups[key] = g = new ArtistGroup { Tokens = NameTokens(name, true) };
                    g.Keys.Add(key);
                    g.Variants[name] = g.Variants.GetValueOrDefault(name) + 1;
                    g.Add(t);
                }
            }

        // «В. Цой» → «Виктор Цой» (или «Цой Виктор»), если такой полный вариант один
        static List<string> Without(string[] tokens, string drop)
        {
            var l = tokens.ToList();
            l.Remove(drop);
            l.Sort(StringComparer.Ordinal);
            return l;
        }
        foreach (var g in groups.Values.Where(g => g.Tokens.Length >= 2 && g.Tokens.Count(t => t.Length == 1) == 1).Distinct().ToList())
        {
            var initial = g.Tokens.First(t => t.Length == 1);
            var rest = Without(g.Tokens, initial);
            var to = groups.Values.Where(o => o != g && o.Tokens.Length == g.Tokens.Length && o.Tokens.All(t => t.Length > 1)
                                              && o.Tokens.Any(t => t[0] == initial[0] && Without(o.Tokens, t).SequenceEqual(rest))).Distinct().ToList();
            if (to.Count != 1) continue;
            var target = to[0];
            foreach (var t in g.Tracks) target.Add(t);
            foreach (var k in g.Keys) { target.Keys.Add(k); groups[k] = target; }
        }

        string Display(ArtistGroup g) => BestVariant(g.Variants);

        _artists = groups.Values.Distinct()
            .Select(g =>
            {
                var name = Display(g);
                return new ArtistInfo
                {
                    Name = name, Key = ArtistKey(name), Keys = g.Keys, Tracks = g.Tracks,
                    Aliases = g.Variants.Keys.Where(v => !string.Equals(v, name, StringComparison.OrdinalIgnoreCase))
                        .GroupBy(v => v, StringComparer.OrdinalIgnoreCase).Select(x => x.First()).ToList(),
                };
            })
            .OrderBy(a => SortKey(a.Name), Cmp).ToList();
        _artistsStamp = stamp;
        return _artists;
    }

    /// <summary>Исполнитель песни (первый из указанных) — для «Перейти к исполнителю».</summary>
    public static ArtistInfo? ArtistOf(Track t)
    {
        var first = SplitArtists(t.Artist).FirstOrDefault();
        return (first is null ? null : FindArtist(first)) ?? Artists().FirstOrDefault(a => a.Tracks.Contains(t));
    }

    /// <summary>Самое подходящее написание из встретившихся: чаще всего, с нормальным регистром, на языке интерфейса.</summary>
    static string BestVariant(Dictionary<string, int> variants)
    {
        var ru = !L.IsEnglish;
        return variants
            .OrderByDescending(v => v.Value)
            .ThenByDescending(v => v.Key.Any(char.IsUpper) && v.Key.Any(char.IsLower)) // «Morgenshtern», а не «MORGENSHTERN» или «morgenshtern»
            .ThenByDescending(v => TagText.HasCyrillic(v.Key) == ru) // при равенстве — на языке интерфейса
            .ThenBy(v => v.Key.Length)
            .ThenBy(v => v.Key, StringComparer.Ordinal)
            .First().Key;
    }

    static readonly HashSet<string> AlbumPlaceholders = new(StringComparer.OrdinalIgnoreCase)
    {
        "unknown", "unknown album", "<unknown>", "[unknown]", "no album", "неизвестный альбом", "без альбома", "неизвестен", // не текст интерфейса
    };

    static string AlbumKey(string album) => SearchKey(album) is { Length: > 0 } k ? k : album.Trim().ToLowerInvariant();

    /// <summary>Чей альбом: исполнитель альбома из тегов, иначе первый исполнитель песни (ключом имени).</summary>
    static string OwnerKey(Track t) =>
        !string.IsNullOrWhiteSpace(t.AlbumArtist) && !IsPlaceholderArtist(t.AlbumArtist) ? ArtistKey(t.AlbumArtist)
        : SplitArtists(t.Artist).FirstOrDefault() is { } a ? ArtistKey(a) : "";

    static List<AlbumInfo>? _albums;
    static (int Ver, string Lang, bool Articles) _albumsStamp;

    /// <summary>
    /// Альбомы — строго по полю «Альбом» в тегах песен: в альбом попадают только песни, у которых он указан.
    /// Одно название в разных написаниях (регистр, кириллица/латиница, знаки) — один альбом;
    /// приписки в скобках различаются («X» и «X (Live)» — разные альбомы).
    /// Одноимённые альбомы разных исполнителей («Greatest Hits») — разные карточки; сборник разных исполнителей
    /// (песни лежат в одной папке или у них общий «исполнитель альбома») — одна карточка.
    /// </summary>
    public static List<AlbumInfo> Albums()
    {
        var stamp = (_version, L.Lang, Settings.Current.IgnoreArticles);
        if (_albums is not null && _albumsStamp == stamp) return _albums;
        var artistNames = new Dictionary<string, string>();
        foreach (var a in Artists()) foreach (var k in a.Keys) artistNames.TryAdd(k, a.Name);

        var result = new List<AlbumInfo>();
        foreach (var byName in Visible.Where(t => !string.IsNullOrWhiteSpace(t.Album) && !AlbumPlaceholders.Contains(t.Album.Trim()))
                                      .GroupBy(t => AlbumKey(t.Album)))
        {
            // Части по исполнителю, затем объединяем те, что лежат в одной папке (сборник)
            var parts = byName.GroupBy(OwnerKey).Select(g => (Owners: new HashSet<string> { g.Key }, Tracks: g.ToList())).ToList();
            for (var merged = true; merged && parts.Count > 1;)
            {
                merged = false;
                for (var i = 0; i < parts.Count && !merged; i++)
                    for (var j = i + 1; j < parts.Count && !merged; j++)
                    {
                        var folders = parts[i].Tracks.Select(t => t.Folder).ToHashSet(StringComparer.OrdinalIgnoreCase);
                        var sameFolder = parts[j].Tracks.Any(t => folders.Contains(t.Folder));
                        var noOwner = parts[i].Owners.Contains("") || parts[j].Owners.Contains("");
                        if (!sameFolder && !(noOwner && parts.Count == 2)) continue;
                        parts[i].Owners.UnionWith(parts[j].Owners);
                        parts[i].Tracks.AddRange(parts[j].Tracks);
                        parts.RemoveAt(j);
                        merged = true;
                    }
            }
            foreach (var (owners, tracks) in parts)
            {
                var names = new Dictionary<string, int>(StringComparer.Ordinal);
                foreach (var t in tracks) { var n = t.Album.Trim(); names[n] = names.GetValueOrDefault(n) + 1; }
                var real = owners.Where(o => o.Length > 0).ToList();
                string artist;
                if (real.Count == 1) artist = artistNames.GetValueOrDefault(real[0]) ?? tracks.Select(t => string.IsNullOrWhiteSpace(t.AlbumArtist) ? t.Artist : t.AlbumArtist).First();
                else if (tracks.FirstOrDefault(t => !string.IsNullOrWhiteSpace(t.AlbumArtist))?.AlbumArtist is { } aa) artist = aa;
                else artist = real.Count == 0 ? L.T("Неизвестный исполнитель") : L.T("Разные исполнители");
                result.Add(new AlbumInfo
                {
                    Name = BestVariant(names), Artist = artist,
                    Key = byName.Key + "|" + string.Join(",", owners.Order(StringComparer.Ordinal)),
                    Tracks = tracks.OrderBy(t => t.TrackNo == 0 ? 999 : t.TrackNo).ThenBy(t => t.Title, Cmp).ToList(),
                });
            }
        }
        _albums = result.OrderBy(a => SortKey(a.Name), Cmp).ToList();
        _albumsStamp = stamp;
        return _albums;
    }

    /// <summary>Тот же альбом в свежем списке (после изменений библиотеки).</summary>
    public static AlbumInfo? FindAlbum(AlbumInfo a) =>
        Albums().FirstOrDefault(x => x.Key == a.Key) ?? Albums().FirstOrDefault(x => x.Tracks.Intersect(a.Tracks).Any());

    /// <summary>Альбом песни — для «Перейти к альбому».</summary>
    public static AlbumInfo? AlbumOf(Track t) => Albums().FirstOrDefault(a => a.Tracks.Contains(t));

    /// <summary>Исполнитель по имени в любом написании («Моргенштерн» найдёт и «MORGENSHTERN»).</summary>
    public static ArtistInfo? FindArtist(string name)
    {
        var key = ArtistKey(name ?? "");
        return key.Length == 0 ? null : Artists().FirstOrDefault(a => a.Keys.Contains(key));
    }

    /// <summary>
    /// Поиск песен по названию, исполнителю, альбому и имени файла. Кириллица и латиница взаимозаменяемы:
    /// «моргенштерн» находит и «MORGENSHTERN», «cvetok» — «Цветок».
    /// </summary>
    public static List<Track> Search(string q)
    {
        q = q.Trim();
        if (q.Length == 0) return [];
        var qk = SearchKey(q);
        if (qk.Length < 3) qk = "";
        bool Match(Track t) =>
            t.Title.Contains(q, StringComparison.OrdinalIgnoreCase) || t.Artist.Contains(q, StringComparison.OrdinalIgnoreCase)
            || t.Album.Contains(q, StringComparison.OrdinalIgnoreCase) || t.FileName.Contains(q, StringComparison.OrdinalIgnoreCase)
            || (qk.Length > 0 && (SearchKey(t.Title).Contains(qk, StringComparison.Ordinal) || SearchKey(t.Artist).Contains(qk, StringComparison.Ordinal)));
        return Visible.Where(Match)
            .OrderByDescending(t => t.Title.StartsWith(q, StringComparison.OrdinalIgnoreCase)).ThenByDescending(t => t.PlayCount).ToList();
    }

    // ---------------- Плейлисты ----------------

    public static Playlist CreatePlaylist(string name)
    {
        var p = new Playlist { Name = name.Trim() };
        _d.Playlists.Add(p);
        Touch();
        return p;
    }

    public static void RenamePlaylist(Playlist p, string name) { p.Name = name.Trim(); Touch(); }

    public static void DeletePlaylist(Playlist p)
    {
        _d.Playlists.Remove(p);
        try { if (p.Cover is not null && File.Exists(p.Cover)) File.Delete(p.Cover); } catch { }
        Touch();
    }

    public static int AddToPlaylist(Playlist p, IEnumerable<Track> tracks)
    {
        var n = 0;
        foreach (var t in tracks)
            if (!p.Tracks.Contains(t.Id)) { p.Tracks.Add(t.Id); n++; }
        Touch();
        return n;
    }

    public static void RemoveFromPlaylist(Playlist p, IEnumerable<Track> tracks)
    {
        foreach (var t in tracks) p.Tracks.Remove(t.Id);
        Touch();
    }

    public static void MoveInPlaylist(Playlist p, IList<string> ids, int insertIndex)
    {
        // Индекс от TrackList относится к видимым строкам. Скрытые оставляем на своих местах.
        var slots = Enumerable.Range(0, p.Tracks.Count).Where(i => Get(p.Tracks[i]) is { Hidden: false }).ToList();
        var visible = slots.Select(i => p.Tracks[i]).ToList();
        var selected = ids.ToHashSet();
        var moving = visible.Where(selected.Contains).ToList();
        if (moving.Count == 0) return;
        var at = visible.Take(insertIndex).Count(id => !selected.Contains(id));
        visible.RemoveAll(selected.Contains);
        visible.InsertRange(at, moving);
        for (var i = 0; i < slots.Count; i++) p.Tracks[slots[i]] = visible[i];
        Touch();
    }

    public static List<Track> PlaylistTracks(Playlist p) => p.Tracks.Select(Get).Where(t => t is { Hidden: false }).Cast<Track>().ToList();

    public static void SetPlaylistCover(Playlist p, string image)
    {
        var target = Path.Combine(Paths.PlaylistCovers, p.Id + "_" + DateTime.Now.Ticks + ".jpg");
        if (!Covers.SaveFromFile(image, target, 700)) return;
        try { if (p.Cover is not null && File.Exists(p.Cover)) File.Delete(p.Cover); } catch { }
        p.Cover = target;
        Touch();
    }

    // ---------------- Дубликаты ----------------

    /// <summary>
    /// Группы повторяющихся песен: одинаковые название и исполнитель (в любом написании — «Цветок» / «Cvetok»,
    /// «Моргенштерн» / «MORGENSHTERN») и почти равная длительность (или один и тот же файл).
    /// </summary>
    public static List<List<Track>> Duplicates()
    {
        var groups = new List<List<Track>>();
        static string TitleKey(Track t) => SearchKey(t.Title) is { Length: > 0 } k ? k : t.Title.Trim().ToLowerInvariant();
        foreach (var g in _d.Tracks.GroupBy(t => TitleKey(t) + "|" + ArtistKey(t.Artist)))
        {
            var items = g.OrderByDescending(t => t.Bitrate).ThenBy(t => t.Added).ToList();
            while (items.Count > 1)
            {
                var first = items[0];
                var same = items.Where(t => Math.Abs(t.Duration - first.Duration) <= 3 || t.Duration == 0 || first.Duration == 0).ToList();
                if (same.Count > 1) groups.Add(same);
                items = items.Except(same).ToList();
            }
        }
        return groups;
    }

    public static IEnumerable<Track> RandomOrder(IEnumerable<Track> src) => src.OrderBy(_ => Random.Shared.Next());
}
