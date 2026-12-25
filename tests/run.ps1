# Tests WyTWEAKS. Meant for a throwaway machine (GitHub Actions): the second half
# runs the real WyTWEAKS.exe and changes that machine's real settings.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$exe = Join-Path $root 'WyTWEAKS.exe'
$out = Join-Path $root 'out'
$net = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
if ($env:GITHUB_ACTIONS -ne 'true') { throw 'This changes real settings, so it only runs on GitHub Actions.' }
New-Item -ItemType Directory -Force $out | Out-Null
$script:bad = 0
function Check($name, $ok) { if ($ok) { "pass  $name" } else { "FAIL  $name"; $script:bad++ } }

'== 1. The code, against copies'
& "$net\csc.exe" /nologo /target:exe "/out:$out\Tests.exe" /main:Tests "/resource:$root\source\MainWindow.xaml,MainWindow.xaml" "/lib:$net\WPF" `
    /r:PresentationFramework.dll /r:PresentationCore.dll /r:WindowsBase.dll /r:UIAutomationTypes.dll /r:System.Xaml.dll /r:System.Management.dll /r:System.Core.dll `
    "$root\source\Engine.cs" "$root\source\Checkup.cs" "$root\source\App.cs" "$PSScriptRoot\Tests.cs"
if ($LASTEXITCODE -ne 0) { throw 'The tests did not compile' }
& "$out\Tests.exe" "$out\code" "$PSScriptRoot\fixture.ini"
if ($LASTEXITCODE -ne 0) { $script:bad++ }

'== 2. The real app, on this machine'
$cfg = "$env:LOCALAPPDATA\FortniteGame\Saved\Config\WindowsClient\GameUserSettings.ini"
New-Item -ItemType Directory -Force (Split-Path $cfg) | Out-Null
Copy-Item "$PSScriptRoot\fixture.ini" $cfg -Force
function Set-Reg($path, $name, $value, $type) {
    if (-not (Test-Path $path)) { New-Item $path -Force | Out-Null }
    Set-ItemProperty $path $name $value -Type $type
}
$bar = 'HKCU:\Software\Microsoft\GameBar'; $dvr = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\GameDVR'
$dx = 'HKCU:\Software\Microsoft\DirectX\UserGpuPreferences'; $mouse = 'HKCU:\Control Panel\Mouse'; $sticky = 'HKCU:\Control Panel\Accessibility\StickyKeys'
Set-Reg $bar AutoGameModeEnabled 0 DWord
Set-Reg $dvr HistoricalCaptureEnabled 1 DWord
Set-Reg $dx DirectXUserGlobalSettings 'SwapEffectUpgradeEnable=0;AutoHDREnable=0;' String
Set-Reg $sticky Flags '510' String
Set-Reg $mouse MouseSpeed '1' String; Set-Reg $mouse MouseThreshold1 '6' String; Set-Reg $mouse MouseThreshold2 '10' String
powercfg /setactive 381b4222-f694-41f0-9685-ff5bb260df2e

function Get-State {
    $m = Get-ItemProperty $mouse
    @(
        "game mode $((Get-ItemProperty $bar).AutoGameModeEnabled)"
        "background recording $((Get-ItemProperty $dvr).HistoricalCaptureEnabled)"
        "directx $((Get-ItemProperty $dx).DirectXUserGlobalSettings)"
        "sticky $((Get-ItemProperty $sticky).Flags)"
        "mouse $($m.MouseSpeed) $($m.MouseThreshold1) $($m.MouseThreshold2)"
        "plan $([regex]::Match((powercfg /getactivescheme), '[0-9a-f-]{36}').Value)"
        "fortnite $((Get-FileHash $cfg).Hash)"
    ) -join "`n"
}
function Start-App($verb) {
    $p = Start-Process $exe $verb -PassThru -Wait
    Write-Host (Get-Content "$env:LOCALAPPDATA\WyTWEAKS\report.txt" -Raw)
    $p.ExitCode
}
$before = Get-State
$before
Check '--status changes nothing' ((Start-App '--status') -eq 0 -and (Get-State) -eq $before)
Check '--apply reports success' ((Start-App '--apply') -eq 0)
$on = Get-State
$on
Check 'game mode, recording, sticky keys, mouse' ($on -match 'game mode 1\n' -and $on -match 'recording 0\n' -and $on -match 'sticky 506\n' -and $on -match 'mouse 0 0 0\n')
Check 'windowed games on, Auto HDR choice kept' ($on -match 'SwapEffectUpgradeEnable=1;AutoHDREnable=0;')
Check 'high performance plan' ($on -match '8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c')
Check 'fortnite is fullscreen, vsync off, reflex on' (@(Select-String $cfg -Pattern '^(FullscreenMode=0|bUseVSync=False|LatencyTweak2=1)\s*$').Count -eq 3)
Check '--undo reports success' ((Start-App '--undo') -eq 0)
Check 'everything is exactly as before' ((Get-State) -eq $before)

'== 3. The window, clicked like a person would'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Windows.Forms, System.Drawing
$ae = [Windows.Automation.AutomationElement]
$p = Start-Process $exe -PassThru
$win = $null
for ($i = 0; $i -lt 60 -and -not $win; $i++) {
    Start-Sleep -Milliseconds 500; $p.Refresh()
    if ($p.HasExited) { throw "The app closed by itself, exit code $($p.ExitCode)" }
    if ($p.MainWindowHandle -ne 0) { $win = $ae::FromHandle($p.MainWindowHandle) }
}
Check 'the window opens' ($null -ne $win)
function Find-Control($name) {
    $win.FindFirst([Windows.Automation.TreeScope]::Descendants, (New-Object Windows.Automation.PropertyCondition($ae::NameProperty, $name)))
}
function Push-Button($name) {
    (Find-Control $name).GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke(); Start-Sleep 2
}
function Save-Screen($file) {
    $s = [Windows.Forms.Screen]::PrimaryScreen.Bounds
    $b = New-Object Drawing.Bitmap $s.Width, $s.Height
    $g = [Drawing.Graphics]::FromImage($b); $g.CopyFromScreen(0, 0, 0, 0, $b.Size); $g.Dispose()
    $b.Save("$out\$file"); $b.Dispose()
}
Start-Sleep 6
Save-Screen 'window-start.png'
$screen = [Windows.Forms.Screen]::PrimaryScreen.WorkingArea; $r = $win.Current.BoundingRectangle
"screen $($screen.Width)x$($screen.Height), window $([int]$r.Width)x$([int]$r.Height)"
$a = (Find-Control 'Apply selected').Current.BoundingRectangle
Check 'the Apply button is on the screen' ($a.Bottom -le $screen.Bottom -and $a.Right -le $screen.Right)
Push-Button 'Apply selected'
Save-Screen 'window-applied.png'
Check 'Apply gives the same result as --apply' ((Get-State) -eq $on)
Push-Button 'Undo Mouse acceleration off'
Check 'a single Undo only touches its own tweak' ((Get-State) -match 'mouse 1 6 10\n' -and (Get-State) -match 'sticky 506\n')
Push-Button 'Undo everything'
Check 'Undo everything puts it all back' ((Get-State) -eq $before)
Save-Screen 'window-undone.png'
[void]$p.CloseMainWindow()
Check 'the window closes normally' ($p.WaitForExit(10000) -and $p.ExitCode -eq 0)

Remove-Item "$out\Tests.exe"
if ($script:bad) { throw "$script:bad check(s) failed" }
'ALL PASSED'
