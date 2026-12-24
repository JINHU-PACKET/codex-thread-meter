$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot
$fw = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
New-Item -ItemType Directory -Force dist | Out-Null
$cli = Join-Path $PSScriptRoot 'dist\ccusage.exe'
if (!(Test-Path $cli)) {
    npm.cmd install --prefix dist --ignore-scripts --no-audit --no-fund --no-save '@ccusage/ccusage-win32-x64@20.1.4'
    if ($LASTEXITCODE) { throw "Cannot download ccusage" }
    Copy-Item 'dist\node_modules\@ccusage\ccusage-win32-x64\bin\ccusage.exe' $cli
}
if ((Get-FileHash $cli).Hash -ne 'B39B944B9D5B7C7A4C1F4B6FC08577572D107E2373DB89A087D2F331944BC4F8') {
    throw "Unexpected ccusage binary"
}
& "$fw\csc.exe" /nologo /nowarn:0649 /optimize+ /target:winexe /out:dist\ThreadMeter.exe /r:System.Web.Extensions.dll /r:$fw\WPF\UIAutomationClient.dll /r:$fw\WPF\UIAutomationTypes.dll /r:$fw\WPF\WindowsBase.dll /platform:x64 /resource:dist\ccusage.exe,ccusage.native /resource:CCUSAGE-LICENSE.txt,ccusage.license /resource:LICENSE,meter.license Meter.cs Demo.cs Plans.cs Bundle.cs
if ($LASTEXITCODE) { throw "Build failed" }
foreach ($lang in 'en','zh') {
    $p = Start-Process "$PSScriptRoot\dist\ThreadMeter.exe" -WorkingDirectory "$PSScriptRoot" -ArgumentList "--demo --$lang" -PassThru -Wait -WindowStyle Hidden
    if ($p.ExitCode -ne 0 -or !(Test-Path "demo-$lang.png")) { throw "Demo failed" }
}
Get-FileHash dist\ThreadMeter.exe
