# Opens a freshly extracted launcher, the way a player does, and checks that it stays open and draws its window.
param([string]$Zip)
$ErrorActionPreference = 'Stop'
$folder = Join-Path $env:RUNNER_TEMP ('fresh-' + [guid]::NewGuid().ToString('N'))
Expand-Archive $Zip $folder
$home1 = Join-Path $folder 'Slowbro Studios'
$started = Get-Date
$app = Start-Process (Join-Path $home1 'Slowbro Studios.exe') -PassThru
$failed = $false
# Long enough for the window to open and the first update check to finish.
if ($app.WaitForExit(30000)) {
  Write-Host "FAIL the launcher closed by itself (exit code $($app.ExitCode))"
  $failed = $true
} else {
  Add-Type -AssemblyName System.Drawing, System.Windows.Forms
  $size = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds.Size
  $picture = [System.Drawing.Bitmap]::new($size.Width, $size.Height)
  $graphics = [System.Drawing.Graphics]::FromImage($picture)
  $graphics.CopyFromScreen(0, 0, 0, 0, $size)
  $small = [System.Drawing.Bitmap]::new($picture, 800, [int](800 * $size.Height / $size.Width))
  $small.Save("$env:RUNNER_TEMP/launcher.jpg", [System.Drawing.Imaging.ImageFormat]::Jpeg)
  # The launcher's background is nearly black. A window that failed to draw is white.
  $dark = 0; $all = 0
  for ($x = 100; $x -lt 700; $x += 10) { for ($y = 100; $y -lt $small.Height - 100; $y += 10) {
    $all++; if ($small.GetPixel($x, $y).GetBrightness() -lt 0.35) { $dark++ }
  } }
  $app.Refresh()
  Write-Host "Window: '$($app.MainWindowTitle)', responding: $($app.Responding), dark: $dark of $all"
  if (-not $app.Responding -or $app.MainWindowTitle -notlike 'Slowbro Studios  *' -or $dark -lt $all / 3) { $failed = $true }
  $app.Kill()
  $app.WaitForExit()
}
$log = Join-Path $home1 'launcher-error.txt'
if (Test-Path $log) { Write-Host 'launcher-error.txt:'; Get-Content $log; $failed = $true }
if ($failed) {
  Get-ChildItem $home1 | Format-Table Name, Length
  Get-WinEvent -FilterHashtable @{ LogName = 'Application'; StartTime = $started } -ErrorAction SilentlyContinue |
    Where-Object ProviderName -in '.NET Runtime', 'Application Error', 'Windows Error Reporting' | Format-List ProviderName, Message
  Write-Host 'FAIL a fresh launcher opens and stays open'
  exit 1
}
Write-Host 'PASS a fresh launcher opens and stays open'
