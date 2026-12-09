param([ValidatePattern('^v?\d+\.\d+\.\d+$')][string]$Version = '1.0.0')

$ErrorActionPreference = "Stop"

$compiler = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$automation = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319\WPF"
$source = Join-Path $PSScriptRoot "work\cnc_gui\Program.cs"
$outputDirectory = Join-Path $PSScriptRoot "dist"
$output = Join-Path $outputDirectory "CncOrderHelper.exe"

if (!(Test-Path -LiteralPath $compiler)) {
    throw "找不到 .NET Framework C# 编译器：$compiler"
}
if (!(Test-Path -LiteralPath $source)) {
    throw "找不到应用源码：$source"
}
New-Item -ItemType Directory -Force -Path $outputDirectory | Out-Null
$versionSource = Join-Path $outputDirectory "AssemblyVersion.cs"
$number = $Version.TrimStart('v')
Set-Content -LiteralPath $versionSource -Encoding ASCII -Value "[assembly: System.Reflection.AssemblyVersion(`"$number.0`")]"

$references = @(
    "/r:System.Drawing.dll",
    "/r:System.Windows.Forms.dll",
    "/r:System.Web.Extensions.dll",
    "/r:$automation\UIAutomationClient.dll",
    "/r:$automation\UIAutomationTypes.dll",
    "/r:$automation\WindowsBase.dll"
)
& $compiler /nologo /target:winexe "/out:$output" $references $source $versionSource
if ($LASTEXITCODE -ne 0) {
    throw "C# 编译失败，退出码：$LASTEXITCODE"
}
Write-Output "Built $output"
