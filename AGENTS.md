# Nesting Pro çalışma rehberi

- Bağlayıcı ürün kapsamı [MASTER_PROMPT.md](MASTER_PROMPT.md) dosyasındadır. [ROADMAP.md](ROADMAP.md) son durumu ve sıradaki somut görevleri gösterir.
- CorelDRAW COM erişimini Windows x64 STA ile sınırla. Hesaplama modüllerine yönetilen, değişmez milimetre verileri aktar.
- Üretim eğrilerini hesaplama poligonlarından bağımsız sakla. Kaynak ayırma işlemlerinde orijinal Bézier segmentlerini kullan.
- Dolgu kuralını açıkça taşı. Belirsiz, kesişen ve temas eden konturları kullanıcı onaysız onarma.
- Her aşamadan sonra Release derlemesini ve otomatik testleri çalıştır. Gerçek CorelDRAW sonuçlarını bağımsız geometri testlerinden ayrı kaydet.
- ROADMAP, FEATURES, TESTING ve CHANGELOG dosyalarını doğrulanmış kanıtla güncelle. Eksik kontrolleri arayüzde etkin gösterme.
- Paket sürümü değişirse kilit dosyalarını güncelle. CDR, kullanıcı çizimleri, yerel SDK ve derleme çıktılarını dağıtım girdilerine ekleme.
- GitHub uzak deposu `origin` üzerindeki özel `Volagejs/nestingpro` deposudur. Yeni çalışmaya yerel ve uzak `main` durumunu kontrol ederek başla. Doğrulanan değişiklikleri ayrı commit olarak gönder ve GitHub Actions sonucunu kaydet.
