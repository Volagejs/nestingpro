# Test ve doğrulama

0.17.3 canlı regresyonu: aynı 11 harfli seçime üç Smart Divide başlatması yapıldı. 0.17.2 ile iki işlem nesne veya seçim hatası verdi. 0.17.3 ile tek işlem 11 eğri oluşturdu, iki tekrar yazım yapmadan sonlandı ve tek Undo metni geri getirdi.

0.17.2 canlı hız ölçümü: Aynı 11 karakterli Humnst777 BT yazısı ayrı CorelDRAW 2026 deneme belgelerinde eski sürümle 20,77 saniye ve yeni sürümle 5,68 saniyede ayrıldı. Süre komut başlatma ve CorelDRAW yazımını içerir. Her iki sürüm 11 eğri oluşturdu ve tek Undo ile metni geri getirdi.

0.17.1 CorelDRAW 2026 kabulü: kesişen konturlar içeren eğride 24 özgün kontur korunarak 18 nesne oluşturuldu. Canlı regresyon testinde ÖÇ ve İA içeren iki satırlı paragraf dört karaktere ayrıldı. Ctrl+Z açık metni geri getirdi.

CorelDRAW 2026 panel testi: deneme belgesinde ADA yazısını seçip panelde Smart Divide düğmesine basınca üç eğri seçili kaldı. Kurulu panelde Kontura göre diz üç parçayı tek levhaya yerleştirdi. Tamam yeni CorelDRAW sayfasına üç eğri yazdı ve her birinin iç konturunu korudu.

0.16.1 canlı kontrolü: Arial Bold KUTU HARF seçimi, 5 mm aralık ve 10 mm kenar payı. CorelDRAW 2026 üzerinde gerçek kontur sonucu 6/8’den 8/8’e, dikdörtgen sonucu 0/8’den 8/8’e çıktı. Her iki önizleme ayrı test sayfalarına uygulandı.

## CorelDRAW 2026 kabulü

2026 hedefinde ilk olarak kilitli Release derlemesini, xUnit, WPF, tam benchmark ve standalone MSI testini çalıştırın. Windows x64 üzerinde CorelDRAW 2026 ve VBA kurulduğunda köprü ile sırasıyla `--integration-probe`, `--fixture`, `--smart-fixture`, `--write-fixture` ve `--acceptance-fixture <yeni-klasör>` çalıştırın. GMS kabulünü yeni bir `NestingProCorel2026.gms` dosyasıyla uygulayın. Tam MSI için `-RequireCorel` ile kurulum testini, ardından sekiz araç düğmesini ve iki oturum/kapanış adımlarını doğrulayın.

Windows 11 x64 yapı 26300, .NET SDK 10.0.404 ile kilitli restore ve Release derlemesi 0 uyarı ve 0 hatayla geçti. 210 xUnit testi, WPF smoke, tam benchmark ve 0.15.0 standalone MSI kurulumu, çalıştırması, preset koruması ve kaldırması geçti. CorelDRAW 27.0.0.121 üzerinde seçim, Smart Divide, CAD, yerleşim, stil, kaynak koruma, rollback, tek Undo, Apply/Cancel ve 1.000 gerçek eğri kabulü geçti. CorelDRAW GMS oluşturdu, yükledi, 20 komutu listeledi ve doğrulama makrosunu çalıştırdı. Tam MSI ile WPF gerçek belgeye yazdı. Aynı adlı yabancı GMS korundu. Sekiz komutlu araç çubuğu silinip aynı komut kimlikleriyle yeniden oluşturuldu. İkinci CorelDRW işlemine ait yabancı pencere ve bu işlem kapandıktan sonraki eski pencere bağlamı reddedildi.

### Önceki sürümün test kayıtları

## Geliştirme ortamı

| Bileşen | Gözlem |
| --- | --- |
| İşletim sistemi | Windows 11 25H2, 10.0.26200, x64 |
| .NET | Sistemde 8.0.428 bulundu. Microsoft SDK 10.0.404 SHA-512 doğrulandı ve çalışma alanındaki `.dotnet` klasörüne açıldı. |
| CorelDRAW | Graphics Suite 2021 x64, 23.1.0.389. Sürüm 23 COM kaydı ve yerel VGCore SDK doğrulandı. CdrVBA.dll ve VbaIntegration.dll dosyaları mevcut. |
| Git ve CI | Git 2.56.0 ve özel GitHub `origin/main`. Windows CI'da kilitli geri yükleme, Release ve xUnit çalıştırılır. |

## Bağımsız xUnit testleri

- Release build 0 hata, 0 uyarı. Paket kilitleriyle yerel geri yükleme başarılı.
- 201 geçti, 0 başarısız, 0 atlandı. Geometri, CAD araçları, optimizasyon, fiziksel stok, yerleşim, WPF ön izleme koordinasyonu ve preset verileri doğrulandı.
- Smart Divide testleri yedi konturlu ABO, dokuz konturlu 888, iç içe dört seviye, Even-Odd ve Non-Zero, açık konturlar, konkav oyuk, uzamsal indeks, Türkçe karakter ilişkileri, kırık eğri adayları ve 2.000 konturlu bölmeyi kapsıyor.
- İlk çalıştırmada üç test koleksiyon kimliği karşılaştırması nedeniyle başarısız oldu. Kontrol, ayırıcının koruduğu özgün kontur örneklerinin kimliğine ve beklenen adede taşındı.

```powershell
dotnet restore NestingPro.sln --locked-mode
dotnet build NestingPro.sln -c Release --no-restore
dotnet test NestingPro.sln -c Release --no-build --no-restore --logger "trx;LogFilePrefix=unit-tests" --results-directory artifacts/test-results
```

Yalıtılmış test işleminde VSTest özel geçici dizin uyarısı verirse yazılabilir dizin atayın. Son yerel testte `$env:VSTEST_ARTIFACTS_BASE_DIRECTORY = Join-Path (Get-Location) 'artifacts/vstest'` kullanıldı. [Microsoft test dizini notu](https://learn.microsoft.com/en-us/dotnet/core/compatibility/containers/11/vstest-artifacts-base-directory)

### Aşama 5 geometri testleri

Kare delikte dört rahatlatma, 30°–120° açıklıklar, 5° teğet filtresi, 2,750 mm çap/yarıçap ayrımı, yansıma, dönüş, ters kontur yönü, L/U konturları ve Bézier kesişimi doğrulandı. Dar köşe ve köprü koruması, kendini kesen kaynak, tek düğüm seçimi, korunmuş yaylarla tekrar uygulama ve iptal kapsanıyor. Testler 1.000 bağımsız parça üzerinde çalıştı ve Smart Divide ile yerleşim doğrulamasının yeni kesim geometrisini doğru tükettiğini gösterdi.

Test ölçüleri analitik CAD örneklerinden geliyor. Ekran görüntüleri yay yönünü gösteriyor ve ölçü kalibrasyonu için CDR veya ölçekli SVG gerekiyor. Bu aşamanın CAD araçları bağımsız geometri düzeyinde sınandı.

T-bone testleri 60°, 90° ve 120° köşelerde merkez, yay, karşı kenar ve yön seçeneklerini doğrular. Fillet, ters kavis ve chamfer testleri çizgi/Bézier teğetliğini, ölçüleri, cebirsel açı çözümünü, açık yarıçap azaltma iznini ve topoloji korunmasını sınar. Kerf testleri lazer/CNC yarıçapı, delik kaybı, sınır bölünmesi ve süpürme zarfını kapsar. Başlangıç/bitiş testleri kapalı nominal geometriyi koruyan açık yolları, kerf takım merkezine bağlantıyı ve güvenlik mesafelerini doğrular. Yerleşim testlerinde çapları nedeniyle çakışan takım yolları ve yinelenen kesim aralıkları ayrı sınanır.

### Aşama 6 yerleştirme testleri

22 senaryo NFP öteleme alanı, Öklid mesafeli yuvarlak boşluk, O biçimli kavisli parça içine yerleşme, iki delik, Non-Zero ada, L/U girintileri, eğri levha sınırı, levha deliği ve ayrık levha bölgelerini karşılaştırır. Ayrıca delikte tam sığma, eşit ve farklı dikdörtgenler, 2 mm parça aralığı, 10 mm kenar boşluğu, sıfır mesafede ortak kenar seçimi, 90° ve 180° dönüş, malzeme yönü, takım yolu, kimlikler, bütçe ve iptal doğrulanır.

Tam sığmada alanı kalmayan öteleme bölgeleri için sınır ve temas adayları yeniden doğrulanır. İlk test turunda noktasal sığmaların devre dışı kalması ve çizgi üzerindeki adayların sıralanması düzeltildi. Her kabul testi, son yerleşim listesini ayrı `PlacementValidation` çağrısıyla yeniden kontrol eder.

### Aşama 7 optimizasyon testleri

19 senaryo tek geçiş, çoklu başlangıç, genetik ve yerel arama, izinli açı seçimi, malzeme yönü ve dönüşü kapalı parçaları kapsar. 6 × 4 mm levhada tek geçişte iki, aramada üç parça yerleşti. Başka bir işte bir parçanın 90° dönüşü toplam kullanılan uzunluğu 5 mm'den 3 mm'ye düşürdü. Uzunluk ve alan hedeflerinin 75° ve 0° seçtiği ayrı örnek doğrulandı.

Adet sınırı ilk geçiş dahil 1, 2, 7 ve 19 adayla sınandı. Denetimli saat, süre ve adet birlikte açıkken her iki sınırın önce dolduğu durumları doğruladı. Gerçek sistem zamanlayıcısı paralel aramada sınandı. Süre girdi okunurken dolduğunda yerleşim yoktur. İlk geçişten sonra iptalde tamamlanan doğrulanmış yerleşim korunur.

Aynı seed ile seri ve paralel arama eşit yerleşim üretti. Geometri, NFP ve IFP önbellek vuruşları ölçüldü. Önbellek açık ve kapalıyken yerleşimler eşleşti. Değişen levha, parça geometrisi, tolerans, boşluk ve takım yolları yeni işte tekrar doğrulandı. Kabul edilen yerleşimler orijinal parça kısıtlarıyla bağımsız olarak yeniden denetlendi.

### Aşama 8 çoklu levha ve stok testleri

19 senaryo L/U levhaları, kavisli ve delikli levhayı, minimum aralığı, kenar boşluğunu, seçili kaynakları, farklı boyut ve malzeme yönlerini ve üç stok önceliğini kapsar. Her levha bağımsız olarak tekrar doğrulandı. Kaynak kimlikleri yerleşen, yerleşmeyen, container ve hariç tutulan kimliklerle karşılaştırıldı.

Fiziksel adet ve maksimum levha sınırının nedenleri ayrıştırıldı. Ön izleme JSON dosyasını değiştirmedi. Açık kısmi onay, tekrar onay, eski stok sürümü, iki eşzamanlı onay, stok kodu çakışması ve katalogdan çıkarma test edildi. Dosya yeniden açıldığında kaynak Bézier kontrol noktaları, delikler ve malzeme bilgileri korundu.

6 × 6 mm artık bir sonraki işte kullanıldı. Köprü biçimli levha kesildiğinde üç artık ayrı stok kayıtlarına dönüştü. Delik ve takım süpürmesi artık alana eklenmedi. İlk turda kavisli levhanın gerçek konturu yapay dış çerçeveye tek noktada temas ettiğinde oluşan boşluk topolojisi düzeltildi.

### Aşama 9 ek yerleşim araçları testleri

24 senaryo MaxRects ölçütlerini, 2 mm aralığı ve 1 mm kenar boşluğunu, malzeme yönünü, dönme merkezini, özel levha deliğini ve çoklu stok adedini sınar. Bir L parçası True Shape ile aynı L levhaya sığdı. Rectangle modunda sınır kutusu reddedildi ve bağımsız doğrulama küçük parçanın güvenli yerleşimini kabul etti.

Multiply testleri 2 × 3 düzende 1 mm yatay ve 2 mm dikey aralığı, 180° dönüşümlü düzeni, otomatik dönüşle dört kopyanın sığmasını, orijinal grup konturlarını, iki levhada sekiz kopyayı, güvenli aday tavanını ve kısmi onayı kapsar.

Manuel testler çakışmayı, yetersiz açıklığı, izinsiz açıyı, eski taslağı, renk uyumsuzluğunu, hassas taşıma ve hizalamayı, Undo/Redo ve başka levhaya taşımayı kapsar. İki otomatik motorda da sabit parçaların rijit dönüşümleri korunur. Engelli levhanın stoğu tüketilmeden aynı türdeki bir sonraki fiziksel levha kullanılabilir. Manuel hareketten sonra artık stok geometrisi yeniden üretildi. Nesne yaklaşımı, açı ve renk grubu öncelikleri de doğrulandı.

### Aşama 11 WPF ve preset testleri

8 yeni xUnit senaryosu referans preset ölçülerini, TR/EN ondalık ayracını, kaydetmeyi, JSON içe/dışa aktarmayı, son pencere ve tema tercihlerini, eski hesabın iptalini, durdurmayı ve kısmi onayı sınar.

İlk Windows CI çalışmasında durdurma testi, sahte hesaplamanın sabit bekleme süresini bitirmesiyle başarısız oldu. Test şimdi iş başladığında doğrudan iptal sinyalini gönderir ve önceki doğrulanmış çıktının korunduğunu denetler.

WPF smoke testi gerçek motorla örnek yerleşim, Smart Divide, CAD ve Multiply çalıştırır. Örnek belgeye uygulama düğmesinin devre dışı olduğunu, Türkçe ve İngilizce erişilebilir adları, sayısal alan etiketini, UI Automation ön izleme öğesini, canlı durum bölgesini ve `Ctrl+Enter` bağlamasını doğrular. Açık ve koyu temada 96 ve 144 DPI görüntülerini işler. Yerel WPF testi pencere açmadan çalıştırıldı. Ekran okuyucuyla uçtan uca sesli gezinme, fiziksel monitörler arası DPI geçişi ve WPF üzerinden CorelDRAW belge uygulaması ayrıca kabul testi gerektirir.

```powershell
dotnet src/NestingPro.Desktop/bin/Release/net10.0-windows/NestingPro.Desktop.dll --smoke artifacts/wpf-smoke.txt
```

### Aşama 12 entegrasyon testleri

Kilitli paket geri yükleme ve Release derlemesi geçti. xUnit 202 test çalıştırdı. Yeni stok testi delikli parçanın net alanını, kenar payı sonrası kullanılabilir alanı, çevreleyen dikdörtgeni, kesim uzunluğunu, yeniden kullanılabilir artığı ve motorun kaydettiği arama sayısını kontrol ediyor.

WPF smoke testi geçersiz konumun reddini, doğrulanmış ön izlemenin korunmasını, sayısal X/Y ve 90° dönüşü, konum kilidini, Undo/Redo'yu, ayar değişikliğinde eski ön izlemenin kapanmasını ve stok ölçülerinin yeniden hesaplanmasını kontrol ediyor. Hazırlık açıkken iki Multiply kopyası üretildi. Parça başka levhaya taşındığında ve ilk levha boşaldığında hedef levhanın numarası ön izleme, stok ve düzenleme alanında korundu. Türkçe ve İngilizce levha adları, erişilebilirlik etiketleri ve ekran görüntüleri denetlendi.

Entegrasyon commit'i `ba5f12c` için Windows CI kilitli geri yükleme, Release, xUnit ve WPF smoke adımlarının tamamını geçti. [GitHub Actions](https://github.com/Volagejs/nestingpro/actions/runs/46644339631)

### Aşama 13 entegrasyon ve regresyon

Release paketindeki 210 xUnit testi geçti. Yeni senaryolar 1.024 konkav, çift delikli parçanın çoklu levha yerleşimini bağımsız doğrulayıcıyla kontrol eder. Veri seti özgün kübik Bézier segmentleri de içerir. Smart Divide testinde 10.000 özgün konturun ebeveynleri, koordinatları, kimlikleri ve toplam dolu alanı doğrulanır. Bağımsız adanın kendi kaynak deliğine yerleşmesi Allow Inside ayarına göre sınanır. Diğer regresyonlar tam 2 mm açıklığı kabul ederken bir ızgara adımı eksiğini reddetmeyi, önbellek varken levha kimliği ve malzeme yönünü korumayı ve eski manuel ön izlemenin yeni sonucu geçersiz kılamamasını sınar.

`3cd3055` için Windows CI kilitli geri yükleme, Release, xUnit, benchmark smoke ve WPF smoke adımlarının tamamını geçti. [GitHub Actions](https://github.com/Volagejs/nestingpro/actions/runs/46649124378)

### Aşama 13 performans ölçümü

AMD Ryzen 5 5600, 12 mantıksal işlemci, Windows yapı 26200, .NET 10.0.15 x64 ve Release derlemesi kullanıldı. Her senaryo önce ısıtıldı ve üç örneğin ortanca duvar saati süresi raporlandı. JSON çıktısı tüm örnekleri, işlemci zamanını, toplam yönetilen bellek tahsisini ve sürecin zirve çalışma kümesini içerir. Sabit süre eşiği uygulanmaz. CI kısa senaryolarda geometri çıktısının doğrulanmasını denetler.

| Girdi adedi | Rectangle (ms) | True Shape (ms) | Smart Divide (ms) | CAD pah (ms) |
| ---: | ---: | ---: | ---: | ---: |
| 10 | 3,03 | 14,00 | 0,01 | 1,08 |
| 50 | 16,15 | 124,93 | — | — |
| 100 | 29,46 | 239,03 | 0,17 | 13,58 |
| 250 | 95,34 | 534,37 | — | — |
| 500 | 132,76 | 1.035,09 | 0,97 | 57,01 |
| 1.000 | 178,83 | 2.057,20 | 2,19 | 75,77 |
| 2.000 | 166,91 | 4.098,51 | — | 102,42 |
| 5.000 | — | — | 26,70 | — |
| 10.000 | — | — | 63,89 | — |

Rectangle, üç farklı konkav geometriyi, iç delikleri ve kübik eğriyi kullanarak 2.000 parçayı dört levhaya yerleştirdi. True Shape veri seti sabit açılı, tekrarlanan konkav parçaları, 60 × 29 mm levhaları ve dönüş başına 256 aday sınırını kullanır. 2.000 parça 334 levhaya yerleşti. İlk karma eğri denemesi varsayılan aday bütçesiyle 50 parça koşusunu tamamlayamadı ve durduruldu. Tablo tekrarlı kontur profilinin ölçümüdür.

2.000 parçada Rectangle toplam yaklaşık 341 MiB, True Shape yaklaşık 9,93 GiB yönetilen bellek tahsis etti. Tüm ölçüm sürecinin zirve çalışma kümesi yaklaşık 117 MiB oldu. Smart Divide 10.000 konturdan 3.334 parça çıkardı. CAD 2.000 parçada iki iç boşluğu koruyarak 28.000 köşeyi pahladı.

```powershell
dotnet run --project tests/NestingPro.Benchmarks -c Release --no-build -- artifacts/stage13-benchmark.json
```

## Gerçek CorelDRAW 2021 testi

```powershell
dotnet run --project src/NestingPro.CorelBridge -c Release --no-build -- --fixture
dotnet run --project src/NestingPro.CorelBridge -c Release --no-build -- --smart-fixture
```

CorelDRAW 23.1.0.389 üzerinde bir geçici çizimle geçti. Test seçili şeklin StaticID değerini, 40 × 50 mm olarak okunan dikdörtgeni, dört kübik segmentli elipsi, iki kapalı alt konturlu birleşik eğriyi, açık çizgiyi, cm/inch dönüşümlerini ve iki farklı birimde aynı sayfa ölçüsünü doğruladı. Yalnızca geçici çizim kapatıldı ve gerektiğinde önceki belge yeniden etkinleştirildi.

İlk COM denemelerinde bu oturumda Running Object Table üzerinden bağlanılamadı ve yalıtılmış süreçte COM aktivasyonu 0x80070005 döndürdü. Açıkça izin verilen test süreci COM sunucusunu aktive etti. Ayrı CorelDRAW COM sarmalayıcıları ilk kimlik kontrolünde yanlış alarm verdi. Okuma kontrolü belge ve sayfa indekslerine, etkin belge durumuna, pencere tutamacına ve belge birimine taşındı. Bu kontroller salt okunur prototip kapsamındadır.

Smart Divide testi bağımsız geçici çizimlerde SVG ön izlemesini, eski ön izlemenin reddini, kontrollü ara hata sonrası geri almayı, özgün Bézier geometrisini ve iç delikleri, renk farkı için açık onayı, doğal grubu ve açık çizgi kardeşini doğrular. Arial `Ö` ve `ÖA` örneklerinde metin dönüşümü ve karakter ilişkisi sınandı. Tek Undo birleşik veya düzenlenebilir kaynağı geri getirir.

CorelDRAW 2021'de düzenlenebilir metindeki boş `DisplayCurve` sonucu geçici belgeyle giderildi. Karakterleri ayrı nesnelere bölme denemesi aynı konturları üretmeyince geçici renk erişimi ve birebir eğri eşleştirmesi kullanıldı. Üretim doğrulaması açık takım yollarını denetler. Fiziksel ayırma, açık konturları işlem dışında tutarak özgün geometrileriyle taşır.

Aşama 5 Release derlemesiyle CorelDRAW 23.1.0.389 üzerinde okuma ve Smart Divide regresyon paketleri tekrar geçti. CAD Tools işlemleri için CorelDRAW belge yazma senaryoları entegrasyon aşamasında çalıştırılacak.

Aşama 6 doğrulamasında yerel okuma testi geçti. Smart Divide ilk çalıştırmada `ÖA` çıktısındaki bir kapalı konturun uç noktalarını eşleyemedi. Hata sonraki iki çalıştırmada tekrarlanmadı. Bu paketler mevcut COM iş akışlarını sınar. Aşama 6 yerleştirme motoru bağımsız geometri testlerinde doğrulandı.

Aşama 7 Release derlemesiyle CorelDRAW 23.1.0.389 okuma ve Smart Divide regresyon paketleri geçti. Optimizasyon motoru bağımsız xUnit paketinde sınandı.

Aşama 8 Release derlemesiyle CorelDRAW 23.1.0.389 okuma ve Smart Divide regresyon paketleri tekrar geçti. Çoklu levha ve stok onayı bağımsız xUnit paketlerinde doğrulandı.

Aşama 9 Release derlemesiyle CorelDRAW 23.1.0.389 okuma ve Smart Divide regresyon paketleri geçti. Yeni yerleşim araçları bağımsız xUnit testlerinde doğrulandı.

### Aşama 10 yerel yazma ve GMS

CorelDRAW 23.1.0.389 üzerinde `--write-fixture` geçti. Geçici çizimde Bézier kontrol noktaları, delikli eğri, renk ve katman, grup çoğaltma, özel levha çizgileri, CAD pah çıktısı, santimetre birimi ve çizim orijini doğrulandı. Kaynak veya etkin belge değiştiğinde eski plan reddedildi. İlk vektörden sonra enjekte edilen hata yeni sayfayı ve kısmi çıktıyı geri aldı. Başarılı yazma tek Undo ile silindi. İlk denemede sayfa değişiminin kaynak çizim orijinini etkilediği ve CorelDRAW'un 0,0001 mm koordinat kuantizasyonu gözlendi. Belge koordinatları geri yükleniyor ve yazılan vektörler yeniden okunuyor.

`--build-gms` ile CorelDRAW gerçek `NestingPro.gms` üretti, modülü yükledi ve dosya tekrar açıldığında 20 komutu listeledi. Kalıcı araç çubuğuna düğme bağlama ve tıklama kabulü henüz yapılmadı. WPF, çoklu CorelDRAW oturumu, Windows 10, paket kurulum ve kaldırma testleri ileriki aşamalarda. [GitHub Actions](https://github.com/Volagejs/nestingpro/actions)

### Aşama 12 yerel CorelDRAW yazımı

CorelDRAW 23.1.0.389 üzerinde iki geçici çizim testi geçti. Köprü testi onaylı delik onarımını, fiziksel ayırmayı, pahı, kerf telafisini, açık bitiş uzatmasını, manuel 90° dönüşü ve stok ölçümünü sınadı. Yazım sırasında enjekte edilen hata tüm sonucu geri aldı. Açık kesim konturu isteğe bağlı atlandı ve kısmi sonuç onaysız reddedildi. `ÖA` karakter grupları gerçek eğri olarak yazıldı ve kaynak metin düzenlenebilir kaldı.

WPF belge testi MVVM ön izleme, elle taşıma, stok güncelleme ve Uygula akışını geçici CorelDRAW çiziminde çalıştırdı. CorelDRAW'dan geri okunan dış eğri, delik ve açık takım yolu doğrulandı. Tek Undo yeni sayfayı kaldırdı ve kaynağı korudu. Kalıcı araç çubuğu düğmesi ve fiziksel fare tıklaması bu otomatik akışın dışındadır.

```powershell
dotnet run --project src/NestingPro.CorelBridge -c Release --no-build -- --write-fixture
dotnet src/NestingPro.Desktop/bin/Release/net10.0-windows/NestingPro.Desktop.dll --corel-smoke artifacts/corel-wpf-smoke.txt
```

### Aşama 13 yerel CorelDRAW kabulü

CorelDRAW 23.1.0.389'da okuma, Smart Divide, vektör yazımı ve WPF belge iş akışları yeniden sınandı. Yeni kabul testi Türkçe ondalık değerlerle 80,5 × 60,25 mm levha oluşturdu. Ön izleme sırasında Cancel çizimi ve kirli durumunu korudu, Apply özgün 25 × 15 mm vektör boyutunu korudu. Sıfırdan farklı bir dönme merkeziyle yazım ve geri okuma, tek Undo ve kapatılmış kaynak belgenin sonucunun başka belgeye uygulanmasının engellenmesi doğrulandı.

Geçici belgedeki 1.000 gerçek eğri belgeye bağlı COM nesneleri üzerinden 86.114,56 ms'de okundu. Süre, eğrilerin oluşturulmasını ve ölçü denetimini içermez. Benzersiz kimlik, 2 × 3 mm boyut ve dört doğru segment doğrulandı. Uzun etkin seçim denemesinde CorelDRAW pencere bağlamı değiştiğinde okuma güvenle reddedildi. 1.000 öğelik karşılaştırma belgeye bağlı nesnelerle, etkin seçim ise ayrı yerel testle yapıldı.

CorelDRAW, 20 komut içeren geçici GMS'yi yeniden yükledi ve kabul makrosunu çalıştırdı. VBA ile hesaplanan pencere, belge, sayfa ve seçim kimlikleri yönetilen köprüyle eşleşti. Test makrosu ayrı geçici projededir. Sanatsal metin analizinde geçici belge kapatıldıktan sonra özgün CorelDRAW penceresini yeniden etkinleştirme düzeltildi. [CorelDRAW 2021 VBA makro yürütme API'si](https://community.coreldraw.com/sdk/api/draw/23/c/gmsmacro?lang=vb)

Fiziksel araç çubuğu tıklaması, ikinci CorelDRAW oturumu ve uygulamanın tümüyle kapanması bu ortamda açık kabul maddeleridir. Kurulum ve kaldırma Aşama 14 kapsamındadır.

```powershell
dotnet run --project src/NestingPro.CorelBridge -c Release --no-build -- --acceptance-fixture artifacts/stage13-corel
dotnet run --project src/NestingPro.CorelBridge -c Release --no-build -- --accept-gms integration/coreldraw/NestingProCommands.bas artifacts/stage13-corel/Stage13Acceptance.gms
```

## Aşama 14 paket kabulü

Kilitli geri yükleme, Release derlemesi ve 210 otomatik test geçti. Windows 11 x64 üzerinde kullanıcı bazlı MSI'nın Release uygulamasını, gömülü .NET Desktop çalışma zamanını, Başlat menüsü kısayolunu, preset ve örnekleri kurduğu doğrulandı. Kurulu WPF, kendi çalışma zamanıyla açıldı ve örnek preseti okudu. Kaldırma bütün kurulu dosyaları ve ürüne ait kayıtları temizledi. Kullanıcı preset dosyası korundu.

Özel kurulum ve preset yolları belirtilerek 0.14.0 kuruldu. 0.14.1 test MSI'sına aynı yollar yeniden girilmeden yükseltildi. Kaldırma kayıtlı özel yolu kullandı. Windows Installer'ın uyumluluk sürüm bilgisini 6.3 döndürdüğü saptanınca Windows 10 ve sonrası için gerçek çekirdek sürümü kayıt defterinden algılandı.

CorelDRAW 23.1.0.389, paketle kurulan yerel GMS'yi yükledi ve 20 komutu doğruladı. Yüklü VBA kaynağından türetilen geçici kabul makrosu seçim bağlamını ve MSI'nın kaydettiği köprü yolunu doğruladı. Kurulu WPF geçici CorelDRAW belgesine vektör yazdı ve tek Undo sonucu kaldırdı. Aynı isimde mevcut gerçek bir test makrosu varken kurulum reddedildi. Kaldırma paketin GMS dosyasını sildi ve diğer makroları korudu.

```powershell
dotnet run --project src/NestingPro.CorelBridge -c Release --no-build -- --build-gms integration/coreldraw/NestingProCommands.bas artifacts/gms-release/NestingProCorel2021.gms
./integration/installer/Build-Installer.ps1 -CorelGms artifacts/gms-release/NestingProCorel2021.gms
./integration/installer/Test-Installer.ps1 -Package artifacts/installer/NestingPro-0.14.0-win-x64.msi -RequireCorel
```

Windows CI, yerel CorelDRAW gerektirmeyen MSI'yı oluşturur, kurar, çalıştırır ve kaldırır. MSI ile SHA-256 dosyası çalışma çıktısı olarak saklanır. [GitHub Actions](https://github.com/Volagejs/nestingpro/actions)

### CorelDRAW araç çubuğu tıklama kabulü

Windows 11 x64 yapı 26200 ve CorelDRAW 23.1.0.389 üzerinde MSI ile kurulan GMS, seçili 70 × 45 mm kapalı eğriyle sınandı. True Shape Nesting, Rectangle Nesting, Multiply, Smart Divide ve CAD Tools düğmeleri kurulu WPF'yi beklenen araç ve aynı CorelDRAW seçim kimliğiyle açtı. Quick Extend Nodes köprüyü `--operation extend` ile başlattı ve onay vermeden kapatıldı. Settings, Windows Installer'ın kaydettiği köprü yolunu gösterdi. Güncel MSI ile Geometry Validation 1 şekil, 1 dış kontur ve 0 delik gösterdi. Geçici çizim ve seçim korundu.

Tam MSI'yı kurun, GMS'yi Scripts penceresinde yükleyin ve CorelDRAW'da bir belge açın. Köprüde `--toolbar-fixture artifacts/toolbar-clicks.json` komutunu kullanın. Sekiz düğmeyi sırasıyla tıklayın ve açılan pencereleri onay vermeden kapatın. Ardından `artifacts/toolbar-clicks.json.finish` dosyasını oluşturun. Köprü, geçici çubuğu ve belgeyi kaldırıp önceki etkin belgeyi geri getirir.

Windows 10 x64 kabulü için `Test-Installer.ps1` komutuna `-RequireWindows10` ekleyin. Betik istemci mimarisini ve gerçek Windows yapı numarasını kontrol eder. Windows 11 yapı 26200 bu modda kurulumdan önce reddedildi. Erişilebilir Windows 10 x64 test makinesi bulunmadı.

Kurulu `--show-toolbar` komutu iki kez çalıştırıldı ve CorelDRAW bir adet sekiz düğmeli Nesting Pro çubuğu bildirdi. Güncel tam MSI ile Windows 11 x64 üzerinde WPF testi, gerçek GMS ve belgeye yazım, tek Undo, preset koruması ve kaldırma tekrar geçti.

### İkinci oturum ve kaynak uygulamanın kapanması

CorelDRAW 2026 x64 üzerinde yalnızca boş test oturumları ve geçici çizimler kullanın. İki ayrı CorelDRW işlem kimliğini kaydedin. Her işlemde bir belge açıp farklı boyda birer dikdörtgen seçin. Belge, sayfa ve seçim sırasını aynı tutarak pencere kimliği denetimini sınayın.

1. Her iki araç çubuğundan ayrı ayrı Rectangle Nesting açın. Ön izleme yalnızca başlatan belgenin ölçüsünü göstermeli. COM diğer oturumu döndürürse köprü bağlam hatası vermeli. Bu durumda iki belgede de sayfa, şekil ve değişiklik durumu korunmalı.
2. Geçerli ön izlemeyi açık bırakıp diğer oturuma geçin. Uygulandığında yalnızca kaynak belgede çıktı oluşmalı veya işlem güvenle reddedilmeli. Çıktı oluştuysa kaynak belgede tek Undo ile geri alın.
3. Geçerli bir ön izleme açıkken kaynak CorelDRAW işlemini normal yoldan kapatın. Diğer oturum açıkken Apply komutunu deneyin. Hata kullanıcıya bildirilmeli, diğer çizim değişmemeli ve yeni CorelDRAW işlemi başlamamalı.
4. İki işlem kimliğini, CorelDRAW sürümünü, kaynak ve diğer belge için önceki/sonraki sayfa ve şekil sayılarını, varsa hata metnini kaydedin. Bu adımların gerçek CorelDRAW ile doğrulaması bekleniyor.

Windows 11 Pro yapı 26300, .NET SDK 10.0.404 ile kilitli restore ve Release derlemesi geçti (0 uyarı, 0 hata). 210/210 test, dört hızlı benchmark ve WPF smoke geçti. Gerçek köprü probu CorelDRAW 2021 COM kaydını bulamadı.
