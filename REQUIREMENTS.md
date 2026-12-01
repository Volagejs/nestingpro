# Gereksinimler ve referans analizi

[MASTER_PROMPT.md](MASTER_PROMPT.md) içindeki 55 bölüm ürünün kapsamını belirler. Bu belge her ekranın gözlemlenebilir davranışını kabul ölçütlerine bağlar. Genişletilmiş menüler, gerçek hesaplama sonuçları ve üretim toleransları için kaynak gereksinimler ayrıca geçerlidir.

## İncelenen ekranlar

| Görsel | Görünen ayrıntılar | Nesting Pro davranışı |
| --- | --- | --- |
| [Main](references/nesting-main.webp) | Solda gri ve kırmızı vektörler, boş ince kırmızı levha, altta 0 × 0 mm ve %0 kullanım. Sağda 150x300 krom, 1490 × 2990, sayfa boyutu kapalı, küçültme 0, kenar 10, mesafe 2,00, Allow Inside açık, 15 saniyelik süre araması, adet 1, renk ayrımı No, High, Auto, sağ-alt ve Bottom (best). Altta Show original, Apply, OK, Cancel. | Kenar boşluğu ve boyut küçültme ayrı uygulanır. Varsayılan kullanılabilir dikdörtgen 1470 × 2970 mm olur. Apply yeniden hesaplar, OK doğrulanmış sonucu uygular, Cancel çizimi değiştirmeden kapatır. |
| [Layout](references/nesting-layout.webp) | Deneysel eşik 0,99, tolerans 0,15, bounding box ve grup açık, legend kapalı, suffix boş. Container No, nesne merkezi, soldan sağa, bloklar arası 100, son dönüş No, mm. | Deneysel tolerans gerçek çakışmayı kabul ettiremez. Çerçeve yardımcı geometri, istatistik gerçek hesaplama ve blok sırası gerçek yerleşim koordinatlarıdır. |
| [Nesne menüsü](references/nesting-context-menu.webp) | Kaynak parça kümesi solda, boş standart levha altında, kıvrımlı kesikli sınır sağda. Menüde işaretli Process shape, Approximation, Fix angle, Use shape as container, This color. Son üçgenler alt menüleri işaret eder. | Nesne ayarı genel ayarı ezer. Container olarak işaretlenen vektör parça listesinden çıkar. Renkte toplu işlem ve sabit engel ile hariç tutma ayrı davranışlardır. |
| [Container](references/nesting-container.webp) | Kalın siyah gerçek sınır ince kırmızı levha zarfıyla birlikte gösteriliyor. Sağ alt tarafta içe kıvrılan oyuk var. Sağda ikinci boş standart levha var. Kaynak şekiller üstte ve kullanım değerleri sıfır. | Parça, gerçek dış sınırın dışında veya oyukta konumlanamaz. Delikli container, gerçek malzeme bölgesini temsil eder. Görüntü boş ön izlemeyi gösterir. |
| [Çoklu levha](references/nesting-multisheet.webp) | Sunulan container görseliyle aynı görünüm. Sheet 1 ve Sheet 2 yan yana, iki ayrı boş istatistik satırı; ilk levhada kalın siyah düzensiz sınır. | Her levha ayrı kimlik ve istatistik taşır. Yerleşen, sığmayan ve hariç tutulan adetler kaynak toplamını korur. Görselden taşma politikasının sonucu çıkarılamaz. |
| [CorelDRAW araç çubuğu](references/coreldraw-toolbar.png) | CorelDRAW 2021 64-bit başlık çubuğu, santimetre göstergeleri ve ana eklenti açılır menüsünde Nesting, Rectangle nesting, Multiply. | Özgün Nesting Pro komutları etkin belge ve seçimle çağrılır. CorelDRAW birimleri mm'ye dönüştürülür; daha yeni sürümler ayrı doğrulanır. |
| [CAD Tools](references/cad-tools.webp) | Dog-bone inner corners yöntemi, Kerf compensation ve Fillet sekmeleri, dikdörtgen boşluğun dört köşesinde dışa kavis. Size 2,750, Min. angle 5,00, Extend nodes açık, Leave original kapalı, mm, Apply ve OK. | Radius, Diameter veya Tool Diameter açıkça seçilir. Extend Nodes yerel segmentleri değiştirir. Tolerans, açılar, etkilenen düğümler ve atlanan köşeler ön izlemede ölçülebilir. |
| [Node Extension çıktısı](references/node-extension-result.webp) | Yatay ve düşey çizgi arasındaki sol üst köşede nominal zarfın yukarısına ve soluna taşan tek küçük yay. Yatay ve düşey bölümler yayla kesintisiz birleşiyor. Ölçek veya ölçü etiketi yok. | Gerçek kesim konturuna bağlı yerel yay gerekir. CAD/SVG ölçüm örneği gelene kadar 2,750 değerinin çap veya yarıçap olduğu belirlenemez. |

## İşlevsel kabul grupları

| Master bölümü | Gereksinim grubu | Kabul ölçütü |
| --- | --- | --- |
| 2–6, 43, 48–49 | Windows, COM, VBA/GMS, araç çubuğu ve dağıtım | Corel 2026 x64'te doğru belge ve şekiller, çevrimdışı çalışma, tek Undo, kurulum/kaldırma ve korunan makro güvenliği. |
| 7–14, 37–38, 45 | Gerçek kontur nesting, arama, artık levha ve ön izleme | Çakışma, sınır, mesafe ve yön doğrulaması. Açık oyuk ile kapalı delik ayrımı, çoklu levha sayım korunumu ve en iyi doğrulanmış aday. |
| 15–16, 40 | Rectangle Nesting ve Multiply | Bağımsız giriş noktaları, gerçek container sınırı denetimi ve yalnızca onayla kopya oluşturma. |
| 17–22, 46 | Smart Divide ve onarım | A/B/O/8 ve iç içe adalar, orijinal segmentler, doğrulanmış karakter eşlemesi, onaylı onarım, belge içi Undo. |
| 23–35, 39, 47 | CAD Tools ve takım yolları | Bağımsız köşe yöntemleri, seçili düğüm, açık ölçü birimi, yerel kesim geometrisi ve tekrar uygulama güvenliği. |
| 9–10, 12–13, 22, 35–40 | WPF, preset, yerelleştirme ve manuel düzenleme | Türkçe/İngilizce, klavye ve DPI, geçersiz sürükleme ön izlemesi, JSON preset yaşam döngüsü ve tutarlı Apply/OK/Cancel/Stop. |
| 41–47, 50–55 | Ortak model, doğrulama, performans ve teslimat | Sonuçlar gerçek geometriyle doğrulanır. Testler ve benchmark çıktıları ölçümle raporlanır. Üretim kabulü için 53. bölüm uygulanır. |
