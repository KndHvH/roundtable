# Puts the VB-CABLE package named in third_party/vbcable/README.md in place, as it comes, and refuses any other file.
$ErrorActionPreference = 'Stop'; $ProgressPreference = 'SilentlyContinue'
$sum = 'bc44e8974191a5a2427d6c979e2dab08dbb09925f3f435dfa2f0ba3e45b6eb90'
$pack = Join-Path $PSScriptRoot '..\third_party\vbcable\pack'
$mark = Join-Path $PSScriptRoot '..\third_party\vbcable\pack\.sha256'
if ((Test-Path $mark) -and (Get-Content $mark) -eq $sum) { return }
$work = Join-Path ([IO.Path]::GetTempPath()) ([Guid]::NewGuid())
New-Item -ItemType Directory $work | Out-Null
try {
    Invoke-WebRequest 'https://download.vb-audio.com/Download_CABLE/VBCABLE_Driver_Pack46.zip' -OutFile "$work\cable.zip" -UseBasicParsing
    if ((Get-FileHash "$work\cable.zip" -Algorithm SHA256).Hash -ne $sum) { throw 'The VB-CABLE that arrived is not the expected one.' }
    if (Test-Path $pack) { Remove-Item $pack -Recurse -Force }
    Expand-Archive "$work\cable.zip" $pack
    Set-Content $mark $sum
} finally { Remove-Item $work -Recurse -Force }
