using System.Diagnostics;
using System.Text;
using Microsoft.Win32;

namespace Veylune.Setup;

/// <summary>
/// Установка и удаление. Установщик — это сам Veylune.exe (со встроенным .NET), запущенный под именем,
/// содержащим «Setup» (или с ключом --setup). Удаление — Veylune.exe --uninstall.
/// Установка для текущего пользователя (права администратора не нужны). Повторный запуск установщика
/// обновляет уже установленную программу; библиотека и настройки (%APPDATA%\Veylune) сохраняются.
/// </summary>
public static class Installer
{
    public const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Veylune";
    public const string ExeName = "Veylune.exe";
    public const string Publisher = "mrsemkaz";

    public static string Version => Paths.Version;

    public static string DefaultDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Veylune");
    static string StartMenuShortcut => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Veylune.lnk");
    static string DesktopShortcut => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Veylune.lnk");

    public static (string Dir, string Version)? Installed()
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(UninstallKey);
            if (k?.GetValue("InstallLocation") is string dir && File.Exists(Path.Combine(dir, ExeName)))
                return (dir, k.GetValue("DisplayVersion") as string ?? "");
        }
        catch { }
        return null;
    }

    public static bool IsSetupMode(string[] args) =>
        args.Contains("--setup") || Path.GetFileNameWithoutExtension(Environment.ProcessPath ?? "").Contains("setup", StringComparison.OrdinalIgnoreCase);

    public static bool CanWrite(string dir)
    {
        try
        {
            Directory.CreateDirectory(dir);
            var probe = Path.Combine(dir, $".veylune-probe-{Guid.NewGuid():N}");
            using var file = new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose);
            file.WriteByte(1);
            return true;
        }
        catch { return false; }
    }

    /// <summary>Закрыть запущенный Veylune (кроме самого установщика), чтобы заменить файл.</summary>
    static void CloseRunning(string target)
    {
        var self = Environment.ProcessId;
        foreach (var p in Process.GetProcessesByName("Veylune"))
        {
            using var process = p;
            if (p.Id == self) continue;
            try
            {
                if (!string.Equals(p.MainModule?.FileName, target, StringComparison.OrdinalIgnoreCase)) continue;
                p.CloseMainWindow();
                if (!p.WaitForExit(1500)) { p.Kill(); p.WaitForExit(4000); }
            }
            catch { }
        }
        // Ждём, пока файл освободится
        for (var i = 0; i < 20 && File.Exists(target); i++)
        {
            try { using var _ = new FileStream(target, FileMode.Open, FileAccess.ReadWrite, FileShare.None); break; }
            catch { Thread.Sleep(250); }
        }
    }

    public static async Task InstallAsync(string dir, bool desktop, bool startMenu, IProgress<(double, string)> progress)
    {
        progress.Report((2, L.T("Подготовка…")));
        dir = Path.GetFullPath(dir);
        var target = Path.Combine(dir, ExeName);
        await Task.Run(() => CloseRunning(target));
        Directory.CreateDirectory(dir);
        var source = Environment.ProcessPath ?? throw new InvalidOperationException("Process path unknown");

        progress.Report((5, L.T("Копирование файлов программы…")));
        await Task.Run(() =>
        {
            var tmp = Path.Combine(dir, $".veylune-copy-{Guid.NewGuid():N}");
            using var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            var output = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write);
            try
            {
                using (output)
                {
                    var buffer = new byte[1 << 20];
                    long total = input.Length, done = 0;
                    int n;
                    while ((n = input.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        output.Write(buffer, 0, n);
                        done += n;
                        progress.Report((5 + 80.0 * done / total, L.F("Копирование файлов программы… {0} из {1}", Fmt.Size(done), Fmt.Size(total))));
                    }
                }
                File.Move(tmp, target, true);
            }
            finally { TryDelete(tmp); }
        });

        progress.Report((88, L.T("Регистрация программы в Windows…")));
        using (var k = Registry.CurrentUser.CreateSubKey(UninstallKey, true))
        {
            k.SetValue("DisplayName", "Veylune");
            k.SetValue("DisplayVersion", Version);
            k.SetValue("Publisher", Publisher);
            k.SetValue("DisplayIcon", $"\"{target}\",0");
            k.SetValue("InstallLocation", dir);
            k.SetValue("UninstallString", $"\"{target}\" --uninstall");
            k.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd"));
            k.SetValue("EstimatedSize", (int)(new FileInfo(target).Length / 1024), RegistryValueKind.DWord);
            k.SetValue("NoModify", 1, RegistryValueKind.DWord);
            k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
            k.SetValue("URLInfoAbout", "https://t.me/mrsemkaz");
        }

        progress.Report((93, L.T("Создание ярлыков…")));
        if (startMenu) TryShortcut(StartMenuShortcut, target); else TryDelete(StartMenuShortcut);
        if (desktop) TryShortcut(DesktopShortcut, target); else TryDelete(DesktopShortcut);

        // Язык установщика становится языком программы; автозапуск указывает на новую копию
        Settings.Current.Language = L.Lang;
        Settings.Current.LanguageChosen = true;
        Settings.SaveNow();
        if (Settings.Current.BackgroundMode)
            try { using var run = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true); run.SetValue("Veylune", $"\"{target}\" --background"); } catch { }

        progress.Report((100, L.T("Готово")));
    }

    public static void Uninstall(bool removeData)
    {
        var dir = Installed()?.Dir ?? Path.GetDirectoryName(Paths.ExePath)!;
        foreach (var p in Process.GetProcessesByName("Veylune").Where(p => p.Id != Environment.ProcessId))
            try { p.Kill(); p.WaitForExit(3000); } catch { }
        TryDelete(StartMenuShortcut);
        TryDelete(DesktopShortcut);
        try { Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, false); } catch { }
        try { using var run = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true); if (run.GetValue("Veylune") is not null) run.DeleteValue("Veylune"); } catch { }
        var extra = new List<string>();
        if (removeData) extra.Add(Paths.Data);
        ScheduleDeletion(dir, extra);
    }

    /// <summary>Удаляет папку программы после завершения текущего процесса (exe заблокирован, пока процесс жив).</summary>
    static void ScheduleDeletion(string dir, IEnumerable<string> extraDirs)
    {
        var pid = Environment.ProcessId;
        var sb = new StringBuilder();
        sb.AppendLine("@echo off");
        sb.AppendLine(":wait");
        sb.AppendLine($"tasklist /fi \"PID eq {pid}\" /nh | find \"{pid}\" >nul && (ping -n 2 127.0.0.1 >nul & goto wait)");
        sb.AppendLine("ping -n 2 127.0.0.1 >nul");
        // Удаляем только то, что принадлежит программе
        sb.AppendLine($"del /f /q \"{Path.Combine(dir, ExeName)}\"");
        sb.AppendLine($"rmdir \"{dir}\" 2>nul");
        foreach (var d in extraDirs) sb.AppendLine($"rmdir /s /q \"{d}\"");
        sb.AppendLine("(goto) 2>nul & del \"%~f0\"");
        var script = Path.Combine(Path.GetTempPath(), $"veylune_uninstall_{Guid.NewGuid():N}.cmd");
        File.WriteAllText(script, sb.ToString(), new UTF8Encoding(false));
        Process.Start(new ProcessStartInfo("cmd.exe", $"/c \"{script}\"") { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetTempPath() });
    }

    public static void LaunchUninstall()
    {
        if (Installed() is not { } i) return;
        try { Process.Start(new ProcessStartInfo(Path.Combine(i.Dir, ExeName), "--uninstall") { UseShellExecute = true }); } catch { }
    }

    public static void CreateShortcut(string lnk, string target, string description)
    {
        var type = Type.GetTypeFromProgID("WScript.Shell") ?? throw new InvalidOperationException("WScript.Shell");
        dynamic shell = Activator.CreateInstance(type)!;
        dynamic l = shell.CreateShortcut(lnk);
        l.TargetPath = target;
        l.WorkingDirectory = Path.GetDirectoryName(target);
        l.IconLocation = target + ",0";
        l.Description = description;
        l.Save();
    }

    static void TryShortcut(string lnk, string target)
    {
        try { Directory.CreateDirectory(Path.GetDirectoryName(lnk)!); CreateShortcut(lnk, target, L.T("Veylune — музыкальный плеер")); } catch { }
    }

    static void TryDelete(string f) { try { if (File.Exists(f)) File.Delete(f); } catch { } }
}
