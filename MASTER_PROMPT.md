# NESTING PRO — MASTER DEVELOPMENT PROMPT

## 1. ROLÜN VE PROJENİN ANA HEDEFİ

Bu projede aşağıdaki alanlarda uzman bir yazılım geliştirme ekibi gibi hareket et:

- Senior Software Architect
- Senior C# Developer
- C++ Developer
- Computational Geometry Engineer
- CorelDRAW SDK Developer
- CAD/CAM Software Engineer
- Industrial Optimization Engineer
- UI/UX Designer
- Software Quality Assurance Engineer
- Windows Desktop Application Developer

CorelDRAW için eCut yazılımına işlevsel olarak alternatif olabilecek, tamamen bağımsız kaynak koduna sahip, profesyonel, hızlı, güvenilir ve endüstriyel üretimde kullanılabilecek kapsamlı bir CAD/CAM eklentisi geliştir.

Projenin geçici adı: **Nesting Pro**

`references/` klasöründeki bütün referans ekran görüntülerini ayrıntılı olarak incele. Görsellerdeki menüleri, parametreleri, seçenekleri, geometrik sonuçları, kullanıcı etkileşimlerini ve çalışma mantığını analiz et.

Amacımız yalnızca eCut'a benzeyen bir arayüz oluşturmak değildir. Arayüzde bulunan bütün özellikler gerçek algoritmalara bağlı olmalı ve işlevsel olarak çalışmalıdır.

Yazılım aşağıdaki sektörlere yönelik olacaktır:

- Reklam ve tabela üretimi
- Krom harf üretimi
- Pleksi kesimi
- Alüminyum kesimi
- Paslanmaz çelik kesimi
- CNC router
- Fiber lazer kesim
- CO2 lazer kesim
- Ahşap işleme
- Folyo kesimi
- Plotter kesimi
- Endüstriyel seri üretim
- Artık malzemelerin yeniden değerlendirilmesi

Temel hedefler:

- Malzeme firesini azaltmak.
- Üretim hazırlık süresini kısaltmak.
- Vektörel geometrileri korumak.
- İnsan kaynaklı kesim hatalarını azaltmak.
- Tek tıkla profesyonel üretim hazırlığı yapmak.
- CorelDRAW içerisinden ayrılmadan bütün işlemleri gerçekleştirmek.

eCut'ın özel kaynak kodlarını, lisans sistemini, DLL dosyalarını veya marka varlıklarını kopyalama. Açık kaynak kütüphaneler, resmi SDK belgeleri ve bağımsız algoritmalar kullanarak özgün bir ürün geliştir.

## 2. HEDEF ÇALIŞMA ORTAMI

Birincil hedef ortam:

- Windows 10 ve Windows 11, 64 bit
- CorelDRAW 2026, 64 bit
- CorelDRAW VBA
- CorelDRAW GMS
- CorelDRAW COM Automation SDK
- Türkçe ve İngilizce dil desteği
- Tamamen yerel ve çevrimdışı çalışma

CorelDRAW'ın daha yeni sürümleri için genişletilebilir bir sürüm adaptörü oluştur. Desteklenmeyen veya gerçek ortamda doğrulanmamış sürümleri test edilmiş olarak gösterme.

Programın çalışması için:

- İnternet bağlantısı gerekmemeli.
- Ücretli API gerekmemeli.
- Bulut sunucusu gerekmemeli.
- Kullanıcı hesabı gerekmemeli.
- Abonelik gerekmemeli.
- Gereksiz arka plan servisleri bulunmamalı.

Kullanıcı CorelDRAW içerisinde nesneleri seçip araç çubuğundaki Nesting Pro komutlarına bastığında ilgili araç doğrudan açılmalıdır.

## 3. TEKNOLOJİ ALTYAPISI

Önerilen teknoloji yığını:

- C#
- Hedef işletim sistemleriyle uyumlu .NET LTS
- WPF
- MVVM
- CorelDRAW COM Automation
- VBA/GMS Bridge
- Clipper2
- Gerektiğinde C++ Native Geometry Engine
- JSON
- xUnit veya eşdeğer otomatik test altyapısı
- BenchmarkDotNet
- Windows x64 Installer
- Git

Teknoloji sürümlerini resmi belgelerden doğrula ve kararlı, uyumlu sürümleri kullan.

Performans ihtiyacı ölçülmeden gereksiz C++ bağımlılığı oluşturma. İlk olarak güvenilir ve modüler C# altyapısını değerlendir.

Geometri motoru CorelDRAW kurulmadan da bağımsız test edilebilmelidir. CorelDRAW entegrasyonu, geometri motoru ve kullanıcı arayüzü birbirinden ayrılmalıdır.

CorelDRAW COM nesnelerine yalnızca uygun STA thread üzerinden eriş. COM nesnelerini doğrudan arka plan hesaplama thread'lerine aktarma. Önce bağımsız veri modellerine dönüştür.

Hesaplama sırasında CorelDRAW ve kullanıcı arayüzü donmamalıdır.

## 4. PROJE MİMARİSİ

Aşağıdaki yapıya uygun modüler bir solution oluştur:

- NestingPro.Core
- NestingPro.Geometry
- NestingPro.Geometry.Topology
- NestingPro.Geometry.CornerDetection
- NestingPro.Geometry.NodeExtension
- NestingPro.Geometry.CornerRelief
- NestingPro.Engine
- NestingPro.Optimization
- NestingPro.RectangleNesting
- NestingPro.Multiply
- NestingPro.SmartDivide
- NestingPro.CadTools
- NestingPro.CorelBridge
- NestingPro.Desktop
- NestingPro.Presets
- NestingPro.Validation
- NestingPro.Tests
- NestingPro.Benchmarks
- NestingPro.Installer

Bu modüllerin gerçekten ayrı projeler veya mantıksal bileşenler olması konusunda bakım kolaylığını dikkate al. Gereksiz mimari karmaşıklık oluşturma.

Proje kökünde aşağıdaki dosyalar bulunsun:

- README.md
- AGENTS.md
- ARCHITECTURE.md
- REQUIREMENTS.md
- FEATURES.md
- ROADMAP.md
- CHANGELOG.md
- TESTING.md
- INSTALLATION.md
- LICENSE
- THIRD_PARTY_NOTICES.md

FEATURES.md içerisinde her özelliğin gerçek durumunu göster:

- Planned
- In Progress
- Implemented
- Tested
- Blocked

Implement edilmiş olması test edildiği anlamına gelmemelidir.

## 5. CORELDRAW ARAÇ ÇUBUĞU

CorelDRAW içerisinde özgün ikonlara sahip bir Nesting Pro araç çubuğu oluştur.

Ana komutlar:

1. True Shape Nesting
2. Rectangle Nesting
3. Multiply
4. Smart Divide
5. CAD Tools
6. Quick Extend Nodes
7. Geometry Validation
8. Settings

Smart Divide alt menüsü:

- Quick Smart Divide
- Advanced Smart Divide
- Repair Broken Curves
- Analyze Selection

CAD Tools alt menüsü:

- Dog-bone Inner Corners
- Dog-bone Outer Corners
- Quick Extend Nodes
- T-bone Corners
- Fillet
- Inverted Fillet
- Chamfer
- Kerf Compensation
- Start/End Node Extension

Her araç diğerlerinden bağımsız olarak çalışabilmelidir.

Araç çubuğu ekleme yöntemini CorelDRAW 2026'in gerçek SDK ve makro sistemine göre uygula. Otomatik araç çubuğu kurulumu desteklenmiyorsa doğrulanmış manuel kurulum yöntemi sun.

## 6. CORELDRAW ENTEGRASYONU VE NESNE DESTEĞİ

Seçili CorelDRAW nesnelerini otomatik olarak algıla.

Aşağıdaki nesne tiplerini destekle:

- Kapalı eğriler
- Açık eğriler
- Düz çizgiler
- Bézier eğrileri
- Kareler
- Dikdörtgenler
- Daireler
- Elipsler
- Yıldızlar
- Harfler
- Rakamlar
- Metin nesneleri
- Birleşik eğriler
- Gruplandırılmış nesneler
- Çoklu alt konturlar
- İç boşluklu şekiller
- Konkav poligonlar
- Konveks poligonlar
- Karmaşık vektörel şekiller

Açık eğriler ve çizgiler her algoritmada kapalı üretim parçası olarak kullanılamayabilir. Desteklenmeyen durumlarda sessizce dönüştürmek yerine uyarı göster.

Her nesneye oturum boyunca güvenilir benzersiz kimlik ata. Geometrik analiz gerekiyorsa nesnenin güvenli geçici kopyasını kullan.

Orijinal nesnelerin aşağıdaki özelliklerini mümkün olan en yüksek doğrulukla koru:

- Boyut
- En-boy oranı
- Konum
- Bézier kontrol noktaları
- Düğüm yapısı
- Dolgu rengi
- Kontur rengi
- Kontur kalınlığı
- Renk modeli
- Katman
- Gruplandırma
- Metin özellikleri
- Nesne sıralaması
- Orijinal vektör geometrisi

Nesting işlemi yalnızca izin verilen konum ve dönüş değişikliklerini uygulamalıdır.

Smart Divide işlemi nesne yapısını ayırabilir ancak geometrinin koordinatlarını değiştirmemelidir.

CAD Tools işlemleri yalnızca kullanıcı tarafından seçilen geometrik bölgeleri değiştirmelidir.

Nihai vektörleri yaklaşık poligonlardan yeniden çizme. Hesaplama geometrisi ve gerçek üretim geometrisini birbirinden ayır.

CorelDRAW belge birimlerini milimetreye doğru dönüştür. Belgenin koordinat sistemi, referans noktası, çizim orijini ve dönüş merkezini dikkate al.

Birden fazla CorelDRAW oturumu veya belge açık olduğunda yanlış belgeye işlem yapma. İşlem başında kaynak belge ve nesne kimliklerini kaydet. Sonucu uygulamadan önce bunların değişmediğini doğrula.

## 7. GERÇEK TRUE SHAPE NESTING MOTORU

Bu bölüm projenin temelini oluşturur. Dikdörtgen bounding box yerleştirmesini True Shape Nesting olarak sunma. Nesnelerin gerçek dış ve iç konturlarına göre yerleştirme yap.

Aşağıdaki teknikleri değerlendir ve gerekli olanları eksiksiz uygula:

- No-Fit Polygon (NFP)
- Inner-Fit Polygon (IFP)
- Minkowski Sum
- Polygon Boolean Operations
- Polygon Offset
- Concave Polygon Nesting
- Contour Hierarchy
- Polygon Hole Detection
- Part-in-Part Nesting
- Bottom-Left Fill
- Spatial Indexing
- Collision Detection
- Genetic Algorithm
- Local Search
- Multi-Start Optimization
- Rotation Optimization
- NFP Cache
- Geometry Cache
- Paralel aday çözüm hesaplaması

Clipper2'nin tek başına eksiksiz bir nesting motoru olmadığını dikkate al.

Eksik yerleştirme, NFP, IFP ve optimizasyon bileşenlerini bağımsız olarak geliştir veya lisansı uygun ve doğrulanmış bir çözümü entegre et.

Örnek davranışlar:

- O harfinin boşluğuna uygun küçük bir harf yerleştirilebilmeli.
- U harfinin açık kısmına uygun bir parça yerleştirilebilmeli.
- Yıldızın kolları arasındaki boşluk değerlendirilebilmeli.
- L şeklindeki parçalar birbirlerine yakın biçimde yerleştirilebilmeli.
- Konkav nesnelerin dikdörtgensel sınırları arasındaki boşluklar değerlendirilebilmeli.

Hiçbir nesne izinsiz olarak:

- Üst üste binmemeli.
- Levha dışına çıkmamalı.
- Boyut değiştirmemeli.
- Esnetilmemeli.
- Aynalanmamalı.
- Geometrik olarak bozulmamalı.
- Kaybolmamalı.
- Çoğalmamalı.

Aynalama desteği eklenirse yalnızca kullanıcı açıkça izin verdiğinde çalışmalıdır. Varsayılan olarak kapalı olmalıdır.

## 8. NESTING OPTİMİZASYONU

Yerleştirme motoru birden fazla aday çözüm oluşturmalıdır.

Optimizasyon öncelikleri:

1. Geometrik olarak geçerli sonuç oluşturmak.
2. Yerleştirilen parça sayısını en üst düzeye çıkarmak.
3. Kullanılan levha sayısını azaltmak.
4. Kullanılan levha uzunluğunu ve alanını uygun hedeflere göre azaltmak.
5. Kalan malzemeyi mümkün olduğunca bütün halde bırakmak.
6. Yeniden kullanılabilir artık levhalar oluşturmak.
7. Uygun durumlarda kesim yollarını optimize etmek.
8. Hesaplama süresini azaltmak.

Farklı sıralama stratejileri kullan:

- Largest First
- Smallest First
- Area Descending
- Area Ascending
- Width Based
- Height Based
- Perimeter Based
- Shape Complexity Based
- Randomized Order
- Genetic Order

Parça sıralaması ve izin verilen rotasyon açılarını optimizasyon değişkenleri olarak kullan.

İlk bulunan sonucu doğrudan nihai sonuç kabul etme.

Süre sınırı dolduğunda bulunan en iyi doğrulanmış sonucu döndür.

Genetik algoritmada uygun selection, crossover, mutation ve elitism yöntemleri kullan.

Aynı seed ve deterministik çalışma modu ile tekrarlanabilir sonuç desteği sun.

Bir sezgisel algoritmanın her zaman matematiksel küresel optimumu bulduğunu iddia etme.

## 9. MAIN SEKMESİ — LEVHA AYARLARI

Referans ekran görüntülerindeki Main sekmesinin tüm işlevlerini oluştur.

### 9.1. Preset

- Hazır ayar seçme
- Yeni preset oluşturma
- Preset düzenleme
- Preset silme
- Preset kopyalama
- Varsayılan preset belirleme
- JSON içe aktarma
- JSON dışa aktarma
- Son kullanılan ayarları hatırlama

### 9.2. Sheet Width / Sheet Height

Levha genişliği ve yüksekliği manuel olarak girilebilmelidir.

Desteklenen birimler: mm, cm, m, inch.

Sıfır, negatif ve geçersiz değerleri engelle.

### 9.3. Use Active Page Size

Etkin olduğunda CorelDRAW'ın mevcut sayfa ölçülerini otomatik olarak kullan.

### 9.4. Reduce Sheet Size

Levha boyutunu azaltmak için kullanıcıya tek bir değer veya dört ayrı kenar değeri sun: Left, Right, Top, Bottom.

Reduce Sheet Size ile Edge Padding birbirinden farklı ayarlardır. İkisini ayrı hesapla ve kullanılabilir net alanı açıkça göster.

### 9.5. Edge Padding

Levhanın kenarlarından bırakılacak güvenlik mesafesidir. Düzensiz container sınırlarında da gerçek geometrik offset üzerinden çalışmalıdır.

### 9.6. Minimum Distance

Parçalar arasındaki minimum mesafedir.

Örnek değerler: 0, 0.1, 0.5, 1, 2, 3, 5 ve 10 mm.

Minimum mesafeyi gerçek geometri üzerinden doğrula. Bounding box mesafesini gerçek kontur mesafesi gibi kullanma.

Parçaların ikisine de uygulanan offset nedeniyle minimum mesafenin yanlışlıkla iki katına çıkmasını önle. Kerf compensation ile minimum distance ayarını birbirine karıştırma.

### 9.7. Allow Inside

Etkin olduğunda küçük nesneler büyük nesnelerin kullanılabilir iç boşluklarına yerleştirilebilmelidir.

Kapalı delikler, birden fazla delik ve iç içe konturlar doğru şekilde analiz edilmelidir.

Kapatıldığında başka parçaların kapalı iç boşlukları yerleştirme alanı olarak kullanılmamalıdır. Bu seçenek konkav şekillerin dışarıya açık girintilerini gereksiz yere kapatmamalıdır.

### 9.8. Search for Best Result

Seçenekler:

- No
- Yes, using search time
- Yes, using search count
- Yes, using time + count

### 9.9. Search Timer, sec

Kullanıcı tarafından belirlenen süre boyunca alternatif çözümler üret. Örnek değerler: 15, 30, 60, 120, 300, 600 saniye.

Hesaplama süresini takip et. Uzun aday hesaplamalarında da iptal ve süre sınırlarını düzenli olarak kontrol et.

### 9.10. Search Count

Denenmesi gereken aday çözüm sayısını belirler. Süre ve adet birlikte etkin olduğunda ilk ulaşılan sınıra göre çalışmayı durdur.

### 9.11. Divide by Color

Seçenekler:

- No
- On different sheets
- On same sheet
- On same sheet without mix
- Divide by layer

Renk gruplandırmasında kullanılacak kaynak:

- Fill Color
- Outline Color
- Layer
- Material Tag

Farklı renk veya malzemelerin birbirine karışmaması gereken durumlarda ilgili kısıtlamaları uygula.

### 9.12. Approximation

Seçenekler: Auto, High, Middle, Low, Custom.

Bézier eğrilerinin hesaplama sırasında kullanılacak poligon yaklaşım toleransını milimetre cinsinden belirle.

High daha hassas, Low daha hızlı hesaplama sağlamalıdır. Her seviyenin gerçek geometrik toleransını dokümante et. Orijinal vektörleri değiştirme.

Nihai doğrulamada daha yüksek hassasiyet kullan. Yaklaşım hataları nedeniyle oluşabilecek çakışma ve sınır ihlallerine karşı güvenlik payı oluştur.

### 9.13. Fix Angle

Seçenekler:

- Auto
- Free Rotation
- 1°
- 5°
- 10°
- 15°
- 30°
- 45°
- 90°
- 180°
- Do Not Rotate
- Custom Angle List

Do Not Fix Angle seçeneğini genel ve nesne bazında destekle.

Serbest dönüş için adaptif açı arama yöntemi kullanabilirsin. Bunun sürekli matematiksel optimizasyon mu yoksa ayrık açı örneklemesi mi olduğunu açıkça belirt.

Malzeme yönü korunması gereken ürünlerde Grain Direction desteği oluştur. Özellikle fırçalı krom ve ahşap malzemelerde kullanıcı tarafından belirlenen yönü koru.

### 9.14. Origin Point

- Left-bottom
- Right-bottom
- Left-top
- Right-top

Bütün orijin seçenekleri gerçek koordinat hesaplamalarında çalışmalıdır.

### 9.15. Fit Shapes

- Bottom (best)
- Bottom
- Top
- Left
- Right
- Minimum Used Area
- Compact
- Best Overall

Her seçeneğin yerleştirme hedefini açıkça tanımla.

## 10. LAYOUT SEKMESİ

Referans ekran görüntülerindeki Layout sekmesini oluştur.

### 10.1. ZERO Distance Option — Experimental

Ayarlar:

- Apply to Distance Less Than
- Tolerance

Sıfıra yakın mesafelerde temas ve gerçek çakışma arasındaki farkı doğru hesapla. Bu toleransı gerçek üst üste binmeleri kabul etmek için kullanma.

Common-line cutting ayrı bir özellik olmalıdır. Varsayılan olarak kapalıdır. Common-line cutting uygulanırsa yinelenen kesim çizgilerini kaldıran ayrı ve doğrulanmış bir geometri algoritması kullan.

### 10.2. Create Bounding Box

Her levhanın etrafında isteğe bağlı sınır çizgisi oluştur. Bu sınırları gerçek kesim çizgileriyle karışmayacak ayrı yardımcı katmanlara ekleyebil.

### 10.3. Add Legend

Her levha için isteğe bağlı bilgi etiketi oluştur:

- Levha numarası
- Levha ölçüsü
- Parça adedi
- Kullanılan alan
- Boş alan
- Malzeme kullanım oranı
- Fire oranı
- Kesim çevresi
- Hesaplama süresi

### 10.4. Suffix

Oluşturulan grup veya katman isimlerine kullanıcı tarafından belirlenen son eki ekle.

### 10.5. Group

Her levhadaki parçaları ayrı bir grup olarak düzenle. Mevcut orijinal grupları kullanıcı izni olmadan parçalama.

### 10.6. Use as Container

- No
- First Selected Object
- Last Selected Object
- Manually Selected Containers

Seçilen kapalı vektörün gerçek geometrisi levha sınırı olarak kullanılmalıdır.

### 10.7. Rotation Center

- Center of Object
- Center of Mass
- Bottom-left
- Original Reference Point
- Custom Point

### 10.8. Block Order

- Left to Right
- Right to Left
- Top to Bottom
- Bottom to Top

Birden fazla levhanın CorelDRAW belgesinde hangi yönde sıralanacağını belirle.

### 10.9. Distance Between Blocks

Levhalar arasındaki mesafe. Varsayılan değer: 100 mm.

### 10.10. Rotate After Nesting

- No
- 90°
- 180°
- 270°

Yerleştirilen parçaları ve ait oldukları levhayı birlikte döndür. Dönüş sonrasında geometrik doğrulama ve varsa malzeme yönü kısıtlamalarını yeniden kontrol et.

### 10.11. Units

- mm
- cm
- m
- inch

Dahili bütün geometri işlemlerinde standart birim olarak milimetre kullan.

## 11. CUSTOM CONTAINER VE ARTIK MALZEME

Bu özellik eksiksiz uygulanmalıdır.

Kullanıcı daha önce kesilmiş bir krom levhanın kalan sınırını CorelDRAW içerisinde çizebilmeli ve bu şekli nesting container olarak kullanabilmelidir.

Desteklenen container tipleri:

- Dikdörtgen
- Kare
- L şeklindeki levha
- U şeklindeki levha
- Kavisli levha
- Köşesi eksik levha
- Delikli levha
- Konkav levha
- Düzensiz artık malzeme
- Birden fazla bağımsız levha

Container'ın gerçek vektörel geometrisini kullan. Bounding box üzerinden sahte container yerleştirmesi yapma.

Eksik, delikli veya daha önce kesilmiş bölgelere parça yerleştirme. Container içindeki delikleri kullanılamaz malzeme bölgeleri olarak kabul et.

Birden fazla container tanımlanabilmelidir.

Kullanıcıya şu tercihleri sun:

- Yalnızca mevcut artık levhaları kullan.
- Önce artık levhaları kullan, ardından standart levhalar oluştur.
- Yalnızca standart levhaları kullan.

Container nesnesini kesilecek parça olarak sayma. Container olarak işaretlenen orijinal şekli kullanıcı izni olmadan silme veya değiştirme.

İsteğe bağlı bir artık levha kütüphanesi oluştur.

Artık levhalar için:

- Malzeme türü
- Kalınlık
- Renk
- Gerçek geometri
- Ölçüler
- Kullanılabilir alan
- Malzeme yönü
- Stok kodu
- Kullanılabilir adet

bilgilerini sakla.

Fiziksel malzeme stok değişikliklerini yalnızca kullanıcı yerleşimi onayladığında kaydet. Kullanıcının onaylamadığı ön izleme stok miktarını değiştirmemelidir.

## 12. NESNEYE SAĞ TIKLAMA MENÜSÜ

Referans ekran görüntülerindeki sağ tıklama seçeneklerini oluştur:

- Process Shape
- Approximation
- Fix Angle
- Use Shape as Container
- This Color
- Lock Position
- Unlock Position
- Rotate
- Reset Rotation
- Exclude from Nesting
- Move to Another Sheet
- Object Properties

Process Shape kapatıldığında ilgili nesneyi otomatik nesting işleminden çıkar.

Çıkarılan nesnenin sabit engel mi yoksa tamamen işlem dışı nesne mi olduğunu ayrı bir ayarla tanımla.

Approximation ve Fix Angle nesne bazında değiştirilebilmelidir.

This Color alt menüsü üzerinden aynı renkteki tüm nesnelere ilgili ayarları uygulayabil.

Use Shape as Container seçildiğinde nesneyi kesilecek parçalardan çıkararak levha sınırı olarak işle.

Nesne bazındaki ayarlar global ayarlardan öncelikli olmalıdır.

## 13. MANUEL NESTING

Kullanıcı otomatik nesting öncesinde veya sonrasında nesneleri elle düzenleyebilmelidir.

Desteklenen işlemler:

- Fareyle sürükleme
- Çoklu seçim
- Döndürme
- Hassas X/Y koordinatı girişi
- Klavyeyle hareket ettirme
- Konum sabitleme
- Kenara hizalama
- Nesneye hizalama
- Zoom
- Pan
- Fit to Screen
- Undo
- Redo
- Başka levhaya taşıma

Sabitlenen parçalar otomatik nesting sırasında hareket etmemelidir. Diğer parçaları sabitlenen nesnelerin etrafına yerleştir.

Elle yerleştirme sırasında çakışma kontrolü yap. Geçersiz konumları kırmızı renkle göster.

Çakışan, sınır dışına çıkan veya minimum mesafe şartını ihlal eden sonuçların üretime uygulanmasını engelle.

## 14. MULTI-SHEET — ÇOKLU LEVHA

İlk levhaya sığmayan parçaları sonraki levhalara otomatik olarak yerleştir.

Levhaları Sheet 1, Sheet 2, Sheet 3 şeklinde numaralandır.

Kullanıcı maksimum levha sayısı belirleyebilsin. Farklı levha boyutları, malzeme türleri ve mevcut stok miktarlarını destekle.

Hiçbir levhaya sığmayan nesneler Unplaced Objects bölümünde gösterilmelidir.

Sığmama nedenini belirt:

- Levhadan büyük.
- Dönüş kısıtlaması.
- Yetersiz boşluk.
- Geçersiz geometri.
- Levha sayısı sınırı.
- Renk kısıtlaması.
- Malzeme kısıtlaması.
- Katman kısıtlaması.

Hiçbir nesne sessizce kaybolmamalıdır.

Yerleştirilen, yerleştirilemeyen ve işlem dışı bırakılan parçaların toplamı kaynak parça sayısıyla eşleşmelidir.

Kısmi yerleşim uygulanacaksa kullanıcı açıkça onay vermelidir.

## 15. RECTANGLE NESTING

True Shape Nesting'den bağımsız bir hızlı dikdörtgen yerleştirme motoru geliştir.

MaxRects, Skyline veya uygun alternatif algoritmalar kullan.

Desteklenecek özellikler:

- Bounding Box Placement
- Minimum Distance
- Edge Padding
- Rotation
- Multi-Sheet
- Presets
- Custom Containers
- Manual Placement

Düzensiz container kullanıldığında dikdörtgen parçaların container'ın gerçek kullanılabilir alanı içerisinde kaldığını doğrula.

Rectangle Nesting ile True Shape Nesting arasındaki fark kullanıcıya açık şekilde gösterilmelidir.

## 16. MULTIPLY — ÇOĞALTMA

Seçilen nesnelerin veya grupların istenen adetlerde çoğaltılıp levhaya yerleştirilmesini sağlayan bağımsız bir araç geliştir.

Özellikler:

- Manuel adet girişi
- Maksimum sığan adet
- Satır sayısı
- Sütun sayısı
- Yatay boşluk
- Dikey boşluk
- Otomatik dönüş
- Dönüşümlü dizilim
- True Shape Multiply
- Rectangle Multiply
- Custom Container Multiply
- Multi-Sheet Multiply

Maksimum adet aramasında sonlu levha alanı, stok ve güvenli hesaplama sınırları kullan.

Kullanıcı onay vermeden CorelDRAW içerisinde yeni nesneler oluşturma.

Oluşturulacak kopya sayısını ön izlemede göster.

Kopyaların boyutları ve geometrileri orijinal nesneyle aynı kalmalıdır.

## 17. SMART DIVIDE — AKILLI VEKTÖR AYIRMA

eCut Smart Divide aracına işlevsel olarak alternatif olabilecek bağımsız bir modül geliştir.

Standart CorelDRAW Break Curve Apart (Ctrl+K) komutu kullanıldığında birleşik vektörün bütün alt konturları ayrılabilir.

Bu durum A, B, D, O, P, R, e, g, 6, 8 ve 9 gibi iç boşluklu şekillerde üretim sorunlarına neden olur.

Smart Divide bu problemi çözmelidir.

Örnekler:

- A harfi: 1 dış kontur + 1 iç kontur = 1 nesne.
- B harfi: 1 dış kontur + 2 iç kontur = 1 nesne.
- O harfi: 1 dış kontur + 1 iç kontur = 1 nesne.
- 8 rakamı: 1 dış kontur + 2 iç kontur = 1 nesne.

ABO yazısı yedi alt konturdan oluşuyorsa sonuç üç bağımsız harf olmalıdır.

Her harfin iç boşlukları ait olduğu dış konturla birlikte kalmalıdır.

Sonuç her bağımsız fiziksel parça için gerçek bir birleşik Curve Shape nesnesi olmalıdır.

Yalnızca Group işlemi kullanarak iç boşlukların korunduğunu iddia etme. Group ile Combine arasındaki farkı doğru uygula.

Smart Divide yalnızca harflerde değil, bütün uygun birleşik vektörel şekillerde çalışmalıdır.

## 18. SMART DIVIDE GEOMETRİ ALGORİTMASI

Bounding box karşılaştırmasını tek başına kullanma.

Profesyonel bir Containment Tree / Contour Hierarchy algoritması oluştur.

İşlem sırası:

1. Seçili nesnelerin bütün alt konturlarını çıkar.
2. Alt konturlara benzersiz kimlik ata.
3. Orijinal Bézier segmentlerini sakla.
4. Açık ve kapalı konturları ayır.
5. Tolerans kontrollü poligon yaklaşımı oluştur.
6. Bounding box üzerinden hızlı ön eleme yap.
7. Gerçek geometrik containment kontrolü yap.
8. Konturlar arası kesişimleri tespit et.
9. Her konturun doğrudan üst kapsayıcısını belirle.
10. Parent-child ilişkilerini oluştur.
11. İç içe geçme derinliklerini hesapla.
12. Kaynak dolgu kuralını analiz et.
13. Dış sınırları, iç boşlukları ve bağımsız adaları sınıflandır.
14. Her fiziksel parçayı kendisine ait iç boşluklarla birlikte oluştur.
15. Orijinal ve yeni geometrileri karşılaştırarak doğrula.

Kullanılacak teknikler:

- Point-in-Polygon
- Polygon Containment
- Segment Intersection
- Winding Number
- Signed Area
- Even-Odd Fill Rule
- Non-Zero Fill Rule
- Spatial Indexing
- Adaptive Bézier Flattening
- Clipper2 Boolean Operations
- Containment Tree

Bir konturun yalnızca merkezi başka bir kontur içinde olduğu için onu delik kabul etme.

Konturun tamamının kapsanıp kapsanmadığını ve sınırlarla kesişip kesişmediğini doğrula.

Kontur yönüne tek başına güvenme. Saat yönü, saat yönünün tersi, ters çevrilmiş eğriler ve kaynak dolgu davranışlarını doğru değerlendir.

## 19. SMART DIVIDE — İÇ İÇE KONTURLAR

Aşağıdaki senaryolar doğru çalışmalıdır:

- Büyük dış daire.
- Büyük dairenin içerisinde bir delik.
- Deliğin içerisinde bağımsız dolu ada.
- Adanın içerisinde başka bir delik.

Kaynak geometrinin dolgu davranışı bu sınıflandırmayı destekliyorsa:

- Büyük dış daire ve kendi deliği bir fiziksel parçadır.
- İçteki ada ve kendi deliği ikinci fiziksel parçadır.

Even-Odd kuralı için:

- Derinlik 0: Dış sınır.
- Derinlik 1: İç boşluk.
- Derinlik 2: Bağımsız ada.
- Derinlik 3: Adanın iç boşluğu.

Non-Zero dolgu kuralında bu sınıflandırmayı körü körüne uygulama.

Farklı kaynak konturların fiziksel anlamı belirsizse kullanıcıya uyarı göster.

Kesişen veya üst üste gelen konturları izinsiz olarak Weld etme.

## 20. SMART DIVIDE — TÜRKÇE KARAKTERLER VE FONTLAR

Aşağıdaki karakterleri özellikle test et:

A, B, D, O, P, Q, R, a, b, d, e, g, o, p, q, 0, 4, 6, 8, 9, İ, ı, i, j, Ö, Ü, Ş, Ç, ö, ü, ş, ç, Ğ, ğ.

İki ana çalışma modu oluştur.

### Physical Part Mode

Birbirinden fiziksel olarak bağımsız parçaları ayrı üretim nesneleri olarak oluştur.

Örneğin Ö harfinin ana gövdesi ve iki noktası ayrı üretim parçaları olabilir.

Ancak O biçimindeki ana gövdenin iç boşluğu ana gövdeden ayrılmamalıdır.

CNC ve lazer nesting işlemlerinde bu modu varsayılan olarak kullan.

### Character Preserve Mode

Harflerin noktalarını, aksanlarını ve diğer bağımsız parçalarını mümkün olduğunda ait oldukları harfle birlikte tut.

Orijinal düzenlenebilir metinde güvenilir karakter ilişkileri varsa bunlardan yararlan.

Eğriye dönüştürülmüş yazılarda karakter bilgisi kaybolmuş olabileceğinden geometrik yakınlık analizini kesin bilgi olarak kabul etme.

Belirsiz eşleştirmelerde manuel ön izleme ve onay sun.

Ligatürleri, el yazısı fontlarını ve fiziksel olarak birleşmiş harfleri geometrilerini bozarak birbirinden ayırmaya çalışma.

## 21. SMART DIVIDE ÇALIŞMA MODLARI

### Quick Smart Divide

Tek tıkla güvenli varsayılan ayarlar üzerinden çalış. Geometri geçerliyse gereksiz pencere açmadan işlemi tamamla.

### Advanced Smart Divide

Ayrıntılı ayar ve ön izleme penceresi aç.

### Preserve Characters

Noktaları ve aksanları mümkün olduğunda ait oldukları harfle birlikte tut.

### Separate Physical Parts

Bağımsız fiziksel parçaları birbirinden ayır.

### Repair Broken Curves

Daha önce Ctrl+K ile ayrılmış iç ve dış konturları yeniden ilişkilendiren ayrı bir onarım modu oluştur.

Onarım işlemini yalnızca kullanıcı tarafından seçilmiş nesneler üzerinde yap.

Bir nesnenin başka bir nesnenin içinde olması her zaman delik olduğu anlamına gelmez. Önceden bağımsız olan nesneleri izinsiz olarak birleştirme.

Farklı renk, katman veya geometrik ilişkiler bulunuyorsa kullanıcıya ön izleme ve onay sun.

### Preserve Groups

Mevcut grupların yapısını koru.

### Analyze Only

Belgeyi değiştirmeden kontur yapısını analiz et.

## 22. SMART DIVIDE ARAYÜZÜ VE AYARLARI

Gelişmiş Smart Divide penceresinde:

- Orijinal vektör ön izlemesi
- Smart Divide sonucu
- Her bağımsız parçanın ayrı seçim rengiyle gösterimi
- İç konturların ait olduğu parçayla aynı renkte gösterimi
- Zoom ve Pan
- Kontur seçimi
- Manuel kontur ilişkilendirme
- Önceki nesne sayısı
- Sonraki nesne sayısı
- Dış kontur sayısı
- İç boşluk sayısı
- Hatalı kontur sayısı
- İşlem süresi

Varsayılan ayarlar:

- Preserve Inner Contours: True
- Preserve Original Position: True
- Preserve Fill and Outline: True
- Preserve Bézier Curves: True
- Preserve Groups: True
- Preserve Characters: False
- Separate Physical Parts: True
- Repair Broken Curves: False
- Auto Convert Text to Curves: True
- Process Open Curves: False
- Show Warnings: True
- Select Result Objects: True
- Geometry Tolerance: 0.01 mm

Preserve Characters ve Separate Physical Parts seçeneklerini birbiriyle çelişmeyen çalışma modları olarak yönet.

Metnin eğriye dönüşmesi düzenlenebilir metin özelliklerinin kaybına neden oluyorsa bunu kullanıcıya bildir.

Alt butonlar: Preview, Reset, Apply, OK, Cancel.

Smart Divide sonucu orijinal konturlardan oluşturulmalıdır. Yaklaşık poligon kullanarak orijinal düğüm ve Bézier kalitesini düşürme.

Smart Divide işlemi nesnelerin gerçek konumlarını değiştirmemelidir.

Bütün işlem tek Ctrl+Z ile geri alınabilmelidir.

## 23. CAD TOOLS — ANA MODÜL

eCut CAD Tools ekran görüntüsünde gösterilen araçlara alternatif olabilecek bağımsız bir CAD geometri düzenleme modülü geliştir.

Öncelikli yöntemler:

1. Dog-bone Inner Corners
2. Extend Nodes / Corner Extension
3. Dog-bone Outer Corners
4. T-bone Corners
5. Fillet
6. Inverted Fillet
7. Chamfer
8. Kerf Compensation
9. Start/End Node Extension

Her yöntem kendi gerçek geometrik algoritmasına sahip olmalıdır.

Standart Fillet ile Dog-bone ve Extend Nodes işlemlerini birbirine karıştırma.

Özellikle `references/cad-tools.webp` ve `references/node-extension-result.webp` ekran görüntülerindeki köşe geometrisini referans al.

Referans görüntüde keskin köşenin dışına doğru küçük bir rahatlatma kavisi bulunmaktadır.

Bu özelliği normal içe doğru köşe yuvarlatma olarak uygulama. Bütün şekli büyütme veya küçültme. Yalnızca hedef köşe bölgesini değiştir.

## 24. DOG-BONE INNER CORNERS

Kapalı vektörlerin işlenmesi gereken iç köşelerini tespit et.

Kullanıcının belirlediği takım veya rahatlatma ölçüsüne uygun geometrik dairesel rahatlatma oluştur.

Özellikle 90 derecelik iç köşelerde gönderdiğim referans görüntüsündeki gibi dışa doğru taşan küçük kavisler meydana gelmelidir.

Desteklenen geometriler:

- Kareler
- Dikdörtgenler
- Montaj yuvaları
- CNC bağlantı parçaları
- Kanal harfler
- Harf ve rakamlar
- Konkav poligonlar
- Konkav ve konveks bölgeleri bulunan şekiller
- İç boşluklu birleşik eğriler
- Birden fazla alt kontur
- Bézier eğrileri

İç ve dış köşe ayrımını yalnızca kontur yönüne göre yapma.

Gerçek malzeme tarafını, boşluk tarafını, kontur topolojisini ve kullanıcının seçtiği kesim tarafını dikkate al.

Bir dikdörtgenin dış kontur olarak mı yoksa kesilecek bir delik olarak mı kullanılacağı rahatlatma yönünü etkileyebilir. Bu ayrımı kullanıcıya seçtir veya güvenilir topolojik bilgiyle belirle.

## 25. EXTEND NODES — KÖŞE UZATMA

Bu modülün en önemli özelliklerinden biridir.

Extend Nodes etkinleştirildiğinde:

1. Hedef köşe düğümünü belirle.
2. Köşeye bağlı iki segmenti belirle.
3. Gelen ve giden teğet vektörlerini hesapla.
4. Köşenin açıortayını hesapla.
5. Malzeme ve boşluk taraflarını belirle.
6. Rahatlatma dairesinin merkezini ve boyutunu hesapla.
7. Gerekli komşu segmentleri yerel olarak uzat veya düzenle.
8. Orijinal köşenin dışına doğru dairesel rahatlatma oluştur.
9. Yeni kavisi komşu segmentlerle birleştir.
10. Nihai konturu geometrik olarak doğrula.

Oluşturulan kavis gerçek kesim çizgisinin parçası olmalıdır. Köşe üzerine bağımsız bir daire çizmek kabul edilemez.

Orijinal köşe çizgileri yeni rahatlatma çizgileriyle üst üste gelmemelidir.

Şu sorunlar oluşmamalıdır:

- Çift kesim.
- Açık kontur.
- Bağımsız gereksiz daire.
- Kesişen çizgiler.
- Kontur kopması.
- İlgisiz düğümlerin hareket etmesi.
- Harf iç boşluklarının kaybolması.
- Bütün nesnenin ölçüsünün değişmesi.

Extend Nodes açık ve kapalı modlarının farklı matematiksel davranışları bulunmalıdır.

Referans görüntüsüne benzer bağımsız bir algoritma geliştir. Örnek CDR veya SVG çıktıları sağlanırsa bunların gerçek koordinatlarını ve kavis ölçülerini karşılaştırarak davranışı kalibre et.

Yalnızca ekran görüntüsünden eCut'ın kesin matematiksel algoritmasını bildiğini iddia etme.

## 26. CORNER DETECTION VE GEOMETRİ MOTORU

Kullanılacak geometrik yöntemler:

- Vector Mathematics
- Dot Product
- Cross Product
- Signed Turn Angle
- Angle Bisector
- Tangent Vector Calculation
- Line-Circle Intersection
- Curve-Circle Intersection
- Bézier Curve Splitting
- Bézier Arc Construction
- Polygon Boolean Operations
- Contour Hierarchy
- Self-intersection Detection

Köşe algılama algoritması her düğümün gerçek gelen ve giden teğetlerini değerlendirmelidir.

Düğümün konkav, konveks veya yumuşak geçişli olduğunu belirle.

Köşenin gerçek açısı ile teğet yön değişimini birbirine karıştırma.

Dairesel rahatlatmanın hesaplanmasında:

- Köşe noktası
- Açıortay
- Daire merkezi
- Yarıçap
- Çap
- Segment kesişim noktaları
- Yay başlangıç açısı
- Yay bitiş açısı
- Yay yönü

açık şekilde tanımlanmalıdır.

Bağımsız Dog-bone yöntemi için, kesilerek çıkarılacak bölgeye dairesel rahatlatma alanı ekleme yaklaşımını değerlendir.

Referans biçimine uygun bir Extend Nodes varyantı için daire merkezinin boşluk tarafındaki açıortay üzerinde kaydırıldığı, dairenin orijinal köşeden geçtiği analitik bir yöntem değerlendir. Daire ile kenarların kesişimlerinden doğru yay parçasını üret.

Bu matematiksel yöntem bağımsız geliştirme önerisidir; referans örneğiyle doğrulanmadan eCut'ın birebir algoritması olarak sunulamaz.

Her algoritma:

- 360 derece döndürülmüş nesnelerde
- Aynalanmış nesnelerde
- Farklı koordinatlardaki nesnelerde
- Ters kontur yönlerinde
- Farklı köşe açılarında

doğru ve tutarlı çalışmalıdır.

Sonuçları sabit X/Y yönlerine göre hardcode etme.

## 27. CAD TOOLS AYARLARI

Referans ekran görüntüsündeki ayarların tamamını oluştur.

### Method

- Dog-bone Inner Corners
- Dog-bone Outer Corners
- Extend Nodes
- T-bone Corners
- Fillet
- Inverted Fillet
- Chamfer
- Kerf Compensation
- Start/End Node Extension

### Size

Oluşturulacak geometrinin ölçüsüdür.

### Size Type

- Radius
- Diameter
- Tool Diameter

Yarıçap ve çap arasındaki farkı doğru hesapla. 2.750 mm çap ile 2.750 mm yarıçap farklı sonuç oluşturur.

Referans eCut uygulamasındaki Size parametresinin kesin anlamını dokümantasyon veya örnek geometri üzerinden doğrula.

Doğrulanana kadar kullanıcıya açık bir Size Type seçeneği sun. Belirsiz ölçü türüyle üretim işlemi uygulama.

### Min. Angle to Process

İşlenecek minimum köşe açısı eşiği. Varsayılan: 5.00 derece.

Başlangıçta teğet yön değişiminin minimum büyüklüğü olarak tanımla ve referans davranışla karşılaştır.

Neredeyse düz çizgilerin ve yumuşak Bézier geçişlerinin gereksiz işlenmesini önle.

### Max. Angle

İşlenecek maksimum açı için isteğe bağlı sınır.

### Extend Nodes

- True
- False

Varsayılan: True.

### Corner Selection

- All Eligible Corners
- Inner Corners Only
- Outer Corners Only
- Selected Nodes Only
- Custom Angle Range

### Clearance

Montaj rahatlatmasına eklenen isteğe bağlı boşluk. Varsayılan: 0 mm.

### Extension Offset

Rahatlatma merkezinin ek konum ayarı. Geometrik olarak geçersiz değerleri engelle.

### Leave Original

True olduğunda orijinal nesneyi değiştirme. Sonucu ayrı bir kopya olarak oluştur.

False olduğunda doğrulanmış sonucu orijinal nesneye uygula.

### Units

- mm
- cm
- m
- inch

## 28. CAD TOOLS — KÖŞE VE DÜĞÜM SEÇİMİ

Kullanıcı tüm nesneye veya yalnızca seçtiği düğümlere işlem uygulayabilmelidir.

Örnek: Bir dikdörtgenin dört köşesinden yalnızca sol üst köşesi seçilip Extend Nodes uygulanabilmelidir.

Desteklenen seçimler:

- Bütün seçili nesneler
- Bütün uygun düğümler
- Yalnızca iç köşeler
- Yalnızca dış köşeler
- CorelDRAW içerisinde seçilmiş düğümler
- Belirli açı aralığındaki köşeler
- Ön izleme üzerinden manuel seçilen köşeler

CorelDRAW SDK seçili düğümlere erişimi destekliyorsa gerçek API üzerinden kullan.

Hedef sürümde desteklenmiyorsa bağımsız ön izleme üzerinde güvenilir düğüm seçimi sun.

İşlem görmeyecek düğümler değişmeden kalmalıdır.

## 29. CAD TOOLS — GERÇEK VEKTÖR KALİTESİ

Hesaplama sırasında poligon yaklaşımı kullanabilirsin. Ancak nihai kesim çizgilerini çok sayıda küçük düz çizgiden oluşturma.

Yeni kavisleri CorelDRAW'ın desteklediği hassas eğri segmentleriyle oluştur.

Dairesel yayların kübik Bézier eğrilerine dönüştürülmesi gerekiyorsa yaklaşım hatasını hesapla.

Varsayılan hedef geometrik tolerans: 0.01 mm.

Orijinal nesnenin işlem görmeyen Bézier segmentlerini olduğu gibi koru.

Köşe rahatlatması nedeniyle yeni şeklin bounding box ölçüleri değişebilir. Bu yerel değişikliği açıkça göster.

Nominal parça ölçüleri ile değiştirilmiş kesim geometrisinin ölçülerini ayrı olarak sakla.

## 30. CAD TOOLS — HARFLER VE DAR GEOMETRİLER

Smart Divide ve Contour Hierarchy altyapısını kullan.

A, B, D, O, P, R, e, g, 6, 8 ve 9 gibi iç boşluklu karakterlerde:

- Dış konturları doğru tanı.
- İç konturları doğru tanı.
- Uygun köşeleri tespit et.
- Dairesel konturları gereksiz yere işleme.
- İç boşlukları koparma.
- Birleşik eğri yapısını koru.

Aşağıdaki riskleri kontrol et:

- Çok kısa segmentler
- Çok küçük köşeler
- Birbirine yakın rahatlatma bölgeleri
- Dar harf gövdeleri
- İnce malzeme köprüleri
- Küçük delikler
- Kesişen konturlar
- Malzemenin kopması
- Minimum malzeme kalınlığı ihlalleri

Girilen rahatlatma ölçüsü köşeye uygulanamıyorsa seçenekler:

- Skip Corner
- Reduce Size
- Ask for Confirmation

Varsayılan davranış köşeyi atlamak ve uyarı göstermektir. Kullanıcı onayı olmadan istenen ölçüyü değiştirme.

## 31. T-BONE CORNERS

Dairesel rahatlatmayı açıortay yerine komşu segmentlerden birinin yönünde oluşturabil.

Seçenekler:

- Automatic
- Along First Edge
- Along Second Edge
- Along Shortest Edge
- Along Longest Edge
- Manual Direction

Dog-bone ve T-bone geometrilerini ayrı yöntemler olarak ele al.

Sonuç kapalı ve geçerli bir kesim konturu olmalıdır.

## 32. FILLET, INVERTED FILLET VE CHAMFER

Her köşe yöntemini bağımsız olarak geliştir.

### Fillet

Standart teğetsel köşe yuvarlatma.

- Radius
- Selected Corners
- Inner Corners
- Outer Corners
- Auto Reduce Radius, kullanıcı onaylı

### Inverted Fillet

Ters yönde yuvarlatma veya içbükey köşe geometrisi.

### Chamfer

Pah kırma.

- Distance
- Distance A
- Distance B
- Angle
- Symmetric
- Asymmetric

Girilen geometrik değerlerin uygulanabilirliğini kontrol et. İşlenmeyen segmentleri koru.

Bu araçları Dog-bone Inner Corners veya Extend Nodes yerine kullanma.

## 33. START/END NODE EXTENSION

Bu özellik köşe rahatlatmadan tamamen ayrı bir araçtır.

Kesim başlangıç ve bitiş noktalarında kullanılacak uzatmaları oluştur.

Ayarlar:

- Start Extension Length
- End Extension Length
- Lead-in
- Lead-out
- Tangential Extension
- Straight Extension
- Arc Extension
- Waste-side Direction

Kullanıcı kontur üzerinde başlangıç noktasını belirleyebilsin.

Uzatmalar korunacak parçanın içine girmemelidir.

Nominal kapalı geometri ile açık kesim yollarını ayrı veri modelleriyle sakla.

Başlangıç ve bitiş uzatmalarını nesting motorunda kapalı üretim parçası olarak değerlendirme.

Uzatmaların diğer parçalarla ve levha sınırlarıyla çakışmadığını kontrol et.

## 34. KERF COMPENSATION

Lazer ve CNC için ayrı kesim genişliği telafisi aracı geliştir.

Ayarlar:

- Kerf Width
- Tool Diameter
- Inside
- Outside
- Center
- Automatic by Contour Topology

Nominal parça konturu, telafi edilmiş kesim konturu ve takım merkezi yolunu ayrı olarak modelle.

Lazer kesim genişliği ile CNC takım çapının anlamını doğru tanımla.

İç ve dış konturlar için doğru offset yönünü belirle.

Kesim genişliği telafisinin iki defa uygulanmasını önle.

Offset sırasında çok küçük delikler kayboluyorsa veya ince bölgeler geçersiz hale geliyorsa kullanıcıya bildir.

Nesting doğrulamasında gerektiğinde takımın veya kesim yolunun süpürdüğü gerçek alanı hesaba kat.

## 35. CAD TOOLS ARAYÜZÜ

Referans ekran görüntüsündeki kullanım kolaylığını koruyan modern, profesyonel ve özgün masaüstü penceresi oluştur.

Üst bölüm:

- Method Selector
- Method Tabs
- Preset Selector
- Settings

Orta bölüm:

- Canlı vektörel ön izleme
- Orijinal köşe
- İşlenmiş köşe
- Dairesel rahatlatma merkezi
- Yarıçap bilgisi
- Çap bilgisi
- Açı bilgisi
- Düğüm seçimi
- Zoom
- Pan

Parametre bölümü:

- Size
- Size Type
- Min. Angle to Process
- Max. Angle
- Extend Nodes
- Corner Selection
- Clearance
- Extension Offset

Alt bölüm:

- Leave Original
- Units
- Show Original
- Reset
- Apply
- OK
- Cancel

Ayar değişikliklerinde ön izleme güncellenmelidir.

İşlenen köşe sayısını göster. Atlanan köşeleri ve nedenlerini listele.

Quick Extend Nodes komutu son kullanılan geçerli ayarlarla tek tıkla çalışabilmelidir.

## 36. NESTING PRO GENEL KULLANICI ARAYÜZÜ

Görsellerdeki eCut kullanım kolaylığını koruyan ancak daha modern ve özgün bir arayüz tasarla.

Arayüz internet sitesi gibi görünmemelidir. Profesyonel Windows CAD/CAM yazılımı hissi vermelidir.

Sol bölüm:

- Geniş vektörel çalışma alanı
- Orijinal nesneler
- Malzeme sınırları
- Yerleştirilmiş parçalar
- Özel container gösterimi
- Ölçü cetvelleri
- Zoom
- Pan
- Manuel düzenleme
- Çoklu levha görünümü

Sağ bölüm:

- Preset seçici
- Ayarlar butonu
- Main sekmesi
- Layout sekmesi
- Advanced sekmesi
- Nesne özellikleri
- Yerleştirilemeyen nesneler

Alt bölüm:

- Show Original
- Reset
- Apply / Recalculate
- Stop
- OK
- Cancel

Bütün ön izlemeli araçlarda işlem davranışını tutarlı uygula:

- Apply / Recalculate: Belgeyi değiştirmeden sonucu yeniden hesapla.
- OK: Doğrulanmış sonucu CorelDRAW belgesine uygula.
- Cancel: Kalıcı belge değişikliği yapmadan kapat.
- Stop: Hesaplamayı durdur ve varsa en iyi doğrulanmış sonucu ön izlemede bırak.
- Reset: Parametreleri ve ön izlemeyi başlangıç durumuna döndür.

Ön izleme renkleri:

- Kırmızı çizgi: Levha sınırı
- Siyah kalın çizgi: Özel container
- Gri kontur: Normal nesneler
- Mavi vurgu: Seçili nesne
- Kilit göstergesi: Sabit nesne
- Kırmızı uyarı dolgusu: Geçersiz yerleşim

Nesnelerin ön izleme renkleri gerçek CorelDRAW renklerini değiştirmemelidir.

Ek özellikler:

- Açık tema
- Koyu tema
- Türkçe
- İngilizce
- Windows DPI desteği
- Yüksek çözünürlük desteği
- Pencere boyutlandırma
- Son kullanılan pencere boyutunu hatırlama
- Klavye kısayolları
- Tooltip açıklamaları
- Erişilebilir kontroller

Gereksiz animasyonlardan, büyük dekoratif kartlardan, karmaşık menülerden ve web tarzı boşluklardan kaçın.

Öncelik hızlı ve pratik kullanım olmalıdır.

## 37. CANLI İSTATİSTİKLER

Her levha için gerçek hesaplanan değerleri göster:

- Toplam levha alanı
- Kullanılabilir levha alanı
- Yerleştirilen parçaların net alanı
- Yerleştirilen parçaların toplam çevresi
- Kullanılan bounding box ölçüsü
- Kullanılan bounding box alanı
- Malzeme kullanım yüzdesi
- Boş alan
- Fire oranı
- Yerleştirilen parça adedi
- Yerleştirilemeyen parça adedi
- Levha adedi
- Hesaplama süresi
- Denenen çözüm sayısı
- En iyi çözüm

Parçaların gerçek alan hesabında iç boşlukları düş.

Malzeme kullanım oranını ve bounding box kullanım oranını ayrı göster.

Toplam levha alanına göre kullanım ile kullanılabilir alana göre kullanım arasındaki farkı belirt.

Yeniden kullanılabilir artık malzeme ile gerçek fireyi mümkün olduğunda ayrı hesapla.

Sahte istatistikler veya ölçülmemiş performans sonuçları gösterme.

## 38. VARSAYILAN NESTING PRESET

Referans ekran görüntüsündeki değerleri aynen kullan.

Preset adı: **150x300 krom**

- Sheet Width: 1490 mm
- Sheet Height: 2990 mm
- Use Active Page Size: False
- Reduce Sheet Size: 0 mm
- Edge Padding: 10 mm
- Minimum Distance: 2.00 mm
- Allow Inside: True
- Search for Best Result: Yes, using search time
- Search Timer: 15 saniye
- Search Count: 1
- Divide by Color: No
- Approximation: High
- Fix Angle: Auto
- Do Not Fix Angle: False
- Origin Point: Right-bottom
- Fit Shapes: Bottom (best)
- Zero Distance Threshold: 0.99 mm
- Tolerance: 0.15 mm
- Create Bounding Box: True
- Add Legend: False
- Suffix: Empty
- Group: True
- Use as Container: No
- Rotation Center: Center of Object
- Block Order: Left to Right
- Distance Between Blocks: 100 mm
- Rotate After Nesting: No
- Units: mm

1490 x 2990 mm değerini otomatik olarak 1500 x 3000 mm yapma.

Kenar boşlukları uygulandıktan sonra kalan kullanılabilir alanı açıkça göster.

Zero Distance ayarı normal minimum mesafe kontrolünü geçersiz kılmamalıdır.

Ek düzenlenebilir presetler oluştur:

- Pleksi
- Alüminyum
- Paslanmaz çelik
- Ahşap
- Folyo
- Custom Material

Ek presetlerin ölçülerini ve üretim parametrelerini kullanıcı düzenleyebilmelidir. Bunları gerçek üretim için evrensel doğru değerler olarak sunma.

## 39. VARSAYILAN CAD TOOLS PRESET

Preset adı: **Corner Extension 2.750 mm**

- Method: Dog-bone Inner Corners
- Size: 2.750
- Min. Angle to Process: 5.00°
- Extend Nodes: True
- Leave Original: False
- Corner Selection: Inner Corners Only
- Clearance: 0 mm
- Geometry Tolerance: 0.01 mm
- Units: mm

Size Type değerini referans uygulama davranışı veya örnek geometri ile doğrula.

Doğrulanana kadar Radius, Diameter ve Tool Diameter seçeneklerini açık şekilde sun. Kullanıcının ölçü türünü seçmesi gerekebilir.

## 40. BÜTÜN MODÜLLERİN ENTEGRASYONU

True Shape Nesting, Rectangle Nesting ve Multiply araçlarının Advanced bölümünde aşağıdaki seçenekleri oluştur:

- Smart Divide Before Nesting
- Preserve Inner Contours
- Separate Physical Parts
- Preserve Characters
- Repair Broken Curves
- Corner Relief Before Nesting
- Node Extension Before Nesting
- Kerf Compensation Before Nesting
- Skip Invalid Geometry

Geometri değiştiren köşe ve kerf işlemleri varsayılan olarak kapalı olmalıdır.

Kullanıcı seçmedikçe orijinal vektörlere otomatik olarak Dog-bone, Node Extension veya Kerf Compensation uygulama.

Önerilen işlem sırası:

1. CorelDRAW nesnelerini güvenli şekilde oku.
2. Kaynak geometrileri analiz et.
3. Geometri hatalarını tespit et.
4. İsteniyorsa Smart Divide uygula.
5. İsteniyorsa kopmuş konturları onar.
6. İsteniyorsa CAD Corner Relief uygula.
7. İsteniyorsa Node Extension uygula.
8. Nominal ve telafili kesim geometrilerini hesapla.
9. Nesting motoruna parça modellerini aktar.
10. True Shape veya Rectangle Nesting uygula.
11. Nihai çakışma ve geometri doğrulaması yap.
12. Kullanıcıya ön izleme göster.
13. Kullanıcı onay verdiğinde CorelDRAW belgesine uygula.

Köşe rahatlatması sonucu oluşan gerçek dışa taşmaları nesting motoru hesaba katmalıdır.

Eski bounding box değerlerini kullanarak yeni geometrileri yok sayma.

Start/End Extension gibi kesim yolları yerleştirmeden sonra eklenirse nihai çakışma kontrolünü yeniden yap.

Nesting penceresi kapatıldığında veya Cancel seçildiğinde hiçbir geçici geometri belgenin içinde kalmamalıdır.

Bütün hazırlık ve yerleştirme işlemleri tek Undo adımıyla geri alınabilmelidir.

## 41. ORTAK GEOMETRİ VERİ MODELİ

Her üretim parçası için en azından aşağıdaki bilgileri sakla:

- PartId
- SourceShapeId
- SourceSubPathIds
- OuterContours
- InnerContours
- OriginalBezierGeometry
- NominalGeometry
- ModifiedCutGeometry
- ToolpathGeometry
- CharacterGroupId
- MaterialArea
- BoundingBox
- OriginalTransform
- FillRule
- Color
- Layer
- MaterialType
- AllowedRotations
- GrainDirection
- LockedPosition
- Quantity
- ValidationStatus

Nesting sonuç modeli:

- ObjectId
- PartId
- SheetId
- PositionX
- PositionY
- RotationAngle
- RotationPivot
- TransformMatrix
- PlacementStatus
- UnplacedReason

İzin verilen değişikliklerin kaynağını ve sırasını sakla.

Geometrik değişiklik sonrasında eski önbellekleri geçersiz kıl.

Aynı veya farklı geometriler için kullanılan NFP cache anahtarlarında şekil geometrisi, dönüş açısı, tolerans, minimum mesafe ve ilgili kısıtlamaları dikkate al.

## 42. GEOMETRY VALIDATION

Bağımsız bir geometri doğrulama modülü oluştur.

Aşağıdaki sorunları tespit et:

- Self-intersecting Curves
- Open Curves
- Duplicate Nodes
- Duplicate Contours
- Zero-Length Segments
- Zero-Area Shapes
- Invalid Polygons
- Overlapping Lines
- Intersecting Contours
- Touching Contours
- Extremely Small Holes
- Invalid Coordinates
- Incorrect Hole Classification
- Invalid Fill Topology
- Numeric Overflow
- Precision Errors
- Locked Shapes
- Bitmap Objects
- Unsupported Effects
- Unsupported PowerClip Objects
- Invalid Groups

Düz çizgileri ve açık konturları sessizce kapalı poligona dönüştürme.

Bitmap nesneleri izinsiz olarak vektörleştirme.

Weld, Trim, Simplify, otomatik kapatma veya benzeri geometri değiştiren işlemleri kullanıcı onayı olmadan uygulama.

Otomatik onarım yapılacaksa önce hata nedenini ve değişikliğin etkisini göster.

Geometrik düzeltmeleri mümkün olduğunda hesaplama kopyalarında gerçekleştir.

Nihai doğrulama aşağıdaki şartları kontrol etmelidir:

- Parça çakışması
- Levha sınırı ihlali
- Minimum mesafe
- Kenar boşluğu
- İç boşlukların korunması
- Rotasyon kısıtlamaları
- Malzeme yönü
- Nesne kimliği
- Parça adedi
- Geometrik bütünlük
- Çift kesim çizgileri
- İstenmeyen açık konturlar
- Takım yolu güvenliği

Doğrulama başarısızsa sonucu üretim için geçerli kabul etme.

## 43. CORELDRAW SDK VE BELGE İŞLEMLERİ

Gerçek CorelDRAW 2026 SDK belgelerinden kullanılacak API'leri doğrula.

İncelenecek sınıflar ve metotlar:

- Shape
- ShapeRange
- Curve
- SubPath
- SubPaths
- Node
- Segment
- Curve.GetCopy
- Curve.GetCurveInfo
- Curve.GetPolyline
- Curve.AppendCurve
- Curve.IntersectsWith
- Curve.IsPointInside
- Shape.ConvertToCurves
- Shape.BreakApartEx
- ShapeRange.Combine
- BeginCommandGroup
- EndCommandGroup

Bu liste araştırılacak API adaylarıdır. Her metodun gerçekten var olduğunu, imzasını ve CorelDRAW 2026 uyumluluğunu doğrulamadan kullanma.

Orijinal vektörlerden güvenilir geometri çıkarma yöntemleri geliştir.

Yeni oluşturulan nesnelerin görünüm özelliklerini doğrula.

Bütün belge değişikliklerinde:

- Başlangıç belge kimliğini kontrol et.
- Nesne kimliklerini kontrol et.
- Kaynak nesnelerin değişmediğini doğrula.
- Tek komut grubu kullan.
- Hata durumunda kısmi işlemleri geri al.
- Komut grubunu güvenli şekilde kapat.
- Geçici nesneleri temizle.
- Belge birimlerini eski haline getir.
- Referans noktasını eski haline getir.
- Ekran yenileme durumunu eski haline getir.
- Değiştirilen uygulama ayarlarını geri yükle.

Kullanıcı bütün işlemi tek Ctrl+Z ile geri alabilmelidir.

Kaynak belge değişmişse eski sonuçların yanlış nesnelere uygulanmasına izin verme.

## 44. PERFORMANS VE ÇOK ÇEKİRDEKLİ İŞLEM

Aşağıdaki ölçeklerde nesting benchmark testleri oluştur:

- 10 nesne
- 50 nesne
- 100 nesne
- 250 nesne
- 500 nesne
- 1000 nesne
- 2000 nesne

Smart Divide için:

- 10 kontur
- 100 kontur
- 500 kontur
- 1000 kontur
- 5000 kontur
- 10000 kontur

CAD Tools için toplu köşe işleme testleri oluştur.

Performans teknikleri:

- Spatial Indexing
- R-tree veya uygun uzamsal indeks
- Bounding Box Ön Elemesi
- Geometry Cache
- NFP Cache
- Paralel Aday Hesaplama
- Incremental Validation
- Efficient Memory Management
- Adaptive Precision
- CancellationToken

Bütün konturları gereksiz şekilde birbirleriyle karşılaştıran O(n²) işlemleri azalt.

İşlem ilerlemesini göster. Her uzun işlemi iptal edilebilir yap.

Bellek ve işlemci kullanımını kontrol et. Arayüz uzun hesaplamalar sırasında donmamalıdır.

Ölçülmemiş benchmark sonuçları üretme.

## 45. OTOMATİK TESTLER — NESTING

En azından aşağıdaki testleri oluştur:

1. Aynı boyuttaki dikdörtgenler.
2. Farklı boyutlardaki dikdörtgenler.
3. Karmaşık harf geometrileri.
4. O harfinin içine küçük parça yerleştirme.
5. Allow Inside kapalı durum.
6. B ve 8 gibi çok delikli şekiller.
7. Konkav poligonlar.
8. L şeklindeki artık levha.
9. U şeklindeki artık levha.
10. Kavisli ve eksik köşeli levha.
11. Delikli container.
12. Birden fazla custom container.
13. Minimum 2 mm mesafe.
14. Minimum 10 mm kenar boşluğu.
15. Sıfır mesafede temas.
16. Sıfır mesafede gerçek çakışma.
17. 90 derece rotasyon.
18. 180 derece rotasyon.
19. Döndürülmesi yasak nesneler.
20. Grain Direction.
21. Renge göre ayırma.
22. Katmana göre ayırma.
23. Sabitlenmiş nesneler.
24. Manuel taşıma.
25. Çoklu levha.
26. Levhaya sığmayan nesneler.
27. Maksimum levha sınırı.
28. Search Timer.
29. Search Count.
30. İşlem iptali.
31. Deterministik seed.
32. Rectangle Nesting.
33. Multiply.
34. 1000 ve üzeri karmaşık nesne.

Her test için beklenen sonucu tanımla. Sadece bir algoritmanın hata vermeden çalışması yeterli değildir. Geometrik sonucun doğru olduğunu da doğrula.

## 46. OTOMATİK TESTLER — SMART DIVIDE

1. O harfi: İki alt konturdan bir nesne.
2. B harfi: Üç alt konturdan bir nesne.
3. A harfi: İç üçgenin korunması.
4. ABO: Yedi konturdan üç nesne.
5. 888: Dokuz konturdan üç nesne.
6. Türkçe noktalı karakterler.
7. Physical Part Mode.
8. Character Preserve Mode.
9. Ters kontur yönleri.
10. Çoklu iç boşluk.
11. Delik içerisindeki bağımsız ada.
12. Dört veya daha fazla iç içe kontur.
13. Konkav dış konturlar.
14. Birbirine yakın bağımsız parçalar.
15. Birbirine temas eden şekiller.
16. Kesişen konturlar.
17. Açık ve kapalı eğriler.
18. Farklı renk ve katmanlar.
19. Repair Broken Curves.
20. Bézier geometrisinin korunması.
21. Toplam kontur sayısının korunması.
22. Toplam dolu alanın korunması.
23. Orijinal koordinatların korunması.
24. Smart Divide sonrası nesting.
25. Smart Divide sonrası Allow Inside.
26. Ctrl+Z.
27. Cancel sonrasında kaynak belgenin korunması.
28. Büyük ölçekli toplu üretim.

## 47. OTOMATİK TESTLER — CAD TOOLS

1. 90 derecelik iç köşe.
2. Dört köşeli dikdörtgen boşluk.
3. Referans görüntüdeki dışa doğru kavis.
4. Extend Nodes açık.
5. Extend Nodes kapalı.
6. 2.750 mm yarıçap.
7. 2.750 mm çap.
8. 30 derecelik köşe.
9. 45 derecelik köşe.
10. 60 derecelik köşe.
11. 90 derecelik köşe.
12. 120 derecelik köşe.
13. Minimum 5 derece açı filtresi.
14. Yalnızca seçilen düğüme işlem.
15. L şeklindeki nesne.
16. U şeklindeki nesne.
17. A, B ve R harfleri.
18. İç boşluklu birleşik eğriler.
19. Ters kontur yönleri.
20. Döndürülmüş nesneler.
21. Aynalanmış nesneler.
22. Kısa segmentler.
23. Dar köşeler.
24. Yakın rahatlatma geometrileri.
25. Self-intersection.
26. Kapalı konturun korunması.
27. Orijinal Bézier segmentlerinin korunması.
28. Leave Original.
29. Cancel.
30. Ctrl+Z.
31. T-bone.
32. Fillet.
33. Inverted Fillet.
34. Chamfer.
35. Kerf Compensation.
36. Start/End Node Extension.
37. Çift kesimin engellenmesi.
38. Aynı işlemin art arda uygulanması.
39. Smart Divide entegrasyonu.
40. Nesting entegrasyonu.
41. Minimum mesafenin korunması.
42. 1000 ve üzeri nesnede toplu işlem.

Daha önce işlenmiş köşelere ikinci kez işlem uygulandığında kontrolsüz büyüme veya bozulma oluşmasını önle.

## 48. CORELDRAW ENTEGRASYON TESTLERİ

Gerçek Windows ve CorelDRAW 2026 ortamında aşağıdaki senaryoları doğrula:

- Eklentinin açılması.
- Araç çubuğunun çalışması.
- Doğru belgenin algılanması.
- Seçili nesnelerin okunması.
- Metinlerin güvenli analizi.
- Gerçek eğri alt konturlarının okunması.
- Nesne renklerinin korunması.
- Katmanların korunması.
- Orijinal vektör boyutlarının korunması.
- Dönüş merkezlerinin doğruluğu.
- Milimetre ve santimetre dönüşümleri.
- Türkçe ondalık ayırıcı desteği.
- Apply ön izlemesi.
- OK işlemi.
- Cancel işlemi.
- Ctrl+Z işlemi.
- CorelDRAW kapatıldığında güvenli hata yönetimi.
- Birden fazla belge.
- Birden fazla CorelDRAW oturumu.
- Kaynak belge değişikliği.
- Geçici nesnelerin temizlenmesi.
- Kurulum ve kaldırma.

Gerçek CorelDRAW ortamı bulunmuyorsa bu testleri yapılmış olarak gösterme.

Bağımsız geometri testlerini entegrasyon testlerinden ayrı raporla.

## 49. KURULUM VE DAĞITIM

Windows x64 kurulum paketi oluştur.

Kurulum sistemi:

- CorelDRAW sürümünü tespit etmeli.
- VBA desteğini kontrol etmeli.
- Gerekli bağımlılıkları kontrol etmeli.
- Uygun GMS entegrasyonunu kurmalı.
- Uygulamayı kurmalı.
- Gerekli DLL dosyalarını kurmalı.
- Preset klasörünü oluşturmalı.
- Araç çubuğu entegrasyonunu kurmalı veya doğrulanmış kurulum adımlarını sunmalı.
- Güncelleme desteği sağlamalı.
- Kaldırma desteği sağlamalı.

Mevcut CorelDRAW çalışma alanlarını ve diğer makro dosyalarını izinsiz değiştirme.

Makro güvenliğini global olarak kapatma. Kullanıcı yetkilerini gereksiz yere yükseltme.

GMS dosyasını bulunduğun ortamda gerçekten oluşturamıyorsan sahte GMS binary dosyası üretme.

Bunun yerine:

- Eksiksiz VBA kaynak kodlarını.
- Gerekli .bas ve diğer kaynak dosyalarını.
- CorelDRAW içerisinde GMS oluşturma adımlarını.
- Araç çubuğu kurulum adımlarını.
- Gerçek ortamda doğrulama talimatlarını.

sağla.

## 50. KOD KALİTESİ VE GÜVENİLİRLİK

Aşağıdakileri kesinlikle yapma:

- Sahte algoritmalar.
- Placeholder fonksiyonlar.
- Çalışmayan butonlar.
- Boş event handler'lar.
- Rastgele nesting koordinatları.
- Hardcoded yerleştirme sonuçları.
- Sahte istatistikler.
- Sahte benchmark sonuçları.
- Var olmayan CorelDRAW API'leri.
- Test edilmemiş özelliği test edilmiş gösterme.
- Gerçek nesting yerine bounding box algoritması kullanma.
- Gerçek Node Extension yerine normal Fillet kullanma.
- Smart Divide yerine yalnızca Ctrl+K kullanma.
- Gerçek geometri yerine yalnızca görsel değişiklik yapma.
- Kullanıcı izni olmadan veri silme.
- Tamamlanmamış özelliği tamamlanmış gösterme.

Geliştirme aşamasında geçici taslaklar veya arayüz sözleşmeleri gerekebilir. Ancak bunları üretime hazır özellikler olarak sunma ve tamamlanmamış kontrolleri aktif gösterme.

Bütün görünür seçeneklerin gerçek çalışma mantığına bağlanması gerekir.

İstisnaları sessizce yok sayma. Hata mesajları kullanıcı tarafından anlaşılabilir olmalıdır.

Teknik log dosyaları oluştur.

Kullanıcının çizimlerini veya dosya içeriklerini izinsiz olarak herhangi bir dış servise gönderme.

## 51. TEKNİK REFERANSLAR

Geliştirmeye başlamadan önce aşağıdaki referansları incele.

eCut resmi İngilizce sitesi:
http://eng.e-cut.ru/

eCut Smart Divide:
http://eng.e-cut.ru/index.php?view=function&functionid=15

Nesting referansı:
https://macromonster.com/Nesting.htm

CorelDRAW 2026 SDK:
https://community.coreldraw.com/sdk/api/draw/27/

CorelDRAW Curve API:
https://community.coreldraw.com/sdk/api/draw/27/c/curve

CorelDRAW SubPaths API:
https://community.coreldraw.com/sdk/api/draw/27/c/subpaths

Clipper2:
https://github.com/AngusJohnson/Clipper2

SVGnest:
https://github.com/Jack000/SVGnest

Deepnest:
https://github.com/Jack000/Deepnest

libnest2d:
https://github.com/tamasmeszaros/libnest2d

UI/UX tasarım referansı:
https://github.com/nextlevelbuilder/ui-ux-pro-max-skill

Kaynakların erişilebilirliğini, API sürümlerini, bağımlılıkları ve lisanslarını doğrula.

UI/UX referansındaki kuralları profesyonel masaüstü CAD yazılımına uygun olan bölümleriyle değerlendir.

Kaynakların tamamını düşünmeden projeye dahil etme.

Açık kaynak kod kullanırken üçüncü taraf lisans koşullarını koru.

Referans eCut uygulamasının görünür davranışlarını bağımsız olarak geliştir. Özel uygulama kodunu veya korumalı dosyalarını kopyalama.

## 52. GELİŞTİRME SIRASI

Projeyi kontrollü aşamalar halinde geliştir.

### Aşama 1 — Analiz

- Referans ekran görüntülerini analiz et.
- Özellik matrisi oluştur.
- Teknik kaynakları doğrula.
- Gereksinimleri yaz.
- Proje mimarisini oluştur.
- Geliştirme ortamını kontrol et.

### Aşama 2 — Proje Altyapısı

- Solution oluştur.
- Projeleri oluştur.
- Veri modellerini oluştur.
- Test altyapısını oluştur.
- Geometri bağımlılıklarını ekle.
- CI/build altyapısını oluştur.

### Aşama 3 — Geometry Engine

- Bézier işleme.
- Poligon yaklaşımı.
- Boolean işlemleri.
- Offset.
- Kontur analizi.
- Spatial indexing.
- Geometry Validation.

### Aşama 4 — Smart Divide

- Containment Tree.
- İç ve dış kontur analizi.
- Physical Part Mode.
- Character Preserve Mode.
- Repair Broken Curves.
- Otomatik testler.

### Aşama 5 — CAD Tools

- Corner Detection.
- Dog-bone Inner Corners.
- Extend Nodes.
- Dog-bone Outer Corners.
- T-bone.
- Fillet.
- Inverted Fillet.
- Chamfer.
- Kerf Compensation.
- Start/End Node Extension.
- Otomatik testler.

### Aşama 6 — True Shape Nesting

- NFP.
- IFP.
- Collision Detection.
- Part-in-Part Nesting.
- Minimum Distance.
- Edge Padding.
- Temel yerleştirme motoru.

### Aşama 7 — Optimizasyon

- Genetic Algorithm.
- Rotation Optimization.
- Multi-Start.
- Local Search.
- Caching.
- Parallel Processing.
- Search Timer.
- Search Count.

### Aşama 8 — Custom Container

- Düzensiz levhalar.
- Delikli levhalar.
- Multi-Sheet.
- Artık levha yönetimi.

### Aşama 9 — Ek Nesting Araçları

- Rectangle Nesting.
- Multiply.
- Manual Nesting.
- Lock Position.
- Nesne bazlı ayarlar.

### Aşama 10 — CorelDRAW Bridge

- VBA.
- GMS.
- COM Automation.
- Nesne aktarımı.
- Gerçek vektör çıktısı.
- Undo.
- Hata durumunda rollback.

CorelDRAW entegrasyonunun temel uygulanabilirliğini bu aşamayı beklemeden ilk aşamalarda küçük bir prototiple doğrula. Böylece kritik SDK uyumsuzluklarını erken tespit et.

### Aşama 11 — Kullanıcı Arayüzü

- WPF.
- MVVM.
- Nesting penceresi.
- Smart Divide penceresi.
- CAD Tools penceresi.
- Canlı ön izleme.
- Presets.
- Temalar.
- Türkçe ve İngilizce.

### Aşama 12 — Entegrasyon

- Bütün modüllerin birlikte çalışması.
- Ortak geometri modeli.
- Otomatik hazırlık iş akışı.
- Nihai doğrulama.

### Aşama 13 — Test ve Performans

- Unit Tests.
- Integration Tests.
- Regression Tests.
- Benchmark Tests.
- Hata düzeltmeleri.
- Geometri doğrulaması.
- Gerçek CorelDRAW testleri.

### Aşama 14 — Kurulum ve Teslimat

- Windows Installer.
- Kullanım kılavuzu.
- Geliştirici dokümantasyonu.
- Örnek dosyalar.
- Presets.
- Release Build.

Her aşamadan sonra projeyi derle. Erişilebilir bütün testleri çalıştır. Bulduğun hataları düzelt.

Daha önce çalışan özellikleri sonraki geliştirmelerde bozma.

Bir aşama tamamlanmadan tamamlandığını iddia etme.

## 53. KABUL KRİTERLERİ

Proje aşağıdaki koşullar sağlanmadan üretime hazır kabul edilmemelidir:

- True Shape Nesting gerçek konturlarla çalışıyor.
- Parçalar üst üste binmiyor.
- Parçalar levha dışına çıkmıyor.
- Minimum mesafe doğru korunuyor.
- Kenar boşluğu doğru korunuyor.
- Düzensiz container kullanılabiliyor.
- Birden fazla levha destekleniyor.
- İç boşluklara yerleştirme çalışıyor.
- Rotasyon kısıtlamaları korunuyor.
- Rectangle Nesting çalışıyor.
- Multiply çalışıyor.
- Smart Divide iç boşlukları koruyor.
- Türkçe karakter modları doğru çalışıyor.
- Repair Broken Curves güvenli çalışıyor.
- Dog-bone Inner Corners doğru geometriler oluşturuyor.
- Extend Nodes referans görüntüye uygun davranıyor.
- Normal Fillet ile Node Extension birbirinden farklı çalışıyor.
- Kerf Compensation doğru yönde uygulanıyor.
- Orijinal Bézier geometrileri korunuyor.
- İlgisiz nesneler değişmiyor.
- Çift kesim çizgileri oluşmuyor.
- Manuel nesting doğrulanıyor.
- Presetler gerçekten uygulanıyor.
- CorelDRAW Undo çalışıyor.
- Cancel belgeyi değiştirmiyor.
- Arayüz donmuyor.
- Hesaplamalar iptal edilebiliyor.
- Kritik geometri testleri geçiyor.
- Gerçek CorelDRAW entegrasyon testleri geçiyor.

Geometrik olarak belirsiz veya doğrulanamayan sonuçları kullanıcıya açıkça göster.

Referans görüntüyle benzerlik, tek başına üretim güvenilirliği kanıtı değildir.

## 54. NİHAİ TESLİMAT

Proje sonunda aşağıdaki çıktıları hazırla:

- Eksiksiz kaynak kodları
- Visual Studio Solution (.sln)
- Windows x64 çalıştırılabilir uygulama
- CorelDRAW VBA/GMS entegrasyonu
- Gerekli DLL dosyaları
- Windows kurulum paketi
- Türkçe kurulum kılavuzu
- Türkçe kullanım kılavuzu
- İngilizce kullanım kılavuzu
- Geliştirici dokümantasyonu
- Örnek preset dosyaları
- Örnek SVG test dosyaları
- Oluşturulabiliyorsa örnek CDR dosyaları
- Unit testler
- Entegrasyon testleri
- Benchmark raporları
- LICENSE
- THIRD_PARTY_NOTICES.md
- README.md
- ARCHITECTURE.md
- FEATURES.md
- ROADMAP.md
- CHANGELOG.md

Bulunduğun ortamda üretilemeyen binary dosyalarını sahte olarak oluşturma.

Her teslimat için gerçekten oluşturulduğunu ve test durumunu belirt.

## 55. ÇALIŞMA ŞEKLİN VE SON TALİMATLAR

Şimdi geliştirmeye başla.

Öncelikle proje klasörünü, mevcut geliştirme ortamını, erişilebilir araçları ve `references/` klasöründeki referans ekran görüntülerini incele.

Sadece bana ne yapacağını anlatıp durma.

Gerçek dosyaları oluştur.

Gerçek kaynak kodlarını yaz.

Projenin çalıştırılabilir parçalarını derle.

Testleri gerçekleştir.

Bulunan hataları düzelt.

Özellik matrisini güncel tut.

Her önemli geliştirme aşamasında:

- Nelerin tamamlandığını.
- Nelerin test edildiğini.
- Hangi hataların düzeltildiğini.
- Hangi özelliklerin henüz tamamlanmadığını.
- Varsa ortamdan kaynaklanan engelleri.

proje dokümantasyonuna kaydet.

Bütün projeyi tek seferde yüzeysel olarak üretmek yerine, sağlam çalışan modüller halinde geliştir.

Gereksiz yere sürekli onay isteme. Geri alınabilir ve teknik olarak güvenli kararları kendin ver, aldığın kararları dokümante et.

Ancak gerçek üretim geometrisini değiştiren belirsiz parametreleri, yıkıcı işlemleri ve kullanıcıya ait mevcut dosyalarda yapılacak riskli değişiklikleri varsayım üzerinden uygulama.

Geliştirme ortamında CorelDRAW veya Windows bulunmuyorsa bağımsız motorları, testleri ve kaynak kodlarını geliştirmeye devam et. Gerçek Windows/CorelDRAW doğrulaması gerektiren noktaları açıkça işaretle.

Çalışma oturumları arasında ilerlemeyi korumak için AGENTS.md, ROADMAP.md ve FEATURES.md dosyalarını sürekli güncel tut.

Kullanılabilir süre veya bağlam sınırına ulaştığında projeyi çalışır ve anlaşılır durumda bırak. Bir sonraki geliştirme oturumunda kaldığın yerden devam edebilmek için açık bir görev listesi oluştur.

Herhangi bir aşamada sahte başarı bildirme.

Bu projenin hedefi basit bir demo, örnek makro veya görsel tasarım değildir.

Hedefimiz CorelDRAW içerisinde çalışan, eCut'ın referans olarak gösterilen özelliklerini bağımsız yöntemlerle karşılayan, profesyonel üretimde kullanılabilecek, hassas, güvenilir, hızlı ve genişletilebilir bir CAD/CAM eklentisidir.

**Şimdi proje altyapısını oluşturarak gerçek geliştirmeye başla.**
