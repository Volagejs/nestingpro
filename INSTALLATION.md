# Windows x64 kurulumu

CorelDRAW 2026 bütünleşmesi kurulduğunda Başlat menüsündeki **Nesting Pro - CorelDRAW Paneli** kısayolu sağa sabitlenebilen aracı açar. CorelDRAW içinden **NestingProCommands.ShowWorkspace** makrosu da aynı paneli açar.

`NestingPro-0.17.3-win-x64.msi` dosyasını açın. Paket geçerli Windows kullanıcısı için kurulur ve .NET Desktop Runtime'ı içerir. Başlat menüsündeki **Nesting Pro** kısayolu örnek çalışma alanını açar. Kurulu uygulamanın yanında kılavuzlar, SVG örneği, preset, VBA kaynağı ve araç çubuğu ikonları bulunur.

CorelDRAW 2026 kaydı ve x64 VBA çalışma zamanı bulunduğunda tam paket `NestingProCorel2026.gms` dosyasını CorelDRAW'ın kullanıcı GMS klasörüne kurar. CorelDRAW açıksa Scripts panelinden bu dosyayı yükleyin veya açık çizimlerinizi kaydedip CorelDRAW'ı yeniden başlatın. CorelDRAW'un geçerli VBA güvenlik ayarları uygulanır. **Standalone** paketi, uygulamayı ve manuel GMS oluşturma kaynaklarını içerir.

Komut satırından sessiz kurulum yapılabilir. Tam pakette `INSTALLCOREL=0` kullanımı, yalnızca masaüstü uygulamasının kurulmasını seçer.

```powershell
msiexec /i NestingPro-0.17.3-win-x64.msi /qn /norestart
msiexec /i NestingPro-0.17.3-win-x64.msi INSTALLCOREL=0 /qn /norestart
```

Güncelleme için daha yeni MSI'yı aynı Windows kullanıcısında çalıştırın. Kaldırmak için **Ayarlar → Uygulamalar → Yüklü uygulamalar → Nesting Pro → Kaldır** yolunu kullanın. İşlem uygulamayı, kurulum kayıtlarını, Başlat menüsü kısayollarını ve varsa paketin GMS dosyasını kaldırır. Presetler ve çalışma alanı ayarları korunur. CorelDRAW'da kendiniz oluşturduğunuz düğmeleri **Tools → Options → Customization → Command Bars** üzerinden kaldırabilirsiniz.

## Geliştirme derlemesi

Geliştirme sürümünü .NET 10 SDK ile derleyin. Belge köprüsü Windows x64 CorelDRAW 2026 kullanır. Geometri ve Smart Divide kütüphaneleri CorelDRAW'sız çalışır.

```powershell
dotnet restore NestingPro.sln --locked-mode
dotnet build NestingPro.sln -c Release --no-restore
dotnet run --project src/NestingPro.CorelBridge -c Release --no-build -- --probe
```

`--probe` çalışan ve COM Running Object Table'a kayıtlı CorelDRAW 2026 uygulamasının etkin seçimini okur. Kayıt bulunamazsa COM aktivasyonu için `--probe --activate` kullanılır. Belge yoksa 3, COM hatasında 1 çıkış kodu döner. `--fixture` geçici bir test çizimi oluşturur, kapatır ve önceki etkin belgeyi geri getirir. [Test prosedürü](TESTING.md)

## GMS ve Nesting Pro araç çubuğu

CorelDRAW 2026'in VBA bileşeni ve x64 köprü uygulaması gerekir. Tam MSI kurulduysa kullanıcı GMS klasöründeki `NestingProCorel2026.gms` dosyasını kullanın. Geliştirme için aşağıdaki komut CorelDRAW'da yeni GMS oluşturur, VBA modülünü aktarır ve yeniden yüklenen komutları denetler.

```powershell
.\.dotnet\dotnet.exe run --project src/NestingPro.CorelBridge -c Release --no-build -- --build-gms integration/coreldraw/NestingProCommands.bas artifacts/gms/NestingPro.gms
```

VBA düzenleyicisine programlı erişim sağlanamıyorsa **Tools → Scripts → Scripts** penceresinde **Visual Basic for Applications → New → New macro project** seçin. `NestingPro.gms` için yeni bir yol seçin. **Tools → Scripts → Script Editor** penceresinde Nesting Pro projesini seçip **File → Import File** ile `integration/coreldraw/NestingProCommands.bas` dosyasını aktarın. **Debug → Compile** ve **File → Save** komutlarını kullanın. CorelDRAW'un mevcut makro güvenliği ve güvenilen yayıncı politikası geçerlidir. [CorelDRAW VBA ve GMS kılavuzu](https://product.corel.com/help/CorelDRAW/540111147/CorelDRAW-en/CorelDRAW-Macros.html)

GMS'yi yükleyip CorelDRAW'da bir belge açın. Tam MSI ile kurulan köprüden sekiz ana komutu etkin çalışma alanında oluşturmak veya yeniden göstermek için şu komutu çalıştırın.

```powershell
$bridge = (Get-ItemProperty 'HKCU:\Software\NestingPro\Installer').BridgePath
& $bridge --show-toolbar
```

Elle yüklenen bir GMS için `--show-toolbar` komutuna GMS dosyasının tam yolunu ekleyin. **Window → Toolbars → Nesting Pro** ile çubuğu yeniden gösterebilirsiniz. Aynı adlı farklı bir araç çubuğu varsa CorelDRAW'daki **Command Bars** bölümünden adını değiştirin. Aşağıdaki adımlar düğmeleri elle eklemek ve özgün ikonları atamak için de kullanılabilir.

1. **Tools → Scripts → Scripts** içinde **Visual Basic for Applications → Load** ile kendi `NestingPro.gms` dosyanızı yükleyin.
2. **Tools → Options → Customization → Command Bars → New** ile `Nesting Pro` adlı bir araç çubuğu oluşturun.
3. **Commands → Macros** altında `NestingProCommands` komutlarını yeni çubuğa sürükleyin. **General → Icon → Browse** ile `integration/coreldraw/icons` altındaki ilgili `.ico` dosyasını seçin. [CorelDRAW araç çubuğu ve simge ekleme](https://product.corel.com/help/CorelDRAW/540111147/CorelDRAW-en/CorelDRAW-Customize-toolbars-and-other-command-bars.html)
4. MSI, köprü yolunu geçerli kullanıcı için kaydeder. El ile kurulumda `Settings` makrosuna masaüstü uygulamasıyla aynı klasördeki `NestingPro.CorelBridge.exe` yolunu verin.
5. Geçici bir çizimde kapalı bir eğri seçin. **True Shape Nesting** WPF ön izlemesini açar. **Uygula** ile sonucu yazın ve tek Ctrl+Z ile yeni sayfayı geri alın.

| Makro | Özgün ikon |
| --- | --- |
| `TrueShapeNesting` | `true-shape.ico` |
| `RectangleNesting` | `rectangle.ico` |
| `Multiply` | `multiply.ico` |
| `SmartDivide` | `smart-divide.ico` |
| `CadTools` | `cad-tools.ico` |
| `QuickExtendNodes` | `extend-nodes.ico` |
| `GeometryValidation` | `validate.ico` |
| `Settings` | `settings.ico` |

`QuickSmartDivide`, `AdvancedSmartDivide`, `RepairBrokenCurves` ve `AnalyzeSelection` ayrı makrolardır. CAD komutları da ayrı sürüklenebilir. Kaldırmak için kendi araç çubuğunuzu Command Bars listesinden kaldırıp Scripts penceresinden Nesting Pro projesini unload edin.

## Vektör yazma komutları

```powershell
.\.dotnet\dotnet.exe run --project src/NestingPro.CorelBridge -c Release --no-build -- --write true --activate --width 400 --height 300 --gap 2 --padding 10 --rotate --sheets 2 --svg artifacts/layout.svg
.\.dotnet\dotnet.exe run --project src/NestingPro.CorelBridge -c Release --no-build -- --write rectangle --activate --apply
.\.dotnet\dotnet.exe run --project src/NestingPro.CorelBridge -c Release --no-build -- --write multiply --activate --copies 3 --apply
.\.dotnet\dotnet.exe run --project src/NestingPro.CorelBridge -c Release --no-build -- --write cad --activate --operation chamfer --size 2,5 --apply
```

Onay için `APPLY`, kısmi bir plan için `APPLY PARTIAL` yazın. Enter ile iptal edebilirsiniz. Varsayılan levha etkin sayfanın boyutunu alır. Özel levha için seçime kapalı bir levha konturu ekleyin ve `--container STATIC_ID` verin. Yeni levhalar ayrı belge sayfalarıdır. Kaynak şekiller korunur. CAD araçları kaynak katmana yeni vektör yazar. SVG kullanırken yeni bir dosya yolu verin.

## WPF çalışma alanı

Windows x64 ve .NET 10 Desktop Runtime gerekir. .NET 10 Desktop Runtime'ı içeren yerel SDK bu çalışma alanında `.dotnet` altındadır.

```powershell
.\.dotnet\dotnet.exe run --project src/NestingPro.Desktop -c Release --no-build
.\.dotnet\dotnet.exe run --project src/NestingPro.Desktop -c Release --no-build -- --corel TrueShape
```

İlk komut gerçek geometri kullanan örnek çizim açar. İkinci komuttan önce CorelDRAW 2026’de kaynak nesneleri seçin. `TrueShape` yerine `Rectangle`, `Multiply`, `SmartDivide` veya `CadTools` kullanılabilir. Örnek çizimde belgeye uygulama kapalıdır. Belgede **Uygula** onayı istenir. Canlı ön izlemeden daha uzun bir arama için **Yeniden hesapla** veya `Ctrl+Enter` kullanın. Ön izleme odaktayken ok tuşları görünümü kaydırır, `+` ve `−` zoom yapar ve `Home` çizimi sığdırır. `Esc` pencereyi kapatır.

Preset adını değiştirip **Kaydet** ile düzenlenebilir bir kopya oluşturun. **İçe aktar** ve **Dışa aktar** sürdürmek istediğiniz JSON dosyasını seçmenizi sağlar. Türkçe/İngilizce, tema, pencere boyutu ve son geçerli ayarlar yerel çalışma alanına kaydedilir.

## Smart Divide

CorelDRAW 2026'de eğrileri seçin ve proje kökünden çalıştırın. Bu makinede yerel SDK için `dotnet` yerine `.\.dotnet\dotnet.exe` kullanabilirsiniz.

```powershell
dotnet run --project src/NestingPro.CorelBridge -c Release --no-build -- --smart-divide --activate --svg artifacts/preview.svg
dotnet run --project src/NestingPro.CorelBridge -c Release --no-build -- --smart-divide --activate --apply
```

- İlk komut yalnızca analiz ve ön izleme yapar. Oluşturulan SVG'de soldaki özgün konturlar `şekil:kontur` biçiminde numaralandırılır. Sağda önerilen sonuç görünür. Yeni bir SVG dosya adı kullanın.
- `--apply` için ön izlemeyi inceleyip `APPLY` yazın. Diğer yanıtlar işlemi iptal eder. `--quick` fiziksel eğri ayırmayı doğrudan uygular. Uygulanan işlem tek Ctrl+Z ile geri alınabilir.
- `--characters` karakterleri birlikte tutar. Artık metin bilgisi taşımayan eğrilerde veya CorelDRAW ile birebir eşleşmeyen metinde `--group şekil:grup:kontur,kontur` seçeneğiyle dış konturları ilişkilendirin. Düzenlenebilir sanatsal metin ancak `--convert-text` verildiğinde ve uygulama onaylandığında değiştirilir.
- `--repair` onarım adaylarını listeler. Uygulamak için `--pair dışŞekil:delikŞekli --apply` ekleyin ve ön izlemede raporlanan gerçek şekil kimliklerini kullanın. Farklı görünüm veya katman için `--accept-appearance` gerekir. Bu durumda birleşik eğri dış şeklin görünümünü ve katmanını devralır.
- Varsayılan hesaplama toleransı 0,01 mm. `--tolerance 0,005` ile değiştirebilirsiniz. Kilitli şekiller, PowerClip ve desteklenmeyen efektler işleme engel olarak raporlanır.
