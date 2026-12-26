# Replays the session logs in tests\logs through the app's own log reader and checks the color it gives at
# every "#expect <state> <background>" line. Lines are fed in one at a time, the way a live log grows.
# "T-600" in a timestamp means 600 seconds ago. Run by build.ps1 after each build.
#   #agentlog <id> <seconds>   an agent's own log file, last written that many seconds ago
#   #open yes|no               a step has been started and has no result yet
#   #derivedfrom <session id>  the log so far names that session as the one it continues
param([Parameter(Mandatory = $true)][string]$Exe)
$ErrorActionPreference = 'Stop'
$asm = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes($Exe))
$tt = $asm.GetType('ClaudeAlert.Transcripts')
$bf = [Reflection.BindingFlags]'Static,NonPublic,Public'
$fsT = $tt.GetNestedType('FileState', 'NonPublic')
$parse = $tt.GetMethod('Parse', $bf); $scan = $tt.GetMethod('ScanBackground', $bf); $pending = $tt.GetMethod('Pending', $bf)
$openStep = $tt.GetMethod('HasOpenStep', $bf)
$fail = 0; $checks = 0

function Read-Log($tmp, $fs) { $parse.Invoke($null, @([string]$tmp, $fs)); $scan.Invoke($null, @([string]$tmp, $fs)) }

foreach ($file in Get-ChildItem (Join-Path $PSScriptRoot '..\tests\logs') -Filter *.jsonl | Sort-Object Name) {
    $name = 'cl-test-' + [guid]::NewGuid().ToString('N').Substring(0, 8)
    $tmp = [string](Join-Path ([IO.Path]::GetTempPath()) ($name + '.jsonl'))
    $agentDir = [string](Join-Path ([IO.Path]::GetTempPath()) ($name + '\subagents'))
    $fs = [Activator]::CreateInstance($fsT); $fsT.GetField('Path').SetValue($fs, $tmp)
    [IO.File]::WriteAllText($tmp, '')
    $n = 0
    foreach ($line in [IO.File]::ReadAllLines($file.FullName)) {
        $n++
        if ($line -match '^#expect (\S+) (\d+)') {
            Read-Log $tmp $fs
            $st = $fsT.GetField('State').GetValue($fs); $bg = $pending.Invoke($null, @($fs))
            if ($st -eq 'ended' -and $fsT.GetField('Asks').GetValue($fs) -and $bg -gt 0) { $st = 'needs' }
            $checks++
            if ($st -ne $Matches[1] -or $bg -ne [int]$Matches[2]) { $fail++; "FAIL $($file.Name):$n  expected $($Matches[1]) $($Matches[2]), got $st $bg" }
            continue
        }
        if ($line -match '^#open (yes|no)') {
            $checks++; $got = $openStep.Invoke($null, (, [string[]][IO.File]::ReadAllLines($tmp)))
            if ($got -ne ($Matches[1] -eq 'yes')) { $fail++; "FAIL $($file.Name):$n  open step: expected $($Matches[1]), got $got" }
            continue
        }
        if ($line -match '^#agentlog (\S+) (\d+)') {
            New-Item -ItemType Directory -Force $agentDir | Out-Null
            $al = Join-Path $agentDir ('agent-' + $Matches[1] + '.jsonl'); [IO.File]::WriteAllText($al, '{}')
            [IO.File]::SetLastWriteTimeUtc($al, [DateTime]::UtcNow.AddSeconds(-[int]$Matches[2]))
            continue
        }
        if ($line -match '^#derivedfrom (\S+)') {
            Read-Log $tmp $fs
            $checks++
            if (-not $fsT.GetField('DerivedFrom').GetValue($fs).Contains($Matches[1])) { $fail++; "FAIL $($file.Name):$n  not read as continuing $($Matches[1])" }
            continue
        }
        if ($line.StartsWith('#')) { continue }
        $line = [regex]::Replace($line, '"T-(\d+)"', { param($m) '"' + [DateTime]::UtcNow.AddSeconds(-[int]$m.Groups[1].Value).ToString('yyyy-MM-ddTHH:mm:ss.fffZ') + '"' })
        [IO.File]::AppendAllText($tmp, $line + "`n")
    }
    Remove-Item $tmp -ErrorAction SilentlyContinue
    Remove-Item (Join-Path ([IO.Path]::GetTempPath()) $name) -Recurse -Force -ErrorAction SilentlyContinue
}

# Continued sessions: a log names the earlier logs it continues, and sometimes itself (2.2.0)
$note = $tt.GetMethod('NoteContinued', $bf); $isCont = $tt.GetMethod('IsContinued', $bf)
$cur = [Activator]::CreateInstance($fsT); $fsT.GetField('Path').SetValue($cur, 'C:\x\aaaa.jsonl'); $fsT.GetField('WriteUtc').SetValue($cur, [DateTime]::UtcNow)
$old = [Activator]::CreateInstance($fsT); $fsT.GetField('Path').SetValue($old, 'C:\x\bbbb.jsonl'); $fsT.GetField('WriteUtc').SetValue($old, [DateTime]::UtcNow.AddHours(-1))
$fsT.GetField('DerivedFrom').GetValue($cur).Add('aaaa') | Out-Null; $fsT.GetField('DerivedFrom').GetValue($cur).Add('bbbb') | Out-Null
$cont = [System.Collections.Generic.Dictionary[string,DateTime]]::new()
$note.Invoke($null, ([object[]]@([System.Collections.Generic.Dictionary[string,DateTime]]$cont, $cur))); $note.Invoke($null, ([object[]]@([System.Collections.Generic.Dictionary[string,DateTime]]$cont, $old)))
$checks++; if ($isCont.Invoke($null, ([object[]]@([System.Collections.Generic.Dictionary[string,DateTime]]$cont, $cur)))) { $fail++; 'FAIL a log that names itself was treated as an earlier session' }
$checks++; if (-not $isCont.Invoke($null, ([object[]]@([System.Collections.Generic.Dictionary[string,DateTime]]$cont, $old)))) { $fail++; 'FAIL the earlier log a session continues was still treated as current' }

# Session names from Claude's sidebar
$st = $asm.GetType('ClaudeAlert.Settings')
$titles = @(
    @('[Complete] A - V1.2 Release Started by Claude from [Research] B - Check', '[Complete] A - V1.2 Release'),
    @('[In Progress] Plain', '[In Progress] Plain'))
foreach ($c in $titles) { $checks++; $got = $st.GetMethod('CleanTitle').Invoke($null, @([string]$c[0])); if ($got -ne $c[1]) { $fail++; "FAIL title: '$($c[0])' -> '$got'" } }
# Statuses in the sidebar, with what Claude may add after them (2.4.1: cloud sessions)
$defaults = [Activator]::CreateInstance($st)
$dot = [string][char]0xB7
foreach ($c in @(@('Some Mod Running', 'working'), @('Some Mod Running Cloud', 'working'), @('Some Mod Awaiting input Cloud', 'needs'), @('Some Mod Unread response Cloud', 'done'),
        @("Some Mod Running Merged $dot 2 pull requests", 'working'), @('Some Mod Cloud', ''), @('Some Mod', ''))) {
    $checks++; $got = ''
    $plain = [string]$st.GetMethod('WithoutBadges').Invoke($null, @([string]$c[0], [string[]]$defaults.RowBadges))
    foreach ($k in @(@('NeedsRows', 'needs'), @('WorkingRows', 'working'), @('DoneRows', 'done'))) {
        $list = [string[]]$defaults.($k[0])
        if ($got -eq '' -and $st.GetMethod('RowMatches').Invoke($null, @($plain, $list))) {
            $got = $k[1]; $title = $st.GetMethod('RowTitle').Invoke($null, @($plain, $list)); if ($title -ne 'Some Mod') { $got = "title '$title'" } } }
    if ($got -ne $c[1]) { $fail++; "FAIL row '$($c[0])': expected '$($c[1])', got '$got'" }
}
# Quiet hours over midnight
$checks++; if ($st.GetMethod('ParseTime').Invoke($null, @('23:30')) -ne 1410) { $fail++; 'FAIL ParseTime' }

# Spoken alerts: the name that's said, and the volume, rendered to memory (plays nothing)
$ctx = $asm.GetType('ClaudeAlert.AlertContext')
foreach ($c in @(@('[Complete] Some Game (GBA) - V1.0 Release', 'Some Game'), @('Plain', 'Plain'))) {
    $checks++; $got = $ctx.GetMethod('ProjectName', $bf).Invoke($null, @([string]$c[0])); if ($got -ne $c[1]) { $fail++; "FAIL spoken name: '$got'" } }
$sp = $asm.GetType('ClaudeAlert.Speech')
function Get-Peak([string]$voice, [int]$vol) {
    $w = [byte[]]$sp.GetMethod('Render', $bf).Invoke($null, @([string]'Some Game is done', $voice, $vol)); $max = 0
    for ($i = 46; $i + 1 -lt $w.Length; $i += 2) { $a = [Math]::Abs([int][BitConverter]::ToInt16($w, $i)); if ($a -gt $max) { $max = $a } }
    $max
}
if ($sp.GetMethod('Voices', $bf).Invoke($null, @()).Count -eq 0) { 'No Windows voices here: voice checks skipped' }
else {
    $loud = Get-Peak '' 100; $soft = Get-Peak '' 20
    $checks++; if ($loud -lt 2000 -or $soft -lt 1 -or $soft * 2 -gt $loud) { $fail++; "FAIL voice volume: 100 -> $loud, 20 -> $soft" }
    $checks++; if ((Get-Peak 'No Such Voice' 100) -lt 2000) { $fail++; 'FAIL a missing voice did not fall back to the default' }
}

if ($fail -gt 0) { "$fail of $checks checks failed"; exit 1 }
"All $checks checks passed"
