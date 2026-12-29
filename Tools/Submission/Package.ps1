#requires -Version 7.0
[CmdletBinding()]
param(
    [string]$Player = 'Builds/DisplayCheck/Player',
    [string]$Output = 'Builds/Submission',
    [string]$Version
)

$ErrorActionPreference = 'Stop'
$project = (Resolve-Path -LiteralPath "$PSScriptRoot/../..").Path
$source = (Resolve-Path -LiteralPath ([IO.Path]::GetFullPath($Player, $project))).Path
$outputRoot = [IO.Path]::GetFullPath($Output, $project)
if (!$Version) {
    $Version = (Select-String -LiteralPath "$project/ProjectSettings/ProjectSettings.asset" -Pattern '^  bundleVersion: (.+)$').Matches[0].Groups[1].Value.Trim()
}
if ($Version -notmatch '^\d[\w.-]*$') { throw 'Invalid version' }
$game = 'InToTheRabbitHole'
$data = "${game}_Data"
$boot = Get-Content -LiteralPath "$source/$data/boot.config" -Raw
if ($boot -notmatch '(?m)^build-guid=([0-9a-f]{32})\s*$') { throw 'Missing build GUID' }
$guid = $Matches[1]
if ($boot -match '(?m)^(player-connection-debug|wait-for-native-debugger|profiler-enable|connect-profiler)=1') {
    throw 'Debug player settings detected'
}
$assembly = [Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes("$source/$data/Managed/Assembly-CSharp.dll"))
if ($assembly.Contains('CDisplayProbe')) { throw 'Display test code is present' }
$required = @("$data/level0", "$data/level1", "$data/globalgamemanagers", "$data/app.info")
foreach ($font in 'GowunBatang','Lora','Lucide','Pretendard') {
    $required += "$data/StreamingAssets/ThirdPartyNotices/$font.txt"
}
foreach ($file in $required) {
    if (!(Get-Item -LiteralPath "$source/$file").Length) { throw "Empty file: $file" }
}

# Select only the Windows Mono player, never the surrounding test directory.
$files = [ordered]@{}
foreach ($root in "$game.exe",'UnityPlayer.dll','UnityCrashHandler64.exe','D3D12','MonoBleedingEdge',$data) {
    $item = Get-Item -LiteralPath "$source/$root" -Force
    if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Link: $root" }
    $entries = if ($item.PSIsContainer) { Get-ChildItem -LiteralPath $item.FullName -Recurse -Force } else { $item }
    foreach ($entry in $entries) {
        $name = [IO.Path]::GetRelativePath($source,$entry.FullName).Replace('\','/')
        if (($entry.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
            $name -match 'DoNotShip|BackUpThisFolder|(^|/)GameplayStats/|\.(pdb|log|csv|cs|mp4|zip|dmp|bak|tmp)$') {
            throw "Unexpected content: $name"
        }
        if (!$entry.PSIsContainer) { $files[$name] = $entry.FullName }
    }
}
$name = "$game-Demo-$Version-Win64"
$folder = Join-Path $outputRoot ("{0}-{1}" -f (Get-Date -Format 'yyyyMMdd-HHmmss'),$guid.Substring(0,8))
if ([IO.Path]::GetRelativePath($source, $folder) -notmatch '^\.\.[\\/]' -and
    [IO.Path]::GetPathRoot($source) -eq [IO.Path]::GetPathRoot($folder)) { throw 'Output must be outside Player' }
[void](New-Item -ItemType Directory -Path $folder)
$readme = [IO.File]::ReadAllText("$PSScriptRoot/README.txt").Replace('{{VERSION}}',$Version) -replace '\r?\n',"`r`n"
$files['README.txt'] = Join-Path $folder 'README.txt'
[IO.File]::WriteAllText($files['README.txt'],$readme,[Text.UTF8Encoding]::new($true))
$partial = Join-Path $folder "$name.partial"
$archive = [IO.Compression.ZipFile]::Open($partial,'Create')
try {
    foreach ($pair in $files.GetEnumerator()) {
        [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive,$pair.Value,$pair.Key,'Fastest')
    }
} finally {
    $archive.Dispose()
}
$extract = Join-Path $folder 'Extracted'
[IO.Compression.ZipFile]::ExtractToDirectory($partial,$extract)
if (@(Get-ChildItem -LiteralPath $extract -File -Recurse -Force).Count -ne $files.Count) { throw 'File count mismatch' }
$manifest = foreach ($pair in $files.GetEnumerator()) {
    $hash = (Get-FileHash -LiteralPath $pair.Value -Algorithm SHA256).Hash
    if ((Get-FileHash -LiteralPath (Join-Path $extract $pair.Key) -Algorithm SHA256).Hash -ne $hash) {
        throw "Checksum mismatch: $($pair.Key)"
    }
    "$hash  $($pair.Key)"
}
$manifest | Set-Content -LiteralPath "$folder/files.sha256" -Encoding utf8
$digest = (Get-FileHash -LiteralPath $partial -Algorithm SHA256).Hash
"$digest  $name.zip" | Set-Content -LiteralPath "$folder/$name.zip.sha256" -Encoding ascii
$report = [ordered]@{ version=$Version; buildGuid=$guid; files=$files.Count; bytes=(Get-Item $partial).Length; sha256=$digest }
$report | ConvertTo-Json | Set-Content -LiteralPath "$folder/verification.json" -Encoding utf8
Rename-Item -LiteralPath $partial -NewName "$name.zip"
Write-Output "$folder/$name.zip"
Write-Output $report
