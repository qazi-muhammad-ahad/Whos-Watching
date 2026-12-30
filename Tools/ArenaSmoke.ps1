param([switch]$BotRoutes, [switch]$Integration, [switch]$ProfileRound, [switch]$CaptureHud, [ValidateSet("Arena","Crossfire","Skybreak","Factory")][string]$Map="Arena", [switch]$Ownership, [switch]$Supply, [switch]$Submission, [switch]$Snatch, [switch]$ColorRush, [switch]$CrateWars, [ValidateSet(2,3)][int]$TeamSize=2)
$ErrorActionPreference = 'Stop'
$label = if ($Integration) { 'Integration' } elseif ($Ownership) { 'Ownership' } elseif ($Supply) { 'Supply' } elseif ($Submission) { 'Submission' } elseif ($Snatch) { 'Snatch' } elseif ($ColorRush) { 'ColorRush' } elseif ($CrateWars) { 'CrateWars' } else { 'Arena' }
if ($BotRoutes) { $label += "-Bots" }
if ($TeamSize -eq 3) { $label += '3' }
if ($Map -ne 'Arena') { $label += "-$Map" }
$project = Split-Path $PSScriptRoot -Parent
$running = @()
try {
    for ($i=0; $i -lt 2; $i++) {
        $role = if ($i -eq 0) { 'host' } else { 'client' }
        $log = Join-Path $project "Logs/$label-$i.log"
        $arguments = @('-batchmode','-nographics','-wwArena',$role,'-logFile',('"'+$log+'"'))
        if ($CaptureHud -and $i -eq 0) {
            $arguments = @('-screen-fullscreen','0','-screen-width','1280','-screen-height','720','-wwHud','-wwArena',$role,'-logFile',('"'+$log+'"'))
        }
        if ($BotRoutes) { $arguments += "-wwBotRoutes" }
        if ($Integration) { $arguments += '-wwIntegration' }
        if ($ProfileRound) { $arguments += '-wwProfile' }
        $arguments += @('-wwMap',$Map)
        if ($TeamSize -eq 3) { $arguments += '-wwThree' }
        if ($Ownership) { $arguments += '-wwOwnership' }
        if ($CrateWars) { $arguments += '-wwCrateWars' }
        if ($ColorRush) { $arguments += '-wwColorRush' }
        if ($Snatch) { $arguments += '-wwSnatch' }
        if ($Submission) { $arguments += '-wwSubmission' }
        if ($Supply) { $arguments += '-wwSupply' }
        $running += Start-Process -FilePath (Join-Path $project 'Builds/Development/WhosWatching.exe') -ArgumentList $arguments -WindowStyle Hidden -PassThru
        Start-Sleep -Seconds 2
    }
    $deadline = (Get-Date).AddSeconds(120)
    while (@($running | Where-Object { !$_.HasExited }).Count) {
        if ((Get-Date) -gt $deadline) { throw 'Arena acceptance timeout.' }
        if (@($running | Where-Object { $_.HasExited -and $_.ExitCode -ne 0 }).Count) {
            Get-Content "$project/Logs/$label-*.log" | Select-String 'WW_ARENA (FAIL|PASS)|WW_ARENA_DIAGNOSTIC'
            throw "$label peer failed"
        }
        Start-Sleep -Milliseconds 300
    }
    for ($i=0; $i -lt 2; $i++) {
        $log = Join-Path $project "Logs/$label-$i.log"
        $result = Select-String -LiteralPath $log -Pattern 'WW_ARENA (PASS|FAIL)'
        $result.Line
        if ($running[$i].ExitCode -ne 0 -or -not $result -or $result.Line -notmatch 'WW_ARENA PASS') { throw "Arena acceptance failed: $log" }
        if (Select-String -LiteralPath $log -Pattern 'Exception:|\[Error\]') { throw "Runtime error: $log" }
    }
} finally { foreach ($process in $running) { if (-not $process.HasExited) { Stop-Process -Id $process.Id } } }

