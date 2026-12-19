# Closes Roundtable for the other Windows users who are signed in, because it keeps the files of an install for everyone in use.
# Runs as administrator, from the installer and the uninstaller. Ends with 0 once nobody else has it open.
# With -List it notes whose app was closed, and with -Reopen as well it starts the app again for them.
param([Parameter(Mandatory)][string]$Folder, [string]$List, [switch]$Reopen)

if ($Reopen) {
    if (-not (Test-Path $List)) { exit 0 }
    foreach ($sid in Get-Content $List | Sort-Object -Unique) {
        try {
            # Only a task can start a program in the Windows session of another user. It runs with that user's own rights.
            $user = ([Security.Principal.SecurityIdentifier]$sid).Translate([Security.Principal.NTAccount]).Value
            $logon = if ($sid -eq 'S-1-5-18') { 'ServiceAccount' } else { 'Interactive' }
            $task = "Roundtable reopen $sid"
            # Tasks run slowly and end after three days unless told otherwise.
            $settings = New-ScheduledTaskSettingsSet -Priority 4 -ExecutionTimeLimit ([TimeSpan]::Zero) -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries
            Register-ScheduledTask $task -Force -Settings $settings -Principal (New-ScheduledTaskPrincipal -UserId $user -LogonType $logon) `
                -Action (New-ScheduledTaskAction -Execute (Join-Path $Folder 'Roundtable.exe') -Argument '--engine') -ErrorAction Stop | Out-Null
            Start-ScheduledTask $task -ErrorAction Stop
            for ($i = 0; $i -lt 20 -and (Get-ScheduledTask $task).State -ne 'Running'; $i++) { Start-Sleep -Milliseconds 250 }
        } catch { Write-Output "not reopened: $_" }
        finally { Unregister-ScheduledTask $task -Confirm:$false -ErrorAction SilentlyContinue }
    }
    exit 0
}

$ErrorActionPreference = 'SilentlyContinue'
$mine = (Get-Process -Id $PID).SessionId
$inside = $Folder.TrimEnd('\') + '\'
function Get-Others {
    @(Get-CimInstance Win32_Process -OperationTimeoutSec 20 -Filter "Name='Roundtable.exe' OR Name='ffmpeg.exe'" |
        Where-Object { $_.SessionId -ne $mine -and "$($_.ExecutablePath)".StartsWith($inside, 'OrdinalIgnoreCase') })
}
function Wait-Gone([int]$seconds, [int[]]$sessions) {
    $clock = [Diagnostics.Stopwatch]::StartNew()
    while (@(Get-Others | Where-Object { $sessions -contains $_.SessionId }).Count -gt 0 -and $clock.Elapsed.TotalSeconds -lt $seconds) { Start-Sleep -Milliseconds 300 }
}

$all = @(Get-Others | ForEach-Object { [int]$_.SessionId } | Sort-Object -Unique)
if ($all.Count -eq 0) { exit 0 }
if ($List) { Get-Others | Where-Object Name -eq 'Roundtable.exe' | ForEach-Object { (Invoke-CimMethod $_ -MethodName GetOwnerSid).Sid } | Where-Object { $_ } | Sort-Object -Unique | Set-Content $List -Encoding ascii }

# Asked nicely first: the sound goes back to normal and a clip on its way is finished.
$asked = @(foreach ($s in $all) {
    try { $signal = [Threading.EventWaitHandle]::OpenExisting("Session\$s\RoundtableQuit", 'Modify'); [void]$signal.Set(); $signal.Dispose(); $s } catch { }
})
if ($asked.Count -gt 0) { Wait-Gone 60 $asked }

# Versions up to 1.6 cannot be asked by another user. The window goes before the engine, which it would start again.
# The guard stays, as it puts the sound back when the engine is gone.
Get-Others | Where-Object { $_.Name -eq 'Roundtable.exe' -and $_.CommandLine -notmatch '--guard' } |
    Sort-Object { $_.CommandLine -match '--engine|--signin' } | ForEach-Object { Stop-Process -Id $_.ProcessId -Force }
Wait-Gone 15 $all
Get-Others | ForEach-Object { Stop-Process -Id $_.ProcessId -Force }
Wait-Gone 5 $all
exit (Get-Others).Count
