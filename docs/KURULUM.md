# Shared PC Kiosk kurulum

## Önkoşullar

1. Windows 10/11 Pro, yönetici hesabı.
2. Office (Word/Excel), Edge veya Chrome kurulu olsun.
3. Hotspot giriş/çıkış adreslerini kendi ağınıza göre verin.
4. Kurulumu konsol oturumundan çalıştırın (RDP değil).

## Ön kontrol

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\Install-SharedPcKiosk.ps1 -InternetConnectUrl "http://hotspot.local/" -IdleTimeoutMinutes 5
```

## Uygulama

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\Install-SharedPcKiosk.ps1 -Apply -InternetConnectUrl "http://hotspot.local/" -IdleTimeoutMinutes 5 -HotspotLogoutUrl "http://hotspot.local/logout" -ExitPassword "ChangeMe"
```

`Kurulum.bat` aynı adımları sorarak çalıştırır.

## Kurulum sonrası

- Hesap: `SharedKiosk` (parolasız)
- Program: `C:\Program Files\SharedPc\Kiosk\SharedPc.Kiosk.exe`
- Ayar: `C:\ProgramData\SharedPc\Kiosk\config.json`
- Rapor: `C:\ProgramData\SharedPc\Kiosk\kurulum-raporu.txt`

Turuncu düğme yalnızca kiosk arayüzünü kapatır. Yöneticiye geçmek için oturumu kapatıp giriş ekranından yönetici hesabını seçin.
