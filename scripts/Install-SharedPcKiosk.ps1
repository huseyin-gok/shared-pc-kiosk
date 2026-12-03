#Requires -Version 5.1
[CmdletBinding()]
param(
    [switch]$Apply,
    [string]$PrinterName,
    [string]$InternetConnectUrl,
    [int]$IdleTimeoutMinutes = 5,
    [int]$NightlyCleanupHour = 2,
    [int]$LowDiskMegabytes = 1024,
    [string]$UpdateFolder = "",
    [string]$ReportUrl = "",
    [int]$ReportSendHour = 17,
    [int]$ReportSendMinute = 20,
    [string]$HotspotLogoutUrl = "http://hotspot.local/logout",
    [string]$ExitPassword = "ChangeMe",
    [string]$KioskUserName = "SharedKiosk"
)

function New-SharedPcExitPasswordHash {
    param([Parameter(Mandatory = $true)][string]$Password)
    if ([string]::IsNullOrWhiteSpace($Password) -or $Password.Length -lt 4) {
        throw "Cikis sifresi en az 4 karakter olmalidir."
    }
    $salt = New-Object byte[] 16
    [System.Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($salt)
    $derive = New-Object System.Security.Cryptography.Rfc2898DeriveBytes(
        [System.Text.Encoding]::UTF8.GetBytes($Password), $salt, 120000,
        [System.Security.Cryptography.HashAlgorithmName]::SHA256)
    $hash = $derive.GetBytes(32)
    $toHex = { param($bytes) ($bytes | ForEach-Object { $_.ToString("x2") }) -join "" }
    return "pbkdf2-sha256$120000$(& $toHex $salt)$(& $toHex $hash)"
}

$ErrorActionPreference = "Stop"
$RepoRoot = Split-Path -Parent $PSScriptRoot
$KioskVersion = (Get-Content -LiteralPath (Join-Path $RepoRoot "VERSION") -Raw).Trim()
. (Join-Path $PSScriptRoot "SupportCheck.ps1")
. (Join-Path $PSScriptRoot "AssignedAccessXml.ps1")
. (Join-Path $PSScriptRoot "Rollback-SharedPcKiosk.ps1")

$script:JournalPath = "C:\ProgramData\SharedPc\Kiosk\journal\install-journal.json"
$script:Journal = $null

function Write-SharedPcStop {
    param([string]$Message, [int]$Code)
    Write-Host $Message
    Write-Host "Sistem ayarı değiştirilmedi."
    exit $Code
}

function Test-SharedPcHttpUrl {
    param([string]$Url)
    $uri = $null
    if (-not [Uri]::TryCreate($Url, [UriKind]::Absolute, [ref]$uri)) { return $false }
    return ($uri.Scheme -eq "http" -or $uri.Scheme -eq "https")
}

function Add-SharedPcStep {
    param([string]$Name)
    $script:Journal.Steps = @($script:Journal.Steps) + $Name
    Save-SharedPcJournal -Journal $script:Journal -Path $script:JournalPath
}

function Set-SharedPcBlankSignIn {
    param([Parameter(Mandatory = $true)][string]$UserName)

    & net.exe user $UserName /passwordreq:no /logonpasswordchg:no | Out-Null
    $account = [ADSI]"WinNT://./$UserName,user"
    $flags = [int]$account.UserFlags.Value
    $flags = $flags -bor 0x20 -bor 0x10000
    $flags = $flags -band (-bnot 0x40)
    $account.UserFlags = $flags
    try {
        $account.SetPassword("")
    }
    catch {
        Write-Host "Boş parola yazılamadı. Yerel parola kuralı buna izin vermiyor olabilir."
    }
    $account.SetInfo()

    & net.exe accounts /minpwlen:0 | Out-Null
    New-Item -Path "HKLM:\SOFTWARE\Policies\Microsoft\PassportForWork" -Force | Out-Null
    New-ItemProperty -Path "HKLM:\SOFTWARE\Policies\Microsoft\PassportForWork" -Name "Enabled" -Value 0 -PropertyType DWord -Force | Out-Null
    New-ItemProperty -Path "HKLM:\SOFTWARE\Policies\Microsoft\PassportForWork" -Name "DisablePostLogonProvisioning" -Value 1 -PropertyType DWord -Force | Out-Null
    New-Item -Path "HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\PasswordLess\Device" -Force | Out-Null
    New-ItemProperty -Path "HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\PasswordLess\Device" -Name "DevicePasswordLessBuildVersion" -Value 0 -PropertyType DWord -Force | Out-Null
    New-ItemProperty -Path "HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System" -Name "EnableFirstLogonAnimation" -Value 0 -PropertyType DWord -Force | Out-Null
}

function Test-SharedPcUsersGroupMember {
    param([string]$Sid)
    $usersName = (New-Object System.Security.Principal.SecurityIdentifier("S-1-5-32-545")).Translate([System.Security.Principal.NTAccount]).Value.Split("\")[-1]
    $group = [ADSI]"WinNT://./$usersName,group"
    foreach ($member in @($group.psbase.Invoke("Members"))) {
        $bytes = $member.GetType().InvokeMember("objectSid", "GetProperty", $null, $member, $null)
        if ($bytes -and (New-Object System.Security.Principal.SecurityIdentifier($bytes, 0)).Value -eq $Sid) { return $true }
    }
    return $false
}

function Add-SharedPcUsersGroupMember {
    param([string]$UserName, [string]$Sid)
    if (-not (Test-SharedPcUsersGroupMember -Sid $Sid)) {
        try {
            Add-LocalGroupMember -SID "S-1-5-32-545" -Member $UserName -ErrorAction Stop
        }
        catch {
            $usersName = (New-Object System.Security.Principal.SecurityIdentifier("S-1-5-32-545")).Translate([System.Security.Principal.NTAccount]).Value.Split("\")[-1]
            & net.exe localgroup $usersName $UserName /add | Out-Null
        }
    }
    if (-not (Test-SharedPcUsersGroupMember -Sid $Sid)) {
        throw "Kiosk hesabı Kullanıcılar grubuna eklenemedi. Giriş ekranında görünmez."
    }
    Write-Host "Kiosk hesabı Kullanıcılar grubunda. Giriş ekranında ve Kullanıcı değiştir menüsünde görünür."
}

function Set-SharedPcHiveValue {
    param([string]$RelativePath, [string]$Name, $Value, [string]$Type)
    $path = "Registry::HKEY_USERS\SharedKioskHive\$RelativePath"
    if (-not (Test-Path $path)) {
        New-Item -Path $path -Force | Out-Null
    }
    New-ItemProperty -Path $path -Name $Name -Value $Value -PropertyType $Type -Force | Out-Null
}

# Silinmiş eski kiosk hesaplarından kalan red kuralları. Yalnız bu bilgisayarın yerel hesaplarına ait,
# artık çözülemeyen SID'ler kaldırılır; etki alanı ve yaşayan hesaplar dokunulmaz.
function Remove-SharedPcOrphanDenyRules {
    param([string]$Path, [string]$KioskSid)
    $prefix = $KioskSid.Substring(0, $KioskSid.LastIndexOf("-") + 1)
    try {
        $dir = New-Object System.IO.DirectoryInfo($Path)
        $sec = $dir.GetAccessControl([System.Security.AccessControl.AccessControlSections]::Access)
        $removed = 0
        foreach ($rule in @($sec.GetAccessRules($true, $false, [System.Security.Principal.SecurityIdentifier]))) {
            $sid = $rule.IdentityReference.Value
            if ($rule.AccessControlType -ne "Deny" -or -not $sid.StartsWith($prefix) -or $sid -eq $KioskSid) { continue }
            try { [void]$rule.IdentityReference.Translate([System.Security.Principal.NTAccount]); continue } catch { }
            [void]$sec.RemoveAccessRuleSpecific($rule)
            $removed++
        }
        if ($removed -gt 0) {
            $dir.SetAccessControl($sec)
            Write-Host "Eski kiosk hesaplarından kalan $removed izin satırı silindi: $Path"
        }
    }
    catch {
        Write-Host "Eski izin satırları temizlenemedi, atlandı: $Path"
    }
}

function Get-SharedPcCompanionApps {
    param([string]$WordPath, [string]$ExcelPath)
    $names = @(
        "WINWORD.EXE", "EXCEL.EXE", "protocolhandler.exe", "OfficeBackgroundTaskHandler.exe",
        "AppVShNotify.exe", "integrator.exe", "MSOXMLED.EXE", "MSOSYNC.EXE"
    )
    $dirs = @()
    if ($WordPath) { $dirs += Split-Path -Parent $WordPath }
    if ($ExcelPath) { $dirs += Split-Path -Parent $ExcelPath }
    $found = @()
    foreach ($dir in ($dirs | Select-Object -Unique)) {
        foreach ($name in $names) {
            $path = Join-Path $dir $name
            if (Test-Path -LiteralPath $path) { $found += (Resolve-Path -LiteralPath $path).Path }
        }
    }
    foreach ($path in @(
        "$env:ProgramFiles\Common Files\Microsoft Shared\ClickToRun\OfficeClickToRun.exe",
        "$env:ProgramFiles\Common Files\Microsoft Shared\ClickToRun\OfficeC2RClient.exe"
    )) {
        if (Test-Path -LiteralPath $path) { $found += (Resolve-Path -LiteralPath $path).Path }
    }
    return $found
}

function Get-SharedPcExtraApps {
    param([string]$Path)
    if (-not (Test-Path -LiteralPath $Path)) { return @() }
    $found = @()
    foreach ($line in Get-Content -LiteralPath $Path) {
        $trim = $line.Trim()
        if ($trim.Length -eq 0 -or $trim.StartsWith("#")) { continue }
        if (-not (Test-Path -LiteralPath $trim)) {
            throw "Ek izin verilen program bulunamadı: $trim"
        }
        $found += (Resolve-Path -LiteralPath $trim).Path
    }
    return $found
}

function Test-SharedPcSaveAsPrinter {
    param($Printer)
    $port = [string]$Printer.PortName
    $text = "$($Printer.Name) $($Printer.DriverName) $port"
    if ($port -match '^(PORTPROMPT:|FILE:|NUL:|XPSPort:|SHRFAX:)') { return $true }
    if ($text -match 'Print to PDF|XPS Document Writer|OneNote|PDFCreator|CutePDF|doPDF|Bullzip|Adobe PDF|Nitro PDF|Foxit|Microsoft Print To PDF|Dosyaya Yazdir|Fax') { return $true }
    return $false
}

function Publish-SharedPcLauncher {
    $project = Join-Path $RepoRoot "src\SharedPc.Kiosk\SharedPc.Kiosk.csproj"
    $publish = Join-Path $RepoRoot "src\SharedPc.Kiosk\bin\Release\net8.0-windows\win-x64\publish\SharedPc.Kiosk.exe"
    if (Test-Path -LiteralPath $publish) { return (Resolve-Path -LiteralPath $publish).Path }
    if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
        throw "dotnet bulunamadı ve yayınlanmış SharedPc.Kiosk.exe yok."
    }
    & dotnet publish $project -c Release -r win-x64 --self-contained true "-p:PublishSingleFile=false"
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $publish)) {
        throw "Başlatıcı yayını oluşturulamadı."
    }
    return (Resolve-Path -LiteralPath $publish).Path
}

$decision = Get-SharedPcSupportDecision
Write-Host "Shared PC Kiosk sürümü: $KioskVersion"
Write-Host "Ürün: $($decision.ProductName)"
Write-Host "Sürüm: $($decision.Caption) $($decision.Version) derleme $($decision.Build).$($decision.Ubr)"
Write-Host "Edisyon: $($decision.Edition)  Mimari: $($decision.Architecture)  Şema: $($decision.Schema)"
if (-not $decision.Supported) {
    foreach ($reason in $decision.Reasons) { Write-Host "Desteklenmiyor: $reason" }
    Write-SharedPcStop "Bu cihazda çok uygulamalı kiosk kurulmaz." 2
}
if (-not $decision.KeyboardFilter) {
    Write-Host "Klavye Filtresi bu edisyonda yok. Kısıt kiosk programı açıkken uygulanır. Program kapanınca masaüstü geri gelir."
}

if (-not (Test-SharedPcAdministrator)) {
    Write-SharedPcStop "Tam ön kontrol ve kurulum için yerel yönetici oturumu gerekir." 1
}
if (-not (Test-SharedPcUacEnabled)) {
    Write-SharedPcStop "UAC kapalı. Kiosk deneyimi UAC açıkken çalışır." 2
}
if (-not (Test-SharedPcConsoleSession)) {
    Write-SharedPcStop "Kurulum Uzak Masaüstü oturumundan yapılamaz. Konsol oturumunda yönetici olarak çalıştırın." 2
}
if ($KioskUserName -notmatch "^[A-Za-z0-9._-]{1,20}$") {
    Write-SharedPcStop "Kiosk hesap adı geçersiz." 1
}
if ($IdleTimeoutMinutes -lt 1 -or $IdleTimeoutMinutes -gt 240) {
    Write-SharedPcStop "Boşta kalma süresi 1 ile 240 dakika arasında olmalıdır." 1
}
if ($NightlyCleanupHour -lt 0 -or $NightlyCleanupHour -gt 23) {
    Write-SharedPcStop "Gece temizlik saati 0 ile 23 arasında olmalıdır." 1
}
if ($LowDiskMegabytes -lt 256 -or $LowDiskMegabytes -gt 20480) {
    Write-SharedPcStop "Disk uyarı sınırı 256 ile 20480 MB arasında olmalıdır." 1
}
if (-not [string]::IsNullOrWhiteSpace($UpdateFolder)) {
    if (-not [System.IO.Path]::IsPathRooted($UpdateFolder)) {
        Write-SharedPcStop "Sürüm klasörü tam yol olmalıdır." 1
    }
    $updateFull = [System.IO.Path]::GetFullPath($UpdateFolder)
    $usersRoot = [System.IO.Path]::GetFullPath("C:\Users")
    if ($updateFull.StartsWith($usersRoot + "\", [System.StringComparison]::OrdinalIgnoreCase)) {
        Write-SharedPcStop "Sürüm klasörü C:\Users altında olamaz." 1
    }
}
if (-not (Test-SharedPcHttpUrl $InternetConnectUrl) -or -not (Test-SharedPcHttpUrl $HotspotLogoutUrl)) {
    Write-SharedPcStop "İnternet ve hotspot adresleri http veya https olmalıdır." 1
}
if (-not [string]::IsNullOrWhiteSpace($ReportUrl) -and -not (Test-SharedPcHttpUrl $ReportUrl)) {
    Write-SharedPcStop "Rapor adresi http veya https olmalıdır." 1
}
if ($ReportSendHour -lt 0 -or $ReportSendHour -gt 23 -or $ReportSendMinute -lt 0 -or $ReportSendMinute -gt 59) {
    Write-SharedPcStop "Rapor saati geçersiz." 1
}
if (Test-Path -LiteralPath $script:JournalPath) {
    Write-SharedPcStop "Kurulum günlüğü zaten var. Önce Uninstall-SharedPcKiosk.ps1 -Apply çalıştırın." 1
}

try {
    $existingAccess = Get-SharedPcExistingKioskConfiguration
}
catch {
    Write-SharedPcStop "Assigned Access MDM köprüsü okunamadı. $($_.Exception.Message)" 2
}
if (-not [string]::IsNullOrWhiteSpace($existingAccess)) {
    Write-SharedPcStop "Bu cihazda zaten bir Assigned Access yapılandırması var. Üzerine yazılmadı." 1
}

$winlogon = Get-ItemProperty "HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Winlogon"
if ([string]$winlogon.AutoAdminLogon -eq "1" -or $winlogon.DefaultPassword) {
    Write-SharedPcStop "Otomatik oturum veya Winlogon parolası zaten tanımlı. Mevcut değer korunarak kurulum durduruldu." 1
}
if (Get-LocalUser -Name $KioskUserName -ErrorAction SilentlyContinue) {
    Write-SharedPcStop "Yerel hesap zaten var: $KioskUserName. Hesap silinmedi ve kurulum durdu." 1
}

$word = Find-SharedPcOfficeExe "WINWORD.EXE"
$excel = Find-SharedPcOfficeExe "EXCEL.EXE"
if (-not $word -or -not $excel) {
    Write-SharedPcStop "Word veya Excel bulunamadı. Office kurulumu ve yolu değişmeden duruldu." 1
}
Write-Host "Office lisansı bu kurulumda kontrol edilmiyor. Word ve Excel yolu yeterli."

$programFilesX86 = [Environment]::GetEnvironmentVariable("ProgramFiles(x86)")
$edge = Find-SharedPcBrowser @(
    "$programFilesX86\Microsoft\Edge\Application\msedge.exe",
    "$env:ProgramFiles\Microsoft\Edge\Application\msedge.exe"
)
$chrome = Find-SharedPcBrowser @(
    "$env:ProgramFiles\Google\Chrome\Application\chrome.exe",
    "$programFilesX86\Google\Chrome\Application\chrome.exe"
)
if (-not $edge -and -not $chrome) {
    Write-SharedPcStop "Edge ve Chrome bulunamadı. En az biri kurulu olmalıdır." 1
}
$browserPath = $edge
$browserName = "Edge"
if (-not $browserPath) {
    $browserPath = $chrome
    $browserName = "Chrome"
}
$palma = Find-SharedPcBrowser @(
    "$programFilesX86\Palma\PALMA.exe",
    "$env:ProgramFiles\Palma\PALMA.exe"
)
$arkCandidates = @(
    "$env:ProgramFiles\Ark\ArkSigner\ArkSignerManagement.exe",
    "$programFilesX86\Ark\ArkSigner\ArkSignerManagement.exe"
)
foreach ($root in @($env:ProgramFiles, $programFilesX86)) {
    if ([string]::IsNullOrWhiteSpace($root)) { continue }
    $arkCandidates += @(Get-ChildItem -Path $root -Directory -Filter "ArkSigner*" -ErrorAction SilentlyContinue |
        ForEach-Object { Get-ChildItem -LiteralPath $_.FullName -Recurse -Filter "ArkSignerManagement.exe" -ErrorAction SilentlyContinue } |
        Select-Object -ExpandProperty FullName)
}
$arkSigner = Find-SharedPcBrowser $arkCandidates
$arkUserCopy = ""
$arkSharedDir = "$env:ProgramFiles\Ark\ArkSigner"
if (-not $arkSigner -and (Test-Path -LiteralPath "$env:LOCALAPPDATA\Programs\Ark\ArkSigner\ArkSignerManagement.exe")) {
    $arkUserCopy = "$env:LOCALAPPDATA\Programs\Ark\ArkSigner"
    Write-Host "ArkSigner yalnızca bu yönetici hesabına kurulmuş. Kurulum onu $arkSharedDir altına kopyalayacak."
}
if (-not $chrome) {
    Write-Host "Chrome bulunamadı. Chrome sonradan kurulursa Program Files altına (tüm kullanıcılar için) kurulmalıdır."
}

$installedPrinters = @(Get-Printer -ErrorAction SilentlyContinue)
$saveAsPrinters = @($installedPrinters | Where-Object { Test-SharedPcSaveAsPrinter $_ })
$realPrinters = @($installedPrinters | Where-Object { -not (Test-SharedPcSaveAsPrinter $_) })

$adminGroup = Get-LocalGroup -SID "S-1-5-32-544"
$admins = @(Get-LocalGroupMember -Group $adminGroup.Name -ErrorAction SilentlyContinue | Where-Object { $_.Name -notlike "*\$KioskUserName" })
if ($admins.Count -lt 1) {
    Write-Host "Yönetici grubu ayrıca listelenemedi. Kurulumu çalıştıran oturum zaten yerel yöneticidir; kiosk hesabına yönetici yetkisi verilmez."
}

Write-Host "Word: $word"
Write-Host "Excel: $excel"
Write-Host "Tarayıcı: $browserName $browserPath"
if ($realPrinters.Count -gt 0) {
    Write-Host "Yazdırılabilir yazıcılar: $($realPrinters.Name -join ', ')"
} else {
    Write-Host "Gerçek yazıcı bulunamadı. Kurulum yine de devam edebilir."
}
if ($saveAsPrinters.Count -gt 0) {
    Write-Host "Klasör açan yazıcılar kiosk hesabında kapatılacak: $($saveAsPrinters.Name -join ', ')"
}
if (-not $Apply) {
    Write-Host "Ön kontrol tamam. -Apply verilmediği için sistem ayarı değiştirilmedi."
    exit 0
}

try {
    $published = Publish-SharedPcLauncher
    $sidAccount = New-Object System.Security.Principal.NTAccount($KioskUserName)
    $null = $published

    $root = "C:\ProgramData\SharedPc\Kiosk"
    New-Item -ItemType Directory -Path (Join-Path $root "journal\acl") -Force | Out-Null
    $script:Journal = @{
        Version = 1
        Status = "in-progress"
        KioskUser = $KioskUserName
        KioskSid = ""
        CreatedUser = $false
        Steps = @()
        PrinterSddl = @()
        AclFiles = @()
        AutologonPrevious = @{
            AutoAdminLogon = [string]$winlogon.AutoAdminLogon
            DefaultUserName = [string]$winlogon.DefaultUserName
            DefaultDomainName = [string]$winlogon.DefaultDomainName
        }
        KeyboardFilterWasEnabled = $false
        KeyboardFilterEnabledByInstaller = $false
        ProfilePath = ""
        HiddenLogonAccounts = @()
        UserSwitchHadEnabled = $false
        UserSwitchEnabled = $null
        EventSourceCreated = $false
    }
    Save-SharedPcJournal -Journal $script:Journal -Path $script:JournalPath

    New-LocalUser -Name $KioskUserName -NoPassword -FullName "Shared PC Kiosk" -Description "SharedPc kiosk hesabi. Standart kullanici." -AccountNeverExpires | Out-Null
    Set-SharedPcBlankSignIn -UserName $KioskUserName
    $script:Journal.CreatedUser = $true
    Save-SharedPcJournal -Journal $script:Journal -Path $script:JournalPath
    $sid = $sidAccount.Translate([System.Security.Principal.SecurityIdentifier]).Value
    $script:Journal.KioskSid = $sid
    # Giriş ekranı yalnız Kullanıcılar grubundaki hesapları listeler; New-LocalUser hesabı gruba eklemez.
    Add-SharedPcUsersGroupMember -UserName $KioskUserName -Sid $sid
    Add-SharedPcStep "user"

    if (-not ("SharedPcProfile" -as [type])) {
        Add-Type @"
using System.Text;
using System.Runtime.InteropServices;
public static class SharedPcProfile {
  [DllImport("userenv.dll", CharSet = CharSet.Unicode, SetLastError = true)]
  public static extern int CreateProfile(string sid, string userName, StringBuilder path, int cch);
}
"@
    }
    $profileBuffer = New-Object System.Text.StringBuilder 260
    $profileResult = [SharedPcProfile]::CreateProfile($script:Journal.KioskSid, $KioskUserName, $profileBuffer, $profileBuffer.Capacity)
    if ($profileResult -ne 0) { throw "Kiosk profili oluşturulamadı. HRESULT $profileResult" }
    $script:Journal.ProfilePath = $profileBuffer.ToString()
    Add-SharedPcStep "profile"

    $destination = "C:\Program Files\SharedPc\Kiosk"
    New-Item -ItemType Directory -Path $destination -Force | Out-Null
    $publishDir = Split-Path -Parent $published
    & robocopy.exe $publishDir $destination /MIR /XF config.json /NFL /NDL /NJH /NJS /NP | Out-Null
    if ($LASTEXITCODE -ge 8) { throw "Başlatıcı kopyalanamadı. Robocopy $LASTEXITCODE" }
    Add-SharedPcStep "files"
    & icacls.exe $destination /inheritance:r /grant:r "*S-1-5-18:(OI)(CI)F" "*S-1-5-32-544:(OI)(CI)F" "*$($script:Journal.KioskSid):(OI)(CI)RX" | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "Başlatıcı izinleri uygulanamadı." }

    if ($arkUserCopy) {
        $script:Journal.ArkSignerCopiedTo = $arkSharedDir
        Save-SharedPcJournal -Journal $script:Journal -Path $script:JournalPath
        & robocopy.exe $arkUserCopy $arkSharedDir /E /R:1 /W:1 /NFL /NDL /NJH /NJS /NP | Out-Null
        if ($LASTEXITCODE -ge 8) { throw "ArkSigner Program Files altına kopyalanamadı. Robocopy $LASTEXITCODE" }
        $arkSigner = Join-Path $arkSharedDir "ArkSignerManagement.exe"
        Write-Host "ArkSigner kiosk hesabı için kopyalandı: $arkSigner"
        Add-SharedPcStep "arksigner"
    }

    $downloads = "C:\Users\$KioskUserName\Downloads"
    if (-not (Test-Path -LiteralPath $downloads)) { New-Item -ItemType Directory -Path $downloads -Force | Out-Null }
    & icacls.exe $root /inheritance:r /grant:r "*S-1-5-18:(OI)(CI)F" "*S-1-5-32-544:(OI)(CI)F" "*$($script:Journal.KioskSid):(OI)(CI)RX" | Out-Null
    $rapor = Join-Path $root "rapor"
    New-Item -ItemType Directory -Path $rapor -Force | Out-Null
    & icacls.exe $rapor /inheritance:r /grant:r "*S-1-5-18:(OI)(CI)F" "*S-1-5-32-544:(OI)(CI)F" "*$($script:Journal.KioskSid):(OI)(CI)M" | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "Rapor klasörü izinleri uygulanamadı." }
    $updates = Join-Path $root "updates"
    New-Item -ItemType Directory -Path $updates -Force | Out-Null
    & icacls.exe $updates /inheritance:r /grant:r "*S-1-5-18:(OI)(CI)F" "*S-1-5-32-544:(OI)(CI)F" "*$($script:Journal.KioskSid):(OI)(CI)RX" | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "Sürüm klasörü izinleri uygulanamadı." }
    $configObject = [ordered]@{
        KioskUserName = $KioskUserName
        InternetConnectUrl = $InternetConnectUrl
        HotspotLogoutUrl = $HotspotLogoutUrl
        IdleTimeoutMinutes = $IdleTimeoutMinutes
        PrinterName = ""
        WordPath = $word
        ExcelPath = $excel
        BrowserPath = $browserPath
        BrowserName = $browserName
        ChromePath = $(if ($chrome) { $chrome } else { "" })
        PalmaPath = $(if ($palma) { $palma } else { "" })
        ArkSignerPath = $(if ($arkSigner) { $arkSigner } else { "" })
        DownloadsPath = $downloads
        LauncherPath = "C:\Program Files\SharedPc\Kiosk\SharedPc.Kiosk.exe"
        ExitPasswordHash = (New-SharedPcExitPasswordHash -Password $ExitPassword)
        NightlyCleanupHour = $NightlyCleanupHour
        LowDiskMegabytes = $LowDiskMegabytes
        UpdateFolder = $(if ([string]::IsNullOrWhiteSpace($UpdateFolder)) { "" } else { [System.IO.Path]::GetFullPath($UpdateFolder) })
        ReportUrl = $ReportUrl
        ReportToken = ""
        ReportSendHour = $ReportSendHour
        ReportSendMinute = $ReportSendMinute
    }
    [System.IO.File]::WriteAllText((Join-Path $root "config.json"), ($configObject | ConvertTo-Json), [System.Text.UTF8Encoding]::new($false))

    $aclIndex = 0
    $denyTargets = @(
        "C:\Users\Public",
        "C:\Users\$KioskUserName\Documents",
        "C:\Users\$KioskUserName\Pictures",
        "C:\Users\$KioskUserName\Videos",
        "C:\Users\$KioskUserName\Music"
    )
    Get-ChildItem "C:\Users" -Directory | Where-Object {
        $_.Name -notin @("Public", "Default", "Default User", "All Users", $KioskUserName) -and
        -not ($_.Attributes -band [IO.FileAttributes]::ReparsePoint)
    } | ForEach-Object { $denyTargets += $_.FullName }

    foreach ($target in $denyTargets) {
        if (-not (Test-Path -LiteralPath $target)) { continue }
        $aclIndex++
        $aclFile = Join-Path $root ("journal\acl\{0:D2}.acl" -f $aclIndex)
        & icacls.exe $target /save $aclFile | Out-Null
        if ($LASTEXITCODE -ne 0) { throw "Erişim listesi kaydedilemedi: $target" }
        & icacls.exe $target /deny "*$($script:Journal.KioskSid):(OI)(CI)(F)" | Out-Null
        if ($LASTEXITCODE -ne 0) { throw "Erişim reddi uygulanamadı: $target" }
        $script:Journal.AclFiles += @{ Target = $target; Parent = (Split-Path -Parent $target); File = $aclFile }
        Save-SharedPcJournal -Journal $script:Journal -Path $script:JournalPath
    }

    $profileRoot = $script:Journal.ProfilePath
    $kioskSid = $script:Journal.KioskSid
    if (-not (Test-Path -LiteralPath $downloads)) { New-Item -ItemType Directory -Path $downloads -Force | Out-Null }
    & icacls.exe $downloads /grant "*${kioskSid}:(OI)(CI)M" | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "İndirilenler klasörüne yazma izni verilemedi." }
    & icacls.exe $downloads /deny "*${kioskSid}:(OI)(IO)(X)" | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "İndirilen programların çalışması kapatılamadı." }
    $aclIndex++
    $profileAcl = Join-Path $root ("journal\acl\{0:D2}.acl" -f $aclIndex)
    & icacls.exe $profileRoot /save $profileAcl | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "Profil erişim listesi kaydedilemedi." }
    & icacls.exe $profileRoot /grant "*S-1-3-4:(NP)RX" | Out-Null
    & icacls.exe $profileRoot /deny "*${kioskSid}:(NP)(W,DC)" | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "Profil köküne kayıt reddi uygulanamadı." }
    $script:Journal.AclFiles += @{ Target = $profileRoot; Parent = (Split-Path -Parent $profileRoot); File = $profileAcl }
    Save-SharedPcJournal -Journal $script:Journal -Path $script:JournalPath
    $lockedNames = @{}
    foreach ($savedTarget in @($script:Journal.AclFiles)) { $lockedNames[[string]$savedTarget.Target] = $true }
    Get-ChildItem -LiteralPath $profileRoot -Force -Directory | ForEach-Object {
        if ($_.Attributes -band [IO.FileAttributes]::ReparsePoint) { return }
        if ($_.Name -in @("Downloads", "AppData")) { return }
        $folderPath = $_.FullName
        if (-not $lockedNames.ContainsKey($folderPath)) {
            $aclIndex++
            $folderAcl = Join-Path $root ("journal\acl\{0:D2}.acl" -f $aclIndex)
            & icacls.exe $folderPath /save $folderAcl | Out-Null
            if ($LASTEXITCODE -ne 0) { throw "Erişim listesi kaydedilemedi: $folderPath" }
            $script:Journal.AclFiles += @{ Target = $folderPath; Parent = (Split-Path -Parent $folderPath); File = $folderAcl }
            $lockedNames[$folderPath] = $true
            Save-SharedPcJournal -Journal $script:Journal -Path $script:JournalPath
        }
        & icacls.exe $folderPath /grant "*S-1-3-4:(OI)(CI)RX" | Out-Null
        & icacls.exe $folderPath /deny "*${kioskSid}:(OI)(CI)(W,DC)" | Out-Null
        if ($LASTEXITCODE -ne 0) { throw "Kayıt reddi uygulanamadı: $folderPath" }
    }
    $script:Journal.DriveRootSddl = @()
    foreach ($drive in @(Get-PSDrive -PSProvider FileSystem)) {
        $driveRoot = [string]$drive.Root
        if ($driveRoot -notmatch '^[A-Z]:\\$') { continue }
        if (-not (Test-Path -LiteralPath $driveRoot -ErrorAction SilentlyContinue)) {
            Write-Host "Sürücü yok, atlandı: $driveRoot"
            continue
        }
        Remove-SharedPcOrphanDenyRules -Path $driveRoot -KioskSid $kioskSid
        try {
            $driveSddl = (Get-Acl -LiteralPath $driveRoot -ErrorAction Stop).Sddl
        }
        catch {
            Write-Host "Sürücü okunamadı, atlandı: $driveRoot"
            continue
        }
        $script:Journal.DriveRootSddl += @{ Drive = $driveRoot; Sddl = $driveSddl }
        Save-SharedPcJournal -Journal $script:Journal -Path $script:JournalPath
        & icacls.exe $driveRoot /deny "*${kioskSid}:(NP)(RD)" | Out-Null
        if ($LASTEXITCODE -ne 0) {
            Write-Host "Sürücü kökü kapatılamadı, atlandı: $driveRoot"
        }
    }
    Save-SharedPcJournal -Journal $script:Journal -Path $script:JournalPath
    Add-SharedPcStep "acls"

    & reg.exe load "HKU\SharedKioskHive" (Join-Path $script:Journal.ProfilePath "NTUSER.DAT") | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "Profil kovanı yüklenemedi." }
    try {
        Set-SharedPcHiveValue "Software\Microsoft\Windows\CurrentVersion\Policies\Explorer" "NoRun" 1 "DWord"
        Set-SharedPcHiveValue "Software\Microsoft\Windows\CurrentVersion\Policies\Explorer" "NoControlPanel" 1 "DWord"
        Set-SharedPcHiveValue "Software\Microsoft\Windows\CurrentVersion\Policies\Explorer" "NoNetHood" 1 "DWord"
        Set-SharedPcHiveValue "Software\Microsoft\Windows\CurrentVersion\Policies\Explorer" "NoDrives" 67108863 "DWord"
        Set-SharedPcHiveValue "Software\Microsoft\Windows\CurrentVersion\Policies\Explorer" "NoViewOnDrive" 67108863 "DWord"
        Set-SharedPcHiveValue "Software\Microsoft\Windows\CurrentVersion\Policies\Network" "NoEntireNetwork" 1 "DWord"
        Set-SharedPcHiveValue "Software\Microsoft\Windows\CurrentVersion\Policies\Network" "NoComputersNearMe" 1 "DWord"
        Set-SharedPcHiveValue "Software\Microsoft\Windows\CurrentVersion\Policies\NonEnum" "{F02C1A0D-BE21-4350-88B0-7367FC96EF3C}" 1 "DWord"
        Set-SharedPcHiveValue "Software\Microsoft\Windows\CurrentVersion\Policies\System" "DisableTaskMgr" 1 "DWord"
        Set-SharedPcHiveValue "Software\Microsoft\Windows\CurrentVersion\Policies\System" "DisableChangePassword" 1 "DWord"
        Set-SharedPcHiveValue "Software\Microsoft\Windows\CurrentVersion\UserOOBE" "SkipUserOOBE" 1 "DWord"
        Set-SharedPcHiveValue "Software\Microsoft\Windows\CurrentVersion\UserProfileEngagement" "ScoobeSystemSettingEnabled" 0 "DWord"
        Set-SharedPcHiveValue "Software\Microsoft\Windows\CurrentVersion\Policies\System" "DisableRegistryTools" 1 "DWord"
        Set-SharedPcHiveValue "Software\Microsoft\Windows\CurrentVersion\Policies\System" "DisableLockWorkstation" 1 "DWord"
        Set-SharedPcHiveValue "Software\Policies\Microsoft\Windows\System" "DisableCMD" 2 "DWord"
        # USB bellek, CD ve telefon depolama kapalı. Akıllı kart sınıfına red yazılmaz; e-imza takılınca okuyucu çalışır.
        Set-SharedPcHiveValue "Software\Policies\Microsoft\Windows\RemovableStorageDevices" "Deny_All" 1 "DWord"
        foreach ($storageClass in @(
            "{53f5630d-b6bf-11d0-94f2-00a0c91efb8b}",
            "{53f56308-b6bf-11d0-94f2-00a0c91efb8b}",
            "{53f56311-b6bf-11d0-94f2-00a0c91efb8b}",
            "{53f5630b-b6bf-11d0-94f2-00a0c91efb8b}",
            "{6AC27878-A6FA-4155-BA85-F98F491D4F33}"
        )) {
            foreach ($denyName in @("Deny_Read", "Deny_Write", "Deny_Execute")) {
                Set-SharedPcHiveValue "Software\Policies\Microsoft\Windows\RemovableStorageDevices\$storageClass" $denyName 1 "DWord"
            }
        }
        Set-SharedPcHiveValue "Software\Policies\Microsoft\Office\16.0\word\security" "vbawarnings" 4 "DWord"
        Set-SharedPcHiveValue "Software\Policies\Microsoft\Office\16.0\excel\security" "vbawarnings" 4 "DWord"
        Set-SharedPcHiveValue "Software\Policies\Microsoft\Office\16.0\word\security" "blockcontentexecutionfrominternet" 1 "DWord"
        Set-SharedPcHiveValue "Software\Policies\Microsoft\Office\16.0\excel\security" "blockcontentexecutionfrominternet" 1 "DWord"
        Set-SharedPcHiveValue "Software\Policies\Microsoft\Office\16.0\Common\SignIn" "SignInOptions" 3 "DWord"
        Set-SharedPcHiveValue "Software\Microsoft\Office\16.0\Word\Options" "DOC-PATH" $downloads "String"
        Set-SharedPcHiveValue "Software\Microsoft\Office\16.0\Excel\Options" "DefaultPath" $downloads "String"
        Set-SharedPcHiveValue "Software\Microsoft\Office\16.0\Common\General" "PreferCloudSaveLocations" 0 "DWord"
        Set-SharedPcHiveValue "Software\Policies\Microsoft\Office\16.0\Common\General" "PreferCloudSaveLocations" 0 "DWord"
        Set-SharedPcHiveValue "Software\Policies\Microsoft\Office\16.0\Common\Identity" "EnableADAL" 0 "DWord"
        foreach ($browserPolicy in @("Software\Policies\Microsoft\Edge", "Software\Policies\Google\Chrome")) {
            if ($browserPolicy -like "*Chrome*" -and -not $chrome) { continue }
            Set-SharedPcHiveValue $browserPolicy "DownloadDirectory" $downloads "String"
            Set-SharedPcHiveValue $browserPolicy "PromptForDownloadLocation" 0 "DWord"
            Set-SharedPcHiveValue $browserPolicy "SyncDisabled" 1 "DWord"
            Set-SharedPcHiveValue $browserPolicy "BrowserSignin" 0 "DWord"
            Set-SharedPcHiveValue $browserPolicy "DownloadRestrictions" 0 "DWord"
            Set-SharedPcHiveValue $browserPolicy "ExemptDomainFileTypePairsFromFileTypeDownloadWarnings" '[{"file_extension":"jnlp","domains":["*"]}]' "String"
            Set-SharedPcHiveValue $browserPolicy "PasswordManagerEnabled" 0 "DWord"
            Set-SharedPcHiveValue $browserPolicy "BackgroundModeEnabled" 0 "DWord"
            Set-SharedPcHiveValue $browserPolicy "ClearBrowsingDataOnExit" 1 "DWord"
        }
        Set-SharedPcHiveValue "Software\Policies\Microsoft\Edge" "HideFirstRunExperience" 1 "DWord"
        if ($realPrinters.Count -gt 0) {
            $defaultPrinter = $realPrinters[0]
            $device = "$($defaultPrinter.Name),winspool,$($defaultPrinter.PortName)"
            Set-SharedPcHiveValue "Software\Microsoft\Windows NT\CurrentVersion\Windows" "Device" $device "String"
            Set-SharedPcHiveValue "Software\Microsoft\Windows NT\CurrentVersion\Windows" "LegacyDefaultPrinterMode" 1 "DWord"
            Set-SharedPcHiveValue "Software\Microsoft\Windows NT\CurrentVersion\Devices" $defaultPrinter.Name "winspool,$($defaultPrinter.PortName)" "String"
        }
    }
    finally {
        [GC]::Collect()
        & reg.exe unload "HKU\SharedKioskHive" | Out-Null
    }

    $userSddl = "D:(A;;CC;;;$($script:Journal.KioskSid))"
    New-NetFirewallRule -Name "SharedPc-Kiosk-Block-SMB-TCP" -DisplayName "Shared PC Kiosk SMB TCP engeli" -Direction Outbound -Action Block -Protocol TCP -RemotePort 139,445 -LocalUser $userSddl -Profile Any -Enabled True | Out-Null
    New-NetFirewallRule -Name "SharedPc-Kiosk-Block-SMB-UDP" -DisplayName "Shared PC Kiosk SMB UDP engeli" -Direction Outbound -Action Block -Protocol UDP -RemotePort 137,138 -LocalUser $userSddl -Profile Any -Enabled True | Out-Null
    Add-SharedPcStep "firewall"

    $savedPrinters = @()
    $skippedPrinters = @()
    foreach ($item in @(Get-Printer -ErrorAction SilentlyContinue)) {
        $original = ""
        try {
            $original = [string]$item.PermissionSDDL
        }
        catch {
            $original = ""
        }
        if ([string]::IsNullOrWhiteSpace($original) -or $original.IndexOf("(") -lt 0) {
            $skippedPrinters += [string]$item.Name
            Write-Host "Yazıcı izni okunamadı, atlandı: $($item.Name)"
            continue
        }
        $savedPrinters += @{ Name = [string]$item.Name; Sddl = $original }
    }
    $script:Journal.PrinterSddl = $savedPrinters
    $script:Journal.SkippedPrinters = $skippedPrinters
    Save-SharedPcJournal -Journal $script:Journal -Path $script:JournalPath
    foreach ($saved in $savedPrinters) {
        $item = Get-Printer -Name $saved.Name -ErrorAction SilentlyContinue
        if (-not $item) { continue }
        $ace = if (Test-SharedPcSaveAsPrinter $item) {
            "(D;;0x000F000C;;;$($script:Journal.KioskSid))"
        } else {
            "(D;;0x000D0004;;;$($script:Journal.KioskSid))(A;;0x00020008;;;$($script:Journal.KioskSid))"
        }
        $index = ([string]$saved.Sddl).IndexOf("(")
        try {
            Set-Printer -Name $saved.Name -PermissionSDDL ([string]$saved.Sddl).Insert($index, $ace) -ErrorAction Stop
        }
        catch {
            $skippedPrinters += [string]$saved.Name
            Write-Host "Yazıcı izni yazılamadı, atlandı: $($saved.Name)"
        }
    }
    $script:Journal.SkippedPrinters = $skippedPrinters
    Save-SharedPcJournal -Journal $script:Journal -Path $script:JournalPath
    Add-SharedPcStep "printers"

    $launcher = "C:\Program Files\SharedPc\Kiosk\SharedPc.Kiosk.exe"
    $shell = New-Object -ComObject WScript.Shell
    $shortcut = $shell.CreateShortcut((Join-Path $env:ProgramData "Microsoft\Windows\Start Menu\Programs\Shared PC Kiosk.lnk"))
    $shortcut.TargetPath = $launcher
    $shortcut.WorkingDirectory = "C:\Program Files\SharedPc\Kiosk"
    $shortcut.IconLocation = "$launcher,0"
    $shortcut.Description = "Shared PC Kiosk"
    $shortcut.Save()
    $desktop = Join-Path $script:Journal.ProfilePath "Desktop"
    if (-not (Test-Path -LiteralPath $desktop)) { New-Item -ItemType Directory -Path $desktop -Force | Out-Null }
    $desktopShortcut = $shell.CreateShortcut((Join-Path $desktop "Shared PC Kiosk.lnk"))
    $desktopShortcut.TargetPath = $launcher
    $desktopShortcut.WorkingDirectory = "C:\Program Files\SharedPc\Kiosk"
    $desktopShortcut.IconLocation = "$launcher,0"
    $desktopShortcut.Description = "Shared PC Kiosk"
    $desktopShortcut.Save()
    $brokerAction = New-ScheduledTaskAction -Execute $launcher -Argument "--broker"
    $brokerTrigger = New-ScheduledTaskTrigger -AtStartup
    $brokerPrincipal = New-ScheduledTaskPrincipal -UserId "SYSTEM" -LogonType ServiceAccount -RunLevel Highest
    $brokerSettings = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -StartWhenAvailable -RestartCount 999 -RestartInterval (New-TimeSpan -Minutes 1) -ExecutionTimeLimit ([TimeSpan]::Zero)
    Register-ScheduledTask -TaskName "Shared PC Kiosk Hazirlik" -Action $brokerAction -Trigger $brokerTrigger -Principal $brokerPrincipal -Settings $brokerSettings -Force | Out-Null
    $userAction = New-ScheduledTaskAction -Execute $launcher
    $userTrigger = New-ScheduledTaskTrigger -AtLogOn -User $KioskUserName
    $userPrincipal = New-ScheduledTaskPrincipal -UserId $KioskUserName -LogonType Interactive -RunLevel Limited
    $userSettings = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -StartWhenAvailable -RestartCount 999 -RestartInterval (New-TimeSpan -Minutes 1) -ExecutionTimeLimit ([TimeSpan]::Zero) -MultipleInstances IgnoreNew
    Register-ScheduledTask -TaskName "Shared PC Kiosk Baslatici" -Action $userAction -Trigger $userTrigger -Principal $userPrincipal -Settings $userSettings -Force | Out-Null
    $limited = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -StartWhenAvailable -ExecutionTimeLimit (New-TimeSpan -Minutes 20)
    $nightlyAt = [datetime]::Today.AddHours($NightlyCleanupHour).AddMinutes(5)
    $nightlyAction = New-ScheduledTaskAction -Execute $launcher -Argument "--nightly"
    $nightlyTrigger = New-ScheduledTaskTrigger -Daily -At $nightlyAt
    Register-ScheduledTask -TaskName "Shared PC Kiosk Gece" -Action $nightlyAction -Trigger $nightlyTrigger -Principal $brokerPrincipal -Settings $limited -Force | Out-Null
    $updateAction = New-ScheduledTaskAction -Execute $launcher -Argument "--apply-update"
    $updateRepeat = New-ScheduledTaskTrigger -Once -At (Get-Date).AddMinutes(2)
    $repetitionClass = Get-CimClass -Namespace "Root/Microsoft/Windows/TaskScheduler" -ClassName "MSFT_TaskRepetitionPattern"
    $updateRepeat.Repetition = New-CimInstance -CimClass $repetitionClass -ClientOnly -Property @{
        Interval = "PT15M"
        Duration = "P1D"
        StopAtDurationEnd = $false
    }
    $updateTriggers = @(
        (New-ScheduledTaskTrigger -AtStartup),
        $updateRepeat
    )
    Register-ScheduledTask -TaskName "Shared PC Kiosk Guncelleme" -Action $updateAction -Trigger $updateTriggers -Principal $brokerPrincipal -Settings $limited -Force | Out-Null
    Start-ScheduledTask -TaskName "Shared PC Kiosk Hazirlik"
    Add-SharedPcStep "tasks"

    try {
        if (-not [System.Diagnostics.EventLog]::SourceExists("Shared PC Kiosk")) {
            New-EventLog -LogName Application -Source "Shared PC Kiosk"
            $script:Journal.EventSourceCreated = $true
            Save-SharedPcJournal -Journal $script:Journal -Path $script:JournalPath
        }
    }
    catch {
        Write-Host "Olay günlüğü kaynağı oluşturulamadı. Kiosk dosya günlüğüne yazmaya devam eder."
    }

    # Yönetici simgeleri gizlenmez. Eski gizleme listesi varsa silinir.
    # Windows 10'da bu liste doluysa oturum kapatınca yalnız SharedKiosk görünür.
    $listPath = "HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Winlogon\SpecialAccounts\UserList"
    if (Test-Path $listPath) {
        Remove-Item -LiteralPath $listPath -Recurse -Force
        Write-Host "Giriş ekranındaki hesap gizleme listesi silindi."
    }
    $script:Journal.HiddenLogonAccounts = @()
    $switchPath = "HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Authentication\LogonUI\UserSwitch"
    New-Item -Path $switchPath -Force | Out-Null
    $switchProperty = Get-ItemProperty -Path $switchPath -Name Enabled -ErrorAction SilentlyContinue
    if ($switchProperty) {
        $script:Journal.UserSwitchHadEnabled = $true
        $script:Journal.UserSwitchEnabled = [int]$switchProperty.Enabled
    }
    New-ItemProperty -Path $switchPath -Name Enabled -Value 1 -PropertyType DWord -Force | Out-Null
    $policyPath = "HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System"
    if (-not (Test-Path $policyPath)) { New-Item -Path $policyPath -Force | Out-Null }
    $hideSwitch = Get-ItemProperty -Path $policyPath -Name HideFastUserSwitching -ErrorAction SilentlyContinue
    if ($hideSwitch) {
        $script:Journal.HideFastUserSwitchingHad = $true
        $script:Journal.HideFastUserSwitching = [int]$hideSwitch.HideFastUserSwitching
    }
    New-ItemProperty -Path $policyPath -Name HideFastUserSwitching -Value 0 -PropertyType DWord -Force | Out-Null
    $lastUser = Get-ItemProperty -Path $policyPath -Name dontdisplaylastusername -ErrorAction SilentlyContinue
    if ($lastUser) {
        $script:Journal.DontDisplayLastUserNameHad = $true
        $script:Journal.DontDisplayLastUserName = [int]$lastUser.dontdisplaylastusername
    }
    New-ItemProperty -Path $policyPath -Name dontdisplaylastusername -Value 0 -PropertyType DWord -Force | Out-Null
    $logonPolicyPath = "HKLM:\SOFTWARE\Policies\Microsoft\Windows\System"
    if (-not (Test-Path $logonPolicyPath)) { New-Item -Path $logonPolicyPath -Force | Out-Null }
    $enumerate = Get-ItemProperty -Path $logonPolicyPath -Name EnumerateLocalUsers -ErrorAction SilentlyContinue
    if ($enumerate) {
        $script:Journal.EnumerateLocalUsersHad = $true
        $script:Journal.EnumerateLocalUsers = [int]$enumerate.EnumerateLocalUsers
    }
    New-ItemProperty -Path $logonPolicyPath -Name EnumerateLocalUsers -Value 1 -PropertyType DWord -Force | Out-Null
    # Yeniden başlatınca Windows son yöneticiyi kendiliğinden açmasın; giriş ekranı gelsin.
    $arso = Get-ItemProperty -Path $policyPath -Name DisableAutomaticRestartSignOn -ErrorAction SilentlyContinue
    if ($arso) {
        $script:Journal.DisableArsoHad = $true
        $script:Journal.DisableArso = [int]$arso.DisableAutomaticRestartSignOn
    }
    New-ItemProperty -Path $policyPath -Name DisableAutomaticRestartSignOn -Value 1 -PropertyType DWord -Force | Out-Null
    Save-SharedPcJournal -Journal $script:Journal -Path $script:JournalPath
    Add-SharedPcStep "logonaccounts"
    Write-Host "Giriş ekranında yönetici hesabı görünür. Oturumu kapatınca diğer hesaba geçilebilir."

    $keyboardRestart = $false
    if ($decision.KeyboardFilter) {
        $feature = Get-WindowsOptionalFeature -Online -FeatureName Client-KeyboardFilter
        $script:Journal.KeyboardFilterWasEnabled = ($feature.State -eq "Enabled")
        if ($feature.State -ne "Enabled") {
            $script:Journal.KeyboardFilterEnabledByInstaller = $true
            Save-SharedPcJournal -Journal $script:Journal -Path $script:JournalPath
            $enabled = Enable-WindowsOptionalFeature -Online -FeatureName Client-KeyboardFilter -NoRestart
            $keyboardRestart = [bool]$enabled.RestartNeeded
        }
        $filterPath = "HKLM:\SOFTWARE\Microsoft\Windows Embedded\KeyboardFilter"
        if (-not (Test-Path $filterPath)) { New-Item -Path $filterPath -Force | Out-Null }
        foreach ($keyName in @("Alt+F4", "Ctrl+F4", "Alt+Esc", "Ctrl+Esc", "Shift+Ctrl+Esc", "Win+R", "Win+E", "Win+D", "Win+X", "Win+L", "Application")) {
            New-ItemProperty -Path $filterPath -Name $keyName -Value "Blocked" -PropertyType String -Force | Out-Null
        }
        New-ItemProperty -Path $filterPath -Name "DisableKeyboardFilterForAdministrators" -Value "1" -PropertyType String -Force | Out-Null
        Add-SharedPcStep "keyboard"
    }

    # Windows sürekli kiosk modunda tutulmaz. Kısıt, SharedPc.Kiosk.exe açıkken geçerlidir.
    # Turuncu düğme programı kapatınca normal masaüstü geri gelir.
    Write-Host "Assigned Access uygulanmadı. Kısıt yalnız kiosk programı açıkken geçerlidir."
    Add-SharedPcStep "desktop"

    $keyboardText = "Klavye Filtresi uygulanmadı. Bu Pro sınırıdır ve tamamlandı sayılmaz."
    if ($decision.KeyboardFilter) {
        $keyboardText = "Klavye Filtresi yöneticiler muaf tutularak uygulandı. Ctrl+Alt+Del kapatılmadı; yönetici Windows güvenlik ekranından oturum açar."
        if ($keyboardRestart) { $keyboardText += " Özelliğin etkili olması için yeniden başlatma gerekir. Kurulum yeniden başlatmadı." }
    }
    $report = @"
SharedPc kiosk kurulum raporu
Kiosk sürümü: $KioskVersion
Ürün: $($decision.ProductName)
Derleme: $($decision.Build).$($decision.Ubr)
Edisyon: $($decision.Edition)
Şema: $($decision.Schema)
Office: Lisans bu kurulumda kontrol edilmedi.
Tarayıcı düğmesi: $browserName
Yazıcılar: kiosk hesabı kurulu gerçek yazıcılara baskı gönderebilir. PDF kaydet, XPS ve klasör penceresi açan yazıcılar bu hesapta engellidir. İzni okunamayan yazıcı değiştirilmedi: $(if ($skippedPrinters.Count -eq 0) { "yok" } else { $skippedPrinters -join ", " }).
$keyboardText
Windows sürekli kilitli tutulmaz. Kısıt yalnız kiosk programı açıkken geçerlidir. Turuncu düğme programı kapatınca masaüstü geri gelir.
Ctrl+Alt+Del Pro sürümünde tamamen kapatılamaz. Kiosk açıkken bu ekranda yalnız İptal kalır; Kilitle, Kullanıcı değiştir, Oturumu kapat, Parola değiştir, Görev Yöneticisi ve güç düğmesi gizlenir. Turuncu düğmeyle şifreli çıkışta Kullanıcı değiştir, Oturumu kapat ve güç düğmesi geri gelir. Bilgisayar yeniden başlayınca da serbest kalır. Oturumu kapatınca giriş ekranında SharedKiosk ve yönetici hesabı birlikte görünür. Kullanıcı değiştir kapatılmaz.
Kiosk hesabı Kullanıcılar grubuna eklendi; giriş ekranında yerel hesaplar listelenir. Yeniden başlatınca son kullanıcı kendiliğinden açılmaz.
ArkSigner: $(if ($arkUserCopy) { "yönetici profilinden $arkSharedDir altına kopyalandı." } elseif ($arkSigner) { $arkSigner } else { "bulunamadı." })
Chrome: $(if ($chrome) { $chrome } else { "kurulum sırasında yoktu. Sonradan Program Files altına kurulursa kiosk kendisi bulur." })
Ctrl+R kapatılmadı. Windows Çalıştır penceresi Win+R ile kısıtlanır.
Word yazıcı özellikleri penceresi görünebilir. Sürücü, bağlantı noktası ve paylaşım değişiklikleri yazıcı izniyle reddedilir. Bu davranış sahada doğrulanacak.
Word ve Excel dosyayı yalnız kiosk İndirilenler klasörüne kaydedebilir. Masaüstü, Belgeler ve diğer profil klasörlerine yazma kapalıdır. AppData açık kalır; Office kendi geçici dosyasını oraya yazabilir. Seçici bir konumu gösterse de yazma izni yoktur.
Hotspot SMS doğrulaması bu kurulumda test edilmedi. Tarayıcı verisini silmek hotspot oturumunu kapatmaz.
Yönetici parolası kaydedilmedi. SharedKiosk hesabının Windows parolası yoktur. Giriş ekranında simgeye basılır. Turuncu düğmedeki kiosk parolası yalnız kiosk ekranını kapatır. Windows oturumu açık kalır.
"@
    [System.IO.File]::WriteAllText((Join-Path $root "kurulum-raporu.txt"), $report, [System.Text.UTF8Encoding]::new($true))
    $script:Journal.Status = "completed"
    Save-SharedPcJournal -Journal $script:Journal -Path $script:JournalPath
    Write-Host "Kurulum tamamlandı. Yönetici oturumu açık. Yeniden başlatma otomatik yapılmadı."
    Write-Host "Rapor: C:\ProgramData\SharedPc\Kiosk\kurulum-raporu.txt"
}
catch {
    Write-Host "Kurulum durdu: $($_.Exception.Message)"
    if (Test-Path -LiteralPath $script:JournalPath) {
        try {
            Undo-SharedPcInstall -JournalPath $script:JournalPath
        }
        catch {
            Write-Host "Geri alma tamamlanamadı: $($_.Exception.Message)"
            Write-Host "Yönetici oturumu açık. Uninstall-SharedPcKiosk.ps1 -Apply ile yeniden deneyin."
        }
    }
    else {
        Write-Host "Sistem ayarı değiştirilmedi."
    }
    exit 1
}
