# Krokiye göre rehine kurtarma senaryosu

Başlangıç sürümü `2e5b511`, dal `dev/hostage-rescue`. İlk hedef tek katlı evler. Masaüstü uygulaması krokiyi JSON olarak aktarır. Unity bu veriyi kullanarak sahneyi editörde hazırlar. Quest 2, hazırlanmış sahneyi çalıştırır.

Tek sahne ve **Evi Yenile** akışı onaylandı. Unity'de `RescueEquipment` sahnesini açıp **Tools → CQB VR → Evi Yenile** menüsünü kullan. JSON'u seç, **Kontrol et** düğmesine bas ve giriş adayını seç. **Evi Yenile** küçük düzeltmeleri otomatik dener. Büyük genişletmeler ve yeni kapılar ayrı onay gerektirir. Başarılı işlemden sonra sahneyi kaydet.

İlk sürümde hedef kapı açıklığı 80 cm. Mevcut dış çevre ve ambulans alanı korunur. Ev, seçilen giriş bu alana bakacak şekilde hizalanır. Mobilyalar için önce boş evin tahliye yolları hesaplanır. Yerleşim ve NavMesh üretimi yalnızca editörde çalışır. Oyun için en fazla 5 rehine noktası ve 7 devriye rotası saklanır. Aynı JSON'un kaydedilmiş düzeltmeleri sahnede tutulur. Kaynak dosya değişirse tekrar kontrol gerekir.

Unity 6000.3.11f1 Edit Mode testi `CQB.Editor.ValidateHouseRefresh.Run` 8/8 kontrolden geçti. RescueGarden için 11 kapı, 5 rehine noktası, XR kapı referansları ve NavMesh doğrulandı. İkinci test 14 × 10 m tek odalı sentetik bir planı ve 90 cm genişliğinde yeni kapıyı kullandı. Ev zeminiyle bahçe arasında boşluk olduğunda girişe yürünebilir bir bağlantı ekleniyor. Test, onaysız büyük genişletmeyi ve yeni kapıyı reddetmeyi, üretim sırasında hata oluştuğunda eski evi korumayı ve geri almayı da doğruladı.

Yeni planın tam XR oynanışı ve Quest 2 performansı açık. Her başarılı yenileme için NavMesh varlığı oluşturulur. Sahneyi paylaşırken ilgili `GeneratedHouseNav*.asset` dosyasını ve metasını da gönderin. Sahne kaydedilmeden önce geri alma kullanılabilir.

## Faz 7E doğrulaması

`RescueEquipment` sahnesinde 14, 1, 9, 2 ve 4 numaralı senaryolar sırasıyla H1–H5 noktalarını seçti. Beşinde de kapalı kapılarla tahliye yolu kesildi. Kapılar açılınca rehine yürüdü, bekle komutuyla durdu ve takip komutuyla devam etti. Ambulans yanındaki fizik tetikleyicisi her koşuda bir defa çalıştı ve görev başarıyla bitti.

Testte düşmanlar devre dışıydı. Oyuncu konumu simüle edildi, komutlar doğrudan oyun bileşenlerinden verildi. Rehine sadece senaryonun başlangıç noktasına yerleştirildi. Tahliye sırasında kendi NavMeshAgent bileşeniyle yürüdü. Fiziksel XR kontrolü ve Quest 2 performansı cihaz testine kaldı.

## Kroki incelemesi

Unity, üç JSON dosyasını ayrı geçici nesnelerde `FloorPlanGenerator` ile oluşturdu. Fizik collider'larından 0,28 m yarıçaplı, 1,75 m yüksekliğinde bir ajan için NavMesh üretildi. Oda merkezinin 0,45 m çevresinde zemin arandı. Kapılar açık geçiş olarak değerlendirildi.

| Plan | Kapı | Yürünebilir iç oda merkezi | En büyük bağlı merkez grubu |
| --- | ---: | ---: | ---: |
| RescueGarden | 11 | 10/10 | 10 |
| kroki_unity | 9 | 10/10 | 8 |
| indir (6)_unity | 8 | 4/7 | 1 |

Merkez örneklemesi oda içindeki diğer olası yerleşimleri kapsamaz. Küçük krokideki 0,28–0,50 m kapılar, 0,56 m çaplı ajan için dar. Orijinal krokinin senaryo kopyasında iki ek geçiş bulunuyor. Yeni planlarda ölçü ve bağlantı sorunları oda ve açıklık kimlikleriyle bildirilmeli.

## Uygulama kapsamı

1. Unity Editor'da `RescueEquipment` içinde JSON seçip **Evi Yenile** ile geçici bir nesne grubu oluştur. Mevcut XR rig, görev, silahlar, rehine ve NPC prefablarını yeniden kullan. Geometriyi `FloorPlanGenerator` ile üret. Doğrulama başarılıysa aynı sahnedeki eski ev grubunu değiştir.
2. Oda poligonlarını ve iç boşluklarını kullanarak iç ve dış alanları belirle. Giriş için dışarıya açılan geçerli kapıyı bul. Birden fazla aday varsa kullanıcıya seçtir. Giriş yoksa sorunlu krokide üretimi durdur.
3. Girişe göre oyuncu başlangıcını, ekipman istasyonunu, dış yürüyüş alanını ve ambulans yanındaki tahliye bölgesini yerleştir. Kapı açıklıklarına mevcut ahşap kapı ve XR etkileşimi bağla. Mobilya ve çevre yerleşimini geçişleri engellemeyecek şekilde doğrula.
4. Açık geçişler için NavMesh oluştur. Hareketli kapıların geçişi çalışma zamanında kapatmasını sağla. Oda poligonları içinde aday noktaları örnekle. Duvar, mobilya, kapı salınımı ve karakter boşluğunu kontrol et. Tahliyeye erişen rehine noktalarını ve geçerli NPC devriye çiftlerini `ScenarioLayout` bileşenine aktar.
5. Aynı JSON ve senaryo numarası aynı yerleşimi üretmeli. Geçersiz plan eski evin konumlarına dönmemeli. Doğrulama bitmeden mevcut sahnenin üzerine yazılmamalı.
6. Kabul için iki farklı geçerli krokide başlangıç, kapılar, yürüyerek tahliye, görev sonucu ve tekrar oynama kontrol edilmeli. Dar kapılı ve bağlantısız planlar açıklayıcı hata vermeli. Quest 2 için 72 Hz hedefi ve 13,89 ms kare bütçesi korunmalı.

Faz 8'de oda aydınlatması, çevre ayrıntıları ve ses kaynakları hazırlanan planın oda ve kapı bilgilerine bağlanacak.

## Otomatik düzeltme kuralları

- **Kontrol et** ölçü ölçeğini, açıklıkların duvarla hizasını, kapı salınımını, her iki yönde geçişi ve girişten tahliyeye kadar yolu denetler. Sorunları oda ve kapı kimlikleriyle gösterir.
- **Otomatik düzelt** yalnızca Unity'deki plan kopyasında çalışır. Önce geçişi engelleyen üretilmiş mobilyaları taşır. Ardından güvenli sınırlar içinde küçük hizalama ve genişlik düzeltmeleri dener. Başlangıç önerisi toplam en fazla 10 cm genişletmedir. Pencere, köşe veya başka bir açıklıkla çakışan değişiklikler elenir. Kapı açıklığıyla birlikte komşu duvar parçaları ve collider'lar güncellenir.
- **Onay gerektiren öneriler** yeni kapı, büyük ölçü değişikliği ve ölçek düzeltmesidir. Önizleme eski ve yeni konumu, ölçüleri ve bağlanacak odaları gösterir. Kullanıcı her öneriyi ayrı kabul eder. Girişten kopuk odalarda önce mevcut kapıları ve olası engelleri kontrol et. Yeni kapıyı yalnızca uygun ortak duvar varsa öner.
- Her değişiklikten sonra NavMesh ve kapı geçişlerini tekrar doğrula. Başarısız adayları geri al. Kaynak JSON'u ve çalışan evi koru. Kabul edilen düzeltmeleri plan kimliğiyle kaydet ki aynı JSON yeniden seçildiğinde aynı sonuç alınabilsin.
