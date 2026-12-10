param(
    [ValidatePattern('^\d+\.\d+\.\d+$')]
    [string]$Version = '1.0.0'
)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$source = Join-Path $root 'Updater.cs'
$payloadSource = Join-Path $root 'payload\JLCSub.exe'
$dist = Join-Path $root 'dist'
$stage = Join-Path $dist 'package'
$versionInfo = Join-Path $dist 'AssemblyVersion.cs'

if (!(Test-Path -LiteralPath $compiler)) {
    throw "Missing .NET Framework compiler: $compiler"
}
if (!(Test-Path -LiteralPath $payloadSource)) {
    throw "Missing original application payload: $payloadSource"
}

if (Test-Path -LiteralPath $dist) {
    Remove-Item -LiteralPath $dist -Recurse -Force
}
New-Item -ItemType Directory -Force -Path $stage | Out-Null

$assemblyVersion = "$Version.0"
$versionSourceText = @"
[assembly: System.Reflection.AssemblyVersion("$assemblyVersion")]
[assembly: System.Reflection.AssemblyFileVersion("$assemblyVersion")]
[assembly: System.Reflection.AssemblyTitle("JLCSub SXR")]
[assembly: System.Reflection.AssemblyDescription("JLCSub SXR automatic updater")]
"@
[IO.File]::WriteAllText($versionInfo, $versionSourceText, [Text.Encoding]::ASCII)

$launcher = Join-Path $stage 'JLCSub-SXR.exe'
$coreName = "JLCSub-Core-v$Version.exe"
$core = Join-Path $stage $coreName
$zip = Join-Path $dist "JLCSub-SXR-v$Version.zip"

& $compiler /nologo /target:winexe "/out:$launcher" `
    /r:System.dll /r:System.Core.dll /r:System.Windows.Forms.dll `
    /r:System.Web.Extensions.dll $source $versionInfo
if ($LASTEXITCODE -ne 0) {
    throw "Updater compilation failed with exit code $LASTEXITCODE."
}

Copy-Item -LiteralPath $payloadSource -Destination $core
Compress-Archive -LiteralPath $launcher,$core -DestinationPath $zip -CompressionLevel Optimal
Copy-Item -LiteralPath $launcher,$core -Destination $dist

Get-Item -LiteralPath (Join-Path $dist 'JLCSub-SXR.exe'), `
    (Join-Path $dist $coreName),$zip |
    Select-Object Name,Length
