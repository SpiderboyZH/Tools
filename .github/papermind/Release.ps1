# Shared validation for the Windows build and the separate publishing job.
$ErrorActionPreference = 'Stop'
$PaperRepo = 'SpiderboyZH/Tools'
$BridgeVersion = '4.2.1'
$PaperApi = "https://api.github.com/repos/$PaperRepo"

function Get-PaperVersion([string]$Tag) {
    if ($Tag -cnotmatch '^v((?:0|[1-9][0-9]{0,4})(?:\.(?:0|[1-9][0-9]{0,4})){2})\z') {
        throw "Expected a stable tag such as v4.2.1."
    }
    $v = [version]$Matches[1]
    if ($v -lt [version]$BridgeVersion -or [Math]::Max($v.Major, [Math]::Max($v.Minor,$v.Build)) -gt 65534) {
        throw 'Version outside the supported Windows assembly range.'
    }
    return $v.ToString()
}

function Get-PaperBaseline([string]$Tag) {
    $target = Get-PaperVersion $Tag
    $best = $null
    for ($page = 1; ; $page++) {
        # The desktop client also reads this public feed without credentials.
        $releases = Invoke-RestMethod -Uri "$PaperApi/releases?per_page=100&page=$page" -TimeoutSec 60
        foreach ($r in $releases) {
            if ($r.draft -or $r.prerelease) { continue }
            if ($r.tag_name -eq $Tag) { throw "Release $Tag already exists." }
            $names = @($r.assets.name)
            if (!($names -like 'PaperMind.Desktop-*-full.nupkg') -and
                !($names -like 'PaperMind-*-Setup.exe') -and $r.name -notlike 'PaperMind*') { continue }
            # There are two incompatible 4.2.0 bases. Neither may be used for a delta.
            if ($r.tag_name -ceq 'v4.2.0') { continue }
            $version = Get-PaperVersion $r.tag_name
            if ([version]$version -ge [version]$target) { throw "Cannot publish $target after $version." }
            if (!$best -or [version]$version -gt [version]$best.version) {
                $best = @{version=$version; names=$names}
            }
        }
        if ($releases.Count -lt 100) { break }
    }
    if ($target -ceq $BridgeVersion) { return 'none' }
    if (!$best) { throw 'The Tools bridge release is missing. Never create deltas from either 4.2.0 build.' }
    foreach ($name in 'releases.win.json',"PaperMind.Desktop-$($best.version)-full.nupkg") {
        if ($best.names -cnotcontains $name) { throw "Previous release is missing $name." }
    }
    return $best.version
}

function Test-PaperAsset($Asset, [string]$Folder, [string]$Version, [string]$Type) {
    $name = "PaperMind.Desktop-$Version-$($Type.ToLowerInvariant()).nupkg"
    if ($Asset.PackageId -cne 'PaperMind.Desktop' -or $Asset.Version -cne $Version -or
        $Asset.Type -cne $Type -or $Asset.FileName -cne $name) { throw "Unexpected manifest entry for $name." }
    $file = Get-Item -LiteralPath (Join-Path $Folder $name)
    if ($file.Length -ne $Asset.Size -or $file.Length -le 0 -or $file.Length -gt 512MB -or
        (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash -ne $Asset.SHA256) {
        throw "Size or SHA-256 mismatch for $name."
    }
}

function Test-PaperPackage([string]$Package, [string]$Version) {
    # Inspect the actual shipped executable without loading or running it.
    $zip = [IO.Compression.ZipFile]::OpenRead($Package)
    $buffer = [IO.MemoryStream]::new()
    try {
        $reader = [IO.StreamReader]::new($zip.GetEntry('lib/app/sq.version').Open())
        try { [xml]$info = $reader.ReadToEnd() } finally { $reader.Dispose() }
        $m = $info.package.metadata
        if ($m.id -cne 'PaperMind.Desktop' -or $m.version -cne $Version -or
            $m.rid -cne 'win-x64' -or $m.channel -cne 'win' -or $m.mainExe -cne 'PaperMind.exe') {
            throw 'Wrong package, version, architecture or channel.'
        }
        $entry = $zip.GetEntry('lib/app/PaperMind.exe')
        if (!$entry -or $entry.Length -gt 512MB) { throw 'Invalid application entry.' }
        $s = $entry.Open()
        try { $s.CopyTo($buffer) } finally { $s.Dispose() }
        $buffer.Position = 0
        $pe = [Reflection.PortableExecutable.PEReader]::new($buffer)
        try {
            $md = [Reflection.Metadata.PEReaderExtensions]::GetMetadataReader($pe)
            if ($pe.PEHeaders.CoffHeader.Machine.ToString() -ne 'Amd64' -or
                $md.GetAssemblyDefinition().Version.ToString() -ne "$Version.0") { throw 'Wrong EXE version or architecture.' }
            foreach ($handle in $md.TypeDefinitions) {
                $type = $md.GetTypeDefinition($handle)
                if ($md.GetString($type.Name) -cne 'PaperFeed' -or $md.GetString($type.Namespace) -cne 'PaperMind') { continue }
                foreach ($fieldHandle in $type.GetFields()) {
                    $field = $md.GetFieldDefinition($fieldHandle)
                    if ($md.GetString($field.Name) -cne 'Repo') { continue }
                    $constant = $md.GetConstant($field.GetDefaultValue())
                    $repo = [Text.Encoding]::Unicode.GetString($md.GetBlobBytes($constant.Value))
                    if ($repo -ceq "https://github.com/$PaperRepo") { return }
                }
            }
            throw "Wrong or missing compiled update source. Expected $PaperRepo."
        } finally { $pe.Dispose() }
    } finally { $buffer.Dispose(); $zip.Dispose() }
}

function Get-PaperContentHash([string]$Package) {
    # Identical to PaperFeed.Contents: ZIP metadata may change after delta reconstruction.
    $zip = [IO.Compression.ZipFile]::OpenRead($Package)
    try {
        $text = [Text.StringBuilder]::new()
        [string[]]$names = $zip.Entries.FullName
        [array]::Sort($names, [StringComparer]::Ordinal)
        foreach ($name in $names) {
            if ($name.EndsWith('/')) { continue }
            $s = $zip.GetEntry($name).Open()
            try { $sha = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($s)) }
            finally { $s.Dispose() }
            $null = $text.Append($name).Append([char]9).Append($sha).Append([char]10)
        }
        return [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($text.ToString())))
    } finally { $zip.Dispose() }
}

function Test-PaperRelease([string]$Folder, [string]$Tag, [string]$BaseVersion) {
    $version = Get-PaperVersion $Tag
    $types = @('Full')
    if ($version -ceq $BridgeVersion) {
        if ($BaseVersion -cne 'none') { throw 'The bridge must contain only the full update.' }
    } else {
        if ([version](Get-PaperVersion "v$BaseVersion") -ge [version]$version) { throw 'Invalid baseline.' }
        $types += 'Delta'
    }
    $index = Join-Path $Folder 'releases.win.json'
    $assets = (Get-Content -Raw -Encoding utf8 -LiteralPath $index | ConvertFrom-Json).Assets
    if ($assets.Count -ne $types.Count) { throw 'Unexpected manifest count.' }
    foreach ($type in $types) {
        $match = @($assets | Where-Object Type -CEQ $type)
        if ($match.Count -ne 1) { throw "Expected exactly one $type package." }
        Test-PaperAsset $match[0] $Folder $version $type
    }
    $full = $assets | Where-Object Type -CEQ 'Full'
    $fullPath = Join-Path $Folder $full.FileName
    Test-PaperPackage $fullPath $version
    if ($full.NotesMarkdown.Trim() -cne ('PM-Contents-SHA256: ' + (Get-PaperContentHash $fullPath))) {
        throw 'Unexpected full package content digest.'
    }
    $setup = Join-Path $Folder "PaperMind-$version-Setup.exe"
    $stream = [IO.File]::OpenRead($setup)
    try {
        $stream.Position = $stream.Length - $full.Size
        if ([Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($stream)) -ne $full.SHA256) {
            throw 'The installer does not contain the expected full package.'
        }
    } finally { $stream.Dispose() }
    $files = @(Get-ChildItem -LiteralPath $Folder -Force)
    if ($files.Count -ne $types.Count + 2 -or ($files | Where-Object { $_.PSIsContainer -or $_.LinkType })) {
        throw 'Unexpected release files.'
    }
    return $files
}
