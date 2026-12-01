# Mimari

## Bağımlılık yönü

| Modül | Sorumluluk | Bağımlılık |
| --- | --- | --- |
| Core | Milimetre koordinatları, orijinal eğriler, üretim parçası, levha ve yerleştirme sözleşmeleri | .NET |
| Geometry | Bézier parçalama, grid dönüşümü, Boolean, offset | Core, Clipper2 |
| Geometry.Topology | Sınır temas taraması, doğrudan ebeveyn ve dolgu analizi | Geometry içinde ad alanı |
| Geometry.Nesting | NFP/IFP, MaxRects, Multiply, manuel yerleşim, bütçeli arama ve artık levha stoğu | Core, Geometry.Topology, Geometry.Validation, Clipper2 |
| Geometry.Validation | Topoloji, levha ve parça kısıtları ile üretim doğrulaması | Geometry içinde ad alanı |
| SmartDivide | Fiziksel ayırma, verilmiş karakter ilişkileri ve kırık kontur onarım adayları | Geometry |
| CorelBridge | CorelDRAW 2021 x64 STA okuma ve gerçek vektör yazma, Smart Divide, VBA/GMS, Undo ve rollback | Core, Geometry, SmartDivide, Windows COM |
| Geometry.CornerDetection, Geometry.CornerRelief | Yerel teğetler, malzeme tarafı ve kapalı kontur köşe işlemleri | Geometry içinde ad alanları |
| Geometry.Kerf, Geometry.NodeExtension | Takım yarıçapı telafisi, takım merkezi, açık giriş ve çıkış yolları | Geometry içinde ad alanları |
| Engine, CadTools | Üretim iş akışı ve belge entegrasyonu | Core, Geometry, uygun araç modülleri |
| Presentation | Presetler, çalışma alanı tercihleri, ön izleme sözleşmeleri ve iptal | Core, Geometry |
| Desktop | WPF/MVVM, vektör tuvali, erişilebilirlik ve belge oturumu | Presentation, CorelBridge |
| Installer, Benchmarks | Paketleme ve ölçüm | İlgili üst düzey modüller |

İlk beş çalışır bileşen derleme kapsamındadır. Yeni bileşenler işlevleri geldikçe solution'a eklenir.

## Geometri ve COM sınırları

- Orijinal eğri değişmez çizgi ve kübik Bézier segmentleri taşır. Kapalı kontur son segmentte başlangıç noktasına dönmelidir.
- Hesaplama grid'i 0,00001 mm adımlıdır. Koordinat aralığı ±1 milyar mm'dir. Int128 yön/işaretli alan hesabı büyük koordinatlarda taşmayı önler. Clipper2 işlemleri poligon döndürür.
- De Casteljau bölmesi her kontrol noktasını kirişin tolerans kapsülüne alır. Eğri tahmini için başlangıç toleransı 0,01 mm. Bütçe tükenmesi ve sayı hassasiyeti hata üretir.
- Topoloji sıralı sınır kutusu taramasıyla aday kenar çiftlerini ön eler. Kenarların teması/kesişmesi grid üzerinde test edilir. Eğri çiftleri arasındaki yaklaşım belirsizliği ayrı bildirilir. Kutu hiyerarşisi olası ebeveynleri uzamsal olarak sınırlar. Gerçek kapsama testiyle alanı en küçük kapsayan kontur doğrudan ebeveyn seçilir. Yoğun, üst üste binen sınır kutularında aday tarama maliyeti büyür.
- Even-Odd derinlik değişimini kullanır. Non-Zero her sınırdaki winding geçişini kullanır. Redundant sınırlar fiziksel ayırmada inceleme gerektirir. Fiziksel ayırıcı tek kaynak şekle uygulanır ve açık konturları ayrı döndürür.
- Son kontrol nominal parçayı levha ve diğer parçalarla karşılaştırır. Çakışmada Boolean alanı, mesafede en yakın kenarlar ve Bézier/grid hata payı kullanılır. Takım yolları levhaya, komşu malzemeye ve diğer parçaların süpürdüğü alana göre doğrulanır. Aynı parçada yolların uçları birleşebilir. Ortak kesim aralığı çift kesim olarak raporlanır.
- COM yalnız STA üzerinde çalışır. Belge/sayfa/pencere, birim, orijin, seçim kimliği, orijinal düğümler ve temel görünüm bilgisi uygulama öncesi yeniden okunur. Smart Divide özgün Corel eğrisinin kopyasında alt konturları seçer. Onarım açıkça seçilen delikleri özgün eğriyle birleştirir. İşlem tek Undo grubuna alınır.
- Düzenlenebilir sanatsal metnin ön izlemesi geçici belge kullanır. Karakter eşlemesi geçici kopyadaki her grafeme atanmış native metin rengi ve özgün segment karşılaştırmasıyla doğrulanır. Birebir eşleşmeyen metin elle ilişkilendirilir. Kaynak metinde dönüşüm ayrıca onaylanır.

## Köşe rahatlatma

- `CornerDetector.Detect` kapalı bölgeyi ve delik rollerini doğrular. Her düğümde gelen ve giden çizgi ya da kübik Bézier teğetinden imzalı yön değişimini çıkarır. Malzeme iç açısı kontur yönü, topolojik rol ve seçilen kesim tarafıyla hesaplanır. Açı filtresi varsayılan olarak 5° teğet yön değişimine uygulanır.
- `CornerRelief.Apply` Dog-bone için daireyi düğümde kurar. Extend Nodes daireyi dar açıortay üzerinde etkin yarıçap kadar kaydırır. İsteğe bağlı negatif merkez ofseti bu mesafeyi 0 ile yarıçap arasında kısaltır. İç köşedeki yay açıklığı malzeme tarafına genişletir. Dış köşedeki yay korunacak ucun içine girer.
- Çizgi-daire kesişimi analitik çözülür. Kübik Bézier için karesel uzaklığın Bernstein katsayıları tek iç kökü doğruladıktan sonra kök ikiye bölünerek bulunur. De Casteljau yalnızca iki komşu segmenti kısaltır. Doğrulanamayan kök, kısa kenar veya dar bölge neden koduyla atlanır.
- Yeni yay gerçek kübik Bézier segmentlerinden oluşur. Bir dilim en fazla 90° içerir ve radyal hata sınırı toleransın dörtte birinden büyükse yeniden bölünür. İşlem yönü her köşenin yerel malzeme yamasıyla, bütün sonuç ise kapalı geometri, kontur rolleri ve ebeveynleriyle doğrulanır. İsteğe bağlı minimum köprü kalınlığı yeni bağlantıları diğer kenarlara ve kabul edilen bağlantılara göre denetler. [Teğet kübik yay yaklaşımı](https://spencermortensen.com/articles/bezier-circle/)
- Sonuç nominal geometriyi ve kesim geometrisini ayrı taşır. Sınırlar kübik eğrilerin gerçek ekstremumlarından hesaplanır. Yeni yay düğümleri ve bağlantıları işlem sonucu üzerinde işaretlenir. Aynı sonucu yeniden vermek bu düğümlere ikinci rahatlatma uygulanmasını önler. CDR dosyası üzerinden bu işaretlerin kalıcılığı köprü aşamasında ele alınacak.
- T-bone merkezi bir yarıçap kadar seçilen komşu teğete kaydırır. İlk/ikinci ve kısa/uzun kenar seçimi vardır. Otomatik seçim uzun kenardan başlar, aday güvenli uygulamaya izin vermezse diğer kenarı dener. Manuel azimut komşu teğetlerden biriyle hizalanır. Karşı kenar daireye düğümde teğetse özgün düğüm korunabilir.
- Fillet iki komşu eğrinin normal ofsetlerini kesiştirir ve teğetliği doğrular. Inverted Fillet aynı kesim noktaları etrafında yayı ters kavisli kurar. İzin verilirse yarıçap uygun bir aday bulunana kadar kontrollü adımlarla azaltılır. Chamfer tek bir çizgi ekler. İki mesafe düğümden kesim noktasına kiriş mesafesi olarak ölçülür. Açılı mod, giriş kesim noktasındaki teğetten çıkan ışın ile giden eğrinin tek kesişimini bulur.

## Kerf ve açık takım yolları

- `KerfCompensation.Apply` lazer kesim genişliği veya CNC takım çapı için yarım ölçüyü kullanır. Otomatik telafi dış sınırı büyütür ve deliğin takım merkezini içeri alır. El ile iç ve dış yönler her kapalı kontura göredir. Merkez modu özgün eğriyi takip eder. Çözüm yerel Clipper2 ofset kılavuzundan, hata sınırı denetlenerek çizgi ve kübik segmentler üretir.
- Kerf sonucu nominal geometriyi, telafi edilmiş kapalı takım merkezi vektörlerini ve hesaplama amaçlı süpürme zarfını ayrı sunar. Yeniden hesaplama nominal geometriden başlar. Kaybolan, bölünen veya başka sınırla kesişen konturlar üretim yolunu geçersiz kılar.
- `NodeExtension.Create` veya `CreateForKerf` seçilen segment ve parametrede bağımsız açık giriş/çıkış yolları kurar. Teğet, açılı düz ve dairesel yollar desteklenir. Kerf ile birleştirmede bağlantı takım merkezi konturuna yapılır ve gerçek takım yarıçapı levha ve komşu parça kontrollerinde kullanılır. Yolun merkez çizgisi korunacak nominal malzemeye girdiğinde sonuç reddedilir.

## Gerçek kontur yerleştirme

- Gerçek dolgu bölgeleri, çizgi ve kübik Bézier kaynaklarından 0,00001 mm grid üzerinde çıkarılır. Varsayılan eğri yaklaşımı 0,001 mm. Kesim yolları verilirse, takımın süpürdüğü bölge aday hesabında dolu kabul edilir. Sonuç kaynak geometriyi olduğu gibi bırakır ve yalnızca dönme/öteleme bildirir.
- NFP için her dolu bölge konveks hücrelere ayrılır. Delikli ve konkav bölgelerde Clipper2 üçgenlemesinin toplam dolu alanı kontrol edilir. Sabit hücre ile hareketli hücrenin negatifinin Minkowski toplamı alınır. Hücre toplamları birleştirilir ve iki parça arasındaki boşluk kesirli grid ve Bézier yaklaşım paylarıyla yuvarlak ofset olarak uygulanır. [Konveks ayrışım ve Minkowski toplamı](https://doc.cgal.org/6.2/Minkowski_sum_2/index.html)
- IFP, olası öteleme aralığından levha dışı bölgelerin ve levha deliklerinin NFP'sini çıkarır. Sınırlayıcı dikdörtgen yalnızca öteleme aralığını ve dış sınır boşluğunu belirler. Tam sığmanın nokta veya çizgi olarak kaldığı durumlarda, poligon alanından bağımsız sınır kesişimleri ve temas hizaları da denenir.
- `AllowInside` parçalar arasındaki delik kullanımını belirler. Kapalı delikler kullanım dışı tutulduğunda her iki parçanın dolu dış silueti kontrol edilir. Dışarıya açılan konkav girintiler kullanılabilir. Levhanın kendi delikleri her durumda malzeme dışıdır.
- Başlangıç politikası parçaları giriş sırasıyla işler ve izinli açılardaki adayları sol-alt konuma göre karşılaştırır. Açı verilmediğinde 0° kullanılır. Sonuç için `PlacementValidation` levha, mesafe, çakışma ve takım yollarını bağımsız denetler. Sıfır mesafede nokta teması kabul edilebilir. Ortak kesim kenarı varsayılan olarak reddedilir. Aday veya Minkowski bütçesi tükendiğinde `SearchLimit` bildirilebilir.

## Yerleşim optimizasyonu

- `NestingOptimizer.Search` tek levhada önce giriş sırasını ve otomatik açı seçimini dener. Çoklu başlangıç, sınır kutusu alanı ve dolu alan için artan ve azalan sıraların yanı sıra genişlik, yükseklik, çevre, köşe sayısı ve seed ile karıştırılmış sıra kullanır. Birbirinin aynısı olan ölçü sıraları atlanır.
- Genetik aday parça kimliklerinin permütasyonunu ve her parça için otomatik veya belirli bir izinli açıyı taşır. Turnuva seçimi, sıralı çaprazlama, sırada taşıma ve açı mutasyonu kullanılır. En iyi 12 farklı aday korunur. Yerel arama elit adaydan izinli açıyı değiştirme, komşu parça takası veya yerleşmeyen parçayı öne alma ile komşu çözümler üretir. [Genetik seçim ve operatörler](https://github.com/DEAP/deap/blob/master/deap/algorithms.py)
- Her aday gerçek kontur motorunda baştan kurulur ve nihai üretim doğrulamasından geçer. Puan önce yerleşen parça sayısını karşılaştırır. Eşitlikte hedefe göre Y ekseninde kullanılan uzunluk veya levhanın alt-solundan yerleşim zarfına uzanan alan küçültülür. Kesim sırası ve çoklu levha hedefleri daha sonraki aşamalara bağlıdır.
- Adaylar en fazla dört işçiyle değerlendirilebilir. Sabit dört adaylık grupta sonuçlar üretilme sırasıyla işlenir. Yalnız adet sınırı kullanıldığında aynı girdi, seed ve yazılım sürümü işçi sayısından bağımsız olarak aynı yerleşimi döndürür. Zaman sınırı tamamlanabilen aday kümesini çalışma süresine bağlar.
- Adet sınırına ilk geçiş de dahildir. Süre sınırı girdi hazırlığında başlar ve iptal sinyali geometri döngülerine taşınır. Tek bir Clipper2 çağrısı döndüğünde yeniden kontrol edilir. Süre dolduğunda veya iptal edildiğinde yalnızca bitmiş ve doğrulanmış adaylar sonuç olabilir. Bunlardan hiçbiri hazır değilse sonuç alanı boştur. [Zaman sınırlı iptal kaynağı](https://learn.microsoft.com/en-us/dotnet/api/system.threading.cancellationtokensource.-ctor?view=net-10.0)
- Önbellek tek arama yaşar ve dönmüş geometriyi, NFP'leri ve levhanın IFP dışlama bölgelerini tutar. Kaynak çizgi/Bézier koordinatları, kontur rolleri ve dolgu biçimi, takım yolu ve yarıçapı, dönme merkezi, açı ve etkin boşluk anahtarı belirler. Levha, tolerans ve yerleştirme seçenekleri bu arama boyunca sabittir. Her tablo giriş ve toplam poligon köşesi sınırıyla çalışır. Yeni arama güncel girdiden başlar.

## Çoklu levha ve artık stok

- `MultiSheetNesting.Preview` işaretlenen kaynak konturları ve stoktaki fiziksel levhaları işler. Her levha bir dış sınır ve varsa delikler taşır. Seçilen levha ve hariç tutulan kimlikler parça listesinden ayrılır. Adaylar yalnızca seçilen levhanın gerçek malzeme bölgesiyle hesaplanır ve her levha bağımsız geometri doğrulamasından geçer.
- Seçim sırası ayarlanır. Yalnız artık, artık ardından standart veya yalnız standart stok kullanılabilir. Artık kullanımında seçili levhalar kayıtlı artıklardan önce denenir. Her dolu sonuç benzersiz bir levha kimliği ve sıra numarası alır. Uyumlu malzeme, kalınlık, renk, katman ve yön kısıtları korunur. Stok adedi ile maksimum levha sayısı ayrı denetlenir. İstenirse Aşama 7 araması her aday levha için etkinleştirilebilir.
- Kullanılmış stok geometrisinden parça ve takım yolu zarfı çıkarılır. Eğri ve grid toleranslarında eski malzeme içeri, kesim bölgeleri dışarı ofsetlenir. Kontur ağacı delikleri korur ve ayrılmış dış bölgelerin her biri bir fiziksel stok adayı olur. Yeni artıklar doğrulanmış grid vektörleri olarak saklanır. En küçük artık alanı varsayılan olarak 1 mm² ve ayarlanabilir. Geometri doğrulamasını geçemeyen artık kaydedilmez. Kütüphaneye kayıtlı levhalardan üretilen artıklar otomatik işlenir. Seçili kaynak vektörlerin fiziksel takibi belge entegrasyonuna bağlıdır. [Clipper2 kontur ağacı](https://angusj.com/clipper2/Docs/Units/Clipper.Engine/Classes/PolyTree64/_Body.htm)
- `SheetStockLibrary` bellek içinde veya sürümlü JSON ile çalışır. Kayıtlar kaynak doğru ve Bézier segmentlerini, delikleri, stok kodunu, ölçü ve alanı, malzeme bilgilerini ve adedi taşır. Ön izleme salt okunur bir stok anlık görüntüsüyle çalışır. Onay, anlık görüntü sürümünü doğrular ve tüketimle yeni artıkları tek işlemde yayımlar. Kısmi yerleşim açıkça onaylanmalıdır. JSON yazımı aynı dizindeki geçici dosyanın yer değiştirmesiyle yapılır. [Dosya değiştirme API'si](https://learn.microsoft.com/en-us/dotnet/api/system.io.file.move)

## Dikdörtgen, çoğaltma ve manuel yerleşim

- `RectangleNesting` MaxRects boş dikdörtgenlerini parçanın döndürülmüş sınır kutusu ve tek seferlik minimum aralıkla böler. Kısa kenar uyumu ve sol-alt seçenekleri `RectanglePreset` içinde saklanabilir. Düzensiz levhada aday kutunun tamamı gerçek kullanılabilir alana sığmalıdır. İzinli açılar, malzeme yönü ve takım yolu zarfı korunur. Başarılı yerleşim ayrıca özgün parça konturlarıyla yeniden doğrulanır. True Shape konkav girintileri ve izinli parça deliklerini kullanabilir. Rectangle her parçanın sınır kutusunu rezerve eder. [MaxRects araştırması](https://github.com/juj/RectangleBinPack)
- `MultiplyNesting.Preview` her kaynak veya birleşik grup için yeni kopya kimlikleri ve rijit dönüşümler üretir. Kaynak eğrileri paylaşılır ve değişmez. Paketleme ve satır/sütun modları True Shape, Rectangle, özel levha ve çoklu stokla çalışır. Dizilimde yatay ve dikey aralıklar bağımsızdır. Paketleme modunda iki istekten büyük olan aralık alt sınır olur. Dönüşümlü dizilim uygun açılar arasından 180° farkı tercih eder. Maksimum adet araması stok alanı, aday sınırı ve levha adediyle sınırlı sezgisel aramadır.
- `ManualNestingSession` kesin koordinat, çoklu taşıma, döndürme, hizalama, başka levhaya geçiş ve Undo/Redo için doğrulanabilir taslak döndürür. Geçersiz ve eski taslaklar uygulanamaz. Otomatik yeniden yerleştirme kilitli parçaları aynen taşır ve kalanları etraflarına dizer. Stok planından açılan oturum doğrulama ayarlarını devralır ve düzenleme sonrası artıkları yeniden hesaplar.
- `NestingObjects` açık nesne ayarlarını genel ayarlardan önce uygular. Geometri toleransı, ayrık açı listesi, renk üzerinden toplu ayar, kaynak levha, tamamen hariç tutma ve sabit engel seçenekleri vardır. Sabit engel doğrulamaya katılır ve kesim listesine eklenmez. Yaklaşım profilleri High için 0,0005 mm, Middle için 0,001 mm ve Low için 0,01 mm kullanır. Auto yerleştirme toleransını alır ve Custom açık bir mm değeri alır. Etkileşim olayları ve belgeye uygulama Aşama 10 ve 11'e bağlıdır.

## CorelDRAW belge yazma

- VBA başlatıcısı pencere, belge ve sayfa indeksleriyle birlikte seçimin `StaticID` değerlerini köprüye verir. Oturum kaynak kapalı alt konturlarını, dolgu kuralını, grup altındaki eğrileri, katmanları ve desteklenen görünümü milimetre cinsinden yakalar. Uygulamadan hemen önce belge ve kaynaklar tekrar karşılaştırılır.
- Yerleşim sonucu onaydan sonra ayrı sayfalara, CAD vektörleri kaynak katmana yazılır. Aynı katmandaki grup bileşenleri yeniden gruplanır. CorelDRAW `CreateSubPath`, `AppendLineSegment`, `AppendCurveSegment2` ve `Layer.CreateCurve` ile gerçek eğrileri oluşturur. Yazılan vektörler CorelDRAW'un 0,0001 mm koordinat çözünürlüğüyle yeniden okunup kontrol edilir. Levha ve aralık denetimi yazılan koordinatlarla tekrar çalışır. [CorelDRAW 2021 Layer.CreateCurve](https://community.coreldraw.com/sdk/api/draw/23/m/layer.createcurve)
- Belgede tek komut grubu kullanılır. Ara hata oluştuğunda grup kapatılır, bir Undo ile çıktı alınır ve kalan kaynaklar yeniden doğrulanır. Birim, orijin, referans noktası, seçim, sayfa ve geçici uygulama ayarları geri yüklenir.
- CorelDRAW'un `GMSManager` ve VBA düzenleyicisi kaynak modülü gerçek bir GMS dosyasına yazar. Program kullanıcı çalışma alanı için CorelDRAW'un kendi komut özelleştirmesini kullanacak VBA komutlarını ve özgün ikonları sağlar. [CorelDRAW 2021 GMS kılavuzu](https://product.corel.com/help/CorelDRAW/540111147/CorelDRAW-en/CorelDRAW-Macros.html)

## WPF çalışma alanı

- `StudioViewModel` girdi alanlarını, presetleri ve komutları yönetir. `PreviewCoordinator` değişiklikleri 230 ms toplar, eski işi iptal eder ve kullanıcıya yalnız güncel sonucu yayınlar. Son doğrulanmış görünüm iptalde korunur. Açık yeniden hesaplama seçili optimizasyon bütçesini kullanır. Canlı çalışma tek yerleştirme geçişiyle başlar.
- `StudioBackend` CorelDRAW oturumunu UI STA üzerinde yakalar. Arka plan hesaplama özgün konturların yönetilen kopyalarını kullanır. Belgeye uygulama yine STA üzerinde çalışır ve Aşama 10 kaynak kimliği denetiminden geçer.
- WPF tuvali `StreamGeometry` ile çizgi ve kübik Bézier parçalarını, levha dış çizgisini ve dolgu kuralını çizer. Sayfalar ayrı gösterilir. Renk teması belge görünümünü etkilemez. Fare ve klavye zoom/pan ile nesne listesi seçimi eşlenir.
- Arayüz TR/EN kaynakları, WPF odak işaretleri, UI Automation adları ve canlı durum bölgesi taşır. Yüksek kontrastta Windows sistem renkleri kullanılır. DPI manifesti PerMonitorV2 kullanır. [WPF UI Automation](https://learn.microsoft.com/en-us/dotnet/api/system.windows.automation.automationproperties?view=windowsdesktop-10.0)
- Preset ve tercihler `%LOCALAPPDATA%/NestingPro` dizininde JSON olarak saklanır. İçe aktarma veri tiplerini ve ölçü aralıklarını denetler. Dışa aktarma mevcut dosyanın üzerine yazmaz. CAD varsayılan ölçüsü 2,750 mm ve ölçü türü seçimi açık bırakılır.

## Windows x64 dağıtımı

`integration/installer/Build-Installer.ps1`, win-x64 paket kilitlerini kullanarak masaüstünü ve CorelDRAW köprüsünü Release olarak yayımlar. Gerekli .NET Desktop çalışma zamanı, uygulama dosyaları, kılavuzlar, lisanslar, örnekler, VBA kaynağı ve ikonlar aynı MSI içindedir. WiX derleyicisinin sürümü `.config/dotnet-tools.json` dosyasında sabitlenmiştir.

`NestingPro.wxs` geçerli Windows kullanıcısı için kurulum yapar. Windows sürümünü, CorelDRAW 2021 COM kaydını ve VBA çalışma zamanını arar. Bir GMS girdisi verilirse MSI, uygun kurulumda CorelDRAW'ın standart kullanıcı GMS klasörüne o dosyayı ekler. Paket, daha önce kendisine ait olmayan aynı adlı GMS'yi korur. VBA komutları kullanıcı kayıt defterindeki uygulama yolunu ve seçili CorelDRAW belge bağlamını kullanarak masaüstü aracını açar.

Yükseltmeler aynı yükseltme kimliğini ve önceki kurulum yollarını kullanır. MSI, kurduğu dosyaları ve kayıtları takip eder. Preset dizinindeki kullanıcı dosyaları ayrı kalır. Dağıtım ve kabul testinin komutları [TESTING.md](TESTING.md) dosyasındadır.

## Teknik kaynaklar

- Desteklenen hedef .NET 10 LTS ve Windows 11 x64. Windows 10 hedefi, Microsoft'un desteklediği Enterprise/LTSC sürümleriyle sınanacak. Geliştirme hostunda başlangıçta .NET 8.0.428 ve CorelDRAW 23.1.0.389 x64 vardı. [.NET yaşam döngüsü](https://dotnet.microsoft.com/en-us/platform/support/policy/dotnet-core) · [Windows sürümleri](https://learn.microsoft.com/en-us/dotnet/core/install/windows)
- Corel 2021 SDK ve yerel VGCore metaverisi kullanıldı. Örnek olarak Curve.GetCurveInfo() bir CurveElement dizisi, GetPolyline(Int32) bir Curve döndürür. BreakApartEx dönüşü ShapeRange, ShapeRange.Combine dönüşü Shape. Document.BeginCommandGroup(String) ve EndCommandGroup() yazma aşamasının adaylarıdır. SubPaths sınıfı sayfa önbelleği boş döndüğünde koleksiyon imzası yerel interop üzerinden doğrulandı. [CorelDRAW 2021 SDK](https://community.coreldraw.com/sdk/api/draw/23/) · [Curve](https://community.coreldraw.com/sdk/api/draw/23/c/curve) · [SubPaths](https://community.coreldraw.com/sdk/api/draw/23/c/subpaths) · [Segment](https://community.coreldraw.com/sdk/api/draw/23/c/segment)
- Clipper2 2.0.0 yönetilen bağımlılıktır ve Boolean/offset için kullanılır. SVGnest, NFP ve arama tasarım referansıdır (MIT). Deepnest deposunun belirtilen dalında kök lisans doğrulanamadı. libnest2d LGPL-3.0 ve C++ bağımlılıklarına sahip alternatif. Bu üç referanstan kaynak kod alınmadı. [Clipper2](https://github.com/AngusJohnson/Clipper2) · [SVGnest](https://github.com/Jack000/SVGnest) · [Deepnest](https://github.com/Jack000/Deepnest) · [libnest2d](https://github.com/tamasmeszaros/libnest2d)
- eCut İngilizce site ve Smart Divide sayfası HTTPS isteğinde 502 döndürdü. MacroMonster Nesting sayfası özel container, elle ilk yerleştirme ve tekrar hesaplamayı belgeliyor. UI/UX referansından erişilebilirlik, odak ve tutarlı durum ilkeleri değerlendirildi. [eCut](http://eng.e-cut.ru/) · [eCut Smart Divide](http://eng.e-cut.ru/index.php?view=function&functionid=15) · [MacroMonster Nesting](https://macromonster.com/Nesting.htm) · [UI/UX referansı](https://github.com/nextlevelbuilder/ui-ux-pro-max-skill)
