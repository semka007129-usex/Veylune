# Сборка установщика Veylune (один exe со встроенным .NET — на другом ПК ничего доустанавливать не нужно)
#   powershell -ExecutionPolicy Bypass -File E:\Claude\Veylune\build-installer.ps1
# Результат: installer\Veylune-Setup-<версия>.exe и installer\Veylune-Setup-<версия>.zip
# Установщик — это сама программа: запущенная под именем с «Setup», она показывает мастер установки.
# Повторный запуск установщика обновляет уже установленную программу (библиотека и настройки сохраняются).

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$proj = Join-Path $root 'src\Veylune\Veylune.csproj'
$publish = Join-Path $root 'src\Veylune\obj\setup-publish'
$out = Join-Path $root 'installer'

[xml]$csproj = Get-Content $proj -Encoding UTF8
$version = ($csproj.Project.PropertyGroup | Where-Object { $_.Version } | Select-Object -First 1).Version

dotnet publish $proj -c Release -r win-x64 --self-contained true -o $publish `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true -p:DebugType=none
if ($LASTEXITCODE -ne 0) { throw 'Ошибка сборки' }

# Проверка: в установщик попадает только программа (без UPDATE_GUIDE.md и других файлов разработчика)
$extra = Get-ChildItem $publish -File | Where-Object { $_.Name -ne 'Veylune.exe' }
if ($extra) { Write-Host ("Внимание: в сборке есть лишние файлы (в установщик не попадают): " + ($extra.Name -join ', ')) -ForegroundColor Yellow }

$setupName = "Veylune-Setup-$version.exe"
$zipName = "Veylune-Setup-$version.zip"
New-Item -ItemType Directory -Force $out | Out-Null
$setup = Join-Path $out $setupName
$zip = Join-Path $out $zipName
$package = Join-Path $out ('.package-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory $package | Out-Null
$stagedSetup = Join-Path $package $setupName
$stagedZip = Join-Path $package $zipName
try {
    Copy-Item -LiteralPath (Join-Path $publish 'Veylune.exe') -Destination $stagedSetup
    Compress-Archive -LiteralPath $stagedSetup -DestinationPath $stagedZip -CompressionLevel Optimal

    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $archive = [System.IO.Compression.ZipFile]::OpenRead($stagedZip)
    try {
        if ($archive.Entries.Count -ne 1 -or $archive.Entries[0].FullName -cne $setupName) {
            throw 'В архиве должен быть только EXE установщика текущей версии.'
        }
    } finally {
        $archive.Dispose()
    }

    if (Test-Path -LiteralPath $setup) { [IO.File]::Replace($stagedSetup, $setup, [NullString]::Value) }
    else { [IO.File]::Move($stagedSetup, $setup) }
    if (Test-Path -LiteralPath $zip) { [IO.File]::Replace($stagedZip, $zip, [NullString]::Value) }
    else { [IO.File]::Move($stagedZip, $zip) }
} finally {
    [IO.File]::Delete($stagedSetup)
    [IO.File]::Delete($stagedZip)
    [IO.Directory]::Delete($package)
}

$size = [math]::Round((Get-Item $setup).Length / 1MB, 1)
$zipSize = [math]::Round((Get-Item $zip).Length / 1MB, 1)
Write-Host "Установщик: $setup ($size МБ)" -ForegroundColor Green
Write-Host "Архив: $zip ($zipSize МБ)" -ForegroundColor Green
