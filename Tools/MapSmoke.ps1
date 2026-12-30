param([ValidateSet('ColorRush','CrateWars')][string]$Mode='ColorRush')
$ErrorActionPreference='Stop'
foreach ($size in 2,3) {
    $special = if ($size -eq 2) { 'Crossfire' } else { 'Skybreak' }
    foreach ($map in $special,'Factory') {
        Write-Output "$Mode $map ${size}v$size"
        $settings = @{ TeamSize=$size; Map=$map }
        $settings[$Mode]=$true
        & (Join-Path $PSScriptRoot 'ArenaSmoke.ps1') @settings
    }
}
