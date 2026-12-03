function ConvertTo-SharedPcXmlText {
    param([AllowEmptyString()][string]$Text)
    if ($null -eq $Text) { return "" }
    return [System.Security.SecurityElement]::Escape($Text)
}

function Get-SharedPcAssignedAccessNamespace {
    param([Parameter(Mandatory = $true)][string]$Schema)
    switch ($Schema) {
        "201810" { return "http://schemas.microsoft.com/AssignedAccess/201810/config" }
        "202010" { return "http://schemas.microsoft.com/AssignedAccess/202010/config" }
        "2021" { return "http://schemas.microsoft.com/AssignedAccess/2021/config" }
        "2022" { return "http://schemas.microsoft.com/AssignedAccess/2022/config" }
        default { throw "Bilinmeyen Assigned Access şeması: $Schema" }
    }
}

function New-SharedPcAssignedAccessXml {
    param(
        [Parameter(Mandatory = $true)][string]$Schema,
        [Parameter(Mandatory = $true)][string]$Account,
        [Parameter(Mandatory = $true)][string[]]$DesktopApps,
        [string[]]$AppUserModelIds = @()
    )

    $profileId = "{B7E2D914-5C38-4A61-9F0D-2E8A4C6B1D73}"
    $root = Get-SharedPcAssignedAccessNamespace -Schema $Schema
    $rs5 = "http://schemas.microsoft.com/AssignedAccess/201810/config"
    if ($Schema -eq "2022") {
        $xmlns = "xmlns=`"http://schemas.microsoft.com/AssignedAccess/2017/config`" xmlns:rs5=`"$rs5`" xmlns:v5=`"http://schemas.microsoft.com/AssignedAccess/2022/config`""
    }
    else {
        $xmlns = "xmlns=`"$root`" xmlns:rs5=`"$rs5`""
    }

    $apps = New-Object System.Collections.Generic.List[string]
    $first = $true
    $seen = @{}
    foreach ($path in $DesktopApps) {
        if ([string]::IsNullOrWhiteSpace($path)) { continue }
        $full = [System.IO.Path]::GetFullPath($path)
        $key = $full.ToLowerInvariant()
        if ($seen.ContainsKey($key)) { continue }
        $seen[$key] = $true
        $auto = ""
        if ($first) {
            $auto = " rs5:AutoLaunch=`"true`""
            $first = $false
        }
        $apps.Add("          <App DesktopAppPath=`"$(ConvertTo-SharedPcXmlText $full)`"$auto />")
    }
    foreach ($aumid in $AppUserModelIds) {
        if ([string]::IsNullOrWhiteSpace($aumid)) { continue }
        $apps.Add("          <App AppUserModelId=`"$(ConvertTo-SharedPcXmlText $aumid)`" />")
    }
    if ($apps.Count -eq 0) {
        throw "İzin listesi boş. Assigned Access dosyası üretilmedi."
    }

    $start = ""
    if ($Schema -eq "2022") {
        $start = @"
      <v5:StartPins><![CDATA[{"pinnedList":[{"desktopAppLink":"%ALLUSERSPROFILE%\\Microsoft\\Windows\\Start Menu\\Programs\\Shared PC Kiosk.lnk"}]}]]></v5:StartPins>
"@
    }
    else {
        $start = @"
      <StartLayout><![CDATA[<LayoutModificationTemplate xmlns:defaultlayout="http://schemas.microsoft.com/Start/2014/FullDefaultLayout" xmlns:start="http://schemas.microsoft.com/Start/2014/StartLayout" Version="1" xmlns="http://schemas.microsoft.com/Start/2014/LayoutModification"><LayoutOptions StartTileGroupCellWidth="6" /><DefaultLayoutOverride><StartLayoutCollection><defaultlayout:StartLayout GroupCellWidth="6"><start:Group Name="SharedPc"><start:DesktopApplicationTile Size="2x2" Column="0" Row="0" DesktopApplicationLinkPath="%ALLUSERSPROFILE%\Microsoft\Windows\Start Menu\Programs\Shared PC Kiosk.lnk" /></start:Group></defaultlayout:StartLayout></StartLayoutCollection></DefaultLayoutOverride></LayoutModificationTemplate>]]></StartLayout>
"@
    }

    $account = ConvertTo-SharedPcXmlText $Account
    return @"
<?xml version="1.0" encoding="utf-8"?>
<AssignedAccessConfiguration $xmlns>
  <Profiles>
    <Profile Id="$profileId" Name="Shared PC Kiosk">
      <AllAppsList>
        <AllowedApps>
$($apps -join "`r`n")
        </AllowedApps>
      </AllAppsList>
      <rs5:FileExplorerNamespaceRestrictions>
        <rs5:AllowedNamespace Name="Downloads" />
      </rs5:FileExplorerNamespaceRestrictions>
$start
      <Taskbar ShowTaskbar="false" />
    </Profile>
  </Profiles>
  <Configs>
    <Config>
      <Account>$account</Account>
      <DefaultProfile Id="$profileId" />
    </Config>
  </Configs>
</AssignedAccessConfiguration>
"@
}
