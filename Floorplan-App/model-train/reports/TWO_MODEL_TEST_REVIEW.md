# İki modelin test ve görsel incelemesi — 30 Kasım 2026

Kaynak: kullanıcının Colab'dan gönderdiği `two-models-f59ce618` klasörü.
Arşiv SHA-256: `213982c02449dbb2c8bbef23011b943c808950d1c107781a2fddba3f59dc8db0`.

## Kayıt kontrolü

- Manifest: `d83b7aadc4fda4e1d24b813057d0fedde6fde76b8da91d94ae522c8dfd242d9b`.
- Kayıtlı best epoch: SegFormer-B2 44; proje MiT-U-Net-B2 varyantı 50.
- Provenance dosyasındaki iki eğitim reçetesi, model adı dışında aynı.
- Görsellerin üretildiği araç SHA-256 değeri yerel kaynakla eşleşiyor.
- CSV'deki 12 oda/alan ve 11 ikon sınıfının ortalamaları özet tabloyla eşleşiyor.
  İki model için sınıf başına gerçek etiket piksel sayıları da aynı.
- Seçim dosyasında test bölümünden seed=42 ile seçilmiş 10 plan var.
  Sayısal metrikler bu 10 plana değil, önceki 400 planlık test çıktısına ait.
- Checkpoint ve ham test JSON dosyaları arşivde bulunmuyor; burada checkpoint
  hash'leri yeniden hesaplanmadı ve tam test tekrarlanmadı. Notebook'un yaptığı
  doğrulamalar provenance kaydından okunuyor. Eski test JSON biçimi metrikleri
  checkpoint hash'ine bağlamadığından bu ilişkinin bağımsız kanıtı mevcut değil.

## Sonuçlar

| Ölçüm | SegFormer-B2 | MiT-U-Net-B2 | Fark (yüzde puan) |
|---|---:|---:|---:|
| Oda/alan mIoU | %67,59 | %68,09 | +0,50 |
| Oda/alan macro F1 | %79,62 | %79,96 | +0,34 |
| Oda/alan sınır F1 | %89,73 | %90,47 | +0,74 |
| İkon mIoU | %60,63 | %61,59 | +0,96 |
| İkon macro F1 | %73,60 | %74,31 | +0,71 |
| İkon sınır F1 | %82,88 | %84,80 | +1,92 |

Ürün için önemli sınıfların F1 değerleri: duvar %86,95 → %87,35;
kapı %71,90 → %74,83; pencere %83,58 → %83,93. MiT-U-Net'in kapı
IoU'su da %56,12'den %59,79'a çıkıyor. Korkuluk F1 %51,74 → %50,73;
bu sınıf iki modelde de zayıf. Baca, şömine ve lavabo gibi bazı sınıflarda
SegFormer daha iyi. Bu tek eğitim tohumu ve test sonucu, mimarilerin genel
veya istatistiksel üstünlüğünü kanıtlamaz.

## On görselin gözlemi

| Plan | GT'ye göre gözlenen durum |
|---|---|
| 01 — architectural/6704 | Ana duvar düzeni izleniyor; iki modelde de bazı oda sınıfları farklı. MiT-U-Net bazı bölgeleri düzeltirken bazı yerlerde sınıf parçalanması gösteriyor. |
| 02 — colorful/13438 | Büyük alanlar korunuyor. İkinci kattaki alt soldaki alan GT'deki Other yerine iki modelde de Storage rengine dönüşüyor; merdiven çevresinde sınıf farkları var. |
| 03 — colorful/11664 | İki model de ana sınıf yerleşimini yakından izliyor; küçük açıklık ve nesnelerde farklılıklar sürüyor. |
| 04 — architectural/9384 | Üstteki uzun dış alan iki modelde de eksik boyanıyor. Alt katın açık hacimlerinde sınıf sınırları GT'den sapıyor. |
| 05 — architectural/1264 | GT'deki Other odaları iki model de Bedroom olarak yorumluyor. Görselin dış çizgileri çevresinde fazladan duvar/alan tahminleri var. |
| 06 — high_quality/9334 | Ana iç yerleşim GT'ye yakın. Salon/mutfak/koridor geçişinde küçük kaymalar mevcut. |
| 07 — high_quality/6521 | İç hacimler büyük ölçüde korunuyor; koridor sınırı kayıyor. MiT-U-Net üst terasın büyük bölümünü Outdoor yerine Other sınıfına atıyor. |
| 08 — high_quality/1506 | Ana duvarlar ve oda yerleşimi yakın. Açık koridor-mutfak sınıf sınırı iki modelde de GT'ye göre kıvrılıp mutfağa taşıyor. |
| 09 — architectural/9270 | Plan dışında GT'de olmayan nesne/alan tahminleri var. İçeride açık mutfak-salon ve koridor sınırları sapıyor. |
| 10 — colorful/13258 | SegFormer sol üstteki alanı kısmen Bedroom olarak yorumluyor; MiT-U-Net burayı GT'deki Living room sınıfına daha yakın veriyor. İki modelde de balkon ve küçük ikon hataları var. |

Gözlemler nitel incelemedir; plan başına sayısal sıralama veya oda-instance
başarısı değildir. Çizgi konumu ile oda sınıfı doğruluğu aynı şey değildir.
Sınır F1, 512 giriş alanında 2 piksel toleranslı, sınıf kimliğini eşleştirmeyen
maske geçişi ölçümüdür; poligon veya fiziksel oda sayımı metriği değildir.

## Ürün için sonraki adım

MiT-U-Net, mevcut ölçümlerde entegrasyon adayı; fark küçük ve örneğe bağlı
hatalar sürüyor. Önce mevcut Studio'nun residual/hourglass modelini aynı 400
plan ve ortak maske metrikleriyle ölçüp tabloya eklemek gerekir. Modelin kendi
normalizasyonu korunmalı, dört döndürme/TTA ve hesaplama maliyeti belirtilmeli.
Eski 391 planlık ham F1/poligon sınır F1 özeti bu karşılaştırmanın yerine geçmez.

Ardından seçilen adayın maskelerinden duvar/kapı/pencere geometrisi üretimi
küçük bir ürün denemesinde kontrol edilmeli: duvar kopukluğu, sahte dış duvar,
kapı açıklığı ve pencere konumu. Test örneklerine göre yeni ayar seçilirse
bağımsız, dokunulmamış değerlendirme verisi gerekir.

## Ek: Studio baseline sonucu — 30 Kasım 2026

Kullanıcı `three-models-5cd58b17` karşılaştırma arşivini gönderdi. On görselin
tamamı incelendi. CSV ortalamaları özetle eşleşiyor; üç modelin sınıf başına
GT piksel sayıları aynı. Manifest ve yeni model checkpoint kimlikleri önceki
incelemeyle tutarlı. Studio checkpoint hash'i yerel dosyayla aynı olarak
kaydedilmiş, epoch 430; GPU Tesla T4, test_count=400, inferred=400, reused=0.
Kayıtlı toplam süre 143,32 sn; çıkarım sürelerinin toplamı 64,33 sn.
Yeni modellerin eş koşullu süreleri bu arşivde olmadığından hız sıralaması yapılmadı.

| Ölçüm | Studio (TTA=4) | SegFormer | MiT-U-Net | MiT − Studio (yüzde puan) |
|---|---:|---:|---:|---:|
| Oda/alan mIoU | %57,70 | %67,59 | %68,09 | +10,39 |
| Oda/alan macro F1 | %71,28 | %79,62 | %79,96 | +8,68 |
| Oda/alan sınır F1 | %83,07 | %89,73 | %90,47 | +7,40 |
| İkon mIoU | %51,45 | %60,63 | %61,59 | +10,14 |
| İkon macro F1 | %64,12 | %73,60 | %74,31 | +10,19 |
| İkon sınır F1 | %77,08 | %82,88 | %84,80 | +7,72 |

Ürüne doğrudan etki eden sınıflar için Studio → MiT-U-Net F1:
duvar %84,69 → %87,35 (+2,66 puan), kapı %71,99 → %74,83 (+2,84),
pencere %79,29 → %83,93 (+4,64). Makro ortalamadaki büyük artışın tamamı
duvar/açıklık iyileşmesi değildir; diğer sınıflardaki artışlar da ortalamaya girer.

Görseller: 01'de Studio'nun oda sınıfları yeni modellere göre GT'den daha fazla
sapıyor; 03'te mutfak-koridor geçişine koridor rengi daha fazla yayılıyor.
05'te sağdaki ve alttaki koyu görsel kenarlığı Studio'da fazladan duvar olarak
boyanıyor. 10'da yeni modellerden özellikle MiT-U-Net'in oda sınıfları daha
tutarlı görünürken Studio'da ek renk parçaları var. Buna karşılık 07'deki terası
Studio doğru Outdoor sınıfıyla ve daha dolu veriyor; 08'de mutfak-koridor
sınırı da Studio'da GT'ye daha yakın. Hiçbir model her örnekte üstün değil.

Bu ölçüm altında her iki yeni model eski Studio boru hattının üzerinde; MiT-U-Net
mevcut adaylar içinde küçük bir avantajla önde. Bu bir mimari izolasyon deneyi
veya istatistiksel anlamlılık iddiası değildir. Aynı veri üzerinde ölçüm olsa da
normalizasyon/resize, eğitim geçmişi ve TTA farklılıkları vardır; orijinal
checkpoint'in bilinen train/test tekrarını görmüş olma ihtimali de sürer.

Ürün önerisi: MiT-U-Net'i entegrasyon adayı olarak tutup küçük bir 3B dönüşüm
denemesi hazırlamak. Eski poligon çözücü 21 junction heatmap kanalını da
kullanıyor; yeni modeller yalnız 12+11 semantik logit çıkarıyor. Doğrudan
checkpoint değiştirmek yeterli değildir. Maskeden duvar/açıklık geometrisine
uyarlama, ayrıca fiziksel oda ayrımı ve duvar kopukluğu kontrolü gerekir.

## Planlanan model iyileştirme deneyleri

Sınıf bazlı F1 tabloları, mimari özet ve örnek tahminler [Model Değerlendirme](Model%20De%C4%9Ferlendirme.docx) raporunda yer alıyor.

1. MiT-U-Net-B2'nin 50. epoch ağırlıklarıyla 512 ve 768 giriş çözünürlüğünü aynı 400 CubiCasa5K doğrulama planında karşılaştır. Tahminleri ortak ölçüm ızgarasına taşı. Oda ve ikon mIoU, sınır F1, duvar, kapı ve pencere F1 değerleri ile aynı donanımdaki çıkarım süresini kaydet.
2. Seçilen çözünürlükte aynı 50. epoch ağırlıklarından iki eşit bütçeli 10–15 epoch koşusu başlat. AdamW, veri ve kayıp fonksiyonu ortak olsun. Sabit `1e-5` ile `1e-5` değerinden sıfıra inen kosinüs takvimini aynı doğrulama kümesinde başlangıç checkpoint'iyle birlikte kıyasla.
3. Ayar seçimini doğrulama sonuçlarıyla tamamla. Son adımda seçilen ayarı 400 test planında mevcut 512 referansıyla karşılaştır.
