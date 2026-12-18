# เรนเดอร์กราฟิก Google Play จาก src/assets.html ด้วย Chrome headless
#   pwsh store-assets/render.ps1
# ผลลัพธ์อยู่ใน store-assets/out/
$ErrorActionPreference = 'Stop'
$here = $PSScriptRoot
$src = (Resolve-Path "$here/src/assets.html").Path -replace '\\', '/'
$out = "$here/out"
New-Item -ItemType Directory -Force $out | Out-Null

$chrome = @(
    "$env:ProgramFiles/Google/Chrome/Application/chrome.exe",
    "${env:ProgramFiles(x86)}/Microsoft/Edge/Application/msedge.exe"
) | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $chrome) { throw 'ไม่พบ Chrome หรือ Edge' }

$assets = [ordered]@{
    'icon'         = @{ size = '512,512';   file = 'icon-512.png' }
    'icon-preview' = @{ size = '512,512';   file = 'icon-512-preview-rounded.png' }
    'feature'      = @{ size = '1024,500';  file = 'feature-graphic-1024x500.png' }
    's1'           = @{ size = '1080,1920'; file = 'screenshot-1-scan.png' }
    's2'           = @{ size = '1080,1920'; file = 'screenshot-2-history.png' }
    's3'           = @{ size = '1080,1920'; file = 'screenshot-3-photo.png' }
    's4'           = @{ size = '1080,1920'; file = 'screenshot-4-edit.png' }
    's5'           = @{ size = '1080,1920'; file = 'screenshot-5-intent.png' }
}

$profileDir = Join-Path ([IO.Path]::GetTempPath()) "caminco-render-$PID"
foreach ($key in $assets.Keys) {
    $a = $assets[$key]
    $target = Join-Path $out $a.file
    & $chrome --headless=new --disable-gpu --hide-scrollbars --force-device-scale-factor=1 `
        --allow-file-access-from-files --default-background-color=00000000 `
        "--user-data-dir=$profileDir" --virtual-time-budget=4000 `
        "--window-size=$($a.size)" "--screenshot=$target" "file:///$src#$key" 2>$null | Out-Null
    Write-Host "$key -> $($a.file)"
}
Remove-Item -Recurse -Force $profileDir -ErrorAction SilentlyContinue

# Google Play: กราฟิกเด่นและภาพหน้าจอต้องไม่มี alpha (24-bit PNG) — ไอคอนเป็น 32-bit ได้
Add-Type -AssemblyName System.Drawing
Get-ChildItem $out -Filter '*.png' | Where-Object { $_.Name -notlike 'icon-*' } | ForEach-Object {
    $img = [System.Drawing.Image]::FromFile($_.FullName)
    $bmp = New-Object System.Drawing.Bitmap $img.Width, $img.Height, ([System.Drawing.Imaging.PixelFormat]::Format24bppRgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.Clear([System.Drawing.Color]::White)
    $g.DrawImage($img, 0, 0, $img.Width, $img.Height)
    $g.Dispose(); $img.Dispose()
    $bmp.Save($_.FullName, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
}
Write-Host "done -> $out"
