function Get-SharedPcSupportDecision {
    $cv = Get-ItemProperty "HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion"
    $os = Get-CimInstance Win32_OperatingSystem
    $build = [int]$cv.CurrentBuild
    $ubr = [int]$cv.UBR
    $edition = [string]$cv.EditionID
    $productType = [int]$os.ProductType
    $arch = [string]$os.OSArchitecture
    $processor = [string]$env:PROCESSOR_ARCHITECTURE
    $reasons = New-Object System.Collections.Generic.List[string]

    $allowed = @(
        "Professional", "ProfessionalN", "ProfessionalEducation", "ProfessionalEducationN",
        "ProfessionalWorkstation", "ProfessionalWorkstationN",
        "Enterprise", "EnterpriseN", "EnterpriseG", "EnterpriseGN", "EnterpriseS", "EnterpriseSN", "EnterpriseEval",
        "Education", "EducationN", "EducationEval",
        "IoTEnterprise", "IoTEnterpriseS"
    )
    $keyboardEditions = @(
        "Enterprise", "EnterpriseN", "EnterpriseG", "EnterpriseGN", "EnterpriseS", "EnterpriseSN", "EnterpriseEval",
        "Education", "EducationN", "EducationEval", "IoTEnterprise", "IoTEnterpriseS"
    )

    if ($productType -ne 1 -or $cv.InstallationType -ne "Client") {
        $reasons.Add("Windows Server veya istemci olmayan bir kurulum. Çok uygulamalı Assigned Access uygulanamaz.")
    }
    if ($processor -ne "AMD64" -or $arch -notmatch "64") {
        $reasons.Add("Yalnızca 64 bit x64 desteklenir. Algılanan mimari: $arch / $processor.")
    }
    if ($build -lt 17763) {
        $reasons.Add("Derleme $build. İndirilenler ad alanı kısıtı Windows 10 1809 (derleme 17763) ile gelir. Daha eski sürümde ayar değiştirilmez.")
    }
    if ($allowed -notcontains $edition) {
        $reasons.Add("Edisyon '$edition' çok uygulamalı Assigned Access için desteklenmiyor. Home, SE ve S Modu kabul edilmez.")
    }

    $sku = Get-ItemProperty "HKLM:\SYSTEM\CurrentControlSet\Control\CI\Policy" -Name SkuPolicyRequired -ErrorAction SilentlyContinue
    if ($sku -and $sku.SkuPolicyRequired -eq 1) {
        $reasons.Add("Windows S Modu açık. Assigned Access kurulumu yapılmaz.")
    }

    $schema = "201810"
    if ($build -ge 22621) {
        $schema = "2022"
    }
    elseif ($build -ge 22000) {
        $schema = "2021"
    }
    elseif ($build -ge 19041) {
        $schema = "202010"
    }

    [pscustomobject]@{
        Supported = ($reasons.Count -eq 0)
        Reasons = $reasons
        Caption = [string]$os.Caption
        Version = [string]$cv.DisplayVersion
        Build = $build
        Ubr = $ubr
        Edition = $edition
        ProductName = [string]$cv.ProductName
        Architecture = $arch
        Schema = $schema
        KeyboardFilter = ($keyboardEditions -contains $edition)
    }
}

function Test-SharedPcAdministrator {
    $identity = [Security.Principal.WindowsIdentity]::GetCurrent()
    $principal = New-Object Security.Principal.WindowsPrincipal($identity)
    return $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}

function Test-SharedPcUacEnabled {
    $lua = Get-ItemProperty "HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System" -Name EnableLUA -ErrorAction SilentlyContinue
    return ($lua -and $lua.EnableLUA -eq 1)
}

function Test-SharedPcConsoleSession {
    return (-not $env:SESSIONNAME -or $env:SESSIONNAME -eq "Console")
}

function Find-SharedPcOfficeExe {
    param([Parameter(Mandatory = $true)][string]$ExeName)
    $candidates = New-Object System.Collections.Generic.List[string]
    foreach ($key in @(
        "HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\$ExeName",
        "HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\App Paths\$ExeName"
    )) {
        $item = Get-ItemProperty $key -ErrorAction SilentlyContinue
        if ($item -and $item.'(default)') {
            $candidates.Add([string]$item.'(default)')
        }
    }

    $programFilesX86 = [Environment]::GetEnvironmentVariable("ProgramFiles(x86)")
    foreach ($path in @(
        "$env:ProgramFiles\Microsoft Office\root\Office16\$ExeName",
        "$programFilesX86\Microsoft Office\root\Office16\$ExeName",
        "$env:ProgramFiles\Microsoft Office\Office16\$ExeName",
        "$programFilesX86\Microsoft Office\Office16\$ExeName"
    )) {
        if ($path) { $candidates.Add($path) }
    }

    foreach ($path in $candidates) {
        if ($path -and (Test-Path -LiteralPath $path)) {
            return (Resolve-Path -LiteralPath $path).Path
        }
    }
    return $null
}

function Find-SharedPcBrowser {
    param([string[]]$Candidates)
    foreach ($path in $Candidates) {
        if ($path -and (Test-Path -LiteralPath $path)) {
            return (Resolve-Path -LiteralPath $path).Path
        }
    }
    return $null
}

function Test-SharedPcOfficeLicense {
    $programFilesX86 = [Environment]::GetEnvironmentVariable("ProgramFiles(x86)")
    $scripts = @(
        "$env:ProgramFiles\Microsoft Office\Office16\ospp.vbs",
        "$env:ProgramFiles\Microsoft Office\root\Office16\ospp.vbs",
        "$programFilesX86\Microsoft Office\Office16\ospp.vbs",
        "$programFilesX86\Microsoft Office\root\Office16\ospp.vbs"
    )
    $scripts = @($scripts | Where-Object { $_ -and (Test-Path -LiteralPath $_) })

    if ($scripts.Count -gt 0) {
        $scriptPath = [string]$scripts[0]
        $output = & cscript.exe '//nologo' $scriptPath '/dstatus' 2>&1 | Out-String
        if ($output -match "---LICENSED---") {
            return [pscustomobject]@{ Ok = $true; Evidence = "ospp.vbs lisans durumu LICENSED." }
        }
        if ($output -notmatch "dosya uzant|Input Error|no file extension") {
            $excerpt = $output.Trim()
            if ($excerpt.Length -gt 400) { $excerpt = $excerpt.Substring(0, 400) }
            return [pscustomobject]@{ Ok = $false; Evidence = "ospp.vbs lisanslı durum döndürmedi. $excerpt" }
        }
    }

    $licensed = Get-CimInstance SoftwareLicensingProduct -ErrorAction SilentlyContinue |
        Where-Object { $_.Name -match "Office" -and $_.LicenseStatus -eq 1 } |
        Select-Object -First 1
    if ($licensed) {
        return [pscustomobject]@{ Ok = $true; Evidence = "SoftwareLicensingProduct: $($licensed.Name)" }
    }

    return [pscustomobject]@{ Ok = $false; Evidence = "Office lisansı doğrulanamadı. Lisans değiştirilmedi." }
}

function Get-SharedPcAssignedAccessInstance {
    $found = @(Get-CimInstance -Namespace "root\cimv2\mdm\dmmap" -ClassName "MDM_AssignedAccess" -ErrorAction Stop)
    return $found | Select-Object -First 1
}

function Set-SharedPcAssignedAccessConfiguration {
    param([Parameter(Mandatory = $true)][string]$Xml)

    $namespace = "root\cimv2\mdm\dmmap"
    $className = "MDM_AssignedAccess"
    $last = "Assigned Access yazılamadı."
    foreach ($value in @($Xml, [System.Net.WebUtility]::HtmlEncode($Xml))) {
        try {
            $instance = @(Get-CimInstance -Namespace $namespace -ClassName $className -ErrorAction SilentlyContinue) | Select-Object -First 1
            if (-not $instance) {
                New-CimInstance -Namespace $namespace -ClassName $className -Property @{
                    ParentID = "./Vendor/MSFT/AssignedAccess"
                    InstanceID = "AssignedAccess"
                    Configuration = $value
                } -ErrorAction Stop | Out-Null
            }
            else {
                $instance.Configuration = $value
                Set-CimInstance -CimInstance $instance -ErrorAction Stop | Out-Null
            }
            return
        }
        catch {
            $last = $_.Exception.Message
        }
    }

    throw "Assigned Access yazılamadı. $last"
}

function Get-SharedPcExistingKioskConfiguration {
    $instance = Get-SharedPcAssignedAccessInstance
    $value = $instance.Configuration
    if ($null -eq $value) { return "" }
    return [string]$value
}
