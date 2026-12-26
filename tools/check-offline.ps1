# Fails if the program could go online: looks inside the built exe for Windows' and .NET's networking code, web
# addresses and unexpected DLLs, and at what the deck plugin loads. Then proves the check works, on a small program
# that does go online. Run by build.ps1 and on GitHub for every change.
param([Parameter(Mandatory = $true)][string]$Exe)
$ErrorActionPreference = 'Stop'
$allowedAssemblies = 'mscorlib', 'System', 'System.Core', 'System.Drawing', 'System.Windows.Forms', 'System.Web.Extensions', 'System.Management',
    'System.Speech', 'Accessibility', 'UIAutomationClient', 'UIAutomationTypes', 'WindowsBase'
$allowedDlls = 'kernel32.dll', 'user32.dll', 'shell32.dll', 'oleacc.dll', 'mscoree.dll'
$network = 'System.Net', 'System.ServiceModel', 'System.Runtime.Remoting', 'System.Messaging', 'System.IO.Pipes', 'WebClient', 'HttpClient', 'WebRequest', 'WebBrowser',
    'TcpClient', 'UdpClient', 'ws2_32', 'wininet', 'winhttp', 'urlmon', 'XMLHTTP', 'WinHttpRequest', 'InternetExplorer', 'ManagementScope', 'ConnectionOptions',
    'http://', 'https://', 'ftp://', 'powershell', 'bitsadmin', 'certutil', 'curl'

function Get-Problems([string]$path) {
    $bytes = [IO.File]::ReadAllBytes($path)
    foreach ($a in [Reflection.Assembly]::Load($bytes).GetReferencedAssemblies()) { if ($allowedAssemblies -notcontains $a.Name) { "uses the library $($a.Name)" } }
    $narrow = [Text.Encoding]::GetEncoding(28591).GetString($bytes)
    # .NET keeps text as two bytes a letter, starting at odd or even places
    $wide = [Text.Encoding]::Unicode.GetString($bytes) + "`n" + [Text.Encoding]::Unicode.GetString($bytes, 1, $bytes.Length - 1)
    foreach ($w in $network) {
        foreach ($t in $narrow, $wide) {
            if ($t.IndexOf($w, [StringComparison]::OrdinalIgnoreCase) -ge 0) { "contains '$w'"; break }
        }
    }
    foreach ($m in [regex]::Matches($narrow, '(?i)[a-z0-9_]+\.dll')) { if ($allowedDlls -notcontains $m.Value) { "calls into $($m.Value)" } }
}

$problems = @(Get-Problems $Exe | Select-Object -Unique)
# The deck plugin: only Node's own modules, and only this computer
$js = [IO.File]::ReadAllText((Join-Path $PSScriptRoot '..\ulanzi\com.ulanzi.claudealert.ulanziPlugin\plugin\app.js'))
foreach ($m in [regex]::Matches($js, "require\('([^']+)'\)")) { if ('net', 'fs', 'path', 'crypto', 'child_process' -notcontains $m.Groups[1].Value) { $problems += "plugin loads $($m.Groups[1].Value)" } }
if ([regex]::Matches($js, 'net\.connect\(').Count -ne 1 -or $js -match 'fetch\(|import\(|https?://' -or $js -notmatch "\['127\.0\.0\.1', 'localhost', '::1'\]\.includes\(HOST\)") { $problems += 'plugin may connect somewhere else' }

# Does the check notice a program that goes online?
$fw = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$bad = Join-Path ([IO.Path]::GetTempPath()) ('online-' + [guid]::NewGuid().ToString('N').Substring(0, 8))
[IO.File]::WriteAllText("$bad.cs", 'class P { static void Main() { new System.Net.WebClient().DownloadString("https://example.com"); } }')
& "$fw\csc.exe" /nologo /out:"$bad.exe" "$bad.cs"
$caught = @(Get-Problems "$bad.exe").Count
Remove-Item "$bad.cs", "$bad.exe" -ErrorAction SilentlyContinue
if ($caught -eq 0) { 'The offline check itself is broken: it missed a program that goes online'; exit 1 }

if ($problems.Count -gt 0) { 'OFFLINE CHECK FAILED:'; $problems | ForEach-Object { "  $_" }; exit 1 }
'Offline check passed: no networking code, web addresses or unexpected DLLs'
