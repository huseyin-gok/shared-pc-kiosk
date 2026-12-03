# Shared PC Kiosk

Windows 10/11 üzerinde ortak kullanımlı bilgisayarlar için .NET 8 WinForms kiosk uygulaması.

Ziyaretçi oturumunda Word, Excel, Edge, Chrome, isteğe bağlı e-imza araçları (Palma / ArkSigner) ve yazıcı durumu sunar. Oturum bitince tarayıcı verisini temizler, indirmeleri siler ve hotspot çıkışını dener.

Bu depo kurum logosu, kurum URL’leri veya canlı parola/hash içermez.

## Özellikler

- Standart kullanıcı hesabı (`SharedKiosk`) ve kiosk arayüzü
- USB depolama kapalı, e-imza okuyucu açık
- İndirilenler klasörü dışında kayıt yok; indirilen `.exe` çalıştırılamaz
- Boşta kalınca oturum kapanır
- Ctrl+Alt+Del menüsünde kiosk açıkken yalnızca İptal
- Günlük kullanım raporu (kişisel veri yok)

## Gereksinimler

- Windows 10/11 Pro (veya üzeri)
- .NET 8 SDK (derleme için)
- Microsoft Office (Word / Excel)
- Edge ve/veya Chrome
- Yönetici oturumu

## Hızlı kurulum

1. Bu klasörü hedef bilgisayara kopyalayın.
2. `Kurulum.bat` dosyasını yönetici olarak çalıştırın.
3. Hotspot adreslerini kendi ağınıza göre `Kurulum.bat` veya kurulum betiği parametrelerinden değiştirin.
4. Turuncu çıkış şifresi varsayılan olarak `ChangeMe` dir. Kurulumda `-ExitPassword "SizinSifreniz"` verin.

Kurulum programı `src\SharedPc.Kiosk\bin\Release\net8.0-windows\win-x64\publish` çıktısını kullanır. Yoksa `dotnet publish` çalıştırır.

## Derleme

```bat
dotnet publish src\SharedPc.Kiosk\SharedPc.Kiosk.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false
```

## Kaldırma

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\Uninstall-SharedPcKiosk.ps1 -Apply
```

## Yapılandırma

Örnek: `config\config.example.json`

Kurulum sonrası canlı ayar: `C:\ProgramData\SharedPc\Kiosk\config.json`

## Lisans

Kaynak kodu kendi sorumluluğunuzda kullanın. Üçüncü taraf yazılımların (Office, Chrome, Edge, Palma, ArkSigner) lisansları sizde kalır.
