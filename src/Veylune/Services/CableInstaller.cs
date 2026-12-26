using System.Diagnostics;
using System.IO.Compression;
using System.Net.Http;
using System.Text.RegularExpressions;

namespace Veylune.UI;

/// <summary>
/// Установка виртуального кабеля VB-CABLE для «Музыки в микрофон».
/// Драйвер нельзя вшивать в Veylune: VB-Audio разрешает распространение только по лицензии (vb-audio.com, раздел Licensing).
/// Поэтому по кнопке пользователя программа скачивает официальный пакет с vb-audio.com и запускает его установщик
/// (Windows попросит права администратора). VB-CABLE — donationware от VB-Audio Software (www.vb-audio.com).
/// </summary>
public static class CableInstaller
{
    const string Page = "https://vb-audio.com/Cable/";
    const string Fallback = "https://download.vb-audio.com/Download_CABLE/VBCABLE_Driver_Pack46.zip";

    static async Task<string> LatestUrl(HttpClient http)
    {
        try
        {
            var html = await http.GetStringAsync(Page);
            var urls = Regex.Matches(html, @"https://download\.vb-audio\.com/Download_CABLE/VBCABLE_Driver_Pack(\d+)\.zip")
                .Select(m => (Url: m.Value, N: int.Parse(m.Groups[1].Value))).ToList();
            if (urls.Count > 0) return urls.OrderByDescending(u => u.N).First().Url;
        }
        catch { }
        return Fallback;
    }

    /// <summary>Окно установки: скачивание → распаковка → установщик VB-CABLE → проверка.</summary>
    public static void Run(Action done)
    {
        var w = MainWindow.Instance;
        var sp = new StackPanel();
        sp.Children.Add(Dialogs.Header(G.Download, L.T("Установка VB-CABLE"),
            L.T("Veylune скачает официальный бесплатный драйвер VB-CABLE с сайта vb-audio.com и запустит его установку. Windows попросит разрешение администратора — нажмите «Да».")));
        var bar = new ProgressBar { Height = 6, Margin = new Thickness(0, 18, 0, 8), Maximum = 100, Foreground = Theme.AccentGrad, Background = Theme.B("SurfaceHi"), BorderThickness = new Thickness(0) };
        var status = Ui.Text(L.T("Подключение…"), 12.5, "TextDim", wrap: true);
        sp.Children.Add(bar); sp.Children.Add(status);
        sp.Children.Add(Ui.Text(L.T("VB-CABLE — программа компании VB-Audio Software (donationware, www.vb-audio.com). Поддержать авторов можно на их сайте."), 11.5, "TextFaint", wrap: true, margin: new Thickness(0, 12, 0, 0)));
        var cts = new CancellationTokenSource();
        var buttons = Dialogs.Buttons();
        sp.Children.Add(buttons);
        Action close = () => { };
        var cancel = Ui.Ghost(L.T("Отмена"), () => close());
        buttons.Children.Add(cancel);
        close = w.ShowDialog(sp, 480, false, () => { cts.Cancel(); done(); });
        _ = Work();

        async Task Work()
        {
            try
            {
                var dir = Path.Combine(Path.GetTempPath(), "Veylune", "vbcable");
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
                Directory.CreateDirectory(dir);
                var zip = Path.Combine(dir, "VBCABLE_Driver_Pack.zip");

                using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(3) };
                http.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) Veylune");
                var url = await LatestUrl(http);
                status.Text = L.F("Скачивание {0}…", Path.GetFileName(url));
                using (var resp = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cts.Token))
                {
                    resp.EnsureSuccessStatusCode();
                    var total = resp.Content.Headers.ContentLength ?? 0;
                    await using var src = await resp.Content.ReadAsStreamAsync(cts.Token);
                    await using var dst = File.Create(zip);
                    var buf = new byte[81920]; long got = 0; int n;
                    while ((n = await src.ReadAsync(buf, cts.Token)) > 0)
                    {
                        await dst.WriteAsync(buf.AsMemory(0, n), cts.Token);
                        got += n;
                        if (total > 0) bar.Value = 70.0 * got / total;
                    }
                }

                status.Text = L.T("Распаковка…");
                bar.Value = 75;
                await Task.Run(() => ZipFile.ExtractToDirectory(zip, dir, true), cts.Token);
                var setup = Directory.GetFiles(dir, Environment.Is64BitOperatingSystem ? "VBCABLE_Setup_x64.exe" : "VBCABLE_Setup.exe", SearchOption.AllDirectories).FirstOrDefault()
                            ?? throw new FileNotFoundException("VBCABLE_Setup_x64.exe");

                status.Text = L.T("Установка драйвера… Подтвердите запрос Windows (права администратора).");
                bar.Value = 85;
                cancel.IsEnabled = false;
                // -i -h: установка без лишних окон установщика
                var p = Process.Start(new ProcessStartInfo(setup, "-i -h") { UseShellExecute = true, Verb = "runas", WorkingDirectory = Path.GetDirectoryName(setup)! });
                if (p is not null) await p.WaitForExitAsync();

                status.Text = L.T("Проверка…");
                for (var i = 0; i < 10 && MicRouter.FindCable() is null; i++) await Task.Delay(1000);
                bar.Value = 100;
                if (MicRouter.FindCable() is { } c)
                {
                    close();
                    Dialogs.Message(G.Check, L.T("VB-CABLE установлен"),
                        L.F("Кабель найден: {0}. Включите «Музыка в микрофон», а в игре или Discord выберите микрофон «CABLE Output». Если звук не появится — перезагрузите компьютер.", MicRouter.Pretty(c.Name)));
                }
                else
                {
                    // Тихая установка не прошла — открываем обычный установщик VB-Audio
                    status.Text = L.T("Не удалось установить автоматически. Откроется установщик VB-Audio: нажмите в нём «Install Driver», затем перезагрузите компьютер.");
                    cancel.IsEnabled = true;
                    try { Process.Start(new ProcessStartInfo(setup) { UseShellExecute = true, Verb = "runas", WorkingDirectory = Path.GetDirectoryName(setup)! }); } catch { }
                }
            }
            catch (OperationCanceledException) { }
            catch (System.ComponentModel.Win32Exception)
            {
                status.Text = L.T("Установка отменена: без прав администратора драйвер установить нельзя.");
                cancel.IsEnabled = true;
            }
            catch (Exception ex)
            {
                Paths.Log(ex, "vbcable");
                status.Text = L.T("Не удалось скачать VB-CABLE. Проверьте интернет или скачайте вручную на vb-audio.com/Cable.");
                cancel.IsEnabled = true;
            }
        }
    }
}
