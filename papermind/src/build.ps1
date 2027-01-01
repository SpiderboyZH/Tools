param([switch]$Test,[switch]$UiTest,[switch]$ChatTest)
$ErrorActionPreference = 'Stop'
Push-Location -LiteralPath $PSScriptRoot
try {
  # Test fixtures are optional for a release build. Do not add them to project.zip.
  if ($Test -or $UiTest -or $ChatTest) {
    $localInputs = @('Verify.cs','CloudVerify.cs','ChatVerify.cs','bad.pdf','columns.pdf','sample.pdf','scanned.pdf','scan-en.pdf','journal.pdf','dense.pdf')
    $missing = @($localInputs | Where-Object { !(Test-Path -LiteralPath (Join-Path $PSScriptRoot $_) -PathType Leaf) })
    if ($missing.Count) { throw 'Optional local tests need the private fixtures. Run build.ps1 without test switches for the public build.' }
  }
  $fw = "$env:windir\Microsoft.NET\Framework64\v4.0.30319"
  $compiler = "$fw\csc.exe"
  $refs = @('/nologo','/utf8output','/optimize+','/platform:x64','/codepage:65001','/r:System.Web.Extensions.dll','/r:System.Web.dll','/r:System.Security.dll','/r:System.IO.Compression.dll','/r:System.Drawing.dll','/r:System.Windows.Forms.dll','/r:Velopack.dll','/r:Newtonsoft.Json.dll','/r:PdfSharp.dll','/r:Markdig.dll','/r:WpfMath.dll','/r:XamlMath.Shared.dll','/r:System.Memory.dll','/r:System.Xaml.dll','/r:System.Net.Http.dll',"/r:$fw\WPF\WindowsBase.dll","/r:$fw\WPF\PresentationCore.dll","/r:$fw\WPF\PresentationFramework.dll",'/win32manifest:app.manifest')
  $assets = @('/resource:PdfSharp.dll,pdfwriter','/resource:project.zip,project','/resource:translation.zip,mt','/resource:engine-map.txt,mtindex','/resource:dll.gz,lib','/resource:notices.gz,licenses','/resource:xi.pdf,xi','/resource:zheng.pdf,zheng','/win32icon:PaperMind.ico','/resource:PaperMind.ico,appicon','/resource:logo.png,logo')
  New-Item -ItemType Directory -Path check -Force | Out-Null
  Add-Type -AssemblyName System.IO.Compression
  # Only files suitable for the distributed source archive. Private test inputs stay local.
  $sourceFiles = @('DesktopUpdate.cs','UpdatePanel.cs','ReadingRules.cs','reading-rules.json','Velopack.dll','Newtonsoft.Json.dll','Make-Release.ps1','UPDATE.md','UpdateVerify.cs','Main.cs','Polish.cs','Symbols.cs','ShelfView.cs','Model.cs','Reader.cs','Assistant.cs','Evidence.cs','ChatTools.cs','ChatPanel.cs','MathView.cs','WpfMath.dll','XamlMath.Shared.dll','MarkdownView.cs','Markdig.dll','System.Memory.dll','System.Buffers.dll','System.Numerics.Vectors.dll','System.Runtime.CompilerServices.Unsafe.dll','Explore.cs','Cards.cs','Pdf.cs','Offline.cs','Lookup.cs','Bilingual.cs','PageText.cs','PageTranslations.cs','BatchTranslation.cs','DeepSeek.cs','EngineMenu.cs','BookTranslation.cs','ProgressView.cs','Library.cs','Notebook.cs','Backup.cs','Citation.cs','Language.cs','ParallelPdf.cs','PdfSharp.dll','Connections.cs','PlanAuth.cs','Providers.cs','Youdao.cs','YoudaoPanel.cs','AccountPanel.cs','Conversations.cs','WindowsWire.cs','ConnectCheck.cs','PageReplica.cs','LayoutPrint.cs','Reflow.cs','Catchup.cs','Spread.cs','Thumbnails.cs','build.ps1','app.manifest','README.md','PaperMind.ico','logo.png','dll.gz','notices.gz','THIRD-PARTY-NOTICES.txt','xi.pdf','zheng.pdf','engine-map.txt','guides.py')
  $f=[System.IO.File]::Create((Join-Path $PSScriptRoot 'project.zip'))
  $z=[System.IO.Compression.ZipArchive]::new($f,[System.IO.Compression.ZipArchiveMode]::Create)
  try {
    foreach ($name in $sourceFiles) {
      $inputStream=[System.IO.File]::OpenRead((Join-Path $PSScriptRoot $name))
      $targetStream=$z.CreateEntry($name).Open()
      try { $inputStream.CopyTo($targetStream) } finally { $inputStream.Dispose(); $targetStream.Dispose() }
    }
  } finally { $z.Dispose(); $f.Dispose() }
  Copy-Item -LiteralPath .\Velopack.dll,.\Newtonsoft.Json.dll,.\reading-rules.json -Destination .\check -Force
  & $compiler @refs /t:winexe /out:check\PaperMind.exe @assets DesktopUpdate.cs UpdatePanel.cs ReadingRules.cs Main.cs Polish.cs Symbols.cs ShelfView.cs Model.cs Pdf.cs Cards.cs Reader.cs Explore.cs Assistant.cs Evidence.cs ChatTools.cs ChatPanel.cs MathView.cs MarkdownView.cs Offline.cs Lookup.cs Bilingual.cs PageText.cs PageTranslations.cs BatchTranslation.cs DeepSeek.cs EngineMenu.cs BookTranslation.cs ProgressView.cs Library.cs Notebook.cs Backup.cs Citation.cs Language.cs ParallelPdf.cs PageReplica.cs LayoutPrint.cs Reflow.cs Catchup.cs Spread.cs Thumbnails.cs WindowsWire.cs ConnectCheck.cs AccountPanel.cs Conversations.cs Providers.cs Youdao.cs YoudaoPanel.cs Connections.cs PlanAuth.cs
  if ($LASTEXITCODE -ne 0) {throw 'Build failed'}
  Write-Output "Built $PSScriptRoot\check\PaperMind.exe"
  if ($Test -or $UiTest -or $ChatTest) {
    & $compiler @refs /t:exe /r:check\PaperMind.exe /out:check\Verify.exe Verify.cs CloudVerify.cs ChatVerify.cs UpdateVerify.cs
    if ($LASTEXITCODE -ne 0) {throw 'Could not build the test runner'}
    if ($ChatTest) { & .\check\Verify.exe chat } elseif ($UiTest) { & .\check\Verify.exe ui } else { & .\check\Verify.exe }
    if ($LASTEXITCODE -ne 0) {throw 'Verification failed'}
  }
} finally {
  Pop-Location
}
