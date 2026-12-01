# Yol haritası

Aşama 1 ve 2 tamamlandı. Aşama 3 bağımsız üretim ve yerleşim doğrulamasını içeriyor. Aşama 4, CorelDRAW 2021'de Smart Divide ön izlemesi ve belgeye uygulaması üzerinden doğrulandı. Aşama 6 motoru kabul ettiği yerleşimleri Aşama 3 doğrulayıcısına gönderiyor. WPF Smart Divide penceresi Aşama 11 kapsamında.

1. Analiz. Sekiz görselin gözlemlerini, kaynak erişimini, gereksinimleri ve mimari kararları kaydet.
2. Altyapı. Solution, .NET 10, modeller, Clipper2, xUnit, CI ve erken CorelDRAW okuma prototipini doğrula.
3. Geometry Engine. Bézier ve grid çekirdeği, uzamsal indeks, iptal ve bağımsız doğrulama test edildi.
4. Smart Divide. Fiziksel ayırma, karakter ilişkisi, onaylı onarım, grup/stil ve COM belgeye uygulama test edildi.
5. CAD Tools. Köşe algılama, Dog-bone, Extend Nodes, T-bone, Fillet, Inverted Fillet, Chamfer, Kerf Compensation ve Start/End Node Extension bağımsız geometri düzeyinde tamamlandı ve test edildi.
6. True Shape Nesting. Kontur tabanlı NFP/IFP, tek levhada yerleştirme, delik kullanımı, dönme kısıtları ve nihai parça/levha mesafe denetimi tamamlandı ve test edildi.
7. Optimizasyon. Çoklu başlangıç, genetik ve yerel arama, izinli dönüş optimizasyonu, seed, paralel değerlendirme, süre/adet bütçeleri, iptal ve geometri önbellekleri tamamlandı ve test edildi.
8. Artık malzeme. Düzensiz ve delikli levhalar, çoklu levha yerleşimi, fiziksel stok adedi ve onaylı artık kaydı geometri API'sinde tamamlandı ve test edildi.
9. Ek araçlar. MaxRects, Multiply, doğrulamalı manuel yerleştirme, konum kilidi ve nesne ayarları yönetilen API'de tamamlandı ve test edildi.
10. CorelDRAW yazma köprüsü. Kaynak kimliği, gerçek vektör, tek Undo, rollback ve gerçek GMS oluşturma yerel CorelDRAW'da doğrulandı. Araç çubuğu için makrolar, ikonlar ve manuel bağlama hazır. Düğme tıklama doğrulaması bekliyor.
11. WPF. Özgün arayüz, canlı ön izleme, preset, TR/EN, tema, DPI ve erişilebilirlik.
12. Entegrasyon. Ortak iş akışı, doğrulama ve istatistik.
13. Test ve performans. Büyük veri, ölçüm ve gerçek CorelDRAW kabul senaryoları.
14. Dağıtım. Windows x64 installer, kılavuzlar, örnekler ve release.

Sıradaki Aşama 11 işi WPF, MVVM, canlı ön izleme, yerelleştirme, preset ve erişilebilirlik. CorelDRAW araç çubuğu düğmelerinin yerel tıklama testi açık. Referanstaki CAD ölçüsü 2,750, ölçekli SVG veya CDR ile kalibre edilecek. [Özellik durumu](FEATURES.md)
