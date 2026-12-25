If (-NOT ([Security.Principal.WindowsPrincipal] [Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole] "Administrator")) {
    Start-Process powershell.exe "-NoProfile -ExecutionPolicy Bypass -File `"$($MyInvocation.MyCommand.Path)`"" -Verb RunAs
    exit
}
$scriptFolder = Split-Path -Parent $MyInvocation.MyCommand.Path
$start_file = "$scriptFolder\UHB Maintenance Tool.ps1"
Start-Process -FilePath powershell.exe `
    -ArgumentList "-WindowStyle Hidden -NoProfile -ExecutionPolicy Bypass -File `"$start_file`"" `
    -NoNewWindow