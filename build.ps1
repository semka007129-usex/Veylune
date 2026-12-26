# Сборка Veylune для этого компьютера в папку App\ (файл запуска: App\Veylune.exe) + ярлык на рабочем столе
#   powershell -ExecutionPolicy Bypass -File E:\Claude\Veylune\build.ps1
#   powershell -ExecutionPolicy Bypass -File E:\Claude\Veylune\build.ps1 -NoShortcut   — без ярлыка
param([switch]$NoShortcut)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$out = Join-Path $root 'App'
$proj = Join-Path $root 'src\Veylune\Veylune.csproj'
$publish = Join-Path $root 'src\Veylune\obj\app-publish'
$exe = Join-Path $out 'Veylune.exe'

dotnet publish $proj -c Release -r win-x64 --self-contained true -o $publish `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none
if ($LASTEXITCODE -ne 0) { throw 'Ошибка сборки' }

# Заменяем только бинарник и только после успешной публикации.
Get-Process Veylune -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe } | ForEach-Object {
    [void]$_.CloseMainWindow()
    if (-not $_.WaitForExit(5000)) { throw 'Закройте Veylune из папки App через меню в трее и повторите сборку.' }
}
New-Item -ItemType Directory -Force $out | Out-Null
$staged = Join-Path $out ('.' + [guid]::NewGuid().ToString('N') + '.tmp')
try {
    Copy-Item -LiteralPath (Join-Path $publish 'Veylune.exe') -Destination $staged
    if (Test-Path -LiteralPath $exe) { [IO.File]::Replace($staged, $exe, [NullString]::Value) }
    else { [IO.File]::Move($staged, $exe) }
} finally {
    [IO.File]::Delete($staged)
}

if (-not $NoShortcut) {
    $shell = New-Object -ComObject WScript.Shell
    $lnk = $shell.CreateShortcut((Join-Path ([Environment]::GetFolderPath('Desktop')) 'Veylune.lnk'))
    $lnk.TargetPath = $exe
    $lnk.WorkingDirectory = $out
    $lnk.IconLocation = "$exe,0"
    $lnk.Description = 'Veylune — музыкальный плеер'
    $lnk.Save()
}
Write-Host "Готово: $exe" -ForegroundColor Green
