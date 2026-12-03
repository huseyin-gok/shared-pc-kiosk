function Save-SharedPcJournal {
    param(
        [Parameter(Mandatory = $true)]$Journal,
        [Parameter(Mandatory = $true)][string]$Path
    )
    $directory = Split-Path -Parent $Path
    if (-not (Test-Path -LiteralPath $directory)) {
        New-Item -ItemType Directory -Path $directory -Force | Out-Null
    }
    $json = $Journal | ConvertTo-Json -Depth 6
    [System.IO.File]::WriteAllText($Path, $json, [System.Text.UTF8Encoding]::new($true))
}

function Undo-SharedPcInstall {
    param([Parameter(Mandatory = $true)][string]$JournalPath)

    if (-not (Test-Path -LiteralPath $JournalPath)) {
        throw "Kurulum günlüğü bulunamadı."
    }

    $journal = Get-Content -LiteralPath $JournalPath -Raw -Encoding UTF8 | ConvertFrom-Json
    Clear-SharedPcAssignedAccess -Journal $journal
    Undo-SharedPcKeyboardFilter -Journal $journal
    Undo-SharedPcTasks
    Undo-SharedPcPrinters -Journal $journal
    Undo-SharedPcFirewall
    Undo-SharedPcAcls -Journal $journal
    Undo-SharedPcFiles
    Undo-SharedPcAutologon -Journal $journal
    Undo-SharedPcLogonAccounts -Journal $journal
    Undo-SharedPcArkSignerCopy -Journal $journal
    Undo-SharedPcEventSource -Journal $journal
    Undo-SharedPcProfile -Journal $journal
    Undo-SharedPcUser -Journal $journal

    $rolled = "$JournalPath.geri-alindi"
    if (Test-Path -LiteralPath $rolled) { Remove-Item -LiteralPath $rolled -Force }
    Move-Item -LiteralPath $JournalPath -Destination $rolled -Force
    Write-Host "Geri alma tamamlandı. Yönetici oturumu açık bırakıldı."
}

function Clear-SharedPcAssignedAccess {
    param($Journal)
    $instance = Get-CimInstance -Namespace "root\cimv2\mdm\dmmap" -ClassName "MDM_AssignedAccess" -ErrorAction SilentlyContinue
    if (-not $instance) { return }
    $current = [string]$instance.Configuration
    if ([string]::IsNullOrWhiteSpace($current)) { return }
    if ($current -notlike "*Shared PC Kiosk*" -and $current -notlike "*C3A8E5B2-7D14-4F6A-9E20-4B7A1D6F8C30*") {
        throw "Assigned Access yapılandırması SharedPc profili değil. Temizlenmedi."
    }
    Set-CimInstance -CimInstance $instance -Property @{ Configuration = "" } | Out-Null
}

function Undo-SharedPcKeyboardFilter {
    param($Journal)
    $configured = $false
    if ($Journal.KeyboardFilterEnabledByInstaller -eq $true) { $configured = $true }
    if (@($Journal.Steps) -contains "keyboard") { $configured = $true }
    if (-not $configured) { return }
    $path = "HKLM:\SOFTWARE\Microsoft\Windows Embedded\KeyboardFilter"
    if (Test-Path $path) {
        foreach ($name in @(
            "Alt+F4", "Ctrl+F4", "Alt+Tab", "Alt+Esc", "Ctrl+Esc", "Shift+Ctrl+Esc",
            "Win+R", "Win+E", "Win+D", "Win+X", "Win+L", "Application",
            "DisableKeyboardFilterForAdministrators"
        )) {
            Remove-ItemProperty -Path $path -Name $name -ErrorAction SilentlyContinue
        }
    }
    if ($Journal.KeyboardFilterEnabledByInstaller -eq $true) {
        Disable-WindowsOptionalFeature -Online -FeatureName Client-KeyboardFilter -NoRestart -ErrorAction SilentlyContinue | Out-Null
        Write-Host "Klavye Filtresi kapatıldı. Bunun etkili olması yeniden başlatma gerektirebilir. Yeniden başlatma yapılmadı."
    }
}

function Undo-SharedPcTasks {
    foreach ($name in @("Shared PC Kiosk Hazirlik", "Shared PC Kiosk Baslatici", "Shared PC Kiosk Gece", "Shared PC Kiosk Guncelleme")) {
        Unregister-ScheduledTask -TaskName $name -Confirm:$false -ErrorAction SilentlyContinue
    }
    $shortcut = Join-Path $env:ProgramData "Microsoft\Windows\Start Menu\Programs\Shared PC Kiosk.lnk"
    if (Test-Path -LiteralPath $shortcut) { Remove-Item -LiteralPath $shortcut -Force }
}

function Undo-SharedPcPrinters {
    param($Journal)
    foreach ($entry in @($Journal.PrinterSddl)) {
        if ($entry -and $entry.Name -and $entry.Sddl) {
            Set-Printer -Name $entry.Name -PermissionSDDL $entry.Sddl -ErrorAction SilentlyContinue
        }
    }
}

function Undo-SharedPcFirewall {
    Get-NetFirewallRule -Name "SharedPc-Kiosk-Block-SMB-*" -ErrorAction SilentlyContinue |
        Remove-NetFirewallRule -ErrorAction SilentlyContinue
}

function Undo-SharedPcAutologon {
    param($Journal)
    $path = "HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Winlogon"
    if ($Journal.AutologonPrevious) {
        Set-ItemProperty -Path $path -Name AutoAdminLogon -Value ([string]$Journal.AutologonPrevious.AutoAdminLogon)
        Set-ItemProperty -Path $path -Name DefaultUserName -Value ([string]$Journal.AutologonPrevious.DefaultUserName)
        Set-ItemProperty -Path $path -Name DefaultDomainName -Value ([string]$Journal.AutologonPrevious.DefaultDomainName)
    }
    else {
        Set-ItemProperty -Path $path -Name AutoAdminLogon -Value "0"
    }
    Remove-ItemProperty -Path $path -Name DefaultPassword -ErrorAction SilentlyContinue
}

function Undo-SharedPcLogonAccounts {
    param($Journal)
    $listPath = "HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Winlogon\SpecialAccounts\UserList"
    foreach ($name in @($Journal.HiddenLogonAccounts)) {
        if ($name) {
            Remove-ItemProperty -Path $listPath -Name ([string]$name) -ErrorAction SilentlyContinue
        }
    }
    $switchPath = "HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Authentication\LogonUI\UserSwitch"
    if ($Journal.UserSwitchHadEnabled -eq $true) {
        New-ItemProperty -Path $switchPath -Name Enabled -Value ([int]$Journal.UserSwitchEnabled) -PropertyType DWord -Force -ErrorAction SilentlyContinue | Out-Null
    }
    elseif (Test-Path $switchPath) {
        Remove-ItemProperty -Path $switchPath -Name Enabled -ErrorAction SilentlyContinue
    }
    $policyPath = "HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System"
    if ($Journal.HideFastUserSwitchingHad -eq $true) {
        New-ItemProperty -Path $policyPath -Name HideFastUserSwitching -Value ([int]$Journal.HideFastUserSwitching) -PropertyType DWord -Force -ErrorAction SilentlyContinue | Out-Null
    }
    else {
        Remove-ItemProperty -Path $policyPath -Name HideFastUserSwitching -ErrorAction SilentlyContinue
    }
    if ($Journal.DontDisplayLastUserNameHad -eq $true) {
        New-ItemProperty -Path $policyPath -Name dontdisplaylastusername -Value ([int]$Journal.DontDisplayLastUserName) -PropertyType DWord -Force -ErrorAction SilentlyContinue | Out-Null
    }
    else {
        Remove-ItemProperty -Path $policyPath -Name dontdisplaylastusername -ErrorAction SilentlyContinue
    }
    $logonPolicyPath = "HKLM:\SOFTWARE\Policies\Microsoft\Windows\System"
    if ($Journal.EnumerateLocalUsersHad -eq $true) {
        New-ItemProperty -Path $logonPolicyPath -Name EnumerateLocalUsers -Value ([int]$Journal.EnumerateLocalUsers) -PropertyType DWord -Force -ErrorAction SilentlyContinue | Out-Null
    }
    else {
        Remove-ItemProperty -Path $logonPolicyPath -Name EnumerateLocalUsers -ErrorAction SilentlyContinue
    }
    if ($Journal.DisableArsoHad -eq $true) {
        New-ItemProperty -Path $policyPath -Name DisableAutomaticRestartSignOn -Value ([int]$Journal.DisableArso) -PropertyType DWord -Force -ErrorAction SilentlyContinue | Out-Null
    }
    else {
        Remove-ItemProperty -Path $policyPath -Name DisableAutomaticRestartSignOn -ErrorAction SilentlyContinue
    }
}

function Undo-SharedPcArkSignerCopy {
    param($Journal)
    $target = [string]$Journal.ArkSignerCopiedTo
    if ([string]::IsNullOrWhiteSpace($target)) { return }
    $expected = Join-Path $env:ProgramFiles "Ark\ArkSigner"
    if (-not [string]::Equals([IO.Path]::GetFullPath($target), [IO.Path]::GetFullPath($expected), [StringComparison]::OrdinalIgnoreCase)) { return }
    Get-Process -Name "ArkSigner*" -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$expected\*" } | Stop-Process -Force -ErrorAction SilentlyContinue
    Remove-Item -LiteralPath $target -Recurse -Force -ErrorAction SilentlyContinue
}

function Undo-SharedPcEventSource {
    param($Journal)
    if ($Journal.EventSourceCreated -eq $true) {
        Remove-EventLog -Source "Shared PC Kiosk" -ErrorAction SilentlyContinue
    }
}

function Undo-SharedPcFiles {
    $install = "C:\Program Files\SharedPc\Kiosk"
    if (Test-Path -LiteralPath $install) {
        Remove-Item -LiteralPath $install -Recurse -Force -ErrorAction SilentlyContinue
    }
    $config = "C:\ProgramData\SharedPc\Kiosk\config.json"
    $report = "C:\ProgramData\SharedPc\Kiosk\kurulum-raporu.txt"
    foreach ($path in @($config, $report)) {
        if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force -ErrorAction SilentlyContinue }
    }
}

function Undo-SharedPcAcls {
    param($Journal)
    foreach ($entry in @($Journal.AclFiles)) {
        if ($entry -and $entry.Parent -and $entry.File -and (Test-Path -LiteralPath $entry.File)) {
            & icacls.exe $entry.Parent /restore $entry.File | Out-Null
        }
    }
    foreach ($entry in @($Journal.DriveRootSddl)) {
        if (-not $entry -or -not $entry.Drive -or -not $entry.Sddl) { continue }
        if (-not (Test-Path -LiteralPath ([string]$entry.Drive))) { continue }
        $acl = Get-Acl -LiteralPath ([string]$entry.Drive)
        $acl.SetSecurityDescriptorSddlForm([string]$entry.Sddl)
        Set-Acl -LiteralPath ([string]$entry.Drive) -AclObject $acl
    }
}

function Undo-SharedPcProfile {
    param($Journal)
    if (-not $Journal.CreatedUser) { return }
    $user = [string]$Journal.KioskUser
    if ([string]::IsNullOrWhiteSpace($user)) { return }
    & reg.exe unload "HKU\SharedKioskHive" | Out-Null
    $profile = "C:\Users\$user"
    if (Test-Path -LiteralPath $profile) {
        Remove-Item -LiteralPath $profile -Recurse -Force -ErrorAction SilentlyContinue
    }
}

function Undo-SharedPcUser {
    param($Journal)
    if ($Journal.CreatedUser -ne $true) {
        Write-Host "Kiosk hesabı bu kurulumda oluşturulmadığı için silinmedi."
        return
    }
    $user = [string]$Journal.KioskUser
    if ($user -and (Get-LocalUser -Name $user -ErrorAction SilentlyContinue)) {
        Remove-LocalUser -Name $user
    }
}
