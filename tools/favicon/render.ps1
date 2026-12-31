# Renders favicon.html to favicon.png, favicon.ico and icon-192.png in Portfolio/wwwroot.
# Usage: pwsh tools/favicon/render.ps1   (needs Edge, and Python with Pillow)
$ErrorActionPreference = 'Stop'

$edge = @(
    "${env:ProgramFiles(x86)}\Microsoft\Edge\Application\msedge.exe",
    "$env:ProgramFiles\Microsoft\Edge\Application\msedge.exe"
) | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $edge) { throw 'Microsoft Edge not found.' }

$source = Join-Path $PSScriptRoot 'favicon.html'
$root   = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..\Portfolio\wwwroot'))
$work   = Join-Path ([IO.Path]::GetTempPath()) ("favicon-" + [Guid]::NewGuid())
New-Item -ItemType Directory $work | Out-Null
$png    = Join-Path $work 'favicon.png'

$edgeArgs = @(
    '--headless', '--disable-gpu', '--hide-scrollbars', '--force-device-scale-factor=1',
    '--default-background-color=00000000', "--user-data-dir=`"$work\profile`"",
    '--window-size=768,768', '--virtual-time-budget=10000',
    "--screenshot=`"$png`"", ([Uri]$source).AbsoluteUri
)
$proc = Start-Process -FilePath $edge -ArgumentList $edgeArgs -PassThru -WindowStyle Hidden `
    -RedirectStandardError (Join-Path $work 'edge.log')
if (-not $proc.WaitForExit(60000)) { $proc.Kill(); throw 'Edge timed out after 60s.' }
if (-not (Test-Path $png)) { throw "Edge did not write $png" }

# The 192 pixel icon is square, because phones round the corners themselves.
@'
import sys
from PIL import Image
src, root = sys.argv[1:]
im = Image.open(src).convert('RGBA').crop((0, 0, 768, 768))
size = lambda n: im.resize((n, n), Image.LANCZOS)
size(96).save(root + '/favicon.png', optimize=True)
size(48).save(root + '/favicon.ico', sizes=[(16, 16), (32, 32), (48, 48)], append_images=[size(16), size(32)])
square = Image.new('RGBA', im.size, '#f5b51f')
square.alpha_composite(im)
square.convert('RGB').resize((192, 192), Image.LANCZOS).save(root + '/icon-192.png', optimize=True)
'@ | python - $png $root
if ($LASTEXITCODE) { throw 'Pillow step failed.' }
Remove-Item $work -Recurse -Force -ErrorAction SilentlyContinue
Get-Item "$root\favicon.png", "$root\favicon.ico", "$root\icon-192.png" | Select-Object Name, Length
