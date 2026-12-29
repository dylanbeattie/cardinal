# Registers bcompare:// links for the current user, so a link on a web page can
# open a Beyond Compare folder compare. See bcompare-url.ps1 for the link format.
#
#   ./install.ps1              register (run it again if this folder moves)
#   ./install.ps1 -Uninstall   remove
#
# It writes only to HKCU\Software\Classes\bcompare, so it needs no admin rights.

param([switch] $Uninstall)

$ErrorActionPreference = 'Stop'

$key = 'HKCU:\Software\Classes\bcompare'

if ($Uninstall) {
	if (Test-Path $key) { Remove-Item $key -Recurse }
	Write-Host 'bcompare:// links are no longer registered.'
	return
}

$handler = Join-Path $PSScriptRoot 'bcompare-url.ps1'
$shell = (Get-Process -Id $PID).Path
$command = "`"$shell`" -NoProfile -WindowStyle Hidden -File `"$handler`" `"%1`""

New-Item -Path "$key\shell\open\command" -Force | Out-Null
Set-ItemProperty -Path $key -Name '(default)' -Value 'URL:Beyond Compare folder compare'
Set-ItemProperty -Path $key -Name 'URL Protocol' -Value ''
Set-ItemProperty -Path "$key\shell\open\command" -Name '(default)' -Value $command

Write-Host "bcompare:// links now run:`n  $command"
