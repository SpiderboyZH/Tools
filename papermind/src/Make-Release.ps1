# Build offline first with build.ps1. This step never contacts a Git remote or publishes a release.
[CmdletBinding()]
param(
    [string]$AppDir=(Join-Path $PSScriptRoot 'check'),
    [string]$OutputDir=(Join-Path $PSScriptRoot 'Releases'),
    [string]$BasePackage,
    [string]$Vpk='vpk',
    [string]$Dotnet='dotnet',
    [string]$NotesFile,
    [switch]$WithPortable,
    [switch]$KeepWork
)
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
function Get-PaperContents([string]$Path) {
    $zip=[IO.Compression.ZipFile]::OpenRead($Path)
    $hash=[Security.Cryptography.SHA256]::Create()
    try {
        [string[]]$names=@($zip.Entries | ForEach-Object { $_.FullName })
        [array]::Sort($names,[StringComparer]::Ordinal)
        $text=[Text.StringBuilder]::new()
        foreach($name in $names) {
            if ($name.EndsWith('/')) {continue}
            $stream=$zip.GetEntry($name).Open()
            try {$hex=[BitConverter]::ToString($hash.ComputeHash($stream)).Replace('-','')}finally{$stream.Dispose()}
            $null=$text.Append($name).Append([char]9).Append($hex).Append([char]10)
        }
        [BitConverter]::ToString($hash.ComputeHash([Text.Encoding]::UTF8.GetBytes($text.ToString()))).Replace('-','')
    } finally { $zip.Dispose(); $hash.Dispose() }
}
$packageId='PaperMind.Desktop'
$AppDir=(Resolve-Path -LiteralPath $AppDir).Path
$exe=Join-Path $AppDir 'PaperMind.exe'
$version=[Reflection.AssemblyName]::GetAssemblyName($exe).Version
if($version.Revision -ne 0){throw 'Use major.minor.patch.0 for the Windows assembly.'}
$v=$version.ToString(3)
if($v -eq '4.2.1' -and $BasePackage){throw 'The 4.2.1 bridge must not be built against a 4.2.0 baseline.'}
if(!(Test-Path -LiteralPath $OutputDir)){New-Item -ItemType Directory -Path $OutputDir | Out-Null}
$OutputDir=(Resolve-Path -LiteralPath $OutputDir).Path
if($v -eq '4.2.1' -and @(Get-ChildItem -LiteralPath $OutputDir -Force).Count){
    throw 'Build the 4.2.1 bridge into a new, empty directory. Keep existing 4.2.0 files unchanged.'
}
$full="$packageId-$v-full.nupkg"
$setup="PaperMind-$v-Setup.exe"
if((Test-Path -LiteralPath (Join-Path $OutputDir $full)) -or (Test-Path -LiteralPath (Join-Path $OutputDir $setup))){
    throw "Release $v already exists. Choose an empty output folder or increment the version."
}
$work=Join-Path ([IO.Path]::GetTempPath()) ('PaperMind-publish-'+[Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work | Out-Null
try {
    $content=Join-Path $work 'app'
    $stage=Join-Path $work 'dist'
    New-Item -ItemType Directory -Path $content,$stage|Out-Null
    # Do not ship the test runner, sample outputs, local credentials or the developer's library.
    foreach($name in 'PaperMind.exe','Velopack.dll','Newtonsoft.Json.dll','reading-rules.json'){
        Copy-Item -LiteralPath (Join-Path $AppDir $name) -Destination $content
    }
    if(!$BasePackage -and $v -ne '4.2.1'){
        $prior=@(Get-ChildItem -LiteralPath $OutputDir -File -Filter "$packageId-*-full.nupkg" |
          Where-Object { $_.Name -match '^PaperMind\.Desktop-(\d+\.\d+\.\d+)-full\.nupkg$' } |
          Sort-Object { [version]($_.Name -replace '^PaperMind\.Desktop-|-full\.nupkg$','') } -Descending)
        if($prior.Count){$BasePackage=$prior[0].FullName}
    }
    if($BasePackage){
        $base=Get-Item -LiteralPath $BasePackage
        if($base.Name -notmatch '^PaperMind\.Desktop-(\d+\.\d+\.\d+)-full\.nupkg$' -or [version]$Matches[1] -ge [version]$v){
            throw 'Expected the preceding PaperMind.Desktop-x.y.z-full.nupkg.'
        }
        if([version]$v -gt [version]'4.2.1' -and [version]$Matches[1] -lt [version]'4.2.1'){
            throw 'Use the Tools 4.2.1 bridge or a later Tools release as the delta base.'
        }
        $previousIndex=Join-Path $base.DirectoryName 'releases.win.json'
        if(Test-Path -LiteralPath $previousIndex) {
            $old=Get-Content -LiteralPath $previousIndex -Encoding UTF8 -Raw|ConvertFrom-Json
            $match=@($old.Assets|Where-Object FileName -eq $base.Name)
            if($match.Count -ne 1 -or $match[0].SHA256 -ne (Get-FileHash -LiteralPath $base.FullName -Algorithm SHA256).Hash){throw 'Previous release does not match its feed.'}
        }
        Copy-Item -LiteralPath $base.FullName -Destination $stage
    }
    $opts=@('pack','--packId',$packageId,'--packVersion',$v,'--packDir',$content,'--mainExe','PaperMind.exe','--packTitle','PaperMind','--packAuthors','PaperMind','--runtime','win-x64','--channel','win','--icon',(Join-Path $PSScriptRoot 'PaperMind.ico'),'--outputDir',$stage,'--delta','BestSpeed')
    if(!$WithPortable){$opts+='--noPortable'}
    if($NotesFile){$opts+=@('--releaseNotes',(Resolve-Path -LiteralPath $NotesFile).Path)}
    if($Vpk.EndsWith('.dll',[StringComparison]::OrdinalIgnoreCase)){& $Dotnet $Vpk @opts}else{& $Vpk @opts}
    if($LASTEXITCODE -ne 0){throw "Velopack packaging failed ($LASTEXITCODE)"}
    $data=Get-Content -LiteralPath (Join-Path $stage 'releases.win.json') -Raw -Encoding UTF8|ConvertFrom-Json
    $items=@($data.Assets|Where-Object {$_.PackageId -eq $packageId -and $_.Version -eq $v -and $_.Type -in 'Full','Delta'})
    if(@($items|Where-Object FileName -eq $full).Count -ne 1){throw 'Missing full package.'}
    if($BasePackage -and @($items|Where-Object Type -eq 'Delta').Count -ne 1){throw 'No delta generated.'}
    foreach($entry in $items){
        $path=Join-Path $stage $entry.FileName
        if($entry.SHA256 -ne (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash){throw 'Package verification failed.'}
        if($entry.Type -eq 'Full') {
            $digest=Get-PaperContents $path
            $note=if($entry.PSObject.Properties['NotesMarkdown']){[string]$entry.NotesMarkdown}else{''}
            $entry|Add-Member NoteProperty NotesMarkdown ($note.TrimEnd()+[char]10+'PM-Contents-SHA256: '+$digest) -Force
        }
    }
    # Publish the index last. Keep previously generated deltas available for skipped versions.
    $index=Join-Path $OutputDir 'releases.win.json'
    $assets=@($items)
    if($v -ne '4.2.1' -and (Test-Path -LiteralPath $index)){
        $previous=Get-Content -LiteralPath $index -Encoding UTF8 -Raw|ConvertFrom-Json
        $assets+=@($previous.Assets|Where-Object { $_.PackageId -eq $packageId -and $_.Type -eq 'Delta' -and $_.Version -ne $v -and (Test-Path -LiteralPath (Join-Path $OutputDir $_.FileName)) }|Sort-Object {[version]$_.Version} -Descending|Select-Object -First 7)
    }
    $files=@($items|ForEach-Object{$_.FileName})
    foreach($name in $files){[IO.File]::Copy((Join-Path $stage $name),(Join-Path $OutputDir $name),$false)}
    [IO.File]::Copy((Join-Path $stage "$packageId-win-Setup.exe"),(Join-Path $OutputDir $setup),$false)
    if($WithPortable){[IO.File]::Copy((Join-Path $stage "$packageId-win-Portable.zip"),(Join-Path $OutputDir "PaperMind-$v-Portable.zip"),$false)}
    $tmp=$index+'.'+[Guid]::NewGuid().ToString('N')+'.tmp'
    [IO.File]::WriteAllText($tmp,(@{Assets=$assets}|ConvertTo-Json -Depth 10 -Compress),[Text.UTF8Encoding]::new($false))
    if(Test-Path -LiteralPath $index){[IO.File]::Replace($tmp,$index,($index+'.bak'))}else{[IO.File]::Move($tmp,$index)}
    Write-Output "Ready in $OutputDir. Nothing uploaded. For this GitHub release attach:"
    Write-Output 'releases.win.json'
    $assets|ForEach-Object{$_.FileName}
    Write-Output $setup
} finally {
    $resolved=(Resolve-Path -LiteralPath $work).Path
    if($resolved -ceq $work -and [IO.Path]::GetDirectoryName($resolved) -eq [IO.Path]::GetTempPath().TrimEnd('\') -and [IO.Path]::GetFileName($resolved) -match '^PaperMind-publish-[0-9a-f]{32}$' -and !((Get-Item -LiteralPath $resolved).Attributes.HasFlag([IO.FileAttributes]::ReparsePoint)) -and !(Get-ChildItem -LiteralPath $resolved -Recurse -Attributes ReparsePoint -Force)){
        if(!$KeepWork){Remove-Item -LiteralPath $resolved -Force -Recurse}
    }
}
