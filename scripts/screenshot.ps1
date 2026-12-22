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

# Also print a copy into the log, for reading the picture where files cannot be downloaded.
$stream = [IO.MemoryStream]::new()
$bitmap.Save($stream, [System.Drawing.Imaging.ImageFormat]::Jpeg)
$text = [Convert]::ToBase64String($stream.ToArray())
Write-Host "PICTURE-BEGIN $Picture"
for ($i = 0; $i -lt $text.Length; $i += 4000) { Write-Host $text.Substring($i, [Math]::Min(4000, $text.Length - $i)) }
Write-Host "PICTURE-END"
Write-Host "Memory $([int]($process.WorkingSet64 / 1MB)) MB, processor time $($process.TotalProcessorTime.TotalSeconds) s"
Stop-Process -Id $process.Id
