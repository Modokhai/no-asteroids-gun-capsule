param([string]$Game)
$ErrorActionPreference = 'Stop'
function Stop-Install($text) { Write-Host ''; Write-Host $text -ForegroundColor Yellow; exit 1 }
try {
    $src = $PSScriptRoot
    if (-not $Game) {
        $steam = (Get-ItemProperty 'HKCU:\Software\Valve\Steam' -ErrorAction SilentlyContinue).SteamPath
        $libs = @()
        if ($steam) {
            $libs += $steam
            $vdf = Join-Path $steam 'steamapps\libraryfolders.vdf'
            if (Test-Path -LiteralPath $vdf) { foreach ($m in [regex]::Matches([IO.File]::ReadAllText($vdf), '"path"\s+"([^"]+)"')) { $libs += $m.Groups[1].Value.Replace('\\', '\') } }
        }
        foreach ($l in $libs) { $try = $l.TrimEnd('\', '/') + '\steamapps\common\No Asteroids'; if (Test-Path -LiteralPath "$try\No Asteroids.exe") { $Game = $try; break } }
    }
    if (-not $Game) { $Game = (Read-Host 'Game not found. In Steam: right-click No Asteroids, Manage, Browse local files. Paste that folder here').Trim().Trim('"') }
    if (-not $Game -or -not (Test-Path -LiteralPath "$Game\No Asteroids.exe")) { Stop-Install 'That folder does not contain "No Asteroids.exe". Nothing was changed.' }
    $Game = (Get-Item -LiteralPath $Game).FullName
    Write-Host "Game folder: $Game"
    if (Get-Process -Name 'No Asteroids' -ErrorAction SilentlyContinue) { Stop-Install 'Close No Asteroids first, then run this again. Nothing was changed.' }

    $loader = "$Game\MelonLoader\net6\MelonLoader.dll"
    if (Test-Path -LiteralPath $loader) {
        $v = [version](Get-Item -LiteralPath $loader).VersionInfo.FileVersion
        if ($v -lt [version]'0.7.5') { Stop-Install "MelonLoader $v is already installed, but this mod needs 0.7.5 or newer. Update MelonLoader, then run this again. Nothing was changed." }
        Write-Host "MelonLoader $v is already there, keeping it."
    } elseif (Test-Path -LiteralPath "$Game\winhttp.dll") {
        Stop-Install 'Another mod loader (winhttp.dll) is already in the game folder. Nothing was changed.'
    } else {
        Copy-Item -LiteralPath "$src\MelonLoader" -Destination $Game -Recurse -Force
        Copy-Item -LiteralPath "$src\winhttp.dll" -Destination $Game
        Write-Host 'MelonLoader 0.7.5 installed.'
    }
    New-Item -ItemType Directory -Force -Path "$Game\Mods" | Out-Null
    Copy-Item -LiteralPath "$src\Mods\GunCapsule.dll" -Destination "$Game\Mods\GunCapsule.dll" -Force
    if ((Get-FileHash -LiteralPath "$src\Mods\GunCapsule.dll").Hash -ne (Get-FileHash -LiteralPath "$Game\Mods\GunCapsule.dll").Hash) { Stop-Install 'The mod file did not copy correctly. Run this again.' }
    Write-Host 'Gun Capsule 0.6.0 installed.' -ForegroundColor Green

    $net = @(Get-ChildItem "$env:ProgramFiles\dotnet\shared\Microsoft.NETCore.App" -Directory -ErrorAction SilentlyContinue | Where-Object { $_.Name -match '^(\d+)\.' -and [int]$Matches[1] -ge 6 })
    if (-not $net) { Write-Host ''; Write-Host 'One thing is missing: the .NET 6 Desktop Runtime (x64). Get it from https://dotnet.microsoft.com/download/dotnet/6.0 before starting the game.' -ForegroundColor Yellow }
    Write-Host ''
    Write-Host 'Start the game from Steam. The first start needs internet and takes a few minutes; a console window opens with it.'
} catch { Stop-Install ("Install failed: " + $_.Exception.Message) }
