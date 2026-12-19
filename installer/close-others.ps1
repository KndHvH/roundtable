# Closes Roundtable for the other Windows users who are signed in, because it keeps the files of an install for everyone in use.
# Runs as administrator, from the installer and the uninstaller. Ends with 0 once nobody else has it open.
param([Parameter(Mandatory)][string]$Folder)
$ErrorActionPreference = 'SilentlyContinue'
$mine = (Get-Process -Id $PID).SessionId
$inside = $Folder.TrimEnd('\') + '\'
function Get-Others {
    @(Get-CimInstance Win32_Process -Filter "Name='Roundtable.exe' OR Name='ffmpeg.exe'" |
        Where-Object { $_.SessionId -ne $mine -and "$($_.ExecutablePath)".StartsWith($inside, 'OrdinalIgnoreCase') })
}
function Wait-Gone([int]$seconds, [int[]]$sessions) {
    $clock = [Diagnostics.Stopwatch]::StartNew()
    while (@(Get-Others | Where-Object { $sessions -contains $_.SessionId }).Count -gt 0 -and $clock.Elapsed.TotalSeconds -lt $seconds) { Start-Sleep -Milliseconds 300 }
}

$all = @(Get-Others | ForEach-Object { [int]$_.SessionId } | Sort-Object -Unique)
if ($all.Count -eq 0) { exit 0 }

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
