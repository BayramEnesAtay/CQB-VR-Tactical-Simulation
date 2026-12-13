# MiT-U-Net-B2 kapı ucu pilotu

[Colab notebook](../notebooks/train_endpoints_colab.ipynb) orijinal MiT-U-Net-B2 epoch 50 checkpoint’ini doğrular. Encoder, decoder ve segmentasyon başlığı ilk pilotta dondurulur ve eval modunda kalır. Yeni başlık 128×128 decoder özelliklerinden PixelShuffle ile 512×512 kapı ucu ısı haritası üretir. Pilot en fazla sekiz epok sürer. Overfit ağırlığı pilot başlangıcında kullanılmaz.

1. Mevcut doğrulanmış CubiCasa paketini ve orijinal SVG/görüntü dizinini bağla. Train ve val dosyalarını hazırlanan manifest ile hash üzerinden karşılaştır.
2. Etiket önizlemesini ve eşleşmeyen, dışarı taşan veya aynı piksele yuvarlanan uç sayılarını incele.
3. Aynı veri ve reçeteyle küçük overfit testini çalıştır. Test raporunda kayıp, bağımsız uç ölçümleri ve dondurulan modelin bütünlüğünü kontrol et.
4. Ön kontrolleri değerlendirdikten sonra tam pilot hücresini aç. En iyi ve son başlık ayrı kaydedilir. Mevcut checkpoint veya veri paketine yazılmaz.
5. Seçilmiş başlığı 30 geliştirme ve kalan 370 doğrulama planında ayrı ayrı değerlendir. Bu deney 400 test planına erişim sağlamaz.

A ve B aynı dondurulmuş segmentasyonu kullanır. C yalnız mevcut adaylarda öğrenilen iki uçla boyuna geometriyi değiştirir. D, SVG uçlarına dayalı tanısal kıyastır. F1@0,50, B ve C arasındaki kazanım/kayıp, ortak kapılarda geometri hatası, 2/4/8 pikselde bağımsız uç başarısı ve eşleştirilmiş plan bootstrap aralığı kaydedilir. Genişlik grupları 512 düzleminde [0,8), [8,16), [16,32), [32,∞) olarak tanımlıdır. Nesne gruplarında gerçek ve eşleşen kapılar gerçek genişlikle, eşleşmeyen tahminler kendi tahmini genişlikleriyle gruplandırılır.

Overfit skoru eşik veya model seçimi için kullanılmaz. Tam pilot çıktıları tamamlandığında makale arşivine eklenir.
