# Piano MR - copy the MIDI takes from the Quest to the PC.
#
# Copies the app's kept takes (Android/data/com.pianomr.app/files/Recordings/*.mid, and for room-view
# takes their .frames.csv and .take.json) into
# $target\<date of the take>\. Takes already copied (same name and size) are skipped.
# Works over the USB cable or over Wi-Fi (after Quest Session Setup); these files are small.

$ErrorActionPreference = "Continue"
$adb = "D:\Program Files\Unity\Hub\Editor\6000.2.8f1\Editor\Data\PlaybackEngines\AndroidPlayer\SDK\platform-tools\adb.exe"
$target = "D:\PianoMR Takes"
$sources = @(
    @{ Dir = "/sdcard/Android/data/com.pianomr.app/files/Recordings"; Pattern = "*.mid" },
    # Room-view takes also save the head movement, for PianoMR > Render Take.
    @{ Dir = "/sdcard/Android/data/com.pianomr.app/files/Recordings"; Pattern = "*.frames.csv" },
    @{ Dir = "/sdcard/Android/data/com.pianomr.app/files/Recordings"; Pattern = "*.take.json" }
)

& $adb start-server | Out-Null
$devices = @(& $adb devices | Select-Object -Skip 1 | Where-Object { $_ -match "\tdevice$" } | ForEach-Object { ($_ -split "\t")[0] })
$device = $devices | Select-Object -First 1
if (-not $device) {
    Write-Host "No headset found. Plug in the USB cable, or wake the headset and run Quest Session Setup to connect over Wi-Fi."
    Read-Host "Press Enter to close"
    exit 1
}

$copied = 0
foreach ($src in $sources) {
    # "size name" per line, for files matching the pattern
    $listing = & $adb -s $device shell "cd '$($src.Dir)' 2>/dev/null && for f in $($src.Pattern); do [ -f `"`$f`" ] && echo `"`$(stat -c %s `"`$f`") `$f`"; done"
    foreach ($line in $listing) {
        if ($line -notmatch "^(\d+) (.+)$") { continue }
        $size = [long]$Matches[1]; $name = $Matches[2]
        $day = if ($name -match "(\d{4})(\d{2})(\d{2})-") { "$($Matches[1])-$($Matches[2])-$($Matches[3])" }
               elseif ($name -match "(\d{4}-\d{2}-\d{2})") { $Matches[1] } else { "other" }
        $dir = Join-Path $target $day
        $dest = Join-Path $dir $name
        if ((Test-Path $dest) -and (Get-Item $dest).Length -eq $size) { continue }
        New-Item -ItemType Directory -Force $dir | Out-Null
        Write-Host "Copying $name..."
        & $adb -s $device pull "$($src.Dir)/$name" $dest | Out-Null
        $copied++
    }
}
Write-Host "`nDone: $copied new take(s) in $target"
Read-Host "Press Enter to close"
