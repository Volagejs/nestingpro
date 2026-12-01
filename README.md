# Nesting Pro

CorelDRAW 2021 x64 için geliştirilen, çevrimdışı çalışacak CAD/CAM eklentisi. Bu geliştirme sürümünde bağımsız geometri kütüphanesi, Smart Divide ayırma ve analiz motoru ve CorelDRAW okuma prototipi bulunur.

## Derleme

.NET 10 SDK ve ilk paket geri yüklemesi için NuGet erişimi gerekir. CorelDRAW yalnızca COM prototipi için gerekir.
Bu makinede doğrulanan yerel SDK'yı kullanmak için komutlardaki `dotnet` çağrısını `.\.dotnet\dotnet.exe` ile değiştirin.

```powershell
dotnet restore NestingPro.sln --locked-mode
dotnet build NestingPro.sln -c Release --no-restore
dotnet test NestingPro.sln -c Release --no-build --no-restore
```

- [Gereksinimler ve sekiz ekran görüntüsünün analizi](REQUIREMENTS.md)
- [Mimari ve teknik kararlar](ARCHITECTURE.md)
- [Özellik durumu](FEATURES.md)
- [Yol haritası](ROADMAP.md)
- [Testler ve CorelDRAW doğrulaması](TESTING.md)
- [Yerel çalıştırma](INSTALLATION.md)
