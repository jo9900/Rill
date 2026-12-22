# Starts Rill, waits for its window and saves a picture of the screen.
param([Parameter(Mandatory)][string]$App, [Parameter(Mandatory)][string]$Picture)
$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Windows.Forms, System.Drawing

$process = Start-Process $App -PassThru
Start-Sleep 12
$process.Refresh()
if ($process.HasExited) { throw "Rill stopped with code $($process.ExitCode)" }
if ($process.MainWindowTitle -ne "Rill") { throw "Rill shows no window" }

$bounds = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
$bitmap = [System.Drawing.Bitmap]::new($bounds.Width, $bounds.Height)
[System.Drawing.Graphics]::FromImage($bitmap).CopyFromScreen($bounds.Location, [System.Drawing.Point]::Empty, $bounds.Size)
$bitmap.Save($Picture)
Write-Host "Memory $([int]($process.WorkingSet64 / 1MB)) MB, processor time $($process.TotalProcessorTime.TotalSeconds) s"
Stop-Process -Id $process.Id
