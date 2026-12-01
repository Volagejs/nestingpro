# Yerel kurulum

Geliştirme sürümünü .NET 10 SDK ile derleyin. Windows x64 CorelDRAW 2021, COM okuma prototipi için gerekir. Geometri ve Smart Divide kütüphaneleri CorelDRAW'sız çalışır.

```powershell
dotnet restore NestingPro.sln --locked-mode
dotnet build NestingPro.sln -c Release --no-restore
dotnet run --project src/NestingPro.CorelBridge -c Release --no-build -- --probe
```

`--probe` çalışan ve COM Running Object Table'a kayıtlı CorelDRAW 2021 uygulamasının etkin seçimini okur. Kayıt bulunamazsa COM aktivasyonu için `--probe --activate` kullanılır. Belge yoksa 3, COM hatasında 1 çıkış kodu döner. `--fixture` geçici bir test çizimi oluşturur, kapatır ve önceki etkin belgeyi geri getirir. [Test prosedürü](TESTING.md)

Dağıtım paketi, GMS ve araç çubuğunun kurulum adımları entegrasyon aşamasında doğrulanacaktır.
