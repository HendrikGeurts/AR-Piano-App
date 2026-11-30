# Piano MR - get the Quest ready for a recording session.
#
#  1. With the USB cable in: switches adb to Wi-Fi, so the PC can still reach the headset once
#     the piano is plugged into the USB port instead.
#  2. Sets the Quest's own video recorder to a 1920x1920 square at up to 40 Mbit/s, so you can
#     cut both a 16:9 (1920x1080) and a 9:16 (1080x1920) video from the same take.
#
# Both reset when the headset restarts: run this again after every restart (cable in).
# Without the cable it reconnects over Wi-Fi to the last known address.

$ErrorActionPreference = "Continue"
$adb = "D:\Program Files\Unity\Hub\Editor\6000.2.8f1\Editor\Data\PlaybackEngines\AndroidPlayer\SDK\platform-tools\adb.exe"
$port = 5555
$stateDir = Join-Path $env:LOCALAPPDATA "PianoMR"
$ipFile = Join-Path $stateDir "quest-ip.txt"
New-Item -ItemType Directory -Force $stateDir | Out-Null

function Get-Devices {
    & $adb devices | Select-Object -Skip 1 | Where-Object { $_ -match "\tdevice$" } | ForEach-Object { ($_ -split "\t")[0] }
}

Write-Host "Piano MR - recording session setup`n"
& $adb start-server | Out-Null
$devices = @(Get-Devices)
$usb = $devices | Where-Object { $_ -notmatch ":" } | Select-Object -First 1
$wifi = $devices | Where-Object { $_ -match ":" } | Select-Object -First 1

if ($usb) {
    Write-Host "Headset found on the USB cable ($usb). Switching adb to Wi-Fi..."
    $ip = (& $adb -s $usb shell ip -f inet addr show wlan0) | Select-String "inet (\d+\.\d+\.\d+\.\d+)" |
          ForEach-Object { $_.Matches[0].Groups[1].Value } | Select-Object -First 1
    if ($ip) {
        & $adb -s $usb tcpip $port | Out-Null
        Start-Sleep -Seconds 3
        & $adb connect "${ip}:$port" | Out-Null
        if (@(Get-Devices) -contains "${ip}:$port") {
            $wifi = "${ip}:$port"
            Set-Content $ipFile $ip
            Write-Host "Wi-Fi connection ready at $ip. You can unplug the cable and plug in the piano."
        }
    }
    if (-not $wifi) { Write-Host "Could not set up Wi-Fi (is the headset on Wi-Fi?). Continuing over the cable." }
}
elseif (-not $wifi -and (Test-Path $ipFile)) {
    $last = (Get-Content $ipFile).Trim()
    Write-Host "No cable. Trying Wi-Fi at the last known address $last..."
    & $adb connect "${last}:$port" | Out-Null
    if (@(Get-Devices) -contains "${last}:$port") { $wifi = "${last}:$port" }
}

$target = if ($wifi) { $wifi } elseif ($usb) { $usb } else { $null }
if (-not $target) {
    Write-Host "`nNo headset found. Wake the headset (it drops Wi-Fi while asleep), or plug in the USB cable,"
    Write-Host "put the headset on, allow USB debugging, and run this again."
    Read-Host "Press Enter to close"
    exit 1
}

Write-Host "`nSetting the Quest's video recording to 1920x1920, up to 40 Mbit/s..."
& $adb -s $target shell setprop debug.oculus.capture.width 1920
& $adb -s $target shell setprop debug.oculus.capture.height 1920
& $adb -s $target shell setprop debug.oculus.capture.bitrate 40000000
& $adb -s $target shell getprop | Select-String "debug.oculus.capture" | ForEach-Object { Write-Host "  $_" }

Write-Host "`nReady. Start the recording in the headset as usual (it now records a square video)."
Write-Host "Restarting the headset undoes this; then run this script again with the cable in."
Read-Host "`nPress Enter to close"
