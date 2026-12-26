using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;

namespace Veylune.UI;

/// <summary>
/// Передача музыки с телефона по Wi‑Fi: на ПК запускается маленький веб-сервер в домашней сети,
/// телефон открывает страницу по QR-коду и отправляет файлы прямо из браузера (приложения не нужны).
/// </summary>
public sealed class WifiTransfer
{
    TcpListener? _listener;
    CancellationTokenSource? _cts;
    public string Url { get; private set; } = "";
    public string Token { get; } = Guid.NewGuid().ToString("N")[..6];
    public bool Running => _listener is not null;
    public string Folder => Paths.Ensure(Path.Combine(Paths.ImportedMusic, "Wi-Fi"));
    /// <summary>Принятые файлы уже добавляются в библиотеку (см. ImportPage.Hook).</summary>
    public bool Hooked { get; set; }

    /// <summary>Файл принят (вызывается в UI-потоке).</summary>
    public event Action<string>? Received;
    public event Action<string, double>? Progress;

    public static WifiTransfer? Active { get; private set; }

    public void Start()
    {
        var ip = LocalIp() ?? throw new InvalidOperationException(L.T("Компьютер не подключён к локальной сети (Wi‑Fi или кабель)"));
        for (var port = 8765; port < 8800; port++)
        {
            try
            {
                var l = new TcpListener(IPAddress.Any, port);
                l.Start();
                _listener = l;
                Url = $"http://{ip}:{port}/{Token}";
                break;
            }
            catch (SocketException) { }
        }
        if (_listener is null) throw new InvalidOperationException(L.T("Не удалось открыть сетевой порт"));
        _cts = new CancellationTokenSource();
        var token = _cts.Token;
        Active = this;
        _ = Task.Run(() => Loop(token));
    }

    public void Stop()
    {
        _cts?.Cancel();
        try { _listener?.Stop(); } catch { }
        _listener = null;
        if (Active == this) Active = null;
    }

    public static string? LocalIp()
    {
        try
        {
            var best = NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType is not (NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel)
                            && !n.Description.Contains("Virtual", StringComparison.OrdinalIgnoreCase) && !n.Description.Contains("Hyper-V", StringComparison.OrdinalIgnoreCase)
                            && !n.Description.Contains("VPN", StringComparison.OrdinalIgnoreCase))
                .Select(n => (n, p: n.GetIPProperties()))
                .Where(x => x.p.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any)))
                .OrderByDescending(x => x.n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211)
                .SelectMany(x => x.p.UnicastAddresses)
                .FirstOrDefault(a => a.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a.Address));
            return best?.Address.ToString();
        }
        catch { return null; }
    }

    async Task Loop(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested && _listener is { } l)
        {
            TcpClient client;
            try { client = await l.AcceptTcpClientAsync(ct); } catch { break; }
            _ = Task.Run(() => Handle(client, ct));
        }
    }

    static async Task<string?> ReadHeaders(NetworkStream s, CancellationToken ct)
    {
        var buf = new List<byte>(1024);
        var one = new byte[1];
        while (buf.Count < 16384)
        {
            var n = await s.ReadAsync(one, ct);
            if (n == 0) return null;
            buf.Add(one[0]);
            var c = buf.Count;
            if (c >= 4 && buf[c - 4] == '\r' && buf[c - 3] == '\n' && buf[c - 2] == '\r' && buf[c - 1] == '\n')
                return Encoding.UTF8.GetString(buf.ToArray());
        }
        return null;
    }

    async Task Handle(TcpClient client, CancellationToken ct)
    {
        using var conn = client;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        ct = timeout.Token;
        timeout.CancelAfter(TimeSpan.FromMinutes(1));
        string? pending = null;
        try
        {
            using var s = client.GetStream();
            var head = await ReadHeaders(s, ct);
            if (head is null) return;
            var lines = head.Split("\r\n");
            var parts = lines[0].Split(' ');
            if (parts.Length < 2) return;
            var method = parts[0];
            var target = parts[1];
            long len = 0;
            foreach (var h in lines.Skip(1))
                if (h.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase)) long.TryParse(h[15..].Trim(), out len);

            var path = target.Split('?')[0].TrimEnd('/');
            var query = target.Contains('?') ? target[(target.IndexOf('?') + 1)..] : "";
            if (method == "GET" && path == "/" + Token)
            {
                await Send(s, 200, "text/html; charset=utf-8", Encoding.UTF8.GetBytes(Page()), ct);
            }
            else if (method == "POST" && path == "/" + Token + "/upload")
            {
                var name = "";
                foreach (var kv in query.Split('&'))
                    if (kv.StartsWith("name=")) name = Uri.UnescapeDataString(kv[5..].Replace('+', ' '));
                name = string.Concat(Path.GetFileName(name).Split(Path.GetInvalidFileNameChars()));
                if (name.Length == 0 || !Paths.IsAudio(name) || len <= 0 || len > 2L * 1024 * 1024 * 1024)
                {
                    await Send(s, 400, "text/plain", "bad file"u8.ToArray(), ct);
                    return;
                }
                var folder = Folder;
                var tmp = Path.Combine(folder, $"{Guid.NewGuid():N}.part");
                await using (var fs = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, true))
                {
                    pending = tmp;
                    var buffer = new byte[1 << 16];
                    long done = 0; var lastReport = 0.0;
                    while (done < len)
                    {
                        timeout.CancelAfter(TimeSpan.FromMinutes(1));
                        var n = await s.ReadAsync(buffer.AsMemory(0, (int)Math.Min(buffer.Length, len - done)), ct);
                        if (n == 0) return;
                        await fs.WriteAsync(buffer.AsMemory(0, n), ct);
                        done += n;
                        var pr = (double)done / len;
                        if (pr - lastReport > 0.05) { lastReport = pr; _ = Application.Current.Dispatcher.BeginInvoke(() => Progress?.Invoke(name, pr)); }
                    }
                }
                ct.ThrowIfCancellationRequested();
                var file = CommitUpload(tmp, Path.Combine(folder, name));
                pending = null;
                _ = Application.Current.Dispatcher.BeginInvoke(() => Received?.Invoke(file));
                await Send(s, 200, "application/json", "{\"ok\":true}"u8.ToArray(), ct);
            }
            else await Send(s, 404, "text/plain", "Not found"u8.ToArray(), ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (Exception ex) { Paths.Log(ex, "Wi-Fi transfer"); }
        finally
        {
            if (pending is not null)
                try { File.Delete(pending); } catch (Exception ex) { Paths.Log(ex, "Wi-Fi cleanup"); }
        }
    }

    static string CommitUpload(string tmp, string file)
    {
        var dir = Path.GetDirectoryName(file)!; var n = Path.GetFileNameWithoutExtension(file); var e = Path.GetExtension(file);
        for (var i = 1; ; i++)
        {
            var candidate = i == 1 ? file : Path.Combine(dir, $"{n} ({i}){e}");
            try { File.Move(tmp, candidate); return candidate; }
            catch (IOException) when (File.Exists(candidate) || Directory.Exists(candidate)) { }
        }
    }

    static async Task Send(NetworkStream s, int code, string type, byte[] body, CancellationToken ct)
    {
        var head = $"HTTP/1.1 {code} {(code == 200 ? "OK" : "Error")}\r\nContent-Type: {type}\r\nContent-Length: {body.Length}\r\nConnection: close\r\nCache-Control: no-store\r\n\r\n";
        await s.WriteAsync(Encoding.ASCII.GetBytes(head), ct);
        await s.WriteAsync(body, ct);
    }

    string Page()
    {
        var a = Theme.Current.Accent; var a2 = Theme.Current.Accent2;
        string hex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";
        var t = (string ru) => WebUtility.HtmlEncode(L.T(ru));
        return $$$"""
<!doctype html><html lang="{{{L.Lang}}}"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<title>Veylune</title><style>
:root{--a:{{{hex(a)}}};--b:{{{hex(a2)}}}}
*{box-sizing:border-box}body{margin:0;font-family:system-ui,-apple-system,Segoe UI,Roboto,sans-serif;background:#100e18;color:#f2f0fa;padding:22px 16px 40px}
h1{margin:6px 0 2px;font-size:28px}h1 span{background:linear-gradient(90deg,var(--a),var(--b));-webkit-background-clip:text;color:transparent}
p{color:#a9a3bf;margin:6px 0 18px;line-height:1.45}
label.pick{display:block;text-align:center;padding:18px;border-radius:18px;background:linear-gradient(135deg,var(--a),var(--b));color:#fff;font-weight:600;font-size:17px}
input{display:none}.item{background:#1d1a29;border:1px solid #2b2740;border-radius:14px;padding:12px 14px;margin-top:10px}
.n{font-size:14px;overflow:hidden;text-overflow:ellipsis;white-space:nowrap}.bar{height:5px;border-radius:3px;background:#2b2740;margin-top:8px;overflow:hidden}
.bar i{display:block;height:100%;width:0;background:linear-gradient(90deg,var(--a),var(--b));transition:width .2s}.s{font-size:12px;color:#a9a3bf;margin-top:6px}
.ok .s{color:#7ee2a8}.err .s{color:#ff8a8a}</style></head><body>
<h1>Vey<span>lune</span></h1><p>{{{t("Выберите песни на телефоне — они сразу появятся в программе на компьютере.")}}}</p>
<label class="pick">{{{t("Выбрать музыку")}}}<input id="f" type="file" multiple accept="audio/*,.mp3,.m4a,.aac,.flac,.wav,.ogg,.opus,.wma,.aiff"></label>
<div id="list"></div>
<script>
const f=document.getElementById('f'),list=document.getElementById('list');let q=[],busy=false;
f.onchange=()=>{for(const file of f.files){const d=document.createElement('div');d.className='item';d.innerHTML='<div class="n"></div><div class="bar"><i></i></div><div class="s">{{{t("В очереди")}}}</div>';d.querySelector('.n').textContent=file.name;list.prepend(d);q.push({file,d});}f.value='';next();};
function next(){if(busy||!q.length)return;busy=true;const {file,d}=q.shift();const x=new XMLHttpRequest();x.open('POST',location.pathname.replace(/\/$/,'')+'/upload?name='+encodeURIComponent(file.name));
x.upload.onprogress=e=>{if(e.lengthComputable){d.querySelector('i').style.width=(e.loaded/e.total*100)+'%';d.querySelector('.s').textContent=Math.round(e.loaded/e.total*100)+'%';}};
x.onload=()=>{d.classList.add(x.status==200?'ok':'err');d.querySelector('.s').textContent=x.status==200?'{{{t("Готово ✓")}}}':'{{{t("Ошибка")}}}';busy=false;next();};
x.onerror=()=>{d.classList.add('err');d.querySelector('.s').textContent='{{{t("Ошибка соединения")}}}';busy=false;next();};x.send(file);}
</script></body></html>
""";
    }

    public static ImageSource Qr(string text)
    {
        using var gen = new QRCoder.QRCodeGenerator();
        using var data = gen.CreateQrCode(text, QRCoder.QRCodeGenerator.ECCLevel.M);
        var png = new QRCoder.PngByteQRCode(data).GetGraphic(12, [20, 18, 30], [255, 255, 255]);
        var bmp = new BitmapImage();
        bmp.BeginInit();
        bmp.CacheOption = BitmapCacheOption.OnLoad;
        bmp.StreamSource = new MemoryStream(png);
        bmp.EndInit();
        bmp.Freeze();
        return bmp;
    }
}

/// <summary>
/// Телефон по USB-кабелю (режим «Передача файлов», MTP): устройство находится через оболочку Windows,
/// музыка ищется автоматически и копируется в «Музыка\Veylune\&lt;телефон&gt;».
/// </summary>
public static class PhoneUsb
{
    public sealed record Device(string Name, string Kind, object Item, string? DrivePath);

    static Task<T> Sta<T>(Func<T> work)
    {
        var tcs = new TaskCompletionSource<T>();
        var th = new Thread(() => { try { tcs.SetResult(work()); } catch (Exception ex) { tcs.SetException(ex); } }) { IsBackground = true };
        th.SetApartmentState(ApartmentState.STA);
        th.Start();
        return tcs.Task;
    }

    static dynamic ShellApp() => Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")!)!;

    /// <summary>Подключённые телефоны/плееры (MTP) и съёмные диски (флешки, карты памяти).</summary>
    public static Task<List<Device>> FindAsync() => Sta(() =>
    {
        var list = new List<Device>();
        dynamic shell = ShellApp();
        dynamic pc = shell.NameSpace(17); // «Этот компьютер»
        foreach (dynamic item in pc.Items())
        {
            string path = item.Path ?? "";
            string name = item.Name ?? "";
            if (path.StartsWith("::") && (bool)item.IsFolder && path.Contains("usb", StringComparison.OrdinalIgnoreCase))
                list.Add(new Device(name, L.T("Телефон / плеер (USB)"), item, null));
        }
        foreach (var d in DriveInfo.GetDrives())
        {
            try
            {
                if (d.DriveType == DriveType.Removable && d.IsReady)
                    list.Add(new Device($"{(string.IsNullOrWhiteSpace(d.VolumeLabel) ? L.T("Съёмный диск") : d.VolumeLabel)} ({d.Name.TrimEnd('\\')})", L.T("Флешка / карта памяти"), d.RootDirectory.FullName, d.RootDirectory.FullName));
            }
            catch { }
        }
        return list;
    });

    static readonly string[] SkipFolders = ["DCIM", "Pictures", "Movies", "Android/data", "Android/obb", ".thumbnails", "Screenshots", "Camera"];

    /// <summary>Поиск музыки на телефоне.</summary>
    public static Task<List<FoundFile>> ScanAsync(Device dev, Action<string> status, CancellationToken ct)
    {
        if (dev.DrivePath is { } root)
            return Task.Run(() => Import.SafeEnum(root, 0, skipShort: true, ct, d => status(d)).ToList(), ct);
        return Sta(() =>
        {
            var res = new List<FoundFile>();
            void Walk(dynamic folder, string rel, int depth)
            {
                if (ct.IsCancellationRequested || depth > 9 || folder is null) return;
                status(rel);
                foreach (dynamic it in folder.Items())
                {
                    if (ct.IsCancellationRequested) return;
                    string name = it.Name ?? "";
                    if ((bool)it.IsFolder)
                    {
                        var sub = rel.Length == 0 ? name : rel + "/" + name;
                        if (SkipFolders.Any(s => sub.EndsWith(s, StringComparison.OrdinalIgnoreCase)) || name.StartsWith('.')) continue;
                        try { Walk(it.GetFolder, sub, depth + 1); } catch { }
                        continue;
                    }
                    string file = name;
                    try { if (it.ExtendedProperty("System.FileName") is string fn && fn.Length > 0) file = fn; } catch { }
                    if (!Paths.IsAudio(file)) continue;
                    long size = 0;
                    try { size = Convert.ToInt64(it.Size); } catch { }
                    if (size > 0 && size < 200_000) continue;
                    res.Add(new FoundFile(dev.Name + "/" + rel + "/" + file, size) { ShellItem = it });
                }
            }
            Walk(((dynamic)dev.Item).GetFolder, "", 0);
            return res;
        });
    }

    /// <summary>Копирует выбранные файлы с телефона на ПК. Возвращает пути скопированных файлов.</summary>
    public static Task<List<string>> CopyAsync(Device dev, List<FoundFile> files, Action<int, int> progress)
    {
        if (dev.DrivePath is not null)
        {
            // Флешка / карта памяти: копируем, чтобы музыка осталась после отключения
            return Task.Run(() =>
            {
                var target = Paths.Ensure(Path.Combine(Paths.ImportedMusic, Safe(dev.Name)));
                var res = new List<string>();
                for (var i = 0; i < files.Count; i++)
                {
                    try
                    {
                        var dst = Path.Combine(target, Path.GetFileName(files[i].Path));
                        if (!File.Exists(dst)) File.Copy(files[i].Path, dst);
                        res.Add(dst);
                    }
                    catch { }
                    progress(i + 1, files.Count);
                }
                return res;
            });
        }
        return Sta(() =>
        {
            var target = Paths.Ensure(Path.Combine(Paths.ImportedMusic, Safe(dev.Name)));
            dynamic shell = ShellApp();
            dynamic dst = shell.NameSpace(target);
            var res = new List<string>();
            for (var i = 0; i < files.Count; i++)
            {
                var f = files[i];
                var name = Path.GetFileName(f.Path);
                var expected = Path.Combine(target, name);
                try
                {
                    if (!File.Exists(expected))
                    {
                        dst.CopyHere(f.ShellItem, 4 | 16 | 512 | 1024);
                        // Копирование асинхронное — ждём, пока файл появится и перестанет расти
                        var start = DateTime.Now; long last = -1; var stable = 0;
                        while ((DateTime.Now - start).TotalSeconds < 180)
                        {
                            Thread.Sleep(250);
                            if (!File.Exists(expected)) continue;
                            long len; try { len = new FileInfo(expected).Length; } catch { continue; }
                            if (len == last && len > 0 && (f.Size <= 0 || len >= f.Size)) { if (++stable >= 2) break; }
                            else stable = 0;
                            last = len;
                        }
                    }
                    if (File.Exists(expected)) res.Add(expected);
                }
                catch { }
                progress(i + 1, files.Count);
            }
            return res;
        });
    }

    static string Safe(string s) => string.Concat(s.Split(Path.GetInvalidFileNameChars())).Trim();
}
