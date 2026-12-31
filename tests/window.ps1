# Finds and presses things in the WyTWEAKS window, the way a screen reader does.
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Windows.Forms, System.Drawing
$ae = [Windows.Automation.AutomationElement]
$script:bad = 0
function Check($name, $ok) { if ($ok) { "pass  $name" } else { "FAIL  $name"; $script:bad++ } }
function Wait-Until($seconds, [scriptblock]$test) {
    for ($i = 0; $i -lt $seconds * 4; $i++) { $r = & $test; if ($r) { return $r }; Start-Sleep -Milliseconds 250 }
}
function Get-Window($process) {
    Wait-Until 30 {
        $process.Refresh()
        if ($process.HasExited) { throw "The app closed by itself, exit code $($process.ExitCode)" }
        if ($process.MainWindowHandle -ne 0) { $ae::FromHandle($process.MainWindowHandle) }
    }
}
# By id (the x:Name in the XAML), or by its label when there is no id.
function Find-Control($id) {
    $c = foreach ($p in $ae::AutomationIdProperty, $ae::NameProperty) { New-Object Windows.Automation.PropertyCondition($p, $id) }
    $script:win.FindFirst([Windows.Automation.TreeScope]::Descendants, (New-Object Windows.Automation.OrCondition($c)))
}
# Hidden controls can be found too, so this also asks if it is on the screen.
function Test-Shown($id) { $c = Find-Control $id; $null -ne $c -and -not $c.Current.IsOffscreen }
function Push-Button($id) { (Find-Control $id).GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke(); Start-Sleep 1 }
# Presses a button that changes settings and waits until the window says it's done.
function Push-AndWait($id, $done, $seconds = 30) {
    (Find-Control $id).GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
    $clock = [Diagnostics.Stopwatch]::StartNew()
    Start-Sleep -Milliseconds 100
    $said = Wait-Until $seconds { $t = (Find-Control 'Status').Current.Name; if ($t -like "$done*") { $t } }
    "      $id took $([math]::Round($clock.Elapsed.TotalSeconds, 1)) s and says: $said"
    if (-not $said) { "      but the window says: $((Find-Control 'Status').Current.Name)" }
}
function Open-Page($id) { (Find-Control $id).GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select(); Start-Sleep -Milliseconds 500 }
function Switch-Box($id) { if (-not (Find-Control $id).Current.IsEnabled) { throw "'$id' can't be ticked" }; (Find-Control $id).GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern).Toggle(); Start-Sleep -Milliseconds 300 }
function Save-Screen($file) {
    $s = [Windows.Forms.Screen]::PrimaryScreen.Bounds
    $b = New-Object Drawing.Bitmap $s.Width, $s.Height
    $g = [Drawing.Graphics]::FromImage($b); $g.CopyFromScreen(0, 0, 0, 0, $b.Size); $g.Dispose()
    $b.Save($file); $b.Dispose()
}
