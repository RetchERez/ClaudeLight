# Draws the deck plugins' fixed pictures with the app's own pet, so they match the taskbar.
$root = Split-Path $PSScriptRoot
$out = "$root\decks\images"
New-Item -ItemType Directory -Force $out | Out-Null
Add-Type -AssemblyName System.Drawing
$asm = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes("$root\dist\ClaudeAlert.exe"))
$key = $asm.GetType('ClaudeAlert.AlertContext').GetMethod('KeyBitmap', [Reflection.BindingFlags]'Static,Public,NonPublic')
function Save-Key($name, $body, $eye, $file) {
    $b = $key.Invoke($null, [object[]]@([string]$name, [Drawing.Color]$body, [Drawing.Color]$eye))
    $b.Save("$out\$file", [Drawing.Imaging.ImageFormat]::Png); $b.Dispose()
}
$black = [Drawing.Color]::Black; $white = [Drawing.Color]::White
Save-Key '' ([Drawing.Color]::FromArgb(70, 196, 96)) $black 'icon.png'
Save-Key 'Claude is closed' $black $white 'closed.png'
Save-Key 'Start Claude Alert' $black $white 'off.png'
$b = New-Object Drawing.Bitmap 196, 196
$g = [Drawing.Graphics]::FromImage($b); $g.Clear($black); $g.Dispose()
$b.Save("$out\blank.png", [Drawing.Imaging.ImageFormat]::Png); $b.Dispose()

# Stream Deck's own sizes: a color icon for the plugin and its key, white shapes for the lists.
$pet = $asm.GetType('ClaudeAlert.AlertContext').GetMethod('PetBitmap', [Reflection.BindingFlags]'Static,Public,NonPublic')
function Save-Pet($body, $line, [int]$size, $file) {
    $b = $pet.Invoke($null, [object[]]@([Drawing.Color]$body, [Drawing.Color]$line, [Drawing.Color]$line, $size))
    $b.Save("$out\$file", [Drawing.Imaging.ImageFormat]::Png); $b.Dispose()
}
$green = [Drawing.Color]::FromArgb(70, 196, 96); $none = [Drawing.Color]::Transparent
foreach ($s in @(@('plugin', 256), @('key', 72))) { Save-Pet $green $black $s[1] "$($s[0]).png"; Save-Pet $green $black ($s[1] * 2) "$($s[0])@2x.png" }
foreach ($s in @(@('category', 28), @('action', 20))) { Save-Pet $white $none $s[1] "$($s[0]).png"; Save-Pet $white $none ($s[1] * 2) "$($s[0])@2x.png" }
