# Özellik matrisi

**Planned** sırada, **In Progress** kısmi, **Implemented** kod mevcut, **Tested** ilgili doğrulama çalıştırıldı, **Blocked** belirtilen dış koşul gerekli.

| Özellik | Master | Durum | Doğrulama kapsamı |
| --- | --- | --- | --- |
| Ekran analizi, teknik kaynaklar ve mimari | 1–4, 51–52 | Implemented | Sekiz görsel ve bağlantı sonuçları kayıtlı. |
| .NET solution, modeller ve xUnit | 3–4, 41, 52 | Tested | Kilitli restore, Release build ve 28 yerel test. |
| Windows CI iş akışı | 52 | Implemented | Yerelde aynı komutlar çalıştı. Uzak çalıştırma bekliyor. |
| Birim ve levha net ölçüsü | 9–10, 38 | Tested | mm, cm, m, inch ve ayrı marjlar. |
| Orijinal çizgi/Bézier ve adaptif yaklaşım | 6, 18, 29, 41 | Tested | Kiriş yaklaşımı, hata sınırı, iptal ve özgün eğriler. |
| Poligon Boolean, offset, alan ve konum | 7, 18, 34 | Tested | Clipper2, Even-Odd/Non-Zero. |
| Kontur topolojisi, uzamsal indeks ve temel doğrulama | 18–19, 42 | Tested | Kapanış, düğüm, tekrar, alan, temas, kesişim, winding ve yakın eğri sınırları. |
| Üretim geometri ve yerleşim doğrulaması | 42 | Planned | Belge etkileri, minimum mesafeler ve takım yolu güvenliği bekliyor. |
| Smart Divide Physical Part Mode | 17–22, 46 | Tested | Bağımsız ayırıcı, özgün segmentler ve iç boşluklar. |
| Smart Divide Character Preserve | 20–22, 46 | In Progress | Bilinen veya açıkça onaylanan ilişkiyi kullanan motor test edildi. Metin ve ön izleme entegrasyonu bekliyor. |
| Smart Divide Repair Broken Curves | 21–22, 46 | In Progress | Sıkı kapsama ve görünüm farkını bildiren aday analizi test edildi. Onay sonrası uygulama bekliyor. |
| Smart Divide Quick ve Advanced | 21–22, 46 | Planned | Arayüz ve belge uygulaması bekliyor. |
| CorelDRAW 2021 okuma prototipi | 6, 43, 48 | Tested | Gerçek CorelDRAW'da STA seçim, sayfa, dikdörtgen, elips, birleşik ve açık eğri, cm ve inch. Polygon Shape için yerel örnek testi bekliyor. |
| CorelDRAW kaynak kimliği, stil, gruplar ve metin | 6, 43, 48 | Planned | Tam kaynak anlık görüntüsü ve belge işlem akışı bekliyor. |
| GMS, araç çubuğu, Undo, rollback ve kurulum | 5, 43, 48–49 | Planned | Yerel uygulama doğrulaması bekliyor. |
| True Shape, NFP, IFP, arama, mesafe ve rotasyon | 7–9, 45 | Planned | Gerçek kontur yerleştirme ve son doğrulama bekliyor. |
| Custom container, çoklu levha ve artık stok | 10–14 | Planned | Delikli levha, adet ve stok onayı bekliyor. |
| Rectangle Nesting, Multiply ve manuel nesting | 12–16 | Planned | Bağımsız motorlar ve manuel doğrulama bekliyor. |
| CAD Tools, Dog-bone, Extend Nodes, Fillet, Chamfer, T-bone, Kerf, Lead-in/out | 23–35, 39, 47 | Planned | Ayrı üretim yöntemleri bekliyor. |
| Referans CAD Size parametresini kalibre etme | 27, 39 | Blocked | Ölçekli, öncesi ve sonrası CDR ya da SVG örneği gerekli. |
| WPF, preset, canlı istatistikler, TR/EN | 9–10, 22, 35–39 | Planned | Arayüz, gerçek ayarlar ve ön izleme bekliyor. |
| Benchmark ve dağıtım | 44, 49, 53–54 | Planned | Ölçüm, üretim kabulü ve installer bekliyor. |
