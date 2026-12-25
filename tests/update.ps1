# Builds an older WyTWEAKS, opens it, presses "Update now" and checks that it became the new one.
#   -Site  where it looks for updates, -Want  the SHA-256 the exe must have afterwards
#   -From  a version that is already out, like 1.1.0: uses that exe instead of building one
param([string]$Site, [string]$Want, [string]$From = '1.0.1')
$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true') { throw 'Only runs on GitHub Actions.' }
. "$PSScriptRoot\window.ps1"
$root = Split-Path $PSScriptRoot
$dir = "$root\out\update-$From"
New-Item -ItemType Directory -Force $dir | Out-Null
$exe = "$dir\WyTWEAKS.exe"
if ($From -ne '1.0.1') { Invoke-WebRequest "https://github.com/WyNRGY/WyTWEAKS/releases/download/v$From/WyTWEAKS.exe" -OutFile $exe -UseBasicParsing }
else {
$info = (Get-Content "$root\source\Info.cs" -Raw) -replace '"\d+\.\d+\.\d+\.0"', '"1.0.1.0"' -replace 'https://github.com/WyNRGY/WyTWEAKS/releases/', $Site
Set-Content "$dir\Info.cs" $info -Encoding utf8
& "$root\source\build.ps1" -Out $exe -Info "$dir\Info.cs" | Out-Null
}
Check "started from version $From" ((Get-Item $exe).VersionInfo.FileVersion -eq "$From.0")

$old = Start-Process $exe -PassThru
$script:win = Get-Window $old
Check 'the update is offered' (Wait-Until 30 { Test-Shown 'UpdateButton' })
Save-Screen "$root\out\update-offered.png"
Push-Button 'UpdateButton'
Check 'the old version closes' ($old.WaitForExit(60000))
$new = Wait-Until 30 { Get-Process WyTWEAKS -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe -and $_.Id -ne $old.Id } | Select-Object -First 1 }
Check 'the new version opens by itself' ($null -ne $new)
$script:win = Get-Window $new
"      now it is version $((Get-Item $exe).VersionInfo.FileVersion)"
Check 'it is the released file' ((Get-FileHash $exe).Hash -eq $Want)
Check 'it says that it was updated' ((Wait-Until 10 { Find-Control 'Status' }).Current.Name -like 'Updated to version*')
Check 'the old file is gone' (-not (Test-Path "$exe.old"))
Start-Sleep 2
Save-Screen "$root\out\update-done.png"
[void]$new.CloseMainWindow(); [void]$new.WaitForExit(10000)
if ($script:bad) { throw "$script:bad update check(s) failed" }
