# Yerel kurulum

Geliştirme sürümünü .NET 10 SDK ile derleyin. Windows x64 CorelDRAW 2021, COM okuma prototipi için gerekir. Geometri ve Smart Divide kütüphaneleri CorelDRAW'sız çalışır.

```powershell
dotnet restore NestingPro.sln --locked-mode
dotnet build NestingPro.sln -c Release --no-restore
dotnet run --project src/NestingPro.CorelBridge -c Release --no-build -- --probe
```

`--probe` çalışan ve COM Running Object Table'a kayıtlı CorelDRAW 2021 uygulamasının etkin seçimini okur. Kayıt bulunamazsa COM aktivasyonu için `--probe --activate` kullanılır. Belge yoksa 3, COM hatasında 1 çıkış kodu döner. `--fixture` geçici bir test çizimi oluşturur, kapatır ve önceki etkin belgeyi geri getirir. [Test prosedürü](TESTING.md)

Dağıtım paketi, GMS ve araç çubuğunun kurulum adımları entegrasyon aşamasında doğrulanacaktır.

## Smart Divide

CorelDRAW 2021'de eğrileri seçin ve proje kökünden çalıştırın. Bu makinede yerel SDK için `dotnet` yerine `.\.dotnet\dotnet.exe` kullanabilirsiniz.

```powershell
dotnet run --project src/NestingPro.CorelBridge -c Release --no-build -- --smart-divide --activate --svg artifacts/preview.svg
dotnet run --project src/NestingPro.CorelBridge -c Release --no-build -- --smart-divide --activate --apply
```

- İlk komut yalnızca analiz ve ön izleme yapar. Oluşturulan SVG'de soldaki özgün konturlar `şekil:kontur` biçiminde numaralandırılır. Sağda önerilen sonuç görünür. Yeni bir SVG dosya adı kullanın.
- `--apply` için ön izlemeyi inceleyip `APPLY` yazın. Diğer yanıtlar işlemi iptal eder. `--quick` fiziksel eğri ayırmayı doğrudan uygular. Uygulanan işlem tek Ctrl+Z ile geri alınabilir.
- `--characters` karakterleri birlikte tutar. Artık metin bilgisi taşımayan eğrilerde veya CorelDRAW ile birebir eşleşmeyen metinde `--group şekil:grup:kontur,kontur` seçeneğiyle dış konturları ilişkilendirin. Düzenlenebilir sanatsal metin ancak `--convert-text` verildiğinde ve uygulama onaylandığında değiştirilir.
- `--repair` onarım adaylarını listeler. Uygulamak için `--pair dışŞekil:delikŞekli --apply` ekleyin ve ön izlemede raporlanan gerçek şekil kimliklerini kullanın. Farklı görünüm veya katman için `--accept-appearance` gerekir. Bu durumda birleşik eğri dış şeklin görünümünü ve katmanını devralır.
- Varsayılan hesaplama toleransı 0,01 mm. `--tolerance 0,005` ile değiştirebilirsiniz. Kilitli şekiller, PowerClip ve desteklenmeyen efektler işleme engel olarak raporlanır.
