$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'

if (-not (Test-Path $csc)) {
    throw "Could not find .NET Framework 4.8 C# compiler at: $csc"
}

# 1) Generate multi-res icon if missing
$iconPath = Join-Path $root 'assets\MatrixWallpaper.ico'
& (Join-Path $root 'make-icon.ps1') -OutPath $iconPath

# 2) Build fresh portable payload executable into a staging folder (doesn't touch live running exe!)
$distDir = Join-Path $root 'dist'
$stageDir = Join-Path $root 'dist\.stage'
New-Item -ItemType Directory -Force -Path $stageDir | Out-Null

$payloadExe = Join-Path $stageDir 'MatrixWallpaper.exe'
$appSrc = @(
    (Join-Path $root 'src\WallpaperConfig.cs'),
    (Join-Path $root 'src\DesktopHost.cs'),
    (Join-Path $root 'src\GlyphAtlas.cs'),
    (Join-Path $root 'src\MatrixSimulation.cs'),
    (Join-Path $root 'src\MatrixRenderer.cs'),
    (Join-Path $root 'src\WallpaperForm.cs'),
    (Join-Path $root 'src\Program.cs')
)

Write-Host "Building universal AnyCPU payload MatrixWallpaper.exe..." -ForegroundColor Cyan
& $csc `
    /nologo `
    /target:winexe `
    /platform:anycpu `
    /optimize+ `
    /unsafe `
    /win32icon:$iconPath `
    /out:$payloadExe `
    /reference:System.dll `
    /reference:System.Core.dll `
    /reference:System.Drawing.dll `
    /reference:System.Windows.Forms.dll `
    $appSrc

if ($LASTEXITCODE -ne 0) { throw "Payload compilation failed ($LASTEXITCODE)" }

# 3) Compile single-file self-extracting GUI installer embedding MatrixWallpaper.exe
$setupExe = Join-Path $distDir 'MatrixWallpaper-Setup.exe'
$installerSrc = Join-Path $root 'installer\InstallerProgram.cs'

Write-Host "Compiling single-file installer MatrixWallpaper-Setup.exe..." -ForegroundColor Cyan
& $csc `
    /nologo `
    /target:winexe `
    /platform:anycpu `
    /optimize+ `
    /win32icon:$iconPath `
    /resource:"$payloadExe,MatrixWallpaper.exe" `
    /out:$setupExe `
    /reference:System.dll `
    /reference:System.Core.dll `
    /reference:System.Drawing.dll `
    /reference:System.Windows.Forms.dll `
    $installerSrc

if ($LASTEXITCODE -ne 0) { throw "Installer compilation failed ($LASTEXITCODE)" }

# Clean staging folder
Remove-Item -Recurse -Force $stageDir

$sizeKB = [math]::Round((Get-Item $setupExe).Length / 1KB, 1)
Write-Host "Installer ready: $setupExe ($sizeKB KB)" -ForegroundColor Green
