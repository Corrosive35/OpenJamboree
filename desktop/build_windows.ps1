# Builds the Windows launcher: desktop/out/OpenJamboree.exe, one file with everything in it.
#   desktop/build_windows.ps1 -Source <OpenJamboree checkout to package> -Upstream 0.4.18 -Revision 1 [-Repository owner/name]
# The package comes from that checkout's own launcher/make_release.ps1. Needs git, Python and the .NET 10 SDK.
param([Parameter(Mandatory)][string]$Source, [Parameter(Mandatory)][string]$Upstream, [int]$Revision = 0, [string]$Repository = '')
$ErrorActionPreference = 'Stop'
$here = $PSScriptRoot
$Source = (Resolve-Path $Source).Path
$out = Join-Path $here 'out'
New-Item -ItemType Directory -Force $out | Out-Null

Push-Location $Source
try { & (Join-Path $Source 'launcher\make_release.ps1') -Version $Upstream }
finally { Pop-Location }
& python (Join-Path $here 'package_payload.py') (Join-Path $Source "dist\OpenJamboree-v$Upstream") (Join-Path $out 'payload.zip')
if ($LASTEXITCODE) { throw 'packing the payload failed' }

$publish = Join-Path $out 'win-x64'
& dotnet publish (Join-Path $here 'OpenJamboree.Desktop.csproj') -c Release -r win-x64 --self-contained -o $publish -v q -nologo `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true `
    "-p:Version=$Upstream.$Revision" "-p:UpstreamVersion=$Upstream" "-p:UpdateRepository=$Repository" "-p:PayloadZip=$(Join-Path $out 'payload.zip')"
if ($LASTEXITCODE) { throw 'building the launcher failed' }
Copy-Item (Join-Path $publish 'OpenJamboree.exe') (Join-Path $out 'OpenJamboree.exe') -Force
Get-Item (Join-Path $out 'OpenJamboree.exe') | ForEach-Object { '{0} ({1:N1} MB)' -f $_.FullName, ($_.Length / 1e6) }
