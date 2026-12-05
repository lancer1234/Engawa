$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$outDir = Join-Path $root 'bin'
New-Item -ItemType Directory -Path $outDir -Force | Out-Null
New-Item -ItemType Directory -Path (Join-Path $outDir 'web') -Force | Out-Null

$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$wpf = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\WPF'

& $csc /nologo /codepage:65001 /target:winexe `
  "/out:$(Join-Path $outDir 'RemoteInputBridge.exe')" `
  "/resource:$(Join-Path $root 'web\index.html'),RemoteInputBridge.web.index.html" `
  /r:System.Windows.Forms.dll `
  /r:System.Drawing.dll `
  "/r:$(Join-Path $wpf 'UIAutomationClient.dll')" `
  "/r:$(Join-Path $wpf 'UIAutomationTypes.dll')" `
  (Join-Path $root 'src\UiaWatcher.cs') `
  (Join-Path $root 'src\WsServer.cs') `
  (Join-Path $root 'src\ApnsSender.cs') `
  (Join-Path $root 'src\QrEncoder.cs') `
  (Join-Path $root 'src\LanDiscovery.cs') `
  (Join-Path $root 'src\BridgeApp.cs')

if ($LASTEXITCODE -ne 0) { throw 'Build failed' }
Copy-Item (Join-Path $root 'web\index.html') -Destination (Join-Path $outDir 'web\index.html') -Force

# Build standalone installer (embeds RemoteInputBridge.exe inside RemoteInputBridge-Setup.exe)
$setupSrc = Join-Path $root 'src\Setup.cs'
if (Test-Path $setupSrc) {
  & $csc /nologo /codepage:65001 /target:winexe `
    "/out:$(Join-Path $outDir 'RemoteInputBridge-Setup.exe')" `
    "/resource:$(Join-Path $outDir 'RemoteInputBridge.exe'),RemoteInputBridge.exe" `
    /r:System.Windows.Forms.dll `
    /r:System.Drawing.dll `
    /r:Microsoft.CSharp.dll `
    $setupSrc
  if ($LASTEXITCODE -ne 0) { throw 'Setup build failed' }
}

Get-Item (Join-Path $outDir 'RemoteInputBridge*.exe') | Select-Object FullName, Length
