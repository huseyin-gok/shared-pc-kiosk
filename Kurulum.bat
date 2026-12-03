@echo off
setlocal EnableExtensions
cd /d "%~dp0"
chcp 65001 >nul

net session >nul 2>&1
if errorlevel 1 (
    echo Yonetici izni gerekiyor. Windows sifre penceresi acilacak.
    echo Sifre bu dosyaya yazilmaz.
    powershell.exe -NoProfile -Command "Start-Process -FilePath \"%~f0\" -Verb RunAs"
    exit /b
)

echo Shared PC Kiosk kurulumu
echo Bu pencere yonetici olarak acildi.
echo Hotspot adreslerini kendi aginiza gore degistirin.
echo Kurulu gercek yazicilar acik kalir. PDF kaydet ve klasor acan yazicilar kapatilir.
echo Turuncu cikis sifresi varsayilan: ChangeMe
echo.
echo On kontrol basliyor. Bu adim ayar degistirmez.
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\Install-SharedPcKiosk.ps1" -InternetConnectUrl "http://hotspot.local/" -IdleTimeoutMinutes 5
set PREFLIGHT=%ERRORLEVEL%
if not "%PREFLIGHT%"=="0" (
    echo.
    echo On kontrol basarisiz. Sistem ayari degismedi. Cikis kodu %PREFLIGHT%
    pause
    exit /b %PREFLIGHT%
)

echo.
set /p ONAY=Kurulum uygulansin mi? Evet icin E, vazgecmek icin H yazin: 
if /I not "%ONAY%"=="E" (
    echo Uygulanmadi. Sistem ayari degismedi.
    pause
    exit /b 0
)

echo.
echo Kurulum uygulaniyor.
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\Install-SharedPcKiosk.ps1" -Apply -InternetConnectUrl "http://hotspot.local/" -IdleTimeoutMinutes 5 -HotspotLogoutUrl "http://hotspot.local/logout" -ExitPassword "ChangeMe"
set RESULT=%ERRORLEVEL%
echo.
if "%RESULT%"=="0" (
    echo Kurulum bitti. Rapor: C:\ProgramData\SharedPc\Kiosk\kurulum-raporu.txt
    echo Test icin bilgisayari yeniden baslatin.
) else (
    echo Kurulum tamamlanamadi. Cikis kodu %RESULT%
    echo Yonetici oturumu acik kalmali. Geri alma gerekiyorsa Uninstall-SharedPcKiosk.ps1 -Apply calistirin.
)
pause
exit /b %RESULT%
