# Eğitim altyapısı kontrolü — 24 Kasım 2026

- Çalışma dalı: `dev/model-train`, Floorplan masaüstü dalından türetildi.
- Veri seti indirilmedi; Colab GPU eğitimi ve Drive bağlantısı henüz çalıştırılmadı.
- Yerel ortam: Python 3.11, PyTorch 2.14.0 CPU, Transformers 5.17.0.
- Dört unittest geçti: letterbox/padding ve sınıf kimlikleri; ignore pikseli ve
  metrikler; iki decoder için geri yayılım/optimizer geri yükleme/checksum
  bozulması; sentetik resmî biçimli SVG hazırlama ve checkpoint sonrasında
  kesilen küçük eğitimin devamı ve test değerlendirme yolu.
- Testlerde küçültülmüş encoder kullanıldı. Ayrıca iki tam B2 yapılandırmasında
  2×3×64×64 sentetik girişle ileri/geri hesaplama ve sonlu loss kontrol edildi.
  Bu kontrol 512 çözünürlükte GPU bellek ihtiyacını doğrulamaz.
- Notebook JSON ve kod hücreleri Python sözdizimi kontrolünden geçti.
- Git kontrolünde veri ve checkpoint yolları ignore edildi; yalnız eğitim kaynakları
  ve belgeleri yeni dosya olarak listelendi.
- MiT-U-Net-B2, projenin çok sınıflı scSE decoder varyantıdır; yayımlanan
  duvar-odaklı MiT-UNet'in birebir tekrarı olarak raporlanmamalıdır.

Colab'da sıradaki doğrulamalar: paket kurulumu ve ön eğitim ağırlığı indirme,
resmî arşiv checksum kontrolü, gerçek SVG-mask hizası, 512 girişle kısa eğitim,
Drive checkpoint'inden yeni oturumda resume. Bunlar tamamlanmadan uzun eğitim
veya model doğruluğu iddiası yapılmamalıdır.
