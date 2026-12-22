# Replays the session logs in tests\logs through the app's own log reader and checks the color it gives at
# every "#expect <state> <background>" line. Lines are fed in one at a time, the way a live log grows.
# "T-600" in a timestamp means 600 seconds ago. Run by build.ps1 after each build.
param([Parameter(Mandatory = $true)][string]$Exe)
$ErrorActionPreference = 'Stop'
$asm = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes($Exe))
$tt = $asm.GetType('ClaudeAlert.Transcripts')
$bf = [Reflection.BindingFlags]'Static,NonPublic,Public'
$fsT = $tt.GetNestedType('FileState', 'NonPublic')
$parse = $tt.GetMethod('Parse', $bf); $scan = $tt.GetMethod('ScanBackground', $bf); $pending = $tt.GetMethod('Pending', $bf)
$tmp = [string](Join-Path ([IO.Path]::GetTempPath()) ('cl-test-' + [guid]::NewGuid().ToString('N').Substring(0, 8) + '.jsonl'))
$fail = 0; $checks = 0
foreach ($file in Get-ChildItem (Join-Path $PSScriptRoot '..\tests\logs') -Filter *.jsonl | Sort-Object Name) {
    $fs = [Activator]::CreateInstance($fsT)
    [IO.File]::WriteAllText($tmp, '')
    $n = 0
    foreach ($line in [IO.File]::ReadAllLines($file.FullName)) {
        $n++
        if ($line -match '^#expect (\S+) (\d+)') {
            $parse.Invoke($null, @([string]$tmp, $fs)); $scan.Invoke($null, @([string]$tmp, $fs))
            $st = $fsT.GetField('State').GetValue($fs); $bg = $pending.Invoke($null, @($fs))
            if ($st -eq 'ended' -and $fsT.GetField('Asks').GetValue($fs) -and $bg -gt 0) { $st = 'needs' }
            $checks++
            if ($st -ne $Matches[1] -or $bg -ne [int]$Matches[2]) { $fail++; "FAIL $($file.Name):$n  expected $($Matches[1]) $($Matches[2]), got $st $bg" }
            continue
        }
        if ($line.StartsWith('#')) { continue }
        $line = [regex]::Replace($line, '"T-(\d+)"', { param($m) '"' + [DateTime]::UtcNow.AddSeconds(-[int]$m.Groups[1].Value).ToString('yyyy-MM-ddTHH:mm:ss.fffZ') + '"' })
        [IO.File]::AppendAllText($tmp, $line + "`n")
    }
}
Remove-Item $tmp -ErrorAction SilentlyContinue

# Session names from Claude's sidebar
$st = $asm.GetType('ClaudeAlert.Settings')
$titles = @(
    @('[Complete] A - V1.2 Release Started by Claude from [Research] B - Check', '[Complete] A - V1.2 Release'),
    @('[In Progress] Plain', '[In Progress] Plain'))
foreach ($c in $titles) { $checks++; $got = $st.GetMethod('CleanTitle').Invoke($null, @([string]$c[0])); if ($got -ne $c[1]) { $fail++; "FAIL title: '$($c[0])' -> '$got'" } }
# Quiet hours over midnight
$checks++; if ($st.GetMethod('ParseTime').Invoke($null, @('23:30')) -ne 1410) { $fail++; 'FAIL ParseTime' }

if ($fail -gt 0) { "$fail of $checks checks failed"; exit 1 }
"All $checks checks passed"
