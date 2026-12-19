# Builds dist\Roundtable-Setup-<version>.exe. The same script runs here and on GitHub.
param([ValidatePattern('^\d+\.\d+$')][string]$Version = '1.0')
$ErrorActionPreference = 'Stop'; $ProgressPreference = 'SilentlyContinue'
$root = Split-Path $PSScriptRoot
$app = Join-Path $root 'dist\app'
$inno = Join-Path $root 'dist\inno-6.7.3'

& "$PSScriptRoot\get-ffmpeg.ps1"
& "$PSScriptRoot\get-vbcable.ps1"
if (Test-Path $app) { Remove-Item $app -Recurse -Force }
dotnet publish "$root\src\Mesa.App" -c Release -r win-x64 --self-contained "-p:Version=$Version" -p:DebugType=none -o $app -v q --nologo
if ($LASTEXITCODE) { throw 'The app did not build.' }
foreach ($file in 'Roundtable.exe', 'ffmpeg.exe', 'df.dll', 'DeepFilterNet3_onnx.tar.gz', 'cable\VBCABLE_Setup_x64.exe') { if (-not (Test-Path "$app\$file")) { throw "$file is missing." } }

if (-not (Test-Path "$inno\tools\ISCC.exe")) {
    New-Item -ItemType Directory $inno -Force | Out-Null
    Invoke-WebRequest 'https://api.nuget.org/v3-flatcontainer/tools.innosetup/6.7.3/tools.innosetup.6.7.3.nupkg' -OutFile "$inno\inno.zip" -UseBasicParsing
    Expand-Archive "$inno\inno.zip" $inno -Force
}
& "$inno\tools\ISCC.exe" /Qp "/DAppVersion=$Version" "/DSource=$app" "$PSScriptRoot\roundtable.iss"
if ($LASTEXITCODE) { throw 'The installer did not build.' }
