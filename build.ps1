# Builds dist\ClaudeAlert.exe with the C# compiler that ships with Windows. No SDK or Visual Studio needed.
#   powershell -ExecutionPolicy Bypass -File build.ps1
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$fw = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
if (-not (Test-Path "$fw\csc.exe")) { $fw = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319' }
$csc = "$fw\csc.exe"
if (-not (Test-Path $csc)) { throw "Can't find csc.exe from .NET Framework 4.x in $fw" }

$obj = Join-Path $root 'build'
$dist = Join-Path $root 'dist'
New-Item -ItemType Directory -Force $obj, $dist | Out-Null

$common = @('/nologo', '/target:winexe', '/optimize+', '/langversion:5',
    '/r:System.Windows.Forms.dll', '/r:System.Drawing.dll', '/r:Accessibility.dll', '/r:System.Web.Extensions.dll', '/r:System.Management.dll',
    "/r:$fw\WPF\UIAutomationClient.dll", "/r:$fw\WPF\UIAutomationTypes.dll", "/r:$fw\WPF\WindowsBase.dll", "/r:$fw\WPF\System.Speech.dll")
$src = Join-Path $root 'src\ClaudeAlert.cs'

function Invoke-Csc([string[]]$extra) {
    & $csc @common @extra $src
    if ($LASTEXITCODE -ne 0) { throw "csc failed ($LASTEXITCODE)" }
}

# 1. A first build, only to draw the pet icon with the app's own drawing code.
$stage = Join-Path $obj ('stage-' + [guid]::NewGuid().ToString('N').Substring(0, 8) + '.exe')
Invoke-Csc @("/out:$stage")
$ico = Join-Path $root 'assets\ClaudeAlert.ico'
$preview = Join-Path $root 'assets\pets.png'
& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $root 'tools\make-icon.ps1') -Exe $stage -Ico $ico -Preview $preview
$iconOk = $LASTEXITCODE -eq 0
Remove-Item (Join-Path $obj 'stage-*.exe') -ErrorAction SilentlyContinue
if (-not $iconOk) { throw "make-icon failed" }

# 2. The real build, with the icon.
$exe = Join-Path $dist 'ClaudeAlert.exe'
Invoke-Csc @("/out:$exe", "/win32icon:$ico")
$v = (Get-Item $exe).VersionInfo
"Built $exe  (version $($v.ProductVersion), $([int]((Get-Item $exe).Length / 1KB)) KB)"
"SHA256 $((Get-FileHash $exe -Algorithm SHA256).Hash)"

# 3. Replay the test session logs through the new build.
& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $root 'tools\test-logs.ps1') -Exe $exe
if ($LASTEXITCODE -ne 0) { throw "log tests failed" }

# 4. Broken and hostile files, and proof that nothing in it can go online.
& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $root 'tools\test-hostile.ps1') -Exe $exe
if ($LASTEXITCODE -ne 0) { throw "hostile-file tests failed" }
& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $root 'tools\check-offline.ps1') -Exe $exe
if ($LASTEXITCODE -ne 0) { throw "offline check failed" }

# 5. The deck plugins. To test them (needs Node.js): node tools\test-deck.js
& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $root 'tools\pack-decks.ps1')
if ($LASTEXITCODE -ne 0) { throw "packing the deck plugins failed" }
