# Yol haritası

Aşama 1 ve 2 tamamlandı. Aşama 3 bağımsız üretim ve yerleşim doğrulamasını içeriyor. Aşama 4, CorelDRAW 2021'de Smart Divide ön izlemesi ve belgeye uygulaması üzerinden doğrulandı. Aşama 6'da yerleşim doğrulaması motorun son kontrolü olacak. WPF Smart Divide penceresi Aşama 11 kapsamında.

1. Analiz. Sekiz görselin gözlemlerini, kaynak erişimini, gereksinimleri ve mimari kararları kaydet.
2. Altyapı. Solution, .NET 10, modeller, Clipper2, xUnit, CI ve erken CorelDRAW okuma prototipini doğrula.
3. Geometry Engine. Bézier ve grid çekirdeği, uzamsal indeks, iptal ve bağımsız doğrulama test edildi.
4. Smart Divide. Fiziksel ayırma, karakter ilişkisi, onaylı onarım, grup/stil ve COM belgeye uygulama test edildi.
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

Sıradaki geliştirme Aşama 5. Köşe teğeti ve malzeme tarafı sınıflandırmasını doğrulanmış kontur topolojisine bağla. Dog-bone ve bağımsız Extend Nodes yöntemlerini ölçülü örneklerle doğrula. [Özellik durumu](FEATURES.md)
