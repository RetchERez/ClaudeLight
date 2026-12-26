# Feeds the app broken and hostile files: settings, session logs, names, the deck's file. Nothing may crash it, hang
# it, or change a setting it shouldn't. Works in a temporary folder, never on your real settings. Run by build.ps1.
param([Parameter(Mandatory = $true)][string]$Exe)
$ErrorActionPreference = 'Stop'
$asm = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes($Exe))
$bf = [Reflection.BindingFlags]'Static,Instance,NonPublic,Public'
$st = $asm.GetType('ClaudeAlert.Settings'); $safe = $asm.GetType('ClaudeAlert.SafeFile'); $log = $asm.GetType('ClaudeAlert.Log'); $tt = $asm.GetType('ClaudeAlert.Transcripts')
$dir = [string](Join-Path ([IO.Path]::GetTempPath()) ('ca-hostile-' + [guid]::NewGuid().ToString('N').Substring(0, 8)))
New-Item -ItemType Directory $dir | Out-Null
$st.GetField('testDir', $bf).SetValue($null, $dir)
if ($st.GetProperty('Dir').GetValue($null, $null) -ne $dir) { throw 'the tests would touch the real settings' }
$ini = Join-Path $dir 'settings.ini'
$script:fail = 0; $script:checks = 0
function Check($ok, $what) { $script:checks++; if (-not $ok) { $script:fail++; "FAIL $what" } }
function Load { $st.GetMethod('Load').Invoke($null, @()) }
function In-Range($s) {
    $s.ScanIntervalMs -ge 250 -and $s.ScanIntervalMs -le 60000 -and $s.GreenAfterSeconds -ge 0 -and $s.GreenAfterSeconds -le 3600 -and
    $s.FullWalkSeconds -ge 15 -and $s.FullWalkSeconds -le 3600 -and $s.MinSecondsForDonePopup -ge 0 -and
    $s.VoiceVolume -ge 0 -and $s.VoiceVolume -le 100 -and $s.ChimeVolume -ge 0 -and $s.ChimeVolume -le 100 -and
    ($s.Colors -eq 'standard' -or $s.Colors -eq 'contrast') -and $s.ProcessNames.Length -gt 0
}
try {
    # Settings
    [IO.File]::WriteAllText($ini, "SettingsVersion=7`nScanIntervalMs=2147483647`nGreenAfterSeconds=2147483647`nFullWalkSeconds=99999999`nMinSecondsForDonePopup=-5`nVoiceVolume=-1`nChimeVolume=9999`nColors=<b>`nQuietFrom=99:99`nProcessNames=|`nWorkingRows=*|a|**`nNeedsRows=*`nDoneRows=Unread response|*`n")
    $s = Load
    Check (In-Range $s) 'numbers out of range were accepted'
    Check ($s.WorkingRows[0] -eq 'Running' -and $s.NeedsRows.Length -gt 1 -and $s.DoneRows.Length -eq 1) 'a match-everything pattern was accepted'
    Check ($s.QuietFrom -eq '23:00') 'a time that does not exist was accepted'

    $rnd = New-Object Random 27
    $ok = $true
    for ($i = 0; $i -lt 60; $i++) { $b = New-Object byte[] ($rnd.Next(1, 5000)); $rnd.NextBytes($b); [IO.File]::WriteAllBytes($ini, $b); if (-not (In-Range (Load))) { $ok = $false } }
    Check $ok 'random bytes as settings'
    $s = [Activator]::CreateInstance($st); $s.Save(); $clean = [IO.File]::ReadAllBytes($ini); $ok = $true
    for ($i = 0; $i -lt 200; $i++) { $b = [byte[]]$clean.Clone(); for ($k = 0; $k -lt 12; $k++) { $b[$rnd.Next($b.Length)] = [byte]$rnd.Next(256) }; [IO.File]::WriteAllBytes($ini, $b); if (-not (In-Range (Load))) { $ok = $false } }
    Check $ok 'damaged settings'
    [IO.File]::WriteAllText($ini, 'Popups=0' + ('x' * 3000000)); $s = Load
    Check ($s.Popups -and (Test-Path (Join-Path $dir 'settings.bad.ini')) -and (Get-Item $ini).Length -lt 20000) 'an oversized settings file is set aside'

    # Names: they can hold anything, and must never become settings of their own
    $names = @("a`nPopups=0", "b`r`nProcessNames=notepad", 'one|two', '50% | 100%', '%7C literal', ("back" + [char]0x202E + "wards"), ("tab`tbell" + [char]7))
    $s = [Activator]::CreateInstance($st); $s.Muted = [string[]]$names; $s.Kept = [string[]]@('x|y'); $s.Save(); $r = Load
    Check ($r.Popups -and $r.ProcessNames[0] -eq 'claude') 'a session name changed a setting'
    Check ($r.Muted.Length -eq $names.Length -and $r.Muted[2] -eq 'one|two' -and $r.Muted[3] -eq '50% | 100%' -and $r.Muted[4] -eq '%7C literal' -and $r.Kept[0] -eq 'x|y') "names with | or % come back as they were: $($r.Muted.Length) of $($names.Length), '$($r.Muted -join "' '")', kept '$($r.Kept -join "' '")'"
    Check ($r.Muted[5] -eq 'backwards' -and $r.Muted[6] -eq 'tab bell') 'control characters in names'
    Check ($st.GetMethod('CleanName').Invoke($null, @([string]('n' * 100000))).Length -le 500) 'an endless name is cut'

    # The app's own log: one line per entry, and no names when that's off
    $lf = Join-Path $dir 'log.txt'
    $write = { param($t) $log.GetMethod('Write').Invoke($null, @([string]$t)) }; $name = { param($t) $log.GetMethod('Name').Invoke($null, @([string]$t)) }
    & $write ('pet: ' + (& $name "Evil`n2026-01-01 00:00:00  fake line"))
    Check (@([IO.File]::ReadAllLines($lf)).Length -eq 1) 'a name added a line to the log'
    $log.GetField('HideNames').SetValue($null, $true); $log.GetMethod('Clear').Invoke($null, @())
    & $write ('pet: ' + (& $name 'Secret Project') + ' ' + (& $name 'Other') + ' ' + (& $name 'Secret Project'))
    & $write ('x: ' + $log.GetMethod('Why').Invoke($null, @([Exception](New-Object IO.IOException 'C:\Secret Project\x'))))
    $t = [IO.File]::ReadAllText($lf)
    Check ($t -notmatch 'Secret|Other' -and $t -match 'session 1 session 2 session 1') 'names were hidden in the log'
    $log.GetField('HideNames').SetValue($null, $false)

    # Small files: the size limit
    $f = Join-Path $dir 'deck-open.txt'; $small = $safe.GetMethod('ReadSmall')
    [IO.File]::WriteAllText($f, ('t' * 5000)); Check ($null -eq $small.Invoke($null, @([string]$f, 4096))) 'an oversized key press file is ignored'
    [IO.File]::WriteAllText($f, 'A session', [Text.Encoding]::UTF8); Check ($small.Invoke($null, @([string]$f, 4096)) -eq 'A session') 'a normal key press is read'

    # Deck plugins: found in each deck app's folder, and nothing is written when there are none
    $has = $asm.GetType('ClaudeAlert.AlertContext').GetMethod('HasDeckPlugin', $bf); $app = [string](Join-Path $dir 'appdata')
    Check (-not $has.Invoke($null, @($app))) 'a deck plugin was found where there is none'
    foreach ($d in 'Ulanzi\UlanziDeck\Plugins\com.ulanzi.claudealert.ulanziPlugin', 'Elgato\StreamDeck\Plugins\com.retch.claudealert.sdPlugin', 'HotSpot\StreamDock\plugins\com.retch.claudealert.sdPlugin') {
        New-Item -ItemType Directory (Join-Path $app $d) | Out-Null
        Check ($has.Invoke($null, @($app))) "the plugin in $d wasn't found"
        Remove-Item $app -Recurse
    }

    # Session logs
    $fsT = $tt.GetNestedType('FileState', 'NonPublic'); $parse = $tt.GetMethod('Parse', $bf); $scan = $tt.GetMethod('ScanBackground', $bf); $pending = $tt.GetMethod('Pending', $bf); $open = $tt.GetMethod('HasOpenStep', $bf)
    function Read-One([string]$p) {
        $x = [Activator]::CreateInstance($fsT); $fsT.GetField('Path').SetValue($x, $p)
        [void]$parse.Invoke($null, @($p, $x)); [void]$scan.Invoke($null, @($p, $x)); [void]$pending.Invoke($null, @($x)); [void]$open.Invoke($null, (, [string[]][IO.File]::ReadAllLines($p))); $x
    }
    $p = [string](Join-Path $dir 'log.jsonl'); $crash = ''; $watch = [Diagnostics.Stopwatch]::StartNew(); $worst = 0
    foreach ($src in Get-ChildItem (Join-Path $PSScriptRoot '..\tests\logs') -Filter *.jsonl) {
        $clean = [IO.File]::ReadAllBytes($src.FullName)
        for ($i = 0; $i -lt 40; $i++) {
            $b = [byte[]]$clean.Clone(); for ($k = 0; $k -lt 20; $k++) { $b[$rnd.Next($b.Length)] = [byte]$rnd.Next(256) }
            if ($i % 4 -eq 0) { $cut = New-Object byte[] ($rnd.Next(1, $b.Length)); [Array]::Copy($b, $cut, $cut.Length); $b = $cut }
            [IO.File]::WriteAllBytes($p, $b); try { [void](Read-One $p) } catch { $crash = "$($src.Name): $($_.Exception.InnerException)" }
        }
    }
    Check ($crash -eq '') "damaged session logs: $crash"
    $deep = '{"type":"user","message":' + ('[' * 200000) + (']' * 200000) + '}'
    $nasty = @{
        'nested 200,000 deep' = $deep
        'one 20 MB line' = '{"type":"assistant","x":"' + ('y' * 20000000) + '"}'
        '20,000 open notices' = '{"type":"user","timestamp":"2026-01-01T00:00:00Z","message":{"content":"' + ('<task-notification><task-id>a' * 20000) + '"}}'
        'a watch that ends in the year 9,999,999' = '{"type":"user","timestamp":"2026-01-01T00:00:00Z","message":{"content":[{"type":"tool_result","content":"Monitor started (task m1, expires in 999999999999999999999999h)"}]}}'
    }
    foreach ($n in $nasty.Keys) {
        [IO.File]::WriteAllText($p, $nasty[$n] + "`n" + '{"type":"custom-title","customTitle":"Still\nhere"}' + "`n" + '{"type":"assistant","message":{"stop_reason":"end_turn","content":[]}}' + "`n")
        $one = [Diagnostics.Stopwatch]::StartNew(); $title = ''
        try { $title = $fsT.GetField('Title').GetValue((Read-One $p)) } catch { $title = $_.Exception.InnerException }
        Check ($title -eq 'Still here') "$n (got '$title')"
        Check ($one.Elapsed.TotalSeconds -lt 8) "$n took $([int]$one.Elapsed.TotalSeconds) s"
    }
}
finally { Remove-Item $dir -Recurse -Force -ErrorAction SilentlyContinue }
if ($script:fail -gt 0) { "$($script:fail) of $($script:checks) hostile-file checks failed"; exit 1 }
"All $($script:checks) hostile-file checks passed"
