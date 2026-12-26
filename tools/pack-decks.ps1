# Puts the deck plugins together: one shared program (decks\app.js) plus each deck app's own manifest and pictures.
#   dist\decks\<plugin folder>       ready to copy
#   dist\*.zip, *.streamDeckPlugin   the files on the release page
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$src = Join-Path $root 'decks'; $dist = Join-Path $root 'dist'; $out = Join-Path $dist 'decks'
if (Test-Path $out) { Remove-Item $out -Recurse -Force }
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
$basic = 'blank.png', 'closed.png', 'off.png', 'icon.png'
$elgato = 'blank.png', 'closed.png', 'off.png', 'plugin.png', 'plugin@2x.png', 'category.png', 'category@2x.png', 'action.png', 'action@2x.png', 'key.png', 'key@2x.png'
foreach ($p in @(
    @('ulanzi', 'com.ulanzi.claudealert.ulanziPlugin', 'ClaudeAlert-Ulanzi-plugin.zip', $basic),
    @('streamdeck', 'com.retch.claudealert.sdPlugin', 'ClaudeAlert.streamDeckPlugin', $elgato),
    @('streamdock', 'com.retch.claudealert.sdPlugin', 'ClaudeAlert-StreamDock-plugin.zip', $basic))) {
    $dir = Join-Path $out "$($p[0])\$($p[1])"
    New-Item -ItemType Directory -Force "$dir\plugin", "$dir\resources" | Out-Null
    Copy-Item "$src\app.js" "$dir\plugin"; Copy-Item "$src\$($p[0])\manifest.json" $dir
    foreach ($i in $p[3]) { Copy-Item "$src\images\$i" "$dir\resources" }
    $file = Join-Path $dist $p[2]
    if (Test-Path $file) { Remove-Item $file }
    $zip = [IO.Compression.ZipFile]::Open($file, 'Create')
    try {
        # Compress-Archive in Windows PowerShell writes "\" in the names, which not every program can unpack.
        foreach ($f in Get-ChildItem $dir -Recurse -File) {
            $name = $p[1] + $f.FullName.Substring($dir.Length).Replace('\', '/')
            [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $f.FullName, $name)
        }
    }
    finally { $zip.Dispose() }
    "Packed $($p[2])"
}
