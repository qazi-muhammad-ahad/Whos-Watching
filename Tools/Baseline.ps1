# Each suite owns the same local transport port. Run sequentially and report every failure.
$ErrorActionPreference = 'Stop'
$project = Split-Path $PSScriptRoot -Parent
$player = Join-Path $project 'Builds/Development/WhosWatching.exe'
if (!(Test-Path -LiteralPath $player)) { throw 'Build Windows probes in Unity before running the baseline.' }
New-Item -ItemType Directory -Force (Join-Path $project 'Logs') | Out-Null
$failed = @()
foreach ($suite in 'Smoke','JumpSmoke','GazeSmoke','ScreenGazeSmoke','AppearanceSmoke','ArenaSmoke') {
    $counts = if ($suite -in 'Smoke','GazeSmoke','ScreenGazeSmoke') { 2,4 } else { 0 }
    foreach ($count in $counts) {
        $parameters = @{}
        $label = $suite
        if ($count) {
            $parameters.Players = $count
            $label += " ($count players)"
        }
        Write-Output "Running $label"
        try {
            & (Join-Path $PSScriptRoot "$suite.ps1") @parameters
        } catch {
            $failed += $label
            Write-Warning $_.Exception.Message
        }
    }
}
if ($failed.Count) { throw "Failed baseline checks — $($failed -join ', ')" }
Write-Output 'All nine multiplayer baseline runs passed.'
