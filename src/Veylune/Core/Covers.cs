namespace Veylune.Core;

/// <summary>Обложки: извлечение из тегов файла (или cover.jpg в папке), кэш на диске, загрузка.</summary>
public static class Covers
{
    static readonly string[] FolderImages = ["cover.jpg", "cover.png", "folder.jpg", "folder.png", "front.jpg", "front.png", "album.jpg", "albumart.jpg"];

    public static ImageSource? Load(string file, int decodeWidth)
    {
        try
        {
            if (!File.Exists(file)) return null;
            var bmp = new BitmapImage();
            using var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.DecodePixelWidth = decodeWidth;
            bmp.StreamSource = fs;
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }
        catch { return null; }
    }

    public static ImageSource? LoadAny(string file, int decodeWidth) => Load(file, decodeWidth);

    /// <summary>Сохраняет картинку (байты из тега) уменьшенной копией JPEG в кэш.</summary>
    public static bool Save(byte[] data, string target, int max = 640)
    {
        try
        {
            using var ms = new MemoryStream(data);
            var dec = BitmapDecoder.Create(ms, BitmapCreateOptions.PreservePixelFormat | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad);
            BitmapSource frame = dec.Frames[0];
            if (frame.PixelWidth < 8 || frame.PixelHeight < 8) return false;
            var scale = Math.Min(1.0, (double)max / Math.Max(frame.PixelWidth, frame.PixelHeight));
            if (scale < 1) frame = new TransformedBitmap(frame, new ScaleTransform(scale, scale));
            if (frame.Format != PixelFormats.Bgr32 && frame.Format != PixelFormats.Bgra32 && frame.Format != PixelFormats.Pbgra32)
                frame = new FormatConvertedBitmap(frame, PixelFormats.Bgr32, null, 0);
            var enc = new JpegBitmapEncoder { QualityLevel = 90 };
            enc.Frames.Add(BitmapFrame.Create(frame));
            using var fs = File.Create(target);
            enc.Save(fs);
            return true;
        }
        catch { return false; }
    }

    public static bool SaveFromFile(string image, string target, int max = 640)
    {
        try { return Save(File.ReadAllBytes(image), target, max); } catch { return false; }
    }

    /// <summary>Ищет обложку: картинка в тегах → картинка в папке песни.</summary>
    public static bool Extract(TagLib.File? tf, string audioPath, string target)
    {
        try
        {
            var pics = tf?.Tag.Pictures;
            if (pics is { Length: > 0 })
            {
                var pic = pics.FirstOrDefault(p => p.Type == TagLib.PictureType.FrontCover) ?? pics[0];
                if (pic.Data?.Data is { Length: > 0 } bytes && Save(bytes, target)) return true;
            }
        }
        catch { }
        try
        {
            var dir = Path.GetDirectoryName(audioPath);
            if (dir is null) return false;
            foreach (var name in FolderImages)
            {
                var f = Path.Combine(dir, name);
                if (File.Exists(f) && SaveFromFile(f, target)) return true;
            }
        }
        catch { }
        return false;
    }
}

/// <summary>
/// Фоновая загрузка миниатюр обложек: два своих потока (не пул потоков — он нужен звуку), сначала то, что
/// запрошено последним (видимые строки), и не больше <see cref="Max"/> миниатюр в памяти.
/// </summary>
public static class ThumbLoader
{
    const int Max = 800, MaxPending = 300;
    static readonly LinkedList<Track> Pending = new();
    static readonly object Gate = new();
    static readonly SemaphoreSlim Signal = new(0);
    static readonly LinkedList<Track> Lru = new();
    static readonly Dictionary<Track, LinkedListNode<Track>> Nodes = new();

    static ThumbLoader()
    {
        for (var i = 0; i < 2; i++)
            new Thread(Work) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "Veylune covers" }.Start();
    }

    public static void Request(Track t)
    {
        lock (Gate)
        {
            Pending.AddFirst(t);
            // Слишком старые запросы (строки давно прокручены) выбрасываем
            while (Pending.Count > MaxPending) { var last = Pending.Last!.Value; Pending.RemoveLast(); Application.Current?.Dispatcher.BeginInvoke(last.DropThumb); }
        }
        Signal.Release();
    }

    static void Work()
    {
        while (true)
        {
            Signal.Wait();
            Track? t;
            lock (Gate)
            {
                if (Pending.Count == 0) continue;
                t = Pending.First!.Value;
                Pending.RemoveFirst();
            }
            var img = Covers.Load(t.CoverFile, 128);
            Application.Current?.Dispatcher.BeginInvoke(() => t.SetThumb(img), DispatcherPriority.Background);
        }
    }

    /// <summary>Миниатюра показана — отмечаем как недавно нужную; лишние старые выгружаем (UI-поток).</summary>
    public static void Used(Track t)
    {
        if (Nodes.TryGetValue(t, out var n)) { Lru.Remove(n); Lru.AddFirst(n); return; }
        Nodes[t] = Lru.AddFirst(t);
        while (Lru.Count > Max)
        {
            var old = Lru.Last!.Value;
            Lru.RemoveLast();
            Nodes.Remove(old);
            old.DropThumb();
        }
    }
}
