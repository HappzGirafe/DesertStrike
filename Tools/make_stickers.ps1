# Makes the letter stickers' pictures: Assets/Resources/Stickers/A.png .. Z.png (256 x 256, transparent outside the
# letter), in the style of the owner's picture: a light lilac letter, a rough dark blotchy band just inside its edge
# and a thin broken light outline. The drawing itself is in Tools/StickerArt.cs.
#   powershell -ExecutionPolicy Bypass -File Tools/make_stickers.ps1
#   powershell -ExecutionPolicy Bypass -File Tools/make_stickers.ps1 -Sheet Logs/stickers/sheet.png   (also all 26 on one sheet)
# Needs Windows PowerShell 5.1 (System.Drawing) and the font Eras Demi ITC (C:\Windows\Fonts\ERASDEMI.TTF, it comes with
# Microsoft Office): its "A" is the closest to the owner's picture. Without it Arial Bold is used, with a warning.
# Every run gives the same pictures (each letter has its own fixed seed). A picture's .meta (import settings: alpha is
# transparency, mipmaps that keep the letter's shape, clamped, trilinear) is written only when it is missing, so a
# re-run keeps the guids. Unity re-imports the pictures the next time it opens the project.
param(
    [string]$Letters = "ABCDEFGHIJKLMNOPQRSTUVWXYZ",
    [string]$Font = "C:\Windows\Fonts\ERASDEMI.TTF",
    [string]$Out = "",
    [string]$Sheet = ""
)
$ErrorActionPreference = "Stop"
$project = Split-Path $PSScriptRoot -Parent
if (-not $Out) { $Out = Join-Path $project "Assets\Resources\Stickers" }
$Out = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Out)   # a relative path: from here
Add-Type -AssemblyName System.Drawing
Add-Type -Path (Join-Path $PSScriptRoot "StickerArt.cs") -ReferencedAssemblies System.Drawing

# The font: Eras Demi ITC, or Arial Bold when this PC does not have it.
if (-not (Test-Path $Font)) {
    Write-Warning "Font $Font not found: using Arial Bold. The pictures will not match the ones in the repository."
    $Font = "C:\Windows\Fonts\arialbd.ttf"
}
$fonts = New-Object System.Drawing.Text.PrivateFontCollection
$fonts.AddFontFile($Font)
$family = $fonts.Families[0]
$style = [System.Drawing.FontStyle]::Regular
if (-not $family.IsStyleAvailable($style)) { $style = [System.Drawing.FontStyle]::Bold }

# The import settings: a copy of a skin picture's .meta with a new guid and the settings stickers need.
$template = Join-Path $project "Assets\Resources\Skins\AK-47\Desert Camo\main.png.meta"
function New-Guid32 { return [guid]::NewGuid().ToString("N") }
function Set-Once([string]$text, [string]$pattern, [string]$with) {
    $found = [regex]::Matches($text, $pattern).Count
    if ($found -ne 1) { throw "make_stickers: '$pattern' found $found times in $template (expected once); check the script." }
    return [regex]::Replace($text, $pattern, $with)
}
function Write-PictureMeta([string]$picture) {
    $meta = "$picture.meta"
    if (Test-Path $meta) { return $false }
    $text = [IO.File]::ReadAllText($template)
    $text = Set-Once $text '(?m)^guid: [0-9a-f]{32}' ("guid: " + (New-Guid32))
    $text = Set-Once $text '(?m)^(\s+mipMapsPreserveCoverage:) 0' '$1 1'      # cut-out letters keep their size in small mipmaps
    $text = Set-Once $text '(?m)^(\s+alphaTestReferenceValue:) [0-9.]+' '$1 0.5'
    $text = Set-Once $text '(?m)^(\s+alphaIsTransparency:) 0' '$1 1'
    $text = Set-Once $text '(?m)^(\s+filterMode:) [0-9]' '$1 2'               # trilinear
    $text = Set-Once $text '(?m)^(\s+aniso:) [0-9]+' '$1 4'                    # the gun's side is seen at a slant
    foreach ($axis in "U", "V", "W") { $text = Set-Once $text "(?m)^(\s+wrap$($axis):) [0-9]" '$1 1' }   # clamp
    [IO.File]::WriteAllText($meta, $text)
    return $true
}

New-Item -ItemType Directory -Force $Out | Out-Null
# The folder's own .meta (Unity would make one, but with a random guid on each PC).
$folderMeta = "$Out.meta"
if (-not (Test-Path $folderMeta)) {
    $text = "fileFormatVersion: 2`nguid: $(New-Guid32)`nfolderAsset: yes`nDefaultImporter:`n  externalObjects: {}`n  userData: `n  assetBundleName: `n  assetBundleVariant: `n"
    [IO.File]::WriteAllText($folderMeta, $text)
    "wrote $folderMeta"
}

$alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ"
$made = @()
$newMetas = 0
foreach ($letter in $Letters.ToUpperInvariant().ToCharArray()) {
    $index = $alphabet.IndexOf($letter)
    if ($index -lt 0) { Write-Warning "skipped '$letter': only A-Z have stickers"; continue }
    $picture = [StickerArt]::Make($letter, $family, $style, 1000 + $index)
    $path = Join-Path $Out "$letter.png"
    $picture.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
    if (Write-PictureMeta $path) { $newMetas++ }
    $made += $picture
}
"wrote $($made.Count) stickers to $Out with $($family.Name) ($newMetas new .meta files)"

if ($Sheet -and $made.Count -gt 0) {
    $Sheet = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Sheet)
    New-Item -ItemType Directory -Force (Split-Path $Sheet -Parent) | Out-Null
    $all = [StickerArt]::Sheet($made, [math]::Min(9, $made.Count))
    $all.Save($Sheet, [System.Drawing.Imaging.ImageFormat]::Png)
    "sheet: $Sheet"
}
