# Değişiklik günlüğü

## Geliştirme sürümü

- Bağımsız üretim doğrulaması gerçek kontur, levha, minimum mesafe, dönüş, malzeme yönü, geometri bütünlüğü ve takım yolu denetimlerini içeriyor.
- Smart Divide komutu CorelDRAW 2021'de analiz, SVG ön izleme, fiziksel ayırma, karakter koruma ve açıkça onaylanan kırık kontur onarımını çalıştırıyor.
- Düzenlenebilir CorelDRAW metninin analizi geçici belgeye taşındı. Karakterler geçici renklendirmeyle eşleştiriliyor ve özgün eğriler doğrulanıyor.
- Belgede eski ön izleme reddi, işlem grubuyla geri alma ve hata sonrası rollback doğrulandı.
- Özel GitHub deposu ve Git `origin/main` senkronizasyonu kuruldu.

- Sekiz referans görselinin görünür işlevleri ve kabul ölçütleri belgelendi.
- .NET solution, Windows CI ve bağımsız xUnit test altyapısı oluşturuldu.
- Milimetre ve levha modelleri, orijinal eğriler, adaptif Bézier yaklaşımı, Clipper2 işlemleri ve kontur topolojisi eklendi.
- Smart Divide fiziksel ayırıcı, özgün eğrilerle O/B ve iç içe ada düzenini taşıyor.
- Karakter koruma bilinen ilişkileri kullanıyor. Kırık eğri analizi sıkı kapsama gösteren onarım adaylarını görünüm farklarıyla raporluyor.
- CorelDRAW 2021 için STA okuma prototipi gerçek dikdörtgen, elips, birleşik eğri, açık çizgi ve birim dönüşümleriyle doğrulandı.
- COM sarmalayıcı kimliği kaynaklı yanlış değişiklik algısı giderildi. Smart Divide testlerindeki koleksiyon karşılaştırmaları özgün kontur kimliğini doğruluyor.
