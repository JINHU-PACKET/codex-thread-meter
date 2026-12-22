$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot
$fw = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
New-Item -ItemType Directory -Force dist | Out-Null
& "$fw\csc.exe" /nologo /nowarn:0649 /optimize+ /target:winexe /out:dist\ThreadMeter.exe /r:System.Web.Extensions.dll /r:$fw\WPF\UIAutomationClient.dll /r:$fw\WPF\UIAutomationTypes.dll /r:$fw\WPF\WindowsBase.dll Meter.cs Demo.cs Plans.cs
if ($LASTEXITCODE) { throw "Build failed" }
foreach ($lang in 'en','zh') {
    $p = Start-Process "$PSScriptRoot\dist\ThreadMeter.exe" -WorkingDirectory "$PSScriptRoot" -ArgumentList "--demo --$lang" -PassThru -Wait -WindowStyle Hidden
    if ($p.ExitCode -ne 0 -or !(Test-Path "demo-$lang.png")) { throw "Demo failed" }
}
Get-FileHash dist\ThreadMeter.exe


