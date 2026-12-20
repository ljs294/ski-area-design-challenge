<#
.SYNOPSIS
  The performance programme's benchmark set (task 4.36 B0): every leg of the index, one after another, on the bundled
  Jackson Hole 5 km demo, then a compare against the fixed v0.3.6 reference. Run it inside ONE measure-lane hold:

    powershell -NoProfile -ExecutionPolicy Bypass -File tools/gpu/gpu.ps1 run -Lane measure -Name "4.36" -- `
      powershell -NoProfile -ExecutionPolicy Bypass -File tools/perf/reference-set.ps1 -Part A -Out <folder>

.DESCRIPTION
  Part A (release player, about 45 min): high drawn + 3,000 guests, the same cold, at the top speed, at night at the
  top speed, with the HUD and a swept pointer; medium drawn + 3,000 guests; high on the bare path; 40 lifts.
  Part B (Development player and edit timing, about 35 min): the Development run with 5 timed saves, -featureab, and
  -designbench.
  Each run passes -quality, -benchres 1920x1080, -errorlogs (its own folder), -package (the build's bundled demo: the
  viewer ignores -data, BB138) and -logFile. Before and after, it records the owner's library hash and every
  Screenmanager value (read only: it never writes the registry) into <Out>\guard.txt and fails if they changed.
  Never passes -screen-*.
#>
param(
    [ValidateSet('A', 'B', 'All')][string]$Part = 'All',
    [Parameter(Mandatory = $true)][string]$Out,
    [string]$Game = '',
    [string]$GameDev = '',
    [string[]]$Only = @()
)
$ErrorActionPreference = 'Stop'
# PowerShell 5.1 leaves $PSScriptRoot empty in parameter defaults, so the players' defaults are set here.
if (-not $Game) { $Game = Join-Path $PSScriptRoot '..\..\Builds\Windows\SkiAreaDesignChallenge.exe' }
if (-not $GameDev) { $GameDev = Join-Path $PSScriptRoot '..\..\Builds\WindowsDev\SkiAreaDesignChallenge.exe' }
New-Item -ItemType Directory -Force $Out | Out-Null
$Out = (Resolve-Path $Out).Path
$guard = Join-Path $Out 'guard.txt'

function Get-DemoPackage([string]$exe) {
    $demo = Join-Path (Split-Path $exe) 'SkiAreaDesignChallenge_Data\StreamingAssets\Demo'
    $dirs = @(Get-ChildItem -Directory $demo -ErrorAction SilentlyContinue)
    if ($dirs.Count -ne 1) { throw "Expected one bundled demo under $demo, found $($dirs.Count)" }
    return $dirs[0].FullName
}

# The owner's library: every save file's path, size and time, hashed (no file is opened for writing).
function Get-LibraryHash {
    $root = Join-Path $env:LOCALAPPDATA 'SkiAreaDesignChallenge'
    $lines = Get-ChildItem -Recurse -File $root -ErrorAction SilentlyContinue |
        Where-Object { $_.FullName -notmatch '\\(Resorts|Logs|Cache|cache-v\d+)\\' } |
        Sort-Object FullName | ForEach-Object { "$($_.FullName)|$($_.Length)|$($_.LastWriteTimeUtc.Ticks)" }
    $sha = [System.Security.Cryptography.SHA256]::Create()
    $bytes = [System.Text.Encoding]::UTF8.GetBytes(($lines -join "`n"))
    return (($sha.ComputeHash($bytes) | ForEach-Object { $_.ToString('x2') }) -join '') + " ($(@($lines).Count) files)"
}

# Every Screenmanager value of the player's prefs key, read only.
function Get-ScreenValues {
    $settings = Get-Content (Join-Path $PSScriptRoot '..\..\ProjectSettings\ProjectSettings.asset')
    $company = (($settings | Select-String '^\s*companyName:\s*(.*)$').Matches[0].Groups[1].Value).Trim()
    $product = (($settings | Select-String '^\s*productName:\s*(.*)$').Matches[0].Groups[1].Value).Trim()
    $key = "HKCU:\Software\$company\$product"
    if (-not (Test-Path $key)) { return @("(no key $key)") }
    $item = Get-ItemProperty $key
    return @($item.PSObject.Properties | Where-Object { $_.Name -like 'Screenmanager*' } | Sort-Object Name | ForEach-Object {
        $v = $_.Value
        if ($v -is [byte[]]) { $v = [System.Text.Encoding]::ASCII.GetString($v).TrimEnd([char]0) }
        "$($_.Name)=$v"
    })
}

function Write-Guard([string]$when) {
    $lib = Get-LibraryHash
    $screen = Get-ScreenValues
    Add-Content $guard "[$when $(Get-Date -Format o)]"
    Add-Content $guard "library $lib"
    $screen | ForEach-Object { Add-Content $guard "  $_" }
    return @{ Library = $lib; Screen = ($screen -join "`n") }
}

$legs = @(
    # name, part, development, arguments
    @('high-drawn-guests',   'A', $false, '-quality high -drawnresort -guests 3000'),
    @('high-cold',           'A', $false, '-quality high -drawnresort -guests 3000 -nowarmup'),
    @('high-top-speed',      'A', $false, '-quality high -drawnresort -guests 3000 -benchspeed 4'),
    @('high-night-top-speed','A', $false, '-quality high -drawnresort -guests 3000 -benchuntil 21:00 -benchspeed 4'),
    @('high-pointer-hud',    'A', $false, '-quality high -drawnresort -guests 3000 -withhud -benchpointer'),
    @('medium-drawn-guests', 'A', $false, '-quality medium -drawnresort -guests 3000'),
    @('high',                'A', $false, '-quality high'),
    @('high-lifts40',        'A', $false, '-quality high -liftbench 40'),
    @('high-dev-drawn-guests','B', $true, '-quality high -laps 1 -drawnresort -guests 3000 -benchsave 5'),
    @('high-dev-featureab',  'B', $true,  '-quality high -laps 2 -drawnresort -guests 3000 -featureab'),
    @('designbench',         'B', $false, '-quality high -drawnresort')
)

$before = Write-Guard 'before'
$failed = @()
foreach ($leg in $legs) {
    $name, $legPart, $dev, $legArgs = $leg
    if ($Part -ne 'All' -and $legPart -ne $Part) { continue }
    if ($Only.Count -gt 0 -and $Only -notcontains $name) { continue }
    $exe = if ($dev) { $GameDev } else { $Game }
    if (-not (Test-Path $exe)) { throw "Missing player: $exe" }
    $package = Get-DemoPackage $exe
    $logs = Join-Path $Out "errorlogs\$name"
    New-Item -ItemType Directory -Force $logs | Out-Null
    $what = if ($name -eq 'designbench') { "-designbench `"$Out\$name.json`"" } else { "-benchmark `"$Out\$name.json`"" }
    $cmd = "$legArgs -benchres 1920x1080 -errorlogs `"$logs`" -package `"$package`" $what -logFile `"$Out\$name.log`""
    Write-Host "[set] $name ($(Get-Date -Format HH:mm:ss)): $cmd"
    $p = Start-Process -FilePath $exe -ArgumentList $cmd -PassThru -Wait
    $ok = Test-Path (Join-Path $Out "$name.json")
    Write-Host "[set] $name exited $($p.ExitCode)$(if (-not $ok) { ', NO REPORT' })"
    if (-not $ok) { $failed += $name }
}
$after = Write-Guard 'after'
if ($before.Library -ne $after.Library) { Write-Host '[set] WARNING: the owner''s library changed during the set'; $failed += 'library' }
if ($before.Screen -ne $after.Screen) { Write-Host '[set] WARNING: Screenmanager values changed during the set (see guard.txt; nothing was written back)'; $failed += 'screen' }

if ($failed.Count) { Write-Host "[set] problems: $($failed -join ', ')"; exit 1 }
Write-Host "[set] done: $Out"
exit 0
