If (-NOT ([Security.Principal.WindowsPrincipal] [Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole] "Administrator"))
{
    Start-Process powershell.exe "-NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`"" -Verb RunAs
    exit
}

$inputImagePath  = "$PSScriptRoot\ico\splash.bmp"
$outputImagePath = "$PSScriptRoot\bootLogo\splash.bmp"

Add-Type -AssemblyName System.Windows.Forms
$screen = [System.Windows.Forms.Screen]::PrimaryScreen
$screenWidth  = $screen.Bounds.Width
$screenHeight = $screen.Bounds.Height

Add-Type -AssemblyName System.Drawing

$image = [System.Drawing.Image]::FromFile($inputImagePath)

$resized = New-Object System.Drawing.Bitmap $screenWidth, $screenHeight
$graphics = [System.Drawing.Graphics]::FromImage($resized)

$graphics.DrawImage($image, 0, 0, $screenWidth, $screenHeight)

$resized.Save($outputImagePath, $image.RawFormat)

$image.Dispose()
$resized.Dispose()
$graphics.Dispose()

Start-Process "$PSScriptRoot\bootLogo\setup.exe"
$wshell = New-Object -ComObject wscript.shell
Start-Sleep -Seconds 5
$wshell.SendKeys("I")
Start-Sleep -Seconds 5
$wshell.SendKeys("%{F4}")
Start-Sleep -Seconds 10
$wshell.SendKeys("I")
Start-Sleep -Seconds 5
$wshell.SendKeys("{enter}")