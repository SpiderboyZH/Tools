#requires -Version 7.4
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Tag,
    [Parameter(Mandatory)][string]$WorkingDirectory,
    [Parameter(Mandatory, ParameterSetName='CI')][switch]$FromGitHub,
    [Parameter(Mandatory, ParameterSetName='Offline')][string]$VpkPackage,
    [Parameter(ParameterSetName='Offline')][string]$PreviousDirectory,
    [string]$Dotnet = 'dotnet'
)
. "$PSScriptRoot/Release.ps1"
$version = Get-PaperVersion $Tag
$bridge = $version -ceq $BridgeVersion
$baseVersion = 'none'
$basePackage = $null
if ($bridge -and $PreviousDirectory) { throw 'Pass no previous package for the full-only 4.2.1 bridge.' }
if (!$bridge -and !$FromGitHub -and !$PreviousDirectory) { throw 'Later versions require the previous Tools release.' }
$source = (Resolve-Path -LiteralPath "$PSScriptRoot/../../papermind/src").Path
if (Test-Path -LiteralPath $WorkingDirectory) { throw 'Use a new working directory.' }
$stageRoot = (New-Item -ItemType Directory -Path $WorkingDirectory).FullName
$staged = Join-Path $stageRoot 'src'
$output = Join-Path $stageRoot 'dist'
if ($FromGitHub) {
    if ($env:GITHUB_ACTIONS -ne 'true' -or $env:GITHUB_REPOSITORY -ne $PaperRepo -or
        $env:GITHUB_REF -cne "refs/tags/$Tag") { throw 'Expected a tag push in the source repository.' }
    $baseVersion = Get-PaperBaseline $Tag
    if (!$bridge) {
        $PreviousDirectory = (New-Item -ItemType Directory -Path "$stageRoot/base").FullName
        foreach ($name in 'releases.win.json',"PaperMind.Desktop-$baseVersion-full.nupkg") {
            Invoke-WebRequest "https://github.com/$PaperRepo/releases/download/v$baseVersion/$name" -OutFile "$PreviousDirectory/$name"
        }
    }
    $VpkPackage = Join-Path $stageRoot 'vpk.1.2.161.nupkg'
    Invoke-WebRequest 'https://api.nuget.org/v3-flatcontainer/vpk/1.2.161/vpk.1.2.161.nupkg' -OutFile $VpkPackage
}
if (!$bridge) {
    $previous = Get-Content -Raw -LiteralPath "$PreviousDirectory/releases.win.json" -Encoding utf8 | ConvertFrom-Json
    $full = @($previous.Assets | Where-Object Type -CEQ 'Full')
    if ($full.Count -ne 1) { throw 'Expected a single previous full package.' }
    if (!$FromGitHub) { $baseVersion = Get-PaperVersion ('v' + $full[0].Version) }
    if ([version]$baseVersion -ge [version]$version) { throw 'The tag must be newer than the previous release.' }
    Test-PaperAsset $full[0] $PreviousDirectory $baseVersion 'Full'
    $basePackage = (Get-Item -LiteralPath "$PreviousDirectory/PaperMind.Desktop-$baseVersion-full.nupkg").FullName
    Test-PaperPackage $basePackage $baseVersion
}
Write-Host "Building $version for $PaperRepo, previous release: $baseVersion"

# Use the NuGet.org-signed package already verified for 4.2.0. No global tool installation.
$hash = 'AC9BE73846D9A7A76483F8684ABD1503CD50703B992727429DCDC045589C5E08'
if ((Get-FileHash -LiteralPath $VpkPackage -Algorithm SHA256).Hash -cne $hash) { throw 'Unexpected vpk package.' }
$runtimes = & $Dotnet --list-runtimes
if ($LASTEXITCODE -ne 0) { throw 'dotnet --list-runtimes failed.' }
$tfm = if ($runtimes -match '^Microsoft\.NETCore\.App 10\.0\.') { 'net10.0' }
       elseif ($runtimes -match '^Microsoft\.NETCore\.App 8\.0\.') { 'net8.0' }
       else { throw 'Requires the .NET 10 or 8 runtime.' }
[IO.Compression.ZipFile]::ExtractToDirectory((Resolve-Path -LiteralPath $VpkPackage).Path, "$stageRoot/vpk")
$toolDll = "$stageRoot/vpk/tools/$tfm/any/vpk.dll"
$toolHost = $Dotnet
function Invoke-PaperMindVpk {
    if ($args[0] -cne 'pack') { throw 'Only pack is permitted.' }
    & $toolHost $toolDll --skip-updates @args
    if ($LASTEXITCODE -ne 0) { throw 'Velopack pack failed.' }
}

# Work on a fresh copy. Keep historical references and the fixed test fixture at 4.2.0.
New-Item -ItemType Directory -Path $staged | Out-Null
Get-ChildItem -LiteralPath $source -File -Exclude 'project.zip' | Copy-Item -Destination $staged
$main = [IO.File]::ReadAllText("$staged/Main.cs")
if ($main -notmatch 'AssemblyVersion\("(\d+\.\d+\.\d+)\.0"\)') { throw 'Missing assembly version.' }
$old = $Matches[1]
foreach ($name in 'Main.cs','app.manifest','Cards.cs','Connections.cs','Lookup.cs','ParallelPdf.cs','WindowsWire.cs','README.md','UPDATE.md','DesktopUpdate.cs','UpdatePanel.cs','UpdateVerify.cs') {
    $file = Join-Path $staged $name
    $text = [IO.File]::ReadAllText($file)
    if ($name -in 'DesktopUpdate.cs','UpdatePanel.cs','UpdateVerify.cs','README.md','UPDATE.md') {
        if (!$text.Contains($PaperRepo)) { throw "Missing public update URL in $name." }
    }
    if ($name.EndsWith('.md')) {
        $text = $text.Replace("# PaperMind $old", "# PaperMind $version").Replace("PaperMind-$old-Setup.exe","PaperMind-$version-Setup.exe")
    } elseif ($name -ne 'UpdateVerify.cs') {
        $text = $text.Replace($old, $version)
    }
    [IO.File]::WriteAllText($file, $text, [Text.UTF8Encoding]::new($false))
}
& "$staged/build.ps1"
& "$staged/Make-Release.ps1" -OutputDir $output -BasePackage $basePackage -Vpk 'Invoke-PaperMindVpk' -KeepWork:(!$FromGitHub)
$files = Test-PaperRelease $output $Tag $baseVersion
if (!$bridge) {
    $rebuilt = Join-Path $stageRoot 'reconstructed.nupkg'
    & $toolHost $toolDll --skip-updates delta patch --base $basePackage --patch "$output/PaperMind.Desktop-$version-delta.nupkg" --output $rebuilt
    if ($LASTEXITCODE -ne 0) { throw 'Delta reconstruction failed.' }
    $newIndex = Get-Content -Raw -LiteralPath "$output/releases.win.json" -Encoding utf8 | ConvertFrom-Json
    $entry = $newIndex.Assets | Where-Object Type -CEQ 'Full'
    if ($entry.NotesMarkdown.Trim() -cne ('PM-Contents-SHA256: ' + (Get-PaperContentHash $rebuilt))) {
        throw 'The reconstructed package differs from the new full release.'
    }
    Write-Host "Verified reconstruction $baseVersion -> $version"
}
foreach ($file in $files) {
    Write-Host "$((Get-FileHash -LiteralPath $file.FullName).Hash)  $($file.Name)"
}
if ($FromGitHub) {
    "base=$baseVersion" | Add-Content -LiteralPath $env:GITHUB_OUTPUT -Encoding utf8
}
