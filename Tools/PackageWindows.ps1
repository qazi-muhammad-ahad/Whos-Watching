param(
    [Parameter(Mandatory=$true)][string]$Archive,
    [switch]$VerifyOnly
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$root = (Resolve-Path (Join-Path $PSScriptRoot '../Builds/Windows')).Path
$path = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Archive)
if ($path.StartsWith($root + '\', [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Keep the archive outside Builds/Windows.'
}

# Package only the player from the Windows build, excluding Unity backup data.
$items = @('D3D12','MonoBleedingEdge','WhosWatching_Data','dstorage.dll',
    'dstoragecore.dll','UnityCrashHandler64.exe','UnityPlayer.dll','WhosWatching.exe')
$files = [ordered]@{}
foreach ($item in $items) {
    foreach ($file in Get-ChildItem -LiteralPath (Join-Path $root $item) -Recurse -File -Force) {
        $files.Add($file.FullName.Substring($root.Length + 1).Replace('\','/'), $file.FullName)
    }
}
foreach ($name in 'WhosWatching_Data/level0','WhosWatching_Data/Managed/WhosWatching.Runtime.dll') {
    if (!$files.Contains($name)) { throw "Missing $name" }
}
if (Select-String -LiteralPath $files['WhosWatching_Data/RuntimeInitializeOnLoads.json'] -Pattern 'ArenaProbe|SmokeProbe' -Quiet) {
    throw 'Development probes detected. Rebuild the release player.'
}
if (!$VerifyOnly) {
    # Create refuses to overwrite an existing archive.
    $zip = [IO.Compression.ZipFile]::Open($path, 'Create')
    try {
        foreach ($name in $files.Keys) {
            [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $files[$name], $name)
        }
    } finally { $zip.Dispose() }
}
$zip = [IO.Compression.ZipFile]::OpenRead($path)
try {
    if ($zip.Entries.Count -ne $files.Count) { throw 'Archive file count mismatch.' }
    foreach ($name in $files.Keys) {
        $entry = $zip.GetEntry($name)
        if (!$entry) { throw "Missing archive entry $name" }
        $stream = $entry.Open()
        try {
            if ((Get-FileHash -InputStream $stream).Hash -ne (Get-FileHash -LiteralPath $files[$name]).Hash) {
                throw "Content mismatch for $name"
            }
        } finally { $stream.Dispose() }
    }
} finally { $zip.Dispose() }
Write-Output "Verified $($files.Count) files"
Get-FileHash -LiteralPath $path
