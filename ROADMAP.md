# Yol haritası

0.17.3, eşzamanlı Smart Divide başlatmalarında tek yazım ve tek Undo davranışını CorelDRAW 2026 üzerinde doğruladı.

0.17.2, Smart Divide COM yazımında tekrar eden kontur okumalarını azalttı.

0.17.1, temas eden konturlar içeren birleştirilmiş yazıda güvenli ayırmayı ve birden çok satırlı paragraf metnini CorelDRAW 2026 üzerinde doğruladı.

CorelDRAW 2026 çalışma alanı paneli Smart Divide ve yerleşim araçlarını seçili çizim üzerinde çalıştırır.

0.16.1 ile sekiz harflik CorelDRAW 2026 seçiminde hızlı ve gerçek kontur yerleşimlerinin her biri sekiz yerel vektör yazdı.

Güncel hedef CorelDRAW 2026 x64. v27 üzerinde COM seçimi, vektör yazımı, tek Undo, GMS, araç çubuğunun yeniden kurulumu, farklı işlem penceresi ve kapanmış pencere reddi doğrulandı. Aşağıdaki aşamalarda belirtilen yerel başarılar önceki hedef sürüme aittir.

Aşama 1 ve 2 tamamlandı. Aşama 3 bağımsız üretim ve yerleşim doğrulamasını içeriyor. Aşama 4, CorelDRAW 2021'de Smart Divide ön izlemesi ve belgeye uygulaması üzerinden doğrulandı. Aşama 6 motoru kabul ettiği yerleşimleri Aşama 3 doğrulayıcısına gönderiyor.

1. Analiz. Sekiz görselin gözlemlerini, kaynak erişimini, gereksinimleri ve mimari kararları kaydet.
2. Altyapı. Solution, .NET 10, modeller, Clipper2, xUnit, CI ve erken CorelDRAW okuma prototipini doğrula.
3. Geometry Engine. Bézier ve grid çekirdeği, uzamsal indeks, iptal ve bağımsız doğrulama test edildi.
4. Smart Divide. Fiziksel ayırma, karakter ilişkisi, onaylı onarım, grup/stil ve COM belgeye uygulama test edildi.
5. CAD Tools. Köşe algılama, Dog-bone, Extend Nodes, T-bone, Fillet, Inverted Fillet, Chamfer, Kerf Compensation ve Start/End Node Extension bağımsız geometri düzeyinde tamamlandı ve test edildi.
6. True Shape Nesting. Kontur tabanlı NFP/IFP, tek levhada yerleştirme, delik kullanımı, dönme kısıtları ve nihai parça/levha mesafe denetimi tamamlandı ve test edildi.
7. Optimizasyon. Çoklu başlangıç, genetik ve yerel arama, izinli dönüş optimizasyonu, seed, paralel değerlendirme, süre/adet bütçeleri, iptal ve geometri önbellekleri tamamlandı ve test edildi.
8. Artık malzeme. Düzensiz ve delikli levhalar, çoklu levha yerleşimi, fiziksel stok adedi ve onaylı artık kaydı geometri API'sinde tamamlandı ve test edildi.
9. Ek araçlar. MaxRects, Multiply, doğrulamalı manuel yerleştirme, konum kilidi ve nesne ayarları yönetilen API'de tamamlandı ve test edildi.
10. CorelDRAW yazma köprüsü. Kaynak kimliği, gerçek vektör, tek Undo, rollback ve gerçek GMS oluşturma yerel CorelDRAW'da doğrulandı. Sekiz ana araç çubuğu düğmesi CorelDRAW 2021'de tıklandı ve açtıkları araçlar doğrulandı.
11. WPF. Yerleşim, Smart Divide ve CAD çalışma alanı, canlı vektör ön izlemesi, JSON preset, TR/EN, açık/koyu tema, DPI ve erişilebilirlik altyapısı eklendi ve örnek çizimle test edildi.
12. Entegrasyon. True Shape, Rectangle ve Multiply ortak hazırlık akışını kullanıyor. WPF manuel düzenleme, levha istatistikleri ve gerçek CorelDRAW yazımı doğrulandı.
13. Test ve performans. Büyük veri regresyonları ve benchmark tamamlandı. Gerçek CorelDRAW yazımı, Cancel/Apply, kapalı kaynak ve GMS yürütmesi geçici çizimlerde doğrulandı.
14. Dağıtım. Windows x64 MSI, Türkçe ve İngilizce kılavuzlar, örnekler ve Release çıktısı hazır. Kurulum, yükseltme, gerçek GMS ve kaldırma doğrulandı.

İkinci CorelDRAW oturumu, uygulama kapanışı ve Windows 10 x64 üzerinde kurulum ve kaldırma kabulü açık. Referanstaki CAD ölçüsü 2,750, ölçekli SVG veya CDR ile kalibre edilecek. [Özellik durumu](FEATURES.md)

Sıradaki ikinci oturum ve kapanış kabulünün adımları TESTING.md içinde. Windows 11 yapı 26300 üzerinde CorelDRAW 2021 COM kaydı bulunamadığı için gerçek oturum kabulü açık.
