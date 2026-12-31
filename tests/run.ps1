# Tests WyTWEAKS. Meant for a throwaway machine (GitHub Actions): from part 2 on it
# runs the real WyTWEAKS.exe and changes that machine's real settings. GitHub runs part 1 (code)
# and the rest (app) at the same time, on two machines.
param([ValidateSet('code', 'app')][string[]]$Parts = ('code', 'app'))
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
if ($Parts -contains 'code') {
& "$net\csc.exe" /nologo /target:exe "/out:$out\Tests.exe" /main:Tests "/resource:$root\source\MainWindow.xaml,MainWindow.xaml" "/resource:$root\source\Logo.xaml,Logo.xaml" "/lib:$net\WPF" `
    /r:PresentationFramework.dll /r:PresentationCore.dll /r:WindowsBase.dll /r:UIAutomationTypes.dll /r:System.Xaml.dll /r:System.Management.dll /r:System.Core.dll `
    (Get-ChildItem "$root\source\*.cs", "$PSScriptRoot\*.cs" | ForEach-Object { $_.FullName })
if ($LASTEXITCODE -ne 0) { throw 'The tests did not compile' }
& "$out\Tests.exe" "$out\code" "$PSScriptRoot\fixture.ini"
if ($LASTEXITCODE -ne 0) { $script:bad++ }
Remove-Item "$out\Tests.exe"
} else { 'On the other machine.' }
if ($Parts -notcontains 'app') { if ($script:bad) { throw 'The code has failed checks' }; return }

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
    @('HKCU:\Software\Microsoft\Multimedia\Audio', 'UserDuckingPreference', $null),
    @("$cv\Explorer\Serialize", 'StartupDelayInMSec', $null), @("$cv\Explorer\Serialize", 'WaitForIdleState', $null),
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
$pcie = '501a4d13-42af-4429-9fd1-a8218c268e20', 'ee12f906-d277-404b-b6da-e5fa1a576df5'
powercfg /setactive $balanced
foreach ($plan in $balanced, $high) { powercfg /setacvalueindex $plan $usb[0] $usb[1] 1; powercfg /setacvalueindex $plan $pcie[0] $pcie[1] 1 }

# Settings for the whole PC. These stay as GitHub's machine has them until the app changes them,
# except for Fast Startup: that is off on servers and on for normal people.
Set-ItemProperty 'HKLM:\SYSTEM\CurrentControlSet\Control\Session Manager\Power' HiberbootEnabled 1 -Type DWord
$deep = [ordered]@{
    'gpu' = 'SYSTEM\CurrentControlSet\Control\GraphicsDrivers', 'HwSchMode', 2
    'updates' = 'SOFTWARE\Policies\Microsoft\Windows\DeliveryOptimization', 'DODownloadMode', 0
    'reserve' = 'SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile', 'SystemResponsiveness', 10
    'throttle' = 'SYSTEM\CurrentControlSet\Control\Power\PowerThrottling', 'PowerThrottlingOff', 1
    'faststart' = 'SYSTEM\CurrentControlSet\Control\Session Manager\Power', 'HiberbootEnabled', 0
    'widgets' = 'SOFTWARE\Policies\Microsoft\Dsh', 'AllowNewsAndInterests', 0
    'store-behind' = 'SOFTWARE\Policies\Microsoft\Windows\AppPrivacy', 'LetAppsRunInBackground', 2
    'diagnostics' = 'SOFTWARE\Policies\Microsoft\Windows\DataCollection', 'AllowTelemetry', 1
    'edge-boost' = 'SOFTWARE\Policies\Microsoft\Edge', 'StartupBoostEnabled', 0
    'first' = 'SOFTWARE\Policies\Microsoft\Windows\QoS\WyTWEAKS Fortnite', 'DSCP Value', '46'
    'first-anywhere' = 'SYSTEM\CurrentControlSet\Services\Tcpip\QoS', 'Do not use NLA', '1'
    'edge-behind' = 'SOFTWARE\Policies\Microsoft\Edge', 'BackgroundModeEnabled', 0
}
function Read-Deep($id) { (Get-ItemProperty "HKLM:\$($deep[$id][0])" -ErrorAction SilentlyContinue).($deep[$id][1]) }

function Get-State {
    $lines = foreach ($w in $watch) {
        $v = (Get-ItemProperty $w[0] -ErrorAction SilentlyContinue).($w[1])
        "$($w[0].Split('\')[-1])\$($w[1]) = $(if ($null -eq $v) { '(none)' } elseif ($v -is [byte[]]) { 'byte ' + $v[0] } else { $v })"
    }
    $lines += "plan = $([regex]::Match((powercfg /getactivescheme), '[0-9a-f-]{36}').Value)"
    foreach ($plan in $balanced, $high) { $lines += "usb = $([regex]::Match(((powercfg /qh $plan $usb[0] $usb[1]) -join ' '), 'AC Power Setting Index: (0x[0-9a-f]+)').Groups[1].Value)" }
    foreach ($plan in $balanced, $high) { $lines += "pcie = $([regex]::Match(((powercfg /qh $plan $pcie[0] $pcie[1]) -join ' '), 'AC Power Setting Index: (0x[0-9a-f]+)').Groups[1].Value)" }
    foreach ($id in $deep.Keys) { $v = Read-Deep $id; $lines += "$id = $(if ($null -eq $v) { '(none)' } else { $v }), key $(Test-Path "HKLM:\$($deep[$id][0])")" }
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
Check 'power plan, and USB and PCIe only in the plan that is used' (Has $on "plan = $high", 'usb = 0x00000001', 'usb = 0x00000000', 'pcie = 0x00000001', 'pcie = 0x00000000')
Check 'calls leave the game volume alone' (Has $on 'Audio\UserDuckingPreference = 3')
Check 'nothing that needs permission changed' ((($on -split "`n") -match ', key ' -join '|') -eq (($before -split "`n") -match ', key ' -join '|'))
Check 'optional things stay off' (Has $on 'PushNotifications\ToastEnabled = (none)', 'Run\TestApp = (none)', 'Serialize\StartupDelayInMSec = (none)')
Check 'fortnite: fullscreen, no vsync, no limit, low shadows, Performance mode' (@(Select-String $cfg -Pattern '^(FullscreenMode=0|bUseVSync=False|FrameRateLimit=0.000000|sg.ShadowQuality=0|PreferredFeatureLevel=es31)\s*$').Count -eq 5)
Check '--undo reports success' ((Start-App '--undo') -eq 0)
Check 'everything is exactly as before' ((Get-State) -eq $before)

# The part that needs permission. GitHub's machines say yes to that by themselves.
function Start-Admin($arguments) { (Start-Process $exe $arguments -Verb RunAs -PassThru -Wait).ExitCode }
$back = ($deep.Keys | ForEach-Object { $v = Read-Deep $_; "$_=$(if ($null -eq $v) { 'none' } else { $v })" }) -join ' '
"To put back: $back"
Check 'one wrong setting and nothing is written' ((Start-Admin '--admin-set reserve=10 gpu=9') -eq 2 -and (Get-State) -eq $before)
Check 'every setting for the whole PC goes through in one go' ((Start-Admin "--admin-set $(($deep.Keys | ForEach-Object { "$_=$($deep[$_][2])" }) -join ' ')") -eq 0)
foreach ($id in $deep.Keys) { Check "  $id" ((Read-Deep $id) -eq $deep[$id][2]) }
Check 'and all of it goes back, also the keys that were not there' ((Start-Admin "--admin-set $back") -eq 0 -and (Get-State) -eq $before)
if ((Get-State) -ne $before) { Compare-Object ($before -split "`n") ((Get-State) -split "`n") | Format-Table -AutoSize | Out-String }

# Do Fortnite's packets really carry the mark? A small program with the game's name sends some to an
# address that belongs to nobody (192.0.2.1), and Windows' own packet monitor looks at what leaves the PC.
Add-Type -OutputAssembly "$out\FortniteClient-Win64-Shipping.exe" -OutputType ConsoleApplication -TypeDefinition @'
class Sender { static void Main() {
    using (var u = new System.Net.Sockets.UdpClient()) for (int i = 0; i < 20; i++) { u.Send(new byte[64], 64, "192.0.2.1", 47111); System.Threading.Thread.Sleep(50); }
} }
'@
Copy-Item "$out\FortniteClient-Win64-Shipping.exe" "$out\Other.exe"
function Read-Marks($program = 'FortniteClient-Win64-Shipping.exe') {
    pktmon filter remove | Out-Null
    pktmon filter add Test -t UDP -p 47111 | Out-Null
    pktmon start --capture --pkt-size 128 --file-name "$out\p.etl" | Out-Null
    & "$out\$program"
    pktmon stop | Out-Null
    pktmon etl2pcap "$out\p.etl" --out "$out\p.pcapng" | Out-Null
    $bytes = [Text.Encoding]::GetEncoding(28591).GetString([IO.File]::ReadAllBytes("$out\p.pcapng"))
    # An IPv4 header to that address and port. The mark is the first six bits of its second byte.
    $marks = [regex]::Matches($bytes, "(?s)E(.).{14}\xC0\x00\x02\x01..\xB8\x07") | ForEach-Object { [int][char]$_.Groups[1].Value -shr 2 }
    Remove-Item "$out\p.etl", "$out\p.pcapng" -ErrorAction SilentlyContinue
    (@($marks | Group-Object | ForEach-Object { "$($_.Name) x$($_.Count)" }) -join ', ')
}
"marks without the tweak: $(Read-Marks)"
Check 'the priority rule is written' ((Start-Admin '--admin-set first=46 first-anywhere=1') -eq 0)
"marks right after: $(Read-Marks)"
New-NetQosPolicy -Name Active -PolicyStore ActiveStore -AppPathNameMatchCondition 'FortniteClient-Win64-Shipping.exe' -DSCPAction 46 -NetworkProfile All | Out-Null
"marks with an active policy: $(Read-Marks)"
Remove-NetQosPolicy -Name Active -PolicyStore ActiveStore -Confirm:$false
"marks without it: $(Read-Marks)"
New-NetQosPolicy -Name Wake -AppPathNameMatchCondition 'Nothing.exe' -DSCPAction 10 -NetworkProfile All | Out-Null
Start-Sleep 3
"our rule, after Windows read its rules again for another one: $(Read-Marks)"
reg query HKLM\SOFTWARE\Policies\Microsoft\Windows\QoS /s
gpupdate /target:computer /force | Out-Null
Start-Sleep 3
"and after a policy update: $(Read-Marks)"
"another program: $(Read-Marks 'Other.exe')"
Remove-NetQosPolicy -Name Wake -Confirm:$false
Start-Sleep 3
"marks when the other one is gone: $(Read-Marks)"
reg query HKLM\SOFTWARE\Policies\Microsoft\Windows\QoS /s
reg query HKLM\SYSTEM\CurrentControlSet\Services\Tcpip\QoS
Check 'and taken out again' ((Start-Admin '--admin-set first=none first-anywhere=none') -eq 0)
Compare-Object ($before -split "`n") ((Get-State) -split "`n") | Format-Table -AutoSize | Out-String
Remove-Item "$out\FortniteClient-Win64-Shipping.exe", "$out\Other.exe"

$cards = Get-ChildItem 'HKLM:\SYSTEM\CurrentControlSet\Control\Class\{4d36e972-e325-11ce-bfc1-08002be10318}' -ErrorAction SilentlyContinue | Where-Object PSChildName -Match '^\d{4}$'
$card = $cards | Where-Object { $_.GetValue('*InterruptModeration') -is [string] } | Select-Object -First 1
if ($card) {
    $id = "card-$($card.PSChildName)-*InterruptModeration"; $old = $card.GetValue('*InterruptModeration')
    Check "a network card setting changes and goes back (was $old)" ((Start-Admin "--admin-set $id=0") -eq 0 -and (Get-ItemProperty $card.PSPath).'*InterruptModeration' -eq '0' -and
        (Start-Admin "--admin-set $id=$old") -eq 0 -and (Get-ItemProperty $card.PSPath).'*InterruptModeration' -eq $old)
    Check 'a setting this card does not have is not made up' ((Start-Admin "--admin-set card-$($card.PSChildName)-AdvancedEEE=0") -eq 0 -and ($null -ne $card.GetValue('AdvancedEEE') -or $null -eq (Get-ItemProperty $card.PSPath).AdvancedEEE))
} else { 'No network card here has these settings.' }

'== 3. Someone who already uses an older version'
foreach ($v in '1.0.0', '1.2.0', '1.3.0', '1.4.0', '1.5.0') {
    Invoke-WebRequest "https://github.com/WyNRGY/WyTWEAKS/releases/download/v$v/WyTWEAKS.zip" -OutFile "$out\old.zip" -UseBasicParsing
    Expand-Archive "$out\old.zip" "$out\old" -Force
    Check "$v applies its tweaks" ((Start-App '--apply' "$out\old\WyTWEAKS\WyTWEAKS.exe") -eq 0 -and (Get-State) -ne $before)
    Check 'the new version adds its own on top' ((Start-App '--apply') -eq 0)
    Check "undo in the new version also undoes $v" ((Start-App '--undo') -eq 0 -and (Get-State) -eq $before)
    Remove-Item "$out\old", "$out\old.zip" -Recurse
}

'== 4. The window, clicked like a person would'
$shader = "$env:LOCALAPPDATA\NVIDIA\DXCache\test.nvph"; $keep = "$env:LOCALAPPDATA\NVIDIA\keep.txt"
New-Item -ItemType Directory -Force (Split-Path $shader) | Out-Null
[IO.File]::WriteAllBytes($shader, (New-Object byte[] 5MB)); 'mine' | Set-Content $keep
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
Switch-Box 'Notifications off'
Push-AndWait 'ApplyButton' 'Applied 1 tweak.'
Check 'an optional tweak works too' (Has (Get-State) 'PushNotifications\ToastEnabled = 0')
Check 'tweaks that do nothing for Fortnite are gone' ($null -eq (Find-Control 'Fastest key repeat') -and $null -eq (Find-Control 'Ad tracking off'))
Open-Page 'FortniteTab'
$stretch = Find-Control 'Stretched resolution'
if ($stretch) {
    Switch-Box 'Stretched resolution'
    Push-AndWait 'ApplyButton' 'Applied 1 tweak.'
    $x = [int][regex]::Match((Get-Content $cfg -Raw), '(?m)^ResolutionSizeX=(\d+)').Groups[1].Value; $y = [int][regex]::Match((Get-Content $cfg -Raw), '(?m)^ResolutionSizeY=(\d+)').Groups[1].Value
    Check "a stretched resolution goes into Fortnite's settings ($x x $y)" ($x -ge 1024 -and $x / $y -lt 1.7 -and (Find-Control "Stretched resolution $x x $y"))
    Save-Screen "$out\window-stretched.png"
} else { 'This screen has no stretched resolution to offer.' }

# A program with Fortnite's name that does nothing, while the settings file gets what the real game does to it.
$count = $(if ($stretch) { 5 } else { 4 })
Copy-Item "$env:WINDIR\System32\PING.EXE" "$out\FortniteClient-Test.exe"
$game = Start-Process "$out\FortniteClient-Test.exe" '-n 600 127.0.0.1' -WindowStyle Hidden -PassThru
$good = Get-Content $cfg -Raw
[IO.File]::WriteAllText($cfg, ($good -replace '(?m)^FullscreenMode=0\r?\n', '' -replace 'PreferredFeatureLevel=es31', 'PreferredFeatureLevel=sm6'))
$dropped = (Get-FileHash $cfg).Hash
Check 'the pretend game dropped two settings' ($dropped -ne [BitConverter]::ToString([Security.Cryptography.SHA256]::Create().ComputeHash([Text.Encoding]::UTF8.GetBytes($good))).Replace('-', ''))
Check '--status says what is off again' ((Start-App '--status') -eq 0 -and (Get-Content "$data\report.txt" -Raw) -match "look \d of your $count in-game tweaks are off again: Real fullscreen")
Check 'the open window notices it by itself' ($null -ne (Wait-Until 20 { Find-Control 'Put them back when I close it' }))
Save-Screen "$out\window-game-open.png"
Push-Button 'Put them back when I close it'
Start-Sleep 6
Check 'nothing is written while the game is open' ((Get-FileHash $cfg).Hash -eq $dropped)
Stop-Process $game; [void]$game.WaitForExit(5000)
Check 'closing the game puts the settings back' ($null -ne (Wait-Until 30 { (Get-Content $cfg -Raw) -eq $good }))
Check 'and the card says so' ($null -ne (Wait-Until 10 { Find-Control "Your $count in-game tweaks are set" }))
Save-Screen "$out\window-game-back.png"
Remove-Item "$out\FortniteClient-Test.exe"
Open-Page 'StartupTab'
Switch-Box 'TestApp'
Push-AndWait 'ApplyButton' 'Applied'
Check 'a startup app can be stopped' (Has (Get-State) 'Run\TestApp = byte 3')
Save-Screen "$out\window-startup.png"
Push-AndWait 'UndoButton' 'Undid'
Check 'Undo everything puts it all back' ((Get-State) -eq $before)
Check 'and unticks the startup app' ((Find-Control 'TestApp').GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern).Current.ToggleState -eq 'Off')
Open-Page 'PotatoTab'
Switch-Box 'Potato builds'; Switch-Box 'Potato graphics'
Push-AndWait 'ApplyButton' 'Applied'
Check 'potato mode is one click away' (@(Select-String $cfg -Pattern '^(MeshQuality=0|PreferredFeatureLevel=es31|sg.TextureQuality=0|sg.ViewDistanceQuality=0|sg.LandscapeQuality=0)\s*$').Count -eq 5)
Save-Screen "$out\window-potato.png"
Push-AndWait 'UndoButton' 'Undid'
Check 'and one click back' ((Get-State) -eq $before)
Open-Page 'PingTab'
Switch-Box 'No sharing updates with other PCs'
Open-Page 'SystemTab'
Switch-Box 'Real shutdown'; Switch-Box 'Edge only runs when you open it'
Push-AndWait 'ApplyButton' 'Applied'
Check 'the settings that need permission work from the window' ((Read-Deep 'updates') -eq 0 -and (Read-Deep 'faststart') -eq 0 -and (Read-Deep 'edge-boost') -eq 0 -and (Read-Deep 'edge-behind') -eq 0)
Save-Screen "$out\window-system.png"
Push-AndWait 'UndoButton' 'Undid'
Check 'and Undo everything puts those back too' ((Get-State) -eq $before)
if ((Get-State) -ne $before) { Compare-Object ($before -split "`n") ((Get-State) -split "`n") | Format-Table -AutoSize | Out-String }
Open-Page 'PingTab'
Save-Screen "$out\window-ping.png"
Push-AndWait 'Lower my ping' 'Applied' 100
Check 'one click turns on every ping tweak' ((Read-Deep 'updates') -eq 0 -and (Read-Deep 'first') -eq '46' -and (Read-Deep 'first-anywhere') -eq '1')
Save-Screen "$out\window-ping-after.png"
[void](Wait-Until 60 { (Find-Control 'UndoButton').Current.IsEnabled })
Push-AndWait 'UndoButton' 'Undid'
Check 'and Undo everything puts the network back' ((Get-State) -eq $before)
if ((Get-State) -ne $before) { Compare-Object ($before -split "`n") ((Get-State) -split "`n") | Format-Table -AutoSize | Out-String }
Open-Page 'PcTab'
Check 'the check-up offers to turn Performance mode on' ($null -ne (Wait-Until 20 { Find-Control 'Turn it on' }))
Push-AndWait 'Turn it on' 'Applied 1 tweak.'
Check 'and one click does it' (@(Select-String $cfg -Pattern '^PreferredFeatureLevel=es31\s*$').Count -eq 1)
Check 'then the check-up is happy' ($null -ne (Wait-Until 20 { Find-Control 'Performance mode is on.' }))
Save-Screen "$out\window-pc.png"
Push-AndWait 'UndoButton' 'Undid'
Check 'and it can be undone' ((Get-State) -eq $before)
Check 'the saved shaders are on the page' ($null -ne (Wait-Until 20 { Find-Control 'Clear them' }))
Push-Button 'Clear them'
Check 'clearing asks first' ((Test-Shown 'AskNo') -and (Test-Path $shader))
Save-Screen "$out\window-shaders.png"
Push-Button 'AskNo'
Check 'Not now keeps them' (Test-Path $shader)
Push-Button 'Clear them'
Push-AndWait 'AskYes' 'Cleared'
Check 'the shaders are gone and nothing next to them is' (-not (Test-Path $shader) -and (Test-Path $keep) -and (Get-State) -eq $before)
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
