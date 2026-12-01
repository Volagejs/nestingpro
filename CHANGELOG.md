# Değişiklik günlüğü

## 0.17.3

Tek tıklamalı Smart Divide, devam eden işlem bitene kadar yinelenen başlatmaları yok sayar.

## 0.17.2

Smart Divide her çıktıya gerekli yerel konturları kopyalar, seçimi toplu günceller ve ayrılabilen nesneleri aynı seçimdeki sorunlu nesnelerden bağımsız işler. Yükleyici açık uygulamaları otomatik kapatmaz.

## 0.17.1

Smart Divide bağımsız eğrileri ayırırken kesişen konturları birlikte korur. Taşma yapmayan, bağlantısız ve tek stile dönüşen paragraf metninde CorelDRAW'ın kontur sırası değişse de karakterler güvenle ayrılır.

## 0.17.0

CorelDRAW 2026 içinde sabitlenebilir Nesting Pro paneli ve paneli yeniden açan Başlat kısayolu eklendi.

## 0.16.1

Tek levhaya sığan seçimlerde hızlı önizleme açılır. Kontura göre iyileştir gerçek şekil aramasını çalıştırır. Karmaşık harflerde arama sınırı ve dikdörtgen modunda kenar yuvarlaması düzeltildi.

## 0.16.0

Nesting penceresi Ana ve Düzen sekmeleriyle açılır. Smart Divide harfleri doğrudan ayırır ve seçili bırakır.

## 0.15.2

CorelDRAW 2026 için VBA başlatma, etkin seçim penceresine bağlanma ve yeniden oluşturulan araç çubuğunda sekiz ayrı komut kimliğini koruma düzeltildi.

## 0.15.0 — CorelDRAW 2026 x64

Köprü, VBA komutları ve MSI, v27 COM sunucusunu ve 2026 kullanıcı profilini hedefler. 2026 GMS dosyasının sahiplik kaydı 2021 kurulumundan ayrıldı.

## Geliştirme sürümü

- CorelDRAW seçiminden başlatılan komutların kaynak kapandıktan sonra yeni bir uygulama başlatması engellendi. Yazma köprüsü seçim bağlamını geometri okumadan önce de doğruluyor.

- CorelDRAW 2021 köprüsü sekiz ana makroyu yüklü VBA projesinden çözerek yerel **Nesting Pro** araç çubuğunu oluşturuyor. Geometry Validation sonucu kendi penceresinde açık kalıyor.
- MSI kabul betiği Windows 10 x64 doğrulaması için `-RequireWindows10` seçeneğini ve işletim sistemi kaydını içeriyor.

- Kullanıcı bazlı Windows x64 MSI, çalışma zamanı ve DLL'leri, Başlat menüsü kısayollarını, kılavuzları, SVG örneğini ve preseti kuruyor.
- Tam MSI, CorelDRAW 2021 ve x64 VBA bulunduğunda gerçek GMS'yi kullanıcı profiline kuruyor. Nesting, Multiply, Smart Divide ve CAD makroları kurulu WPF aracını seçili belge bağlamıyla açıyor.
- Kurulum ve kaldırma testleri özel kurulum dizini, 0.14.0 → 0.14.1 yükseltmesi, preset koruması, aynı adlı yabancı makronun korunması ve gerçek CorelDRAW yazımını kapsıyor.

- Aşama 13 benchmark çalıştırıcısı duvar saati, işlemci zamanı, toplam bellek tahsisi ve geometrik sonuçları raporluyor. Büyük veri ve eski ön izleme regresyonları CI kapsamına alındı.
- Izgara hizalı vektörlerde kayan nokta yuvarlamasının tam aralıkları reddetmesine neden olan doğrulama hatası giderildi. True Shape aynı stok geometrisinde hesaplama önbelleğini ve dolu levhadaki eşdeğer aday sonuçlarını yeniden kullanıyor.
- Yerel CorelDRAW kabulüne Türkçe ölçülerle ön izleme, Cancel ve Apply, dönme merkezi, kapatılmış kaynak ve gerçek VBA yürütmesi eklendi. Sanatsal metin analizinden sonra kaynak pencere yeniden etkinleştiriliyor.

- True Shape, Rectangle ve Multiply aynı kontur doğrulama, Smart Divide, onaylı onarım, köşe işleme, düğüm uzatması ve kerf hazırlığını kullanıyor. Varsayılan preset üretim eğrilerini değiştirmiyor.
- WPF'de sürükleme, sayısal konum ve açı, levha seçimi, hizalama, kilit ve Undo/Redo doğrulanmış yerleşimi güncelliyor. Stok paneli delikleri düşen net alanı, kesim uzunluğunu, levha kullanımını ve hesaplanabilen artık ile fireyi gösteriyor.
- CorelDRAW yazımı nominal parçayı ve gerçek takım yollarını son kontrolde birlikte denetliyor. Yerel testler elle düzenlenen kesim vektörlerini, karakter kaynağının korunmasını, ara hata sonrası rollback'i ve tek Undo'yu kapsıyor.

- Nesting, Rectangle, Multiply, Smart Divide ve CAD Tools için WPF/MVVM çalışma alanı eklendi. Vektör ön izlemesi gerçek çizgi ve Bézier segmentlerini, kenarları, delikleri ve sayfa düzenini kullanıyor.
- Türkçe ve İngilizce, açılır tema seçimi, sistem yüksek kontrastı, klavye odağı, ekran okuyucu etiketleri ve Per-Monitor DPI manifesti eklendi.
- Adlandırılmış JSON presetleri, içe/dışa aktarma, son pencere boyutu ve ayarlar eklendi. Canlı ön izleme eski hesapları iptal ediyor ve belgeye uygulamadan önce güncel sonucu denetliyor.

- CorelDRAW 2021 x64 yazma köprüsü gerçek doğru ve kübik Bézier vektörleri, delikler, dolgu kuralı ve kaynak görünümüyle çıktı üretiyor. Nesting sonuçları yeni sayfalara, CAD sonuçları kaynak katmana yazılıyor.
- Kaynak seçim ve belge kimliği tekrar doğrulanıyor. Yazılan vektörler CorelDRAW'dan yeniden okunuyor. Tek komut grubuyla Undo ve kısmi hata rollback'i yerel CorelDRAW'da sınandı.
- CorelDRAW VBA komut modülü, yerel GMS oluşturma ve yeniden yükleme, araç çubuğu ikonları ve manuel bağlama adımları eklendi.

- MaxRects Rectangle Nesting, gerçek levha konturuna göre kutu doğrulaması ve çoklu levha desteği eklendi.
- Multiply için istenen ve kapasiteye göre adetler, satır/sütun, ayrı boşluklar, dönüşümlü dizilim ve kaynak grup kimliği eklendi.
- Manuel düzenleme için doğrulanan taslaklar, taşıma, açı, hizalama, levha değişimi, konum kilidi ve Undo/Redo eklendi. Nesne ayarları yaklaşım toleransını, açıları, renk gruplarını, işleme durumunu ve sabit engelleri kapsıyor.

- Düzensiz ve delikli vektör levhalarda çoklu yerleşim, stok türü seçimi, adet ve levha sınırı eklendi.
- Onaylı yerleşim için sürümlü stok kaydı eklendi. Gerçek kesim bölgelerinden doğrulanmış artıklar üretiliyor, yeniden kullanılan veya eski ön izlemeler reddediliyor.
- Kavisli levhanın dış boşluğunu üretmek için kullanılan hesaplama çerçevesi, tek noktada birleşen geçersiz boşluk konturlarını önlüyor.

- Tek levhada çoklu başlangıç, turnuva seçimi ve sıralı çaprazlamalı genetik arama, yerel komşu araması ve izinli dönme optimizasyonu eklendi.
- Tek geçiş, süre, aday adedi ve birleşik bütçe modları eklendi. Dört paralel işçiye kadar değerlendirme, seed ile tekrarlanabilir adet araması ve iptalde en iyi doğrulanmış yerleşim destekleniyor.
- Döndürülmüş geometri, NFP ve IFP dışlama bölgeleri arama başına sınırlı önbelleklerde saklanıyor.

- Gerçek kontur tabanlı NFP ve IFP hesapları, konkav bölgeler ve delikler için konveks hücre toplamlarıyla eklendi.
- Tek levhada temel True Shape yerleştirme artık parça içi boşluk, kenar boşluğu, minimum mesafe, izinli dönüş ve takım yolunu birlikte denetliyor.
- Tam nokta ve çizgi sığmalarında poligon farkının kaybettiği adaylar sınır kesişimleri ve temas hizalarıyla doğrulayıcıya ulaştırılıyor.

- T-bone yön seçimi, teğet Fillet, ters kavisli Inverted Fillet ve simetrik, asimetrik veya açılı Chamfer eklendi.
- Lazer ve CNC kerf telafisi nominal parça, takım merkezi konturları ve süpürme zarfını ayrı taşıyor. Kaybolan, bölünen veya kesişen sınırlar raporlanıyor.
- Açık başlangıç/bitiş yolları gerçek çizgi veya kübik yay olarak üretiliyor. Kerf ile kullanıldığında bağlantı takım merkezi konturuna yapılıyor.
- Yerleşim doğrulaması farklı parçalara ait süpürme alanı çakışmalarını ve aynı parçada yinelenen kesim aralıklarını bildiriyor.

- Kapalı konturlarda gerçek teğet, delik rolü, malzeme tarafı ve seçili düğümleri kullanan köşe algılama eklendi.
- Dog-bone ve bağımsız Extend Nodes, kaynak Bézier segmentlerini yerel olarak kısaltıyor ve doğrulanmış kübik yayları aynı kesim konturuna bağlıyor.
- Nominal ve kesim sınırları ayrı döndürülüyor. Kısa kenar, yakın düğüm, minimum köprü ve güvenli olmayan topoloji atlama nedeni olarak raporlanıyor.
- Tekrarlı uygulama testi, seçili yöntemin filtresine bakılmaksızın korunmuş yay düğümlerinin raporlanmasını doğruluyor.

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
