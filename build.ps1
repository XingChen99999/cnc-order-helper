param(
    [ValidatePattern('^v?\d+\.\d+\.\d+$')][string]$Version = '1.0.0',
    [string]$OutputDirectory = (Join-Path $PSScriptRoot "dist")
)

$ErrorActionPreference = "Stop"

$compiler = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$automation = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319\WPF"
$source = Join-Path $PSScriptRoot "work\cnc_gui\Program.cs"
$outputDirectory = $OutputDirectory
$output = Join-Path $outputDirectory "CncOrderHelper.exe"
$packageDirectory = Join-Path $PSScriptRoot "packages"
$referenceRoot = Join-Path $packageDirectory "Microsoft.NETFramework.ReferenceAssemblies.net462.1.0.3\build\.NETFramework\v4.6.2"

if (!(Test-Path -LiteralPath $compiler)) {
    throw "找不到 .NET Framework C# 编译器：$compiler"
}
if (!(Test-Path -LiteralPath $source)) {
    throw "找不到应用源码：$source"
}
$onova = Join-Path $packageDirectory "Onova.2.6.13\lib\net462\Onova.dll"
if (!(Test-Path -LiteralPath $onova) -or !(Test-Path -LiteralPath $referenceRoot)) {
    throw "缺少 Onova 或 .NET Framework 4.6.2 构建依赖，请先在仓库根目录运行 nuget restore packages.config -PackagesDirectory packages"
}
New-Item -ItemType Directory -Force -Path $outputDirectory | Out-Null
$versionSource = Join-Path $outputDirectory "AssemblyVersion.cs"
$number = $Version.TrimStart('v')
Set-Content -LiteralPath $versionSource -Encoding ASCII -Value "[assembly: System.Reflection.AssemblyVersion(`"$number.0`")]`r`n[assembly: System.Reflection.AssemblyFileVersion(`"$number.0`")]"

$references = @()
$runtimeAssemblies = @(
    @{Path = "Onova.2.6.13\lib\net462\Onova.dll"; Name = "Onova.dll"},
    @{Path = "System.Text.Json.8.0.5\lib\net462\System.Text.Json.dll"; Name = "System.Text.Json.dll"},
    @{Path = "System.Text.Encodings.Web.8.0.0\lib\net462\System.Text.Encodings.Web.dll"; Name = "System.Text.Encodings.Web.dll"},
    @{Path = "Microsoft.Bcl.AsyncInterfaces.8.0.0\lib\net462\Microsoft.Bcl.AsyncInterfaces.dll"; Name = "Microsoft.Bcl.AsyncInterfaces.dll"},
    @{Path = "System.Memory.4.5.5\lib\net461\System.Memory.dll"; Name = "System.Memory.dll"},
    @{Path = "System.Buffers.4.5.1\lib\net461\System.Buffers.dll"; Name = "System.Buffers.dll"},
    @{Path = "System.Numerics.Vectors.4.5.0\lib\netstandard2.0\System.Numerics.Vectors.dll"; Name = "System.Numerics.Vectors.dll"},
    @{Path = "System.Runtime.CompilerServices.Unsafe.6.0.0\lib\net461\System.Runtime.CompilerServices.Unsafe.dll"; Name = "System.Runtime.CompilerServices.Unsafe.dll"},
    @{Path = "System.Runtime.InteropServices.RuntimeInformation.4.3.0\lib\net45\System.Runtime.InteropServices.RuntimeInformation.dll"; Name = "System.Runtime.InteropServices.RuntimeInformation.dll"},
    @{Path = "System.Threading.Tasks.Extensions.4.5.4\lib\net461\System.Threading.Tasks.Extensions.dll"; Name = "System.Threading.Tasks.Extensions.dll"},
    @{Path = "System.ValueTuple.4.5.0\lib\net461\System.ValueTuple.dll"; Name = "System.ValueTuple.dll"}
)
$runtimeAssemblies = foreach ($assembly in $runtimeAssemblies) {
    $assembly.FullPath = Join-Path $packageDirectory $assembly.Path
    if (!(Test-Path -LiteralPath $assembly.FullPath)) {
        throw "找不到更新器依赖：$($assembly.FullPath)"
    }
    $references += "/r:$($assembly.FullPath)"
    $assembly
}
$embeddedSources = Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot "work") -Filter "*.cs" -Recurse |
    Where-Object { $_.FullName -ne $source } |
    ForEach-Object { $_.FullName }
$embeddedResources = $runtimeAssemblies | ForEach-Object {
    "/resource:$($_.FullPath),CncOrderHelper.Updater.$($_.Name)"
}
$referenceAssemblies = Get-ChildItem -LiteralPath $referenceRoot -Filter "*.dll" |
    Where-Object { $_.Name -notlike "*.Thunk.dll" -and $_.Name -notlike "*.Wrapper.dll" } |
    ForEach-Object { "/r:$($_.FullName)" }
& $compiler /nologo /noconfig /nostdlib /target:winexe "/out:$output" $referenceAssemblies $references $embeddedResources $source $versionSource $embeddedSources
if ($LASTEXITCODE -ne 0) {
    throw "C# 编译失败，退出码：$LASTEXITCODE"
}
Write-Output "Built $output"
