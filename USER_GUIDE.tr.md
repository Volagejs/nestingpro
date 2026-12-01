# Nesting Pro kullanım kılavuzu

**Sabit panel:** Başlat menüsünde **Nesting Pro - CorelDRAW Paneli** kısayolunu açın. Panel açıkken çizimde nesneleri seçip panelden komuta basın. Kapattığınız paneli aynı kısayol veya **NestingProCommands.ShowWorkspace** makrosuyla yeniden açabilirsiniz.

Seçim tek levhaya sığıyorsa Nesting hızlı yerleşimi otomatik gösterir. **Tamam** ekrandaki sonucu uygular. Daha sıkı bir dizilim aramak için **Kontura göre iyileştir** düğmesini kullanın.

CorelDRAW araç çubuğunda **Smart Divide** seçili sanatsal yazıyı tek tıklamada harflere ayırır. Sonuç seçili kalır. Ctrl+Z ile düzenlenebilir yazıya dönebilirsiniz. **True Shape Nesting** penceresinde solda ön izleme, sağda preset, Ana ve Düzen sekmeleri vardır. Levha ölçülerini girin veya etkin sayfa ölçüsünü kullanın. ⚙ gelişmiş ayarları açar. Tamam sonucu belgeye yazar ve pencereyi kapatır.

Nesting Pro, lazer ve CNC için CorelDRAW eğrilerinden yerleşim ön izlemesi ve gerçek vektör çıktısı üretir. Ölçüler milimetredir. Kurulum ve makro düğmeleri için [Kurulum kılavuzu](INSTALLATION.md) dosyasına bakın.

## İlk çizim

1. CorelDRAW 2026'de bir çizim açın. Kapalı dış konturu ve delikleri olan eğrileri seçin.
2. Nesting Pro makrosundan **Gerçek kontur**, **Dikdörtgen** veya **Çoğalt** aracını açın. CorelDRAW olmadan Başlat menüsündeki **Nesting Pro** örnek çizimi açar.
3. Levha boyutunu, kenar payını ve parça aralığını girin. Özel levha seçtiyseniz nesne kimliğini **Yerleşim** sekmesinde levha olarak işaretleyin.
4. **Yeniden hesapla** ile güncel sonucu oluşturun. **Gelişmiş** sekmesinde hazırlığı seçebilir, **Manuel** sekmesinde parçayı sürükleyebilir veya X/Y ve açı girebilirsiniz. **Stok** sekmesi hesaplanan alanları gösterir.
5. **Uygula** ile ön izlemeyi onaylayın. Kısmi bir sonuç için ek onay gerekir. Yeni levhalar CorelDRAW belgesine sayfa olarak eklenir. Tek Ctrl+Z uygulamayı geri alır.

**Akıllı ayır** dış kontur ve deliği birlikte korur. Kesişme veya temas raporlandığında kaynak eğrileri inceleyin. Ayrılmış delikleri birleştirmek için onarımda dış kontur ve delik çiftini açıkça onaylayın.

**CAD araçları** seçilen yöntemle köşeleri ve takım yollarını ön izler. Yarıçap, çap, takım ölçüsü ve yöntem belirtilmelidir. **Orijinali göster** ile kaynak eğriyi inceleyebilirsiniz. Sonuç yazılana kadar kaynak vektörler korunur.

## Preset ve örnek

**İçe aktar** ile [150x300 krom](samples/150x300-krom.json) presetini açabilirsiniz. Preset 1490 × 2990 mm levha, 10 mm kenar payı ve 2 mm parça aralığı kullanır. [Delikli levha örneği](samples/holed-sheet.svg) kıvrımlı parça ve delikli levha sınırını içerir. CorelDRAW SVG dönüştürmesinden sonra ölçüleri kontrol edin ve seçilen levhayla kesilecek parçaları ayrı işaretleyin.
