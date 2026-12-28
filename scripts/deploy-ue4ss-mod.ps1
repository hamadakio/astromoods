param(
    [Parameter(Mandatory = $false)]
    [string]$GameWin64Path,

    [Parameter(Mandatory = $false)]
    [string]$GameModsPath
)

$ErrorActionPreference = "Stop"

if ([string]::IsNullOrWhiteSpace($GameWin64Path) -and [string]::IsNullOrWhiteSpace($GameModsPath)) {
    throw "Informe -GameWin64Path (ex.: ...\Astro\Binaries\Win64) ou -GameModsPath (ex.: ...\ue4ss\Mods)."
}

$scriptRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
$repoRoot = Split-Path -Parent $scriptRoot
$sourceMod = Join-Path $repoRoot "ue4ss-mod\AstroInventoryBridge"

if (-not (Test-Path $sourceMod)) {
    throw "Pasta fonte do mod não encontrada: $sourceMod"
}

# Resolve target Mods directory cleanly for both UE4SS v3 (Win64\Mods) and v4 (Win64\ue4ss\Mods)
if (-not [string]::IsNullOrWhiteSpace($GameWin64Path)) {
    $ue4ssMods = Join-Path $GameWin64Path "ue4ss\Mods"
    $legacyMods = Join-Path $GameWin64Path "Mods"
    if (Test-Path $ue4ssMods) {
        $resolvedModsPath = $ue4ssMods
    } elseif (Test-Path $legacyMods) {
        $resolvedModsPath = $legacyMods
    } elseif (Test-Path (Join-Path $GameWin64Path "ue4ss")) {
        $resolvedModsPath = $ue4ssMods
    } else {
        $resolvedModsPath = $legacyMods
    }
} else {
    $normalized = $GameModsPath.TrimEnd('\', '/')
    if ($normalized -match '(?i)\\ue4ss\\Mods$' -or $normalized -match '(?i)\\Mods$') {
        $resolvedModsPath = $normalized
    } elseif (Test-Path (Join-Path $normalized "ue4ss\Mods")) {
        $resolvedModsPath = Join-Path $normalized "ue4ss\Mods"
    } elseif (Test-Path (Join-Path $normalized "Mods")) {
        $resolvedModsPath = Join-Path $normalized "Mods"
    } else {
        $resolvedModsPath = $normalized
    }
}

$targetMod = Join-Path $resolvedModsPath "AstroInventoryBridge"
$ipcDir = Join-Path $env:LOCALAPPDATA "AstroInventory\ipc"

New-Item -ItemType Directory -Force -Path $resolvedModsPath | Out-Null
if (Test-Path $targetMod) {
    Remove-Item -Recurse -Force $targetMod
}
Copy-Item -Recurse -Force $sourceMod $targetMod

# Guarantee enabled.txt exists
$enabledFile = Join-Path $targetMod "enabled.txt"
if (-not (Test-Path $enabledFile)) {
    New-Item -ItemType File -Force -Path $enabledFile | Out-Null
}

# Register in mods.txt if present (avoid duplicates, insert before Keybinds if present)
$modsTxt = Join-Path $resolvedModsPath "mods.txt"
if (Test-Path $modsTxt) {
    $lines = [System.Collections.Generic.List[string]](Get-Content $modsTxt)
    $existingIdx = -1
    for ($i = 0; $i -lt $lines.Count; $i++) {
        if ($lines[$i] -match '^\s*AstroInventoryBridge\s*:') {
            $existingIdx = $i
            break
        }
    }

    if ($existingIdx -ge 0) {
        $lines[$existingIdx] = "AstroInventoryBridge : 1"
    } else {
        $insertIdx = -1
        for ($i = 0; $i -lt $lines.Count; $i++) {
            if ($lines[$i] -match '^\s*;\s*Built-in keybinds' -or $lines[$i] -match '^\s*Keybinds\s*:') {
                $insertIdx = $i
                break
            }
        }
        if ($insertIdx -ge 0) {
            $lines.Insert($insertIdx, "AstroInventoryBridge : 1")
        } else {
            $lines.Add("AstroInventoryBridge : 1")
        }
    }

    Set-Content -Path $modsTxt -Value $lines -Encoding UTF8
    Write-Host "[OK] mods.txt atualizado em: $modsTxt" -ForegroundColor Green
}

New-Item -ItemType Directory -Force -Path $ipcDir | Out-Null

Write-Host "[OK] Mod instalado em: $targetMod" -ForegroundColor Cyan
Write-Host "[OK] Pasta IPC criada em: $ipcDir" -ForegroundColor Green
Write-Host "Abra o Astroneer pela Steam, entre em um save e selecione 'Tempo Real' em http://localhost:5080." -ForegroundColor Yellow
