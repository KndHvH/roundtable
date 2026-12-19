# Puts the ffmpeg.exe named in third_party/ffmpeg/README.md in place, and refuses any other file.
$ErrorActionPreference = 'Stop'; $ProgressPreference = 'SilentlyContinue'
$sum = 'b90225987bdd042cca09a1efb5e34e9848f2d1dbf5fbcd388753a44145522997'
$exe = Join-Path $PSScriptRoot '..\third_party\ffmpeg\ffmpeg.exe'
function Test-Ffmpeg([string]$path) { (Test-Path $path) -and (Get-FileHash $path -Algorithm SHA256).Hash -eq $sum }
if (Test-Ffmpeg $exe) { return }
$work = Join-Path ([IO.Path]::GetTempPath()) ([Guid]::NewGuid())
New-Item -ItemType Directory $work | Out-Null
try {
    Invoke-WebRequest 'https://github.com/GyanD/codexffmpeg/releases/download/7.1.1/ffmpeg-7.1.1-essentials_build.zip' -OutFile "$work\ffmpeg.zip" -UseBasicParsing
    Expand-Archive "$work\ffmpeg.zip" "$work\out"
    $found = Join-Path $work 'out\ffmpeg-7.1.1-essentials_build\bin\ffmpeg.exe'
    if (-not (Test-Ffmpeg $found)) { throw 'The ffmpeg that arrived is not the expected one.' }
    Copy-Item $found $exe -Force
} finally { Remove-Item $work -Recurse -Force }
