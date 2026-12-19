# Installs, updates while running, and uninstalls, on a machine made for that. It would replace the real app anywhere else.
param([Parameter(Mandatory)][string]$Setup)
$ErrorActionPreference = 'Stop'
if (-not $env:GITHUB_ACTIONS) { throw 'Only for GitHub Actions.' }
$run = 'Software\Microsoft\Windows\CurrentVersion\Run'
function Assert-That([bool]$ok, [string]$what) { if (-not $ok) { throw "Failed: $what" }; Write-Host "ok: $what" }
function Invoke-Wait([string]$file, [string[]]$with) {
    $p = Start-Process $file $with -PassThru
    if (-not $p.WaitForExit(240000)) { throw "$file took too long." }
    $p.ExitCode
}
function Get-SignIn([string]$hive) { (Get-ItemProperty "${hive}:\$run" -ErrorAction SilentlyContinue).Roundtable }
function Wait-Engine {
    for ($i = 0; $i -lt 100; $i++) {
        $signal = $null
        if ([Threading.EventWaitHandle]::TryOpenExisting('Local\RoundtableQuit', [ref]$signal)) { $signal.Dispose(); return $true }
        Start-Sleep -Milliseconds 200
    }
    $false
}

# Machines at GitHub start with the sound service off.
Start-Service AudioEndpointBuilder, Audiosrv
function Test-Cable { [bool](Get-PnpDevice -Class AudioEndpoint -PresentOnly -ErrorAction SilentlyContinue | Where-Object FriendlyName -like '*(VB-Audio Virtual Cable)') }
Assert-That (-not (Test-Cable)) 'the sound cable is not there yet'

foreach ($mode in @{ For = '/CURRENTUSER'; Hive = 'HKCU'; Folder = "$env:LOCALAPPDATA\Programs\Roundtable"; Starts = '--engine' }, @{ For = '/ALLUSERS'; Hive = 'HKLM'; Folder = "$env:ProgramFiles\Roundtable"; Starts = '--signin' }) {
    Write-Host "== $($mode.For)"
    $exe = Join-Path $mode.Folder 'Roundtable.exe'
    $with = '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', $mode.For
    Assert-That ((Invoke-Wait $Setup $with) -eq 0) 'installs'
    foreach ($file in 'Roundtable.exe', 'ffmpeg.exe', 'df.dll', 'licenses\ffmpeg.md', 'licenses\vbcable.md') { Assert-That (Test-Path (Join-Path $mode.Folder $file)) "$file is there" }
    Assert-That ((Get-SignIn $mode.Hive) -eq "`"$exe`" $($mode.Starts)") 'starts with Windows'
    Assert-That (Test-Cable) 'the sound cable is installed'
    Assert-That ((Invoke-Wait $exe '--cable') -eq 0) 'the app finds the cable'

    $engine = Start-Process $exe $mode.Starts -PassThru
    Assert-That (Wait-Engine) 'the engine runs'
    Remove-ItemProperty "$($mode.Hive):\$run" Roundtable
    Assert-That ((Invoke-Wait $Setup $with) -eq 0) 'updates while running'
    Assert-That $engine.WaitForExit(1000) 'the engine was closed first'
    Assert-That ($engine.ExitCode -eq 0) 'the engine closed normally'
    Assert-That (-not (Get-SignIn $mode.Hive)) 'an update keeps the choice of not starting with Windows'

    $settings = "$env:LOCALAPPDATA\Roundtable\state.json"
    Assert-That (Test-Path $settings) 'settings were saved'
    Assert-That ((Invoke-Wait (Join-Path $mode.Folder 'unins000.exe') @('/VERYSILENT', '/SUPPRESSMSGBOXES')) -eq 0) 'uninstalls'
    for ($i = 0; $i -lt 50 -and (Test-Path $exe); $i++) { Start-Sleep -Milliseconds 200 }
    Assert-That (-not (Test-Path $exe)) 'the program is gone'
    Assert-That (Test-Path $settings) 'settings stay'
    Assert-That (Test-Cable) 'the cable stays for other programs'
}
