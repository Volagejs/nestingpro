# Test ve doğrulama

## Geliştirme ortamı

| Bileşen | Gözlem |
| --- | --- |
| İşletim sistemi | Windows 11 25H2, 10.0.26200, x64 |
| .NET | Sistemde 8.0.428 bulundu. Microsoft SDK 10.0.404 SHA-512 doğrulandı ve çalışma alanındaki `.dotnet` klasörüne açıldı. |
| CorelDRAW | Graphics Suite 2021 x64, 23.1.0.389. Sürüm 23 COM kaydı ve yerel VGCore SDK doğrulandı. CdrVBA.dll ve VbaIntegration.dll dosyaları mevcut. |
| Git ve CI | Git 2.56.0 kurulu. Çalışma klasöründe Git deposu bulunmadı. Windows CI iş akışı kaynakta ve uzak çalıştırma henüz yok. |

## Bağımsız xUnit testleri

- Release build 0 hata, 0 uyarı. Paket kilitleriyle yerel geri yükleme başarılı.
- 28 geçti, 0 başarısız, 0 atlandı. Birimler, levha küçültme ve kenar boşluğu, Bézier hata sınırı, Clipper2 Boolean/offset/konum, temas, tekrar ve kesişim tanıları kapsanır.
- Smart Divide testleri yedi konturlu ABO, iç içe dört seviye, Even-Odd ve Non-Zero, açık konturlar, konkav oyuk, uzamsal indeks, verilen Türkçe karakter ilişkileri ve kırık eğri adaylarını ölçer. Kurmaca örnek geometriler kullanılır ve referans uygulamayla ölçü karşılaştırması yapılmaz.
- İlk çalıştırmada üç test koleksiyon kimliği karşılaştırması nedeniyle başarısız oldu. Kontrol, ayırıcının koruduğu özgün kontur örneklerinin kimliğine ve beklenen adede taşındı.

```powershell
dotnet restore NestingPro.sln --locked-mode
dotnet build NestingPro.sln -c Release --no-restore
dotnet test NestingPro.sln -c Release --no-build --no-restore --logger "trx;LogFilePrefix=unit-tests" --results-directory artifacts/test-results
```

Yalıtılmış test işleminde VSTest özel geçici dizin uyarısı verirse yazılabilir dizin atayın. Son yerel testte `$env:VSTEST_ARTIFACTS_BASE_DIRECTORY = Join-Path (Get-Location) 'artifacts/vstest'` kullanıldı. [Microsoft test dizini notu](https://learn.microsoft.com/en-us/dotnet/core/compatibility/containers/11/vstest-artifacts-base-directory)

## Gerçek CorelDRAW 2021 testi

```powershell
dotnet run --project src/NestingPro.CorelBridge -c Release --no-build -- --fixture
```

CorelDRAW 23.1.0.389 üzerinde bir geçici çizimle geçti. Test seçili şeklin StaticID değerini, 40 × 50 mm olarak okunan dikdörtgeni, dört kübik segmentli elipsi, iki kapalı alt konturlu birleşik eğriyi, açık çizgiyi, cm/inch dönüşümlerini ve iki farklı birimde aynı sayfa ölçüsünü doğruladı. Yalnızca geçici çizim kapatıldı ve gerektiğinde önceki belge yeniden etkinleştirildi.

İlk COM denemelerinde bu oturumda Running Object Table üzerinden bağlanılamadı ve yalıtılmış süreçte COM aktivasyonu 0x80070005 döndürdü. Açıkça izin verilen test süreci COM sunucusunu aktive etti. Ayrı CorelDRAW COM sarmalayıcıları ilk kimlik kontrolünde yanlış alarm verdi. Okuma kontrolü belge ve sayfa indekslerine, etkin belge durumuna, pencere tutamacına ve belge birimine taşındı. Bu kontroller salt okunur prototip kapsamındadır.

Bekleyen entegrasyon senaryoları MASTER_PROMPT 48. bölümündedir. Özellikle belgeye uygulama, renk, gruplar, metin, GMS, araç çubuğu, Undo, çok oturum, kurulum ve kaldırma için ürün testi henüz yok. Windows 10 ayrı doğrulama gerektiriyor.
