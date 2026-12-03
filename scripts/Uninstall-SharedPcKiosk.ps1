#Requires -Version 5.1
[CmdletBinding()]
param([switch]$Apply)

$ErrorActionPreference = "Stop"
. (Join-Path $PSScriptRoot "SupportCheck.ps1")
. (Join-Path $PSScriptRoot "Rollback-SharedPcKiosk.ps1")

$journalPath = "C:\ProgramData\SharedPc\Kiosk\journal\install-journal.json"

if (-not (Test-SharedPcAdministrator)) {
    Write-Host "Geri alma için yerel yönetici gerekir. Sistem ayarı değiştirilmedi."
    exit 1
}

if (-not $Apply) {
    Write-Host "-Apply verilmedi. Sistem ayarı değiştirilmedi."
    if (Test-Path -LiteralPath $journalPath) {
        Write-Host "Günlük bulundu: $journalPath"
    }
    else {
        Write-Host "Günlük yok. -Apply, SharedPc profilini içeren Assigned Access kaydını, SharedPc görevlerini, SharedPc güvenlik duvarı kurallarını ve kiosk otomatik oturumunu kaldırır. Günlük yoksa kullanıcı hesabı ve yazıcı izinleri silinmez."
    }
    exit 0
}

if (Test-Path -LiteralPath $journalPath) {
    Undo-SharedPcInstall -JournalPath $journalPath
    exit 0
}

$instance = Get-CimInstance -Namespace "root\cimv2\mdm\dmmap" -ClassName "MDM_AssignedAccess" -ErrorAction SilentlyContinue
if ($instance) {
    $current = [string]$instance.Configuration
    if ($current -like "*Shared PC Kiosk*") {
        Set-CimInstance -CimInstance $instance -Property @{ Configuration = "" } | Out-Null
        Write-Host "SharedPc Assigned Access yapılandırması kaldırıldı."
    }
    elseif (-not [string]::IsNullOrWhiteSpace($current)) {
        Write-Host "Mevcut Assigned Access kaydı SharedPc profili değil. Dokunulmadı."
    }
}

Get-NetFirewallRule -Name "SharedPc-Kiosk-Block-SMB-*" -ErrorAction SilentlyContinue | Remove-NetFirewallRule -ErrorAction SilentlyContinue
foreach ($name in @("Shared PC Kiosk Hazirlik", "Shared PC Kiosk Baslatici", "Shared PC Kiosk Gece", "Shared PC Kiosk Guncelleme")) {
    Unregister-ScheduledTask -TaskName $name -Confirm:$false -ErrorAction SilentlyContinue
}
$shortcut = Join-Path $env:ProgramData "Microsoft\Windows\Start Menu\Programs\Shared PC Kiosk.lnk"
if (Test-Path -LiteralPath $shortcut) { Remove-Item -LiteralPath $shortcut -Force }

$winlogon = "HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Winlogon"
$currentUser = [string](Get-ItemProperty $winlogon -Name DefaultUserName -ErrorAction SilentlyContinue).DefaultUserName
if ($currentUser -eq "SharedKiosk") {
    Set-ItemProperty -Path $winlogon -Name AutoAdminLogon -Value "0"
    Remove-ItemProperty -Path $winlogon -Name DefaultPassword -ErrorAction SilentlyContinue
    Write-Host "SharedKiosk otomatik oturumu kapatıldı. Hesap silinmedi çünkü kurulum günlüğü yok."
}

$install = "C:\Program Files\SharedPc\Kiosk"
if (Test-Path -LiteralPath $install) { Remove-Item -LiteralPath $install -Recurse -Force }
Write-Host "Günlüksüz geri alma bitti. Önceden var olan kullanıcı ve yazıcı izinleri korundu. Yönetici oturumu açık."
exit 0
