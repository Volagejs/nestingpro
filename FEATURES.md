# Özellik matrisi

Sağ panelden veya araç çubuğundan tekrarlanan Smart Divide tıklamaları, ilk işlem tamamlanana kadar yeni bir ayırma başlatmaz.

Tek tıklamalı Smart Divide, karma seçimde ayrılabilen çizimleri işler ve ayrılması mümkün olmayan seçili nesneleri yerinde korur.

Smart Divide, sorunlu konturların bulunduğu bir eğride birbirinden bağımsız bölgeleri ayırabilir. Bağlantısız ve çerçeveye sığan tek stilli paragraf metinlerini de destekler.

CorelDRAW içinde sabitlenebilen Nesting Pro panelinde Smart Divide, iki dizilim modu, Çoğalt, CAD ve geometri kontrolü bulunur.

CorelDRAW seçiminde tek levhaya sığan doğrulanmış hızlı yerleşimi Tamam ile uygulayabilirsiniz. Kontura göre iyileştir seçili parçaların gerçek konturlarını kullanır.

2026 köprüsü ve VBA sürüm denetimi v27 için uygulandı. Aşağıdaki geçmiş CorelDRAW test kayıtları 2021 ortamına aittir. 27.0.0.121 kabul sonuçları TESTING.md içinde.

**Planned** sırada, **In Progress** kısmi, **Implemented** kod mevcut, **Tested** ilgili doğrulama çalıştırıldı, **Blocked** belirtilen dış koşul gerekli.

| Özellik | Master | Durum | Doğrulama kapsamı |
| --- | --- | --- | --- |
| Ekran analizi, teknik kaynaklar ve mimari | 1–4, 51–52 | Implemented | Sekiz görsel ve bağlantı sonuçları kayıtlı. |
| .NET solution, modeller ve xUnit | 3–4, 41, 52 | Tested | Kilitli restore, Release build ve yerel otomatik testler. |
| Windows CI iş akışı | 52 | Tested | GitHub main dalındaki Windows derleme ve xUnit akışı çalıştırıldı. |
| Birim ve levha net ölçüsü | 9–10, 38 | Tested | mm, cm, m, inch ve ayrı marjlar. |
| Orijinal çizgi/Bézier ve adaptif yaklaşım | 6, 18, 29, 41 | Tested | Kiriş yaklaşımı, hata sınırı, iptal ve özgün eğriler. |
| Poligon Boolean, offset, alan ve konum | 7, 18, 34 | Tested | Clipper2, Even-Odd/Non-Zero. |
| Kontur topolojisi, uzamsal indeks ve temel doğrulama | 18–19, 42 | Tested | Kapanış, düğüm, tekrar, alan, temas, kesişim, winding ve yakın eğri sınırları. |
| Üretim geometri ve yerleşim doğrulaması | 42 | Tested | Yerel API çakışma, malzeme/levha boşlukları, kenar ve parça mesafesi, kimlik/adet, dönüş/yön, özgün segmentler ve açık takım yolu denetimi yapıyor. Gelecek yerleştirme motoru bu API'yi kullanacak. |
| Smart Divide Physical Part Mode | 17–22, 46 | Tested | Bağımsız ayırıcı, özgün segmentler ve iç boşluklar. |
| Smart Divide Character Preserve | 20–22, 46 | Tested | Geçici yerel kopyada karakter eşlemesi, Ö ve ÖA, manuel kontur ilişkileri. Karmaşık ve eşleşmeyen metinler elle ilişkilendirme gerektiriyor. |
| Smart Divide Repair Broken Curves | 21–22, 46 | Tested | Adaylar, açık eşleştirme onayı, renk/katman uyarıları ve tek Undo. Grup sınırları korunuyor. |
| Smart Divide Quick, Advanced ve Analyze Only | 21–22, 46 | Tested | SVG ve WPF vektör ön izlemesi, fiziksel/karakter/onarım ayarları, kontur ilişkileri, onay ve iptal. WPF örneği sınandı. |
| CorelDRAW 2021 okuma prototipi | 6, 43, 48 | Tested | Gerçek CorelDRAW'da STA seçim, sayfa, dikdörtgen, elips, birleşik ve açık eğri, cm ve inch. Polygon Shape için yerel örnek testi bekliyor. |
| CorelDRAW kaynak kimliği, stil, gruplar ve metin | 6, 43, 48 | Tested | Smart Divide için etkin belge denetimi, kaynak kontur karşılaştırma, doğal grup ve uygun sanatsal metin. Genel geometri bağdaştırıcısı ileriki aşamada. |
| Smart Divide Undo ve rollback | 43, 46, 48 | Tested | Kontrollü ara hata, eski ön izlemenin reddi ve tek adımda geri alma. |
| CorelDRAW belge yazma, tek Undo ve rollback | 43, 48 | Tested | CorelDRAW 2021'de gerçek çizgi ve Bézier, delik, renk, katman, grup kopyası, CAD, özel levha, eski kaynak kontrolü ve kontrollü hata. |
| VBA ve GMS | 5, 48–49 | Tested | VBA kaynak modülü CorelDRAW 2021'de yeni GMS'ye aktarıldı, dosya yeniden yüklenip makrolar listelendi. |
| Nesting Pro araç çubuğu | 5, 48–49 | Tested | CorelDRAW 2021'de sekiz ana düğme fareyle tıklandı. Beş WPF aracı, Quick Extend Nodes, Geometry Validation ve Settings doğrulandı. Özgün ikonlar elle atanabilir. |
| True Shape NFP/IFP ve temel yerleştirme | 7–9, 45 | Tested | Tek levhada gerçek kontur, delikler, konkav girinti, tam sığma, minimum mesafe, kenar boşluğu ve nihai doğrulama. |
| Açılı yerleştirme ve malzeme yönü | 9, 45 | Tested | Belirtilen açılar, gerçek dönüş merkezi, 90° ve 180° denemeleri, malzeme yönü filtresi. |
| Nesting optimizasyonu ve gelişmiş arama | 8–9, 45 | Tested | Tek levhada çoklu başlangıç, genetik ve yerel arama, izinli dönüşler, uzunluk ve alan hedefleri, paralel ve seed ile tekrarlanabilir adet araması. |
| Arama bütçesi ve önbellek | 7–9, 41, 45 | Tested | Süre, adet, ikisinin birlikte kullanımı ve iptalde tamamlanan en iyi aday. Dönmüş geometri, NFP ve IFP önbellekleri. |
| Düzensiz ve delikli tek levha | 10–14, 45 | Tested | Gerçek eğri sınırları, delikler ve ayrık dolu bölgeler geometri API'sinde. |
| Çoklu levha, container ve artık stok | 10–14, 45 | Tested | CorelDRAW seçiminden levha sınırı, delikler ve çoklu levha uygulanabilir. WPF ön izlemesi stok ölçülerini gösterir. Kalıcı JSON stok kaydı ve artık onayı yönetilen API'dedir. |
| Rectangle Nesting | 15, 45 | Tested | MaxRects, iki yerleştirme ölçütü, dönüş, takım zarfı, boşluk, özel levha ve çoklu stok. |
| Multiply | 16, 45 | Tested | Yönetilen ön izleme, grup ve parça kopyaları, istenen ve kapasiteye göre adet, satır/sütun, ayrı boşluklar, dönüşümlü dizilim. |
| Manuel yerleşim, kilit ve nesne ayarları | 12–13, 45 | Tested | WPF'de sürükleme, ok tuşuyla hassas taşıma, sayısal X/Y, dönüş, kullanılan levhalar arasında taşıma, levhaya hizalama, kilit ve Undo/Redo. Nesne bazlı malzeme ve sabit engel ayarları yönetilen API'dedir. |
| Köşe algılama ve seçili düğüm | 23–30, 47 | Tested | Bézier teğeti, malzeme tarafı, kontur hiyerarşisi ve açı filtresi. |
| Dog-bone Inner/Outer ve Extend Nodes | 23–30, 47 | Tested | Bağımsız vektör motoru, boyut türleri, yerel yay, minimum köprü ve tekrar koruması. CorelDRAW yazma ve arayüz bağlantısı bekliyor. |
| T-bone | 31, 47 | Tested | İlk/ikinci, kısa/uzun, otomatik ve elle hizalanmış yönler. Kapalı kontur ve yeniden uygulama denetimi. |
| Fillet, Inverted Fillet ve Chamfer | 32, 47 | Tested | Teğet yuvarlatma, ters kavis, mesafeli ve açılı pah, seçili düğüm, izinli yarıçap azaltma. |
| Kerf Compensation | 34, 47 | Tested | Lazer/CNC ölçüleri, iç/dış/merkez/otomatik telafi, dar delik/topoloji uyarıları ve takım süpürme zarfı. |
| Start/End Node Extension | 33, 47 | Tested | Açık teğet, düz ve dairesel yollar. Nominal veya kerf takım merkezi bağlantısı, levha ve parça boşluğu doğrulaması. |
| CAD Tools CorelDRAW yazma ve WPF | 28, 35, 47–48 | Implemented | CAD araçları WPF vektör ön izlemesine bağlandı. Kaynak vektörler korunur. Pah yazma Aşama 10'da yerel CorelDRAW'da ve WPF örneği bu aşamada sınandı. |
| Referans CAD Size parametresini kalibre etme | 27, 39 | Blocked | Ölçekli, öncesi ve sonrası CDR ya da SVG örneği gerekli. |
| WPF, preset, canlı ön izleme, TR/EN | 9–10, 22, 35–39 | Tested | Çözümün beş aracı, vektör, cetvel, zoom/pan, JSON ve son ayarlar. Yerel WPF örnek testinde tema, dil, erişilebilir adlar ve DPI render doğrulandı. |
| Ortak hazırlık ve nihai yazım | 40–41 | Tested | Onaylı kontur onarımı, fiziksel ayırma, karakter koruma, seçmeli köşe işleme, başlangıç/bitiş uzatması ve kerf üç yerleşim aracına bağlı. Geçersiz parçalar isteğe bağlı atlanır ve kısmi çıktı ayrıca onaylanır. CorelDRAW yazımı gerçek konturları, takım yollarını ve tek Undo'yu doğrular. |
| WPF stok istatistikleri | 37 | Tested | Toplam ve kullanılabilir alan, delikler düşüldükten sonraki net parça alanı, yerleşim zarfı, kesim uzunluğu, kullanım oranları, kullanılabilir artık ve fire tahmini. Son iki değer doğrulanmış stok artığı hesabı mevcutsa gösterilir. |
| Büyük çizim benchmark ve regresyonları | 44–47 | Tested | Rectangle ve True Shape 2.000, Smart Divide 10.000, CAD 2.000 girdiye kadar ölçüldü. 1.024 karmaşık parça doğrulaması, 10.000 kontur testi ve benchmark smoke CI kapsamındadır. |
| CorelDRAW 2021 yerel kabul | 48 | Tested | Geçici belgelerde Türkçe ölçü, dönme merkezi, Apply/Cancel, tek Undo, geri okuma, kapalı ve değişen kaynak, WPF belge akışı, GMS ve sekiz ana araç çubuğu düğmesi sınandı. Uygulama kapanışı ve ikinci oturum ayrı kabul maddeleridir. |
| Windows x64 MSI | 49, 53–54 | Tested | Windows 11 x64'te kullanıcı bazlı kurulum, yükseltme ve kaldırma sınandı. CorelDRAW 2021 ve VBA algılandığında GMS kurulur. Presetler ve mevcut makrolar korunur. Windows 10 x64 kabulü bekliyor. |

Başlatıcı seçim bağlamı taşıdığında köprü çalışan CorelDRAW oturumunu arar. İki gerçek oturumla kabul bekleniyor.
