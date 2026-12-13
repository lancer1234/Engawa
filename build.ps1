$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$outDir = Join-Path $root 'bin'
New-Item -ItemType Directory -Path $outDir -Force | Out-Null
New-Item -ItemType Directory -Path (Join-Path $outDir 'web') -Force | Out-Null

$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$wpf = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\WPF'

$winmd = Join-Path $env:WINDIR 'System32\WinMetadata'
$fxDir = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'

$icoFile = Join-Path $root 'src\app.ico'
$iconArg = if (Test-Path $icoFile) { "/win32icon:$icoFile" } else { $null }

$appArgs = @(
  '/nologo', '/codepage:65001', '/target:winexe',
  "/out:$(Join-Path $outDir 'RemoteInputBridge.exe')",
  "/resource:$(Join-Path $root 'web\index.html'),RemoteInputBridge.web.index.html",
  '/r:System.Windows.Forms.dll',
  '/r:System.Drawing.dll',
  "/r:$(Join-Path $fxDir 'System.Runtime.dll')",
  "/r:$(Join-Path $fxDir 'System.Runtime.WindowsRuntime.dll')",
  "/r:$(Join-Path $fxDir 'System.Runtime.InteropServices.WindowsRuntime.dll')",
  "/r:$(Join-Path $winmd 'Windows.Foundation.winmd')",
  "/r:$(Join-Path $winmd 'Windows.Media.winmd')",
  "/r:$(Join-Path $winmd 'Windows.Storage.winmd')",
  "/r:$(Join-Path $winmd 'Windows.UI.winmd')",
  "/r:$(Join-Path $winmd 'Windows.Data.winmd')",
  "/r:$(Join-Path $wpf 'UIAutomationClient.dll')",
  "/r:$(Join-Path $wpf 'UIAutomationTypes.dll')"
)
if ($iconArg) { $appArgs += $iconArg }
$appArgs += @(
  (Join-Path $root 'src\UiaWatcher.cs'),
  (Join-Path $root 'src\WsServer.cs'),
  (Join-Path $root 'src\ApnsSender.cs'),
  (Join-Path $root 'src\QrEncoder.cs'),
  (Join-Path $root 'src\LanDiscovery.cs'),
  (Join-Path $root 'src\MediaController.cs'),
  (Join-Path $root 'src\GamepadBridge.cs'),
  (Join-Path $root 'src\BridgeApp.cs')
)
& $csc @appArgs

if ($LASTEXITCODE -ne 0) { throw 'Build failed' }
Copy-Item (Join-Path $root 'web\index.html') -Destination (Join-Path $outDir 'web\index.html') -Force

# Build standalone installer (embeds RemoteInputBridge.exe and optional ViGEmBus inside RemoteInputBridge-Setup.exe)
$setupSrc = Join-Path $root 'src\Setup.cs'
$vigemExe = Join-Path $root 'deps\ViGEmBus_1.22.0_x64_x86_arm64.exe'
if (Test-Path $setupSrc) {
  $setupArgs = @(
    '/nologo', '/codepage:65001', '/target:winexe',
    "/out:$(Join-Path $outDir 'RemoteInputBridge-Setup.exe')",
    "/resource:$(Join-Path $outDir 'RemoteInputBridge.exe'),RemoteInputBridge.exe",
    '/r:System.Windows.Forms.dll',
    '/r:System.Drawing.dll',
    '/r:Microsoft.CSharp.dll'
  )
  if ($iconArg) {
    $setupArgs += $iconArg
  }
  if (Test-Path $vigemExe) {
    $setupArgs += "/resource:$vigemExe,ViGEmBus.exe"
  }
  $setupArgs += $setupSrc
  & $csc @setupArgs
  if ($LASTEXITCODE -ne 0) { throw 'Setup build failed' }
}

Get-Item (Join-Path $outDir 'RemoteInputBridge*.exe') | Select-Object FullName, Length
