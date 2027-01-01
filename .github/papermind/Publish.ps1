#requires -Version 7.4
param(
    [Parameter(Mandatory)][string]$Tag,
    [Parameter(Mandatory)][string]$BaseVersion,
    [Parameter(Mandatory)][string]$Folder
)
. "$PSScriptRoot/Release.ps1"
if ($env:GITHUB_ACTIONS -ne 'true' -or $env:GITHUB_EVENT_NAME -ne 'push' -or
    $env:GITHUB_REPOSITORY -ne $PaperRepo -or $env:GITHUB_REF -cne "refs/tags/$Tag" -or !$env:GH_TOKEN) {
    throw 'Only the tagged GitHub Actions publish job can publish.'
}
$files = Test-PaperRelease $Folder $Tag $BaseVersion
if ((Get-PaperBaseline $Tag) -ne $BaseVersion) {
    throw 'The latest public release changed during the build. Rebuild against the new baseline.'
}
$headers = @{ Authorization = "Bearer $env:GH_TOKEN"; Accept = 'application/vnd.github+json' }
$tagCommit = Invoke-RestMethod -Uri "$PaperApi/commits/$Tag" -Headers $headers -MaximumRedirection 0
if (!$env:GITHUB_SHA -or $tagCommit.sha -ne $env:GITHUB_SHA) { throw 'The pushed tag no longer matches the build.' }
$notes = "Windows x64 · $Tag"
if ($BaseVersion -eq 'none') { $notes += ' · 完整过渡版，后续更新由 Tools 提供' }
else { $notes += " · 增量更新基于 v$BaseVersion" }
$body = @{
    tag_name = $Tag
    name = "PaperMind $Tag"
    body = "$($notes)。首次安装请下载 PaperMind-$($Tag.Substring(1))-Setup.exe。"
    draft = $true
    prerelease = $false
} | ConvertTo-Json

# Fail closed: never overwrite a published version or make a partial upload public.
$draft = Invoke-RestMethod -Method Post -Uri "$PaperApi/releases" -Headers $headers -MaximumRedirection 0 -ContentType 'application/json; charset=utf-8' -Body $body
if (!$draft.draft -or $draft.tag_name -cne $Tag -or !$draft.id) { throw 'Invalid draft response.' }
$id = [long]$draft.id
Write-Host "Created draft $id. If verification fails, inspect the unpublished draft before retrying."
foreach ($file in $files) {
    $uri = "https://uploads.github.com/repos/$PaperRepo/releases/$id/assets?name=$($file.Name)"
    $asset = Invoke-RestMethod -Method Post -Uri $uri -Headers $headers -MaximumRedirection 0 -InFile $file.FullName -ContentType 'application/octet-stream'
    $digest = 'sha256:' + (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash
    if ($asset.name -cne $file.Name -or $asset.state -ne 'uploaded' -or $asset.size -ne $file.Length -or $asset.digest -ne $digest) {
        throw "Upload verification failed for $($file.Name). Draft $id remains unpublished."
    }
    Write-Host "Verified $($file.Name) $digest"
}
$release = Invoke-RestMethod -Method Patch -Uri "$PaperApi/releases/$id" -Headers $headers -MaximumRedirection 0 -ContentType 'application/json' -Body '{"draft":false,"make_latest":"true"}'
if ($release.draft -or $release.prerelease -or $release.tag_name -cne $Tag -or $release.assets.Count -ne $files.Count) {
    throw 'Unexpected final release state. Check the GitHub release before retrying.'
}
Write-Host "Published $($release.html_url)"
