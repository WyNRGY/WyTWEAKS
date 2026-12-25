# Builds WyTWEAKS.exe with the C# compiler that ships inside Windows. Nothing to install.
# The tests use the options to build an older version that updates itself.
param([string]$Out = (Join-Path (Split-Path $PSScriptRoot) 'WyTWEAKS.exe'), [string]$Info = "$PSScriptRoot\Info.cs")
$ErrorActionPreference = 'Stop'
$src = $PSScriptRoot
$net = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$code = @(Get-ChildItem "$src\*.cs" -Exclude Info.cs | ForEach-Object { $_.FullName }) + $Info
& "$net\csc.exe" /nologo /target:winexe /optimize+ /warn:4 "/out:$Out" "/win32icon:$src\icon.ico" "/win32manifest:$src\app.manifest" `
    "/resource:$src\MainWindow.xaml,MainWindow.xaml" "/resource:$src\Logo.xaml,Logo.xaml" "/lib:$net\WPF" `
    /r:PresentationFramework.dll /r:PresentationCore.dll /r:WindowsBase.dll /r:UIAutomationTypes.dll /r:System.Xaml.dll /r:System.Management.dll /r:System.Core.dll `
    $code
if ($LASTEXITCODE -ne 0) { throw 'Build failed' }
Get-Item $Out | Select-Object Name, Length
