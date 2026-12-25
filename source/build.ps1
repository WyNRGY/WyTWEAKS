# Builds WyTWEAKS.exe with the C# compiler that ships inside Windows. Nothing to install.
$ErrorActionPreference = 'Stop'
$src = $PSScriptRoot
$out = Join-Path (Split-Path $src) 'WyTWEAKS.exe'
$net = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
& "$net\csc.exe" /nologo /target:winexe /optimize+ /warn:4 "/out:$out" "/win32icon:$src\icon.ico" "/win32manifest:$src\app.manifest" `
    "/resource:$src\MainWindow.xaml,MainWindow.xaml" "/lib:$net\WPF" `
    /r:PresentationFramework.dll /r:PresentationCore.dll /r:WindowsBase.dll /r:UIAutomationTypes.dll /r:System.Xaml.dll /r:System.Management.dll /r:System.Core.dll `
    "$src\Engine.cs" "$src\Checkup.cs" "$src\App.cs" "$src\Info.cs"
if ($LASTEXITCODE -ne 0) { throw 'Build failed' }
Get-Item $out | Select-Object Name, Length
