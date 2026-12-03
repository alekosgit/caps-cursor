# Builds Caps Cursor with the C# compiler that ships with Windows (.NET Framework 4.x).
# Output: dist\CapsCursor.exe (+ dist\caps_ibeam.cur)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }

# The cursor is built from the live system text cursor, and the exe would be locked anyway.
if (Get-Process CapsCursor -ErrorAction SilentlyContinue) { throw 'Exit Caps Cursor (tray icon > Exit) before building.' }

New-Item -ItemType Directory -Force build, assets, dist | Out-Null

# 1. Generate the cursor and icons
& $csc /nologo /optimize /out:build\AssetGen.exe /r:System.Drawing.dll src\AssetGen.cs
if ($LASTEXITCODE) { throw 'AssetGen compile failed' }
& .\build\AssetGen.exe assets
if ($LASTEXITCODE) { throw 'AssetGen failed' }

# 2. Build the tray app with the assets embedded
& $csc /nologo /optimize /target:winexe /out:dist\CapsCursor.exe `
    /win32icon:assets\app_on.ico `
    /r:System.Drawing.dll /r:System.Windows.Forms.dll `
    /resource:assets\caps_ibeam.cur,CapsCursor.caps_ibeam.cur `
    /resource:assets\app_on.ico,CapsCursor.app_on.ico `
    /resource:assets\app_off.ico,CapsCursor.app_off.ico `
    src\CapsCursor.cs
if ($LASTEXITCODE) { throw 'CapsCursor compile failed' }

Copy-Item assets\caps_ibeam.cur dist\ -Force
Write-Host "Built: $(Resolve-Path dist\CapsCursor.exe)"
