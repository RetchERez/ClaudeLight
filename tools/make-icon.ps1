# Draws the pet with the app's own PetBitmap and writes:
#   - the exe icon (.ico with sizes 16-256, PNG-compressed), in the yellow "working" color
#   - a preview image of the four states for the README
param(
    [Parameter(Mandatory = $true)][string]$Exe,
    [Parameter(Mandatory = $true)][string]$Ico,
    [string]$Preview
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing, System.Windows.Forms

$asm = [Reflection.Assembly]::LoadFrom($Exe)
$pet = $asm.GetType("ClaudeAlert.AlertContext").GetMethod("PetBitmap", [Type[]]@([Drawing.Color], [Drawing.Color], [Drawing.Color], [int]))
$black = [Drawing.Color]::Black; $white = [Drawing.Color]::White
$yellow = [Drawing.Color]::FromArgb(255, 210, 0)
$green  = [Drawing.Color]::FromArgb(70, 196, 96)
$red    = [Drawing.Color]::FromArgb(232, 52, 52)

function Get-Png($bmp) {
    $ms = New-Object IO.MemoryStream
    $bmp.Save($ms, [Drawing.Imaging.ImageFormat]::Png)
    return , $ms.ToArray()
}

# ICO: header, one 16-byte entry per size, then the PNG data.
$sizes = 16, 20, 24, 32, 40, 48, 64, 128, 256
$images = @()
foreach ($s in $sizes) { $images += , (Get-Png ($pet.Invoke($null, @($yellow, $black, $black, $s)))) }
$out = New-Object IO.MemoryStream
$bw = New-Object IO.BinaryWriter($out)
$bw.Write([UInt16]0); $bw.Write([UInt16]1); $bw.Write([UInt16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i]; $b = if ($s -ge 256) { 0 } else { $s }
    $bw.Write([Byte]$b); $bw.Write([Byte]$b); $bw.Write([Byte]0); $bw.Write([Byte]0)
    $bw.Write([UInt16]1); $bw.Write([UInt16]32)
    $bw.Write([UInt32]$images[$i].Length); $bw.Write([UInt32]$offset)
    $offset += $images[$i].Length
}
foreach ($img in $images) { $bw.Write($img) }
$bw.Flush()
[IO.File]::WriteAllBytes($Ico, $out.ToArray())

if ($Preview) {
    $states = @(
        @($yellow, $black, $black, "working"),
        @($red, $black, $black, "needs you"),
        @($green, $black, $black, "done"),
        @($black, $white, $white, "Claude closed")
    )
    $cell = 150; $pad = 20
    $img = New-Object Drawing.Bitmap ($cell * $states.Count + $pad), 190
    $g = [Drawing.Graphics]::FromImage($img)
    $g.Clear([Drawing.Color]::FromArgb(36, 36, 40))
    $g.TextRenderingHint = 'AntiAlias'
    $font = New-Object Drawing.Font "Segoe UI", 13
    $fmt = New-Object Drawing.StringFormat; $fmt.Alignment = 'Center'
    $i = 0
    foreach ($s in $states) {
        $bmp = $pet.Invoke($null, [object[]]@([Drawing.Color]$s[0], [Drawing.Color]$s[1], [Drawing.Color]$s[2], 128))
        $x = $pad + $i * $cell
        $g.DrawImage($bmp, $x, 16, 128, 128)
        $rect = [Drawing.RectangleF]::new([float]($x - 10), [float]150, [float]148, [float]30)
        $g.DrawString($s[3], $font, [Drawing.Brushes]::White, $rect, $fmt)
        $i++
    }
    $img.Save($Preview, [Drawing.Imaging.ImageFormat]::Png)
}
