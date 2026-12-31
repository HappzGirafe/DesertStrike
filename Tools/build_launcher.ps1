# Builds Builds/LowStrike-Windows.exe: one file that carries the whole Windows game (Builds/Windows)
# and starts it. Run after "Low Strike > Build Windows Game". Uses the C# compiler that ships with Windows.
#   powershell -ExecutionPolicy Bypass -File Tools/build_launcher.ps1
# -Demo: Builds/LowStrike-Demo-Windows.exe from the demo (Builds/WindowsDemo, "Low Strike > Build Windows Demo"); it
# unpacks to its own folder (%LOCALAPPDATA%\LowStrikeDemo), apart from the game's.
# -WithHands: package "Low Strike > Build Windows Hands Beta" into Builds/Beta 1.22.6 With Hands.
# -Advent: package "Low Strike > Build Windows Advent Beta" into Builds/Beta 1.22.6 Advent.
# -CharacterHands: package "Low Strike > Build Windows Character Hands Beta" into Builds/Beta 1.22.7 Character Hands.
param([switch] $Demo, [switch] $WithHands, [switch] $Advent, [switch] $CharacterHands)
$ErrorActionPreference = "Stop"
if (@($Demo, $WithHands, $Advent, $CharacterHands | Where-Object { $_ }).Count -gt 1) { throw "Choose only one build option." }
$project = Split-Path $PSScriptRoot -Parent
if ($Advent) {
    $game = Join-Path $project "Logs\WindowsAdvent"
    $work = Join-Path $project "Logs\launcher-advent"
    $output = Join-Path $project "Builds\Beta 1.22.6 Advent\LowStrike-1.22.6-beta-Advent-Windows.exe"
    $define = "/define:ADVENT_BETA"
} elseif ($WithHands) {
    $game = Join-Path $project "Logs\WindowsWithHands"
    $work = Join-Path $project "Logs\launcher-hands"
    $output = Join-Path $project "Builds\Beta 1.22.6 With Hands\LowStrike-1.22.6-beta-With-Hands-Windows.exe"
    $define = "/define:HANDS_BETA"
} elseif ($CharacterHands) {
    $game = Join-Path $project "Logs\WindowsCharacterHands"
    $work = Join-Path $project "Logs\launcher-character-hands"
    $output = Join-Path $project "Builds\Beta 1.22.7 Character Hands\LowStrike-1.22.7-beta-Character-Hands-Windows.exe"
    $define = "/define:CHARACTER_HANDS_BETA"
} else {
    $game = Join-Path $project $(if ($Demo) { "Builds\WindowsDemo" } else { "Builds\Windows" })
    $work = Join-Path $project $(if ($Demo) { "Logs\launcher-demo" } else { "Logs\launcher" })
    $output = Join-Path $project $(if ($Demo) { "Builds\LowStrike-Demo-Windows.exe" } else { "Builds\LowStrike-Windows.exe" })
    $define = if ($Demo) { "/define:DEMO" } else { "/define:GAME" }
}
if (-not (Test-Path (Join-Path $game "LowStrike.exe"))) { throw "Build the Windows game first ($game\LowStrike.exe is missing)." }

New-Item -ItemType Directory -Force $work | Out-Null
New-Item -ItemType Directory -Force (Split-Path $output -Parent) | Out-Null
$zip = Join-Path $work "game.zip"
$icon = Join-Path $work "game.ico"
Compress-Archive -Path (Get-ChildItem $game).FullName -DestinationPath $zip -Force

# Reuse the game's own icon for the launcher.
Add-Type -AssemblyName System.Drawing
$file = [System.IO.File]::Create($icon)
[System.Drawing.Icon]::ExtractAssociatedIcon((Join-Path $game "LowStrike.exe")).Save($file)
$file.Close()

$csc = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319\csc.exe"
& $csc /nologo /target:winexe /optimize $define "/out:$output" "/win32icon:$icon" "/resource:$zip,game.zip" `
    /reference:System.IO.Compression.dll /reference:System.IO.Compression.FileSystem.dll `
    /reference:System.Windows.Forms.dll /reference:System.Drawing.dll `
    (Join-Path $PSScriptRoot "Launcher\Launcher.cs")
if ($LASTEXITCODE -ne 0) { throw "Compiling the launcher failed." }
"Built {0} ({1:N1} MB)" -f $output, ((Get-Item $output).Length / 1MB)
