$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'

if (-not (Test-Path $csc)) {
    throw "Could not find .NET Framework 4.8 C# compiler at: $csc"
}

$iconPath = Join-Path $root 'assets\MatrixWallpaper.ico'
if (-not (Test-Path $iconPath)) {
    & (Join-Path $root 'make-icon.ps1') -OutPath $iconPath
}

$outExe = Join-Path $root 'MatrixWallpaper.exe'
$srcFiles = @(
    (Join-Path $root 'src\WallpaperConfig.cs'),
    (Join-Path $root 'src\DesktopHost.cs'),
    (Join-Path $root 'src\GlyphAtlas.cs'),
    (Join-Path $root 'src\MatrixSimulation.cs'),
    (Join-Path $root 'src\MatrixRenderer.cs'),
    (Join-Path $root 'src\WallpaperForm.cs'),
    (Join-Path $root 'src\Program.cs')
)

Write-Host "Compiling MatrixWallpaper.exe (AnyCPU, optimized, unsafe)..." -ForegroundColor Cyan

& $csc `
    /nologo `
    /target:winexe `
    /platform:anycpu `
    /optimize+ `
    /unsafe `
    /win32icon:$iconPath `
    /out:$outExe `
    /reference:System.dll `
    /reference:System.Core.dll `
    /reference:System.Drawing.dll `
    /reference:System.Windows.Forms.dll `
    $srcFiles

if ($LASTEXITCODE -ne 0) {
    throw "Compilation failed with exit code $LASTEXITCODE"
}

Write-Host "Build succeeded: $outExe ($(([math]::Round((Get-Item $outExe).Length / 1KB, 1))) KB)" -ForegroundColor Green
