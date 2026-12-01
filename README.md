# Nesting Pro

Hedef sürüm CorelDRAW Graphics Suite 2026 (v27, Windows x64). 27.0.0.121 üzerinde gerçek vektör yazımı, Undo, GMS yükleme ve sekiz komutlu araç çubuğunu yeniden oluşturma doğrulandı. [CorelDRAW 2026 SDK](https://community.coreldraw.com/sdk/api/draw/27)

CorelDRAW 2026 x64 için geliştirilen çevrimdışı CAD/CAM eklentisi. Bu sürümde yerleşim ve CAD sonuçları gerçek belge vektörleri olarak yazılabilir. Smart Divide ve VBA/GMS komutları da CorelDRAW içinde kullanılabilir. [GMS ve araç çubuğu kurulumu](INSTALLATION.md)

Windows x64 MSI, uygulamayı ve çalışma zamanını geçerli kullanıcı için kurar. Tam paket CorelDRAW 2026 ve VBA varsa hazır GMS'yi kurar. [Kurulum](INSTALLATION.md) · [Türkçe kullanım](USER_GUIDE.tr.md) · [English guide](USER_GUIDE.en.md)

CAD Tools geometri API'si `CornerDetector.Detect` ve `CornerRelief.Apply` ile kullanılır. Efektif yarıçap `Radius` için mm'ye çevrilmiş ölçüye, `Diameter` ve `ToolDiameter` için ölçünün yarısına radyal boşluk eklenerek hesaplanır. API nominal parçayı, yeni kesim konturlarını, işlenen düğümleri ve atlama nedenlerini döndürür.

`CornerRelief.Chamfer` çizgiyle pah üretir. `KerfCompensation.Apply` lazer ve CNC takım merkezi konturlarını hazırlar. `NodeExtension.Create` ve `CreateForKerf` ayrı açık giriş/çıkış yolları döndürür. Yerleşimde bu yollar `CutPartSpec.Toolpaths` üzerinden denetlenir.

`NestingPro.Geometry.Nesting.TrueShapeNesting.Place` tek levha ve `CutPartSpec` tabanlı parçalarla çalışır. `TrueShapeOptions` minimum mesafeyi, kenar boşluğunu ve parça içi yerleşimi belirler. Sonuç doğrulanmış `CutPlacement` dönüşümlerini ve yerleşmeyen parça kimliklerini nedenleriyle sunar. `FitPolygons.NoFit` ve `InnerFit` öteleme bölgelerini hesaplar.

`NestingOptimizer.Search` aynı girdilerle farklı sıraları ve izinli dönüşleri dener. `NestingSearchOptions` ile süre, aday adedi veya ikisi, seed, paralel işçi sayısı ve en küçük uzunluk veya alan hedefi seçilebilir. Süre ve adet verilmezse tek geçiş yapılır. Sonuç en iyi doğrulanmış yerleşimi, bitiş nedenini ve arama istatistiklerini taşır.

`MultiSheetNesting.Preview`, `SheetStockLibrary.Snapshot` ve işaretlenmiş kaynak levhalarla birden fazla düzensiz veya delikli levhaya yerleştirme yapar. `SheetStockLibrary.Open(path)` JSON stok kütüphanesini açar. Kullanıcı onayından sonra `Approve` kullanılan fiziksel levhaları düşer ve doğrulanabilen artık stokları ekler. Kısmi plan için `acceptPartial: true` gerekir.

`RectangleNesting.Place` orijinal parçaların sınır kutuları ile hızlı çoklu levha yerleşimini destekler. `MultiplyNesting.Preview` istenen veya sığabilen kopyaları, satır/sütun ve boşluk ayarlarıyla ön izler. `ManualNestingSession`, bir yerleşimi elle düzenlemek ve doğrulamak için kullanılır. Nesne bazında açı, yaklaşık geometri toleransı ve sabit engel seçimi `NestingObjectSettings` ile tanımlanır.

WPF çalışma alanı, Nesting, Rectangle, Multiply, Smart Divide ve CAD Tools için canlı vektör ön izlemesi sunar. Windows'ta örnek çizimi açmak için `dotnet run --project src/NestingPro.Desktop -c Release` çalıştırın. [Masaüstü kullanım ve CorelDRAW bağlantısı](INSTALLATION.md)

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
- [Özel GitHub deposu ve derleme durumu](https://github.com/Volagejs/nestingpro)
