# Brings every one of the player's saves (and their areas) into a demo data folder that lasts between demos, so a demo
# build opens at the title with Load game listing all of them. The player's own save folder ($Mine) is ONLY READ, never
# written, moved or deleted: a demo build may write newer formats, so it only ever plays copies in $Demo. Games saved inside the demo stay: a save is copied in when the demo
# folder lacks it or the player's own copy is newer, and a copy the demo saved over (newer) is kept.
# Writes <demo>\pick.txt: "<n> saves" or "none".
param(
    [string]$Demo = (Join-Path $env:LOCALAPPDATA 'SkiAreaDesignChallenge-demo'),
    [string]$Mine = (Join-Path $env:LOCALAPPDATA 'SkiAreaDesignChallenge')
)
$ErrorActionPreference = 'Stop'
New-Item -ItemType Directory -Force $Demo | Out-Null
$pickFile = Join-Path $Demo 'pick.txt'
function Get-SaveTime($folder) {
    $json = Join-Path $folder 'save.json'
    if (Test-Path $json) { (Get-Item $json).LastWriteTimeUtc } else { [datetime]::MinValue }
}
# Library folders aren't always named by package id: map each manifest's id to its folder.
$packages = @{}
Get-ChildItem (Join-Path $Mine 'Resorts') -Directory -ErrorAction SilentlyContinue | ForEach-Object {
    $manifest = Join-Path $_.FullName 'manifest.json'
    if (Test-Path $manifest) { $packages[(Get-Content $manifest -Raw | ConvertFrom-Json).PackageId] = $_ }
}
$count = 0; $copied = 0; $newest = $null; $newestTime = [datetime]::MinValue
New-Item -ItemType Directory -Force (Join-Path $Demo 'Resorts') | Out-Null
foreach ($areaDir in (Get-ChildItem (Join-Path $Mine 'Saves') -Directory -ErrorAction SilentlyContinue)) {
    $area = $areaDir.Name
    if (-not $packages.ContainsKey($area)) { continue }   # the area left the library: the save can't open
    $package = $packages[$area]
    $demoPackage = Join-Path (Join-Path $Demo 'Resorts') $package.Name
    $demoManifest = Join-Path $demoPackage 'manifest.json'
    if (-not (Test-Path $demoManifest) -or (Get-Item (Join-Path $package.FullName 'manifest.json')).LastWriteTimeUtc -gt (Get-Item $demoManifest).LastWriteTimeUtc) {
        if (Test-Path $demoPackage) { Remove-Item -Recurse -Force $demoPackage }   # the area changed since (a re-key, a rebuild)
        Copy-Item -Recurse $package.FullName (Join-Path $Demo 'Resorts')
    }
    $demoSaves = Join-Path $Demo "Saves\$area"
    New-Item -ItemType Directory -Force $demoSaves | Out-Null
    foreach ($save in (Get-ChildItem $areaDir.FullName -Directory)) {
        if (-not (Test-Path (Join-Path $save.FullName 'save.json'))) { continue }
        $count++
        $mineTime = Get-SaveTime $save.FullName
        if ($mineTime -gt $newestTime) { $newestTime = $mineTime; $newest = $area }
        $there = Join-Path $demoSaves $save.Name
        if ((Test-Path $there) -and (Get-SaveTime $there) -ge $mineTime) { continue }   # the demo's copy is as new or newer
        if (Test-Path $there) { Remove-Item -Recurse -Force $there }
        Copy-Item -Recurse $save.FullName $demoSaves
        $copied++
    }
}
if ($count -eq 0) { 'none' | Set-Content $pickFile; exit 0 }
# Continue on the title opens the area of the newest of the player's saves.
"{`"Version`": 1, `"Opened`": {`"$newest`": `"2099-01-01T00:00:00Z`"}}" | Set-Content -Encoding ascii (Join-Path $Demo 'recent.json')
"$count saves ($copied brought in fresh)" | Set-Content $pickFile
