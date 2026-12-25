# Tests WyTWEAKS. Meant for a throwaway machine (GitHub Actions): from part 2 on it
# runs the real WyTWEAKS.exe and changes that machine's real settings.
$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true') { throw 'This changes real settings, so it only runs on GitHub Actions.' }
$root = Split-Path $PSScriptRoot
$exe = Join-Path $root 'WyTWEAKS.exe'
$out = Join-Path $root 'out'
$net = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$data = "$env:LOCALAPPDATA\WyTWEAKS"
New-Item -ItemType Directory -Force $out | Out-Null
. "$PSScriptRoot\window.ps1"

'== 1. The code, against copies'
& "$net\csc.exe" /nologo /target:exe "/out:$out\Tests.exe" /main:Tests "/resource:$root\source\MainWindow.xaml,MainWindow.xaml" "/resource:$root\source\Logo.xaml,Logo.xaml" "/lib:$net\WPF" `
    /r:PresentationFramework.dll /r:PresentationCore.dll /r:WindowsBase.dll /r:UIAutomationTypes.dll /r:System.Xaml.dll /r:System.Management.dll /r:System.Core.dll `
    (Get-ChildItem "$root\source\*.cs" | ForEach-Object { $_.FullName }) "$PSScriptRoot\Tests.cs"
if ($LASTEXITCODE -ne 0) { throw 'The tests did not compile' }
& "$out\Tests.exe" "$out\code" "$PSScriptRoot\fixture.ini"
if ($LASTEXITCODE -ne 0) { $script:bad++ }
Remove-Item "$out\Tests.exe"

'== 2. The real app, on this machine'
$cfg = "$env:LOCALAPPDATA\FortniteGame\Saved\Config\WindowsClient\GameUserSettings.ini"
New-Item -ItemType Directory -Force (Split-Path $cfg) | Out-Null
Copy-Item "$PSScriptRoot\fixture.ini" $cfg -Force
$cv = 'HKCU:\Software\Microsoft\Windows\CurrentVersion'
$watch = @(     # path, name, value before (null = not there)
    @('HKCU:\Software\Microsoft\GameBar', 'AutoGameModeEnabled', 0),
    @("$cv\GameDVR", 'HistoricalCaptureEnabled', 1),
    @('HKCU:\Software\Microsoft\DirectX\UserGpuPreferences', 'DirectXUserGlobalSettings', 'SwapEffectUpgradeEnable=0;AutoHDREnable=0;'),
    @('HKCU:\Control Panel\Mouse', 'MouseSpeed', '1'), @('HKCU:\Control Panel\Mouse', 'MouseThreshold1', '6'), @('HKCU:\Control Panel\Mouse', 'MouseThreshold2', '10'),
    @('HKCU:\Control Panel\Accessibility\StickyKeys', 'Flags', '510'),
    @('HKCU:\Control Panel\Accessibility\Keyboard Response', 'Flags', '126'), @('HKCU:\Control Panel\Accessibility\ToggleKeys', 'Flags', '62'),
    @("$cv\Themes\Personalize", 'EnableTransparency', 1),
    @('HKCU:\Control Panel\Desktop\WindowMetrics', 'MinAnimate', '1'), @("$cv\Explorer\Advanced", 'TaskbarAnimations', 1),
    @("$cv\ContentDeliveryManager", 'SilentInstalledAppsEnabled', 1), @("$cv\ContentDeliveryManager", 'SoftLandingEnabled', $null),
    @("$cv\PushNotifications", 'ToastEnabled', $null), @("$cv\Explorer\StartupApproved\Run", 'TestApp', $null)
)
foreach ($w in $watch) {
    if (-not (Test-Path $w[0])) { New-Item $w[0] -Force | Out-Null }
    if ($null -eq $w[2]) { Remove-ItemProperty $w[0] $w[1] -ErrorAction SilentlyContinue }
    else { Set-ItemProperty $w[0] $w[1] $w[2] -Type $(if ($w[2] -is [int]) { 'DWord' } else { 'String' }) }
}
if (-not (Test-Path "$cv\Run")) { New-Item "$cv\Run" -Force | Out-Null }
Set-ItemProperty "$cv\Run" TestApp "$env:WINDIR\System32\notepad.exe"
$balanced = '381b4222-f694-41f0-9685-ff5bb260df2e'; $high = '8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c'
$usb = '2a737441-1930-4402-8d77-b2bebba308a3', '48e6b7a6-50f5-4782-a5d4-53bb8f07e226'
powercfg /setactive $balanced
foreach ($plan in $balanced, $high) { powercfg /setacvalueindex $plan $usb[0] $usb[1] 1 }

function Get-State {
    $lines = foreach ($w in $watch) {
        $v = (Get-ItemProperty $w[0] -ErrorAction SilentlyContinue).($w[1])
        "$($w[0].Split('\')[-1])\$($w[1]) = $(if ($null -eq $v) { '(none)' } elseif ($v -is [byte[]]) { 'byte ' + $v[0] } else { $v })"
    }
    $lines += "plan = $([regex]::Match((powercfg /getactivescheme), '[0-9a-f-]{36}').Value)"
    foreach ($plan in $balanced, $high) { $lines += "usb = $([regex]::Match(((powercfg /qh $plan $usb[0] $usb[1]) -join ' '), 'AC Power Setting Index: (0x[0-9a-f]+)').Groups[1].Value)" }
    $lines += "fortnite = $((Get-FileHash $cfg).Hash)"
    $lines -join "`n"
}
function Has($state, [string[]]$lines) { @($lines | Where-Object { ($state -split "`n") -notcontains $_ }).Count -eq 0 }
function Start-App($verb, $file = $exe) {
    $p = Start-Process $file $verb -PassThru -Wait
    Write-Host (Get-Content "$data\report.txt" -Raw)
    $p.ExitCode
}
$before = Get-State
$before
Check '--status changes nothing' ((Start-App '--status') -eq 0 -and (Get-State) -eq $before)
Check '--apply reports success' ((Start-App '--apply') -eq 0)
$on = Get-State
$on
Check 'games: Game Mode, recording, windowed games' (Has $on 'GameBar\AutoGameModeEnabled = 1', 'GameDVR\HistoricalCaptureEnabled = 0', 'UserGpuPreferences\DirectXUserGlobalSettings = SwapEffectUpgradeEnable=1;AutoHDREnable=0;')
Check 'mouse and keyboard' (Has $on 'Mouse\MouseSpeed = 0', 'Mouse\MouseThreshold1 = 0', 'Mouse\MouseThreshold2 = 0', 'StickyKeys\Flags = 506', 'Keyboard Response\Flags = 122', 'ToggleKeys\Flags = 58')
Check 'Windows looks and ads' (Has $on 'Personalize\EnableTransparency = 0', 'WindowMetrics\MinAnimate = 0', 'Advanced\TaskbarAnimations = 0', 'ContentDeliveryManager\SilentInstalledAppsEnabled = 0', 'ContentDeliveryManager\SoftLandingEnabled = 0')
Check 'power plan, and USB only in the plan that is used' (Has $on "plan = $high", 'usb = 0x00000001', 'usb = 0x00000000')
Check 'optional things stay off' (Has $on 'PushNotifications\ToastEnabled = (none)', 'Run\TestApp = (none)')
Check 'fortnite: fullscreen, no vsync, no limit, low shadows, Performance mode' (@(Select-String $cfg -Pattern '^(FullscreenMode=0|bUseVSync=False|FrameRateLimit=0.000000|sg.ShadowQuality=0|PreferredFeatureLevel=es31)\s*$').Count -eq 5)
Check '--undo reports success' ((Start-App '--undo') -eq 0)
Check 'everything is exactly as before' ((Get-State) -eq $before)

# The part that needs permission. GitHub's machines say yes to that by themselves.
$gpuKey = 'HKLM:\SYSTEM\CurrentControlSet\Control\GraphicsDrivers'
function Get-Scheduling { (Get-ItemProperty $gpuKey).HwSchMode }
function Start-Admin($arguments) { (Start-Process $exe $arguments -Verb RunAs -PassThru -Wait).ExitCode }
$old = Get-Scheduling
"GPU scheduling before: $(if ($null -eq $old) { 'none' } else { $old })"
Check 'GPU scheduling can be switched with permission' ((Start-Admin '--admin-gpu 2') -eq 0 -and (Get-Scheduling) -eq 2)
Check 'the admin part refuses a value it does not know' ((Start-Admin '--admin-gpu 9') -eq 2 -and (Get-Scheduling) -eq 2)
Check 'and it can be taken out again' ((Start-Admin '--admin-gpu none') -eq 0 -and $null -eq (Get-Scheduling))
if ($null -ne $old) { [void](Start-Admin "--admin-gpu $old") }

'== 3. Someone who already uses version 1.0'
Invoke-WebRequest https://github.com/WyNRGY/WyTWEAKS/releases/download/v1.0.0/WyTWEAKS.zip -OutFile "$out\v1.zip" -UseBasicParsing
Expand-Archive "$out\v1.zip" "$out\v1" -Force
Check '1.0 applies its tweaks' ((Start-App '--apply' "$out\v1\WyTWEAKS\WyTWEAKS.exe") -eq 0 -and (Get-State) -ne $before)
Check 'the new version adds its own on top' ((Start-App '--apply') -eq 0)
Check 'undo in the new version also undoes 1.0' ((Start-App '--undo') -eq 0 -and (Get-State) -eq $before)
Remove-Item "$out\v1", "$out\v1.zip" -Recurse

'== 4. The window, clicked like a person would'
$p = Start-Process $exe -PassThru
$script:win = Get-Window $p
Check 'the window opens' ($null -ne $win)
Start-Sleep 4
Save-Screen "$out\window-start.png"
$screen = [Windows.Forms.Screen]::PrimaryScreen.WorkingArea; $r = $win.Current.BoundingRectangle
"screen $($screen.Width)x$($screen.Height), window $([int]$r.Width)x$([int]$r.Height)"
$a = (Find-Control 'ApplyButton').Current.BoundingRectangle
Check 'the Apply button is on the screen' ($a.Bottom -le $screen.Bottom -and $a.Right -le $screen.Right)
Push-AndWait 'ApplyButton' 'Applied'
$now = Get-State
Check 'Apply gives the same result as --apply' ($now -eq $on)
if ($now -ne $on) { Compare-Object ($on -split "`n") ($now -split "`n") | Format-Table -AutoSize | Out-String }
Save-Screen "$out\window-applied.png"
Open-Page 'WindowsTab'
Push-AndWait 'Undo Mouse acceleration off' 'Undid 1 tweak.'
Check 'a single Undo only touches its own tweak' (Has (Get-State) 'Mouse\MouseSpeed = 1', 'Mouse\MouseThreshold2 = 10', 'StickyKeys\Flags = 506')
Open-Page 'StartupTab'
Switch-Box 'TestApp'
Push-AndWait 'ApplyButton' 'Applied'
Check 'a startup app can be stopped' (Has (Get-State) 'Run\TestApp = byte 3')
Save-Screen "$out\window-startup.png"
Push-AndWait 'UndoButton' 'Undid'
Check 'Undo everything puts it all back' ((Get-State) -eq $before)
Check 'and unticks the startup app' ((Find-Control 'TestApp').GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern).Current.ToggleState -eq 'Off')
Open-Page 'PcTab'
Check 'the check-up offers to turn Performance mode on' ($null -ne (Wait-Until 20 { Find-Control 'Turn it on' }))
Push-AndWait 'Turn it on' 'Applied 1 tweak.'
Check 'and one click does it' (@(Select-String $cfg -Pattern '^PreferredFeatureLevel=es31\s*$').Count -eq 1)
Check 'then the check-up is happy' ($null -ne (Wait-Until 20 { Find-Control 'Performance mode is on.' }))
Save-Screen "$out\window-pc.png"
Push-AndWait 'UndoButton' 'Undid'
Check 'and it can be undone' ((Get-State) -eq $before)
Open-Page 'GuidesTab'
$ram = Find-Control 'Run your RAM at full speed'
$ram.GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Expand(); Start-Sleep 1
Check 'the steps open inside the app' ($null -ne (Find-Control 'Pick Profile 1'))
Save-Screen "$out\window-guide.png"
if (Find-Control 'Restart into the BIOS') {
    $asked = Test-Shown 'AskNo'
    Push-Button 'Restart into the BIOS'
    Check 'the BIOS restart asks first' (-not $asked -and (Test-Shown 'AskNo'))
    Save-Screen "$out\window-bios.png"
    Push-Button 'AskNo'
    Check 'Not now does nothing' (-not (Test-Shown 'AskNo') -and -not (Test-Path "$data\ram-before.txt"))
} else { 'This machine has an old BIOS, so there is no button to press.' }

'== 5. The desktop icon'
Push-Button 'DesktopButton'
[void]$p.CloseMainWindow()
Check 'the window closes normally' ($p.WaitForExit(10000) -and $p.ExitCode -eq 0)
$link = Join-Path ([Environment]::GetFolderPath('DesktopDirectory')) 'WyTWEAKS.lnk'
Check 'the icon is on the desktop' (Test-Path $link)
Check 'it points to the app''s own copy' ((New-Object -ComObject WScript.Shell).CreateShortcut($link).TargetPath -eq "$data\WyTWEAKS.exe" -and (Get-FileHash "$data\WyTWEAKS.exe").Hash -eq (Get-FileHash $exe).Hash)
(New-Object -ComObject Shell.Application).MinimizeAll(); Start-Sleep 3
Save-Screen "$out\desktop.png"
Start-Process $link
$p = Wait-Until 20 { Get-Process WyTWEAKS -ErrorAction SilentlyContinue | Select-Object -First 1 }
$script:win = Get-Window $p
Check 'opening the icon starts the app' ($p.Path -eq "$data\WyTWEAKS.exe")
[void]$p.CloseMainWindow(); [void]$p.WaitForExit(10000)

'== 6. An older version updates itself'
$version = (Get-Item $exe).VersionInfo.FileVersion -replace '\.0$'
$sha = (Get-FileHash $exe).Hash.ToLower()
[IO.File]::WriteAllText("$root\update.txt", "$version`n$sha`n")
$site = "$out\site"
New-Item -ItemType Directory -Force "$site\latest\download", "$site\download\v$version" | Out-Null
Copy-Item "$root\update.txt" "$site\latest\download"
Copy-Item $exe "$site\download\v$version"
$web = Start-Process python '-m', 'http.server', '8123', '--bind', '127.0.0.1', '--directory', $site -PassThru -WindowStyle Hidden
try { Start-Sleep 3; & "$PSScriptRoot\update.ps1" -Site 'http://127.0.0.1:8123/' -Want $sha }
finally { Stop-Process $web -ErrorAction SilentlyContinue; Remove-Item $site -Recurse -ErrorAction SilentlyContinue }

if ($script:bad) { throw "$script:bad check(s) failed" }
'ALL PASSED'
