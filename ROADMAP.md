# Yol haritası

Aşama 1'in görsel, gereksinim ve ortam incelemesi tamamlandı. Aşama 2'nin solution'ı ve erken COM prototipi derlendi ve doğrulandı. Aşama 3'ün bağımsız geometri çekirdeği ve Aşama 4'ün Smart Divide modülleri çalışıyor. Üretim doğrulaması, karakter kaynağı, onaylı onarım ve CorelDRAW belge yazımı açık.

1. Analiz. Sekiz görselin gözlemlerini, kaynak erişimini, gereksinimleri ve mimari kararları kaydet.
2. Altyapı. Solution, .NET 10, modeller, Clipper2, xUnit, CI ve erken CorelDRAW okuma prototipini doğrula.
3. Geometry Engine. Bézier ve grid çekirdeğinden sonra hassasiyet sınırları, iptal, uzamsal indeks ve üretim doğrulamasını tamamla.
4. Smart Divide. Fiziksel parçadan sonra güvenilir karakter ilişkisi, onaylı Repair Broken Curves, grup/stil korunumu ve gerçek belgeye uygulama.
5. CAD Tools. Teğet ve malzeme tarafı belirleme, Dog-bone ve bağımsız lokal Extend Nodes yöntemi, diğer köşe/offset araçları.
6. True Shape Nesting. Kontur tabanlı NFP/IFP, nihai parça/levha mesafe testleri ve delik yerleşimi.
7. Optimizasyon. Seed, çoklu başlangıç, genetik ve yerel arama, süre/adet, iptal ve önbellek.
8. Artık malzeme. Düzensiz levha, delik, çoklu levha, fiziksel stok.
9. Ek araçlar. Rectangle Nesting, Multiply, nesne/konum kısıtları ve manuel yerleştirme.
10. CorelDRAW yazma köprüsü. VBA/GMS, toolbar, kaynak kimliği, gerçek vektör, tek Undo ve rollback.
11. WPF. Özgün arayüz, canlı ön izleme, preset, TR/EN, tema, DPI ve erişilebilirlik.
12. Entegrasyon. Ortak iş akışı, doğrulama ve istatistik.
13. Test ve performans. Büyük veri, ölçüm ve gerçek CorelDRAW kabul senaryoları.
14. Dağıtım. Windows x64 installer, kılavuzlar, örnekler ve release.

Sonraki çalışma, açık ve yakın konturların tanı kapsamını genişletmek ve hassasiyet testlerini büyük örneklerle çalıştırmak. Smart Divide için CorelDRAW metin karakter ilişkisini ve dolgu kuralını doğrulamak, bir onarım ön izlemesi göstermek ve orijinal Bézier segmentlerini tek geri alma işlemiyle CorelDRAW'a uygulamak gerekiyor. [Özellik durumu](FEATURES.md)
