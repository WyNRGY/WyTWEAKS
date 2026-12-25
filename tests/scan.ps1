# Packs the download and lets Microsoft Defender look at it, with the newest virus
# definitions. If Defender finds something, there is no release.
$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true') { throw 'Only runs on GitHub Actions.' }
$root = Split-Path $PSScriptRoot

# Only the app and its text. The code is on GitHub, and scripts in a download make virus scanners nervous.
$pack = Join-Path $env:RUNNER_TEMP 'pack'
New-Item -ItemType Directory -Force "$pack\WyTWEAKS" | Out-Null
Copy-Item "$root\WyTWEAKS.exe", "$root\README.txt" "$pack\WyTWEAKS"
& "$env:WINDIR\System32\tar.exe" -a -cf "$root\WyTWEAKS.zip" -C $pack WyTWEAKS
if ($LASTEXITCODE -ne 0) { throw 'Could not make the zip' }

$defender = Get-ChildItem "$env:ProgramData\Microsoft\Windows Defender\Platform\*\MpCmdRun.exe", "$env:ProgramFiles\Windows Defender\MpCmdRun.exe" -ErrorAction SilentlyContinue |
    Sort-Object FullName -Descending | Select-Object -First 1
if (-not $defender) { throw 'No Microsoft Defender on this machine' }
& $defender.FullName -SignatureUpdate | Out-Host
$s = Get-MpComputerStatus
"Defender $($s.AMProductVersion), definitions $($s.AntivirusSignatureVersion) from $($s.AntivirusSignatureLastUpdated)"

function Test-Clean($file) {
    & $defender.FullName -Scan -ScanType 3 -File $file -DisableRemediation | Out-Host
    $LASTEXITCODE -eq 0
}
# First a file that every scanner has to find (eicar.org, harmless). If this one passes, the scan is worth nothing.
$known = Join-Path $env:RUNNER_TEMP 'must-be-found.txt'
[IO.File]::WriteAllText($known, 'X5O!P%@AP[4\PZX54(P^)7CC)7}' + '$EICAR-STANDARD-' + 'ANTIVIRUS-TEST-FILE!$H+H*')
if (Test-Clean $known) { throw 'Defender did not find the test file, so this scan proves nothing' }
Remove-Item $known -ErrorAction SilentlyContinue

foreach ($file in "$root\WyTWEAKS.exe", "$root\WyTWEAKS.zip") {
    if (-not (Test-Clean $file)) { throw "Defender doesn't like $file" }
    "pass  Defender finds nothing in $(Split-Path $file -Leaf)"
}
