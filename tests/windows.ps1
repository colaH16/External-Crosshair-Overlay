$ErrorActionPreference = 'Stop'
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$bin = Resolve-Path "$PSScriptRoot\..\CrossHair_Overlay_Test\bin\x64\Release"
$refs = @("/reference:$bin\ExternalCrosshairOverlay.exe", "/reference:$framework\WPF\PresentationCore.dll",
          "/reference:$framework\WPF\PresentationFramework.dll", "/reference:$framework\WPF\WindowsBase.dll",
          "/reference:$framework\System.Xaml.dll")
foreach ($test in 'Checks', 'InstanceSmoke', 'WindowsSmoke') {
    & "$framework\csc.exe" /nologo /platform:x64 @refs "/out:$bin\$test.exe" "$PSScriptRoot\$test.cs"
    if ($LASTEXITCODE -ne 0) { throw "Compilation failed for $test" }
    & "$bin\$test.exe"
    if ($LASTEXITCODE -ne 0) { throw "Failed $test" }
}
