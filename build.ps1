param([string]$OutputDir = "dist")
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$dist=Join-Path $PSScriptRoot $OutputDir
$build=Join-Path $PSScriptRoot 'build'
New-Item -ItemType Directory -Force $dist,$build,"$build\server" | Out-Null
$csc='C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$node=(Get-Command node.exe).Source
$source=[IO.File]::OpenRead($node);$target=[IO.File]::Create("$build\node.exe.gz");$gzip=[IO.Compression.GZipStream]::new($target,[IO.Compression.CompressionLevel]::Fastest)
try{$source.CopyTo($gzip)}finally{$gzip.Dispose();$target.Dispose();$source.Dispose()}
& javac -d "$build\server" server\src\Agent.java server\src\Bridge.java
if($LASTEXITCODE -ne 0){throw 'Server compile failed'}
& jar cfm "$dist\ZomboidLiveEditorServer.jar" server\manifest.mf -C "$build\server" zle
if($LASTEXITCODE -ne 0){throw 'Server package failed'}
& $csc /nologo /target:winexe /reference:System.Windows.Forms.dll "/out:$build\UpdateWorker.exe" desktop\UpdateWorker.cs
if($LASTEXITCODE -ne 0){throw 'Updater worker compile failed'}
& $csc /nologo /target:winexe /platform:anycpu /reference:System.Security.dll /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Web.Extensions.dll /win32icon:desktop\ZomboidLiveEditor.ico "/out:$dist\Zomboid-Live-Editor.exe" "/resource:$build\node.exe.gz,node.exe.gz" /resource:desktop\editor.js,editor.js /resource:desktop\catalog.js,catalog.js /resource:desktop\vehicle-preview.js,vehicle-preview.js /resource:desktop\index.html,index.html "/resource:$build\UpdateWorker.exe,UpdateWorker.exe" "/resource:$dist\ZomboidLiveEditorServer.jar,ZomboidLiveEditorServer.jar" desktop\native.cs desktop\Updates.cs desktop\Appearance.cs desktop\Localization.cs
if($LASTEXITCODE -ne 0){throw 'Editor compile failed'}
$assets=@('Zomboid-Live-Editor.exe','ZomboidLiveEditorServer.jar')
$assets | ForEach-Object {((Get-FileHash (Join-Path $dist $_) -Algorithm SHA256).Hash.ToLowerInvariant()+'  '+$_)} | Set-Content -Encoding ascii "$dist\checksums.sha256"



