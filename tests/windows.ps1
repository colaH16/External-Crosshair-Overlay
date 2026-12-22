$ErrorActionPreference = 'Stop'
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$bin = Resolve-Path "$PSScriptRoot\..\CrossHair_Overlay_Test\bin\x64\Release"
$refs = @("/reference:$bin\ExternalCrosshairOverlay.exe", "/reference:$framework\WPF\PresentationCore.dll",
          "/reference:$framework\WPF\PresentationFramework.dll", "/reference:$framework\WPF\WindowsBase.dll",
          "/reference:$framework\System.Xaml.dll", "/reference:$framework\System.Drawing.dll")
[xml]$project = Get-Content -LiteralPath "$PSScriptRoot\..\CrossHair_Overlay_Test\ExternalCrosshairOverlay by Cola.csproj" -Raw
$product = [string]$project.Project.PropertyGroup[0].OverlayVersion
$info = (Get-Item -LiteralPath "$bin\ExternalCrosshairOverlay.exe").VersionInfo
if ($product -notmatch '^\d+\.\d+\.\d+$' -or $info.ProductVersion -ne $product -or $info.FileVersion -ne "$product.0") {
    throw "Version mismatch: project $product, product $($info.ProductVersion), file $($info.FileVersion)"
}
if ($env:GITHUB_STEP_SUMMARY) {
    "Product v$product - Windows file $($info.FileVersion)" | Out-File -FilePath $env:GITHUB_STEP_SUMMARY -Append -Encoding utf8
}
foreach ($test in 'Checks', 'InstanceSmoke', 'WindowsSmoke') {
    & "$framework\csc.exe" /nologo /platform:x64 @refs "/out:$bin\$test.exe" "$PSScriptRoot\$test.cs"
    if ($LASTEXITCODE -ne 0) { throw "Compilation failed for $test" }
    & "$bin\$test.exe"
    if ($LASTEXITCODE -ne 0) { throw "Failed $test" }
}
