# Faz 8 – Dinamik evlerde görsel kalite ve performans

Başlangıç sürümü `e4250e4`. Dal `dev/hostage-rescue`. Sahne `Assets/_Project/Scenes/RescueEquipment.unity`. 8A ve 8B editörde tamamlandı. **Gravity için sıradaki iş 8C.1 kapı sesleri.** Quest 2 cihaz testlerini proje sahibi yapacak.

## Gravity ile devam

1. Proje kökünde `AGENTS.md`, [devir rehberi](REHINE_KURTARMA_DEVIR.md) ve [dinamik kroki notunu](DINAMIK_KROKI_PLANI.md) oku. Önemli özelliklere başlamadan uygulama planını sun ve onay al.
2. `dev/hostage-rescue` dalını güncelle. `git pull --ff-only` ve `git lfs pull` ile ışık haritalarını da al. Unity 6000.3.11f1 ile `RescueEquipment` sahnesini aç. Tek oyunculu akış ve Quest 2 öncelikli.
3. Yeni kroki için **Tools → CQB VR → Evi Yenile** penceresini kullan. JSON'u seç, kontrol et, giriş seçimini doğrula ve evi yenile. En fazla 10 cm genişletme otomatik uygulanır. Yeni kapı ve daha büyük değişiklikler açık onay gerektirir. Kaydet, ışık hesaplaması bitince tekrar kaydet.
4. Sahneyle birlikte `RescueEquipment/` içindeki LightingData, EXR dosyaları ve metaları, `RescueLighting.lighting` ve varsa kullanılan `GeneratedHouseNav*.asset` dosyası paylaşılır. Mevcut sahne için 8B eşyaları sonraki yenilemede oluşur. Testte üretilen evler ayrı sahne olarak kaydedilmedi.
5. Gravity'de Neon'a sınırlı kod görevleri, Hydrogen'a test ve hata analizi ver. Önce sonuçları ve değişen dosyaları kontrol et. Geçici kayıtları ve yerel kullanıcı dosyalarını commit kapsamı dışında tut.

## Başlangıç ölçümü

`CQB.Editor.AuditRescueRendering.Run` Unity 6000.3.11f1 Edit Mode'da başarılı. Etkin sahnede 113 renderer, 77 farklı mesh, 281.241 üçgen, 66 materyal ve 95 doku var. Editörün doku belleği ölçümü yaklaşık 194 MiB. Bir kamera ve gerçek zamanlı gölge üreten tek yönlü ışık bulunuyor. Bunlar varlık sayılarıdır. Kamerada çizilen üçgen, draw call, cihaz belleği ve Quest 2 FPS değeri ayrıca ölçülür.

## 8A – İç mekân aydınlatması

1. Mevcut ev ve ikinci bir kroki için giriş, koridor ve oda içinden aynı koşullarda görüntü al. Kapı eşiği, karanlık köşeler ve karakter siluetlerini karşılaştır.
2. Oda poligonlarından aydınlatma noktalarını editörde türet. Mevcut güneş ışığını koru. İç ışıklar için öncelikle statik aydınlatma ve hareketli karakterler için ışık problarını dene. Ek gerçek zamanlı gölge kullanma.
3. Ev yenilendiğinde eski aydınlatma verisinin yeni geometriye taşınmasını önle. Aynı planı iki kez oluşturduğunda ışık ve prob sayıları sabit kalmalı. Geri alma ve sahne yeniden açma testlerini çalıştır.
4. Frame Debugger ile görünür çizim çağrıları, materyaller ve gölge geçişlerini karşılaştır. Quest 2'de kullanıcı aynı rotayı tek ve iki NPC ile 60 saniye test eder. Hedef 72 Hz ve 13,89 ms kare bütçesidir.

## 8A uygulama ve test sonuçları

`RescueHouseLighting` her başarılı ev yenilemesinde oda poligonlarından ışık noktalarını, iç mekân ve kapı çevresinden ışık problarını üretir. 0,36 m² altındaki alanlar karakter yerleşiminde olduğu gibi elenir. En fazla 96 prob kullanılır. Mevcut sahne için **Tools → CQB VR → İç aydınlatmayı hazırla** menüsü kullanılabilir. Sahneyi kaydedince hesaplama başlar. Tamamlandıktan sonra sahne değişikliklerini kaydedin. Yeni evde eski aydınlatma verileri yerine yeni hesaplamanın tamamlanmasını bekleyin.

`RescueLighting.lighting` sahneye özel ayardır. Progressive CPU, metre başına 8 texel, en fazla 1024 piksel, yönsüz ışık haritası ve iki ışık sıçraması kullanır. Ek gerçek zamanlı ışık veya gölge oluşturulmaz. Mevcut sahne kaydedilip tekrar açıldığında 9 oda ışığı, 65 prob ve bir 512 × 512 ışık haritası doğrulandı. Yenileme testinde mevcut ev 9 ışık ve 66 prob, tek odalı ikinci plan 1 ışık ve 6 prob üretti. Tekrar üretme, geri alma ve başarısız planın korunması geçti.

RTX 3060 Laptop GPU, Direct3D 11 ve 1280 × 720 tek gözlü kamera ölçümünde 60 örnek alındı. İç mekân tek NPC çizim çağrısı 73, iki NPC 75 olarak kaldı. SetPass tek NPC için 19'dan 20'ye, iki NPC için 19'dan 21'e yükseldi. Bu değerler Quest 2 cihaz ölçümü değildir. `ValidateHouseRefresh`, `ValidateHouseLighting`, `AuditRescueRendering.RunVisual` ve `ValidateRescueCombat` başarılı.

NPC'nin sol eli için `NpcSupportHand` yalnızca Aim ve Walk animasyonlarında görsel IK uygular. `ValidateNpcGrip` testinde avuç merkezi ile en yakın model köşesi arasındaki mesafe nişanda 11,3 cm'den 3,0 cm'ye, yürüyüşte 13,0 cm'den 1,7 cm'ye indi. Bu değerler örneklenen pozlara aittir. Bekleme pozunda sol el serbesttir.

Neon içbükey oda merkezi ve sol el IK kodunu, Hydrogen tekrar üretim ve ışık doğrulama örneklerini hazırladı. Codex entegrasyonu, sahne kaydını ve Unity koşularını yürüttü.

## 8B – Mobilya çeşitliliği

- **8B** Yeni krokilerde mobilya çeşitliliği editörde doğrulandı. `RoomFurniture` oda türü ve alanına göre mevcut InteriorKit modellerini seçer. Türü bilinmeyen odalarda seçim sabittir. Ev başına en fazla 6 ek eşya kullanılır. Önceki otomatik grup yeniden üretilir. Odaya sığmayan veya kapı ve tahliye yolunu engelleyen eşya atlanır. Mevcut evde kitaplık, TV ve halı, tek odalı planda TV ve halı yerleşti. `ValidateHouseRefresh` iki plan ve tekrar üretim için geçti.

## 8C – Sesler

**Durum:** Plan hazır, uygulama bekliyor. Önce kapı ve ayak sesleri. Oda ortamı bunların ardından gelir.

### 8C.1 – Kapı hareketi

- Mevcut ses envanterinde silah ve arayüz klipleri var. Kapı, ayak sesi ve ortam için uygun klipleri seç. Kaynak, lisans, atıf ve kullanım bilgisini kaydet. Kısa efektlerde mono klipler ve paylaşılan referanslar kullan.
- `RescueDoor.Swing` içinde hareketin gerçekten başladığı, tamamlandığı ve engelle geri döndüğü anları olay olarak aktar. Kapı kanadında konumsal ses kullan. Hareket engellenince kapanma sesi çalma. Tekrarlanan XR seçimleri üst üste ses başlatmasın.
- `RescueHouseBuilder.CreateDoor` mevcut kapıyı kopyalıyor. Yeni kapıların da aynı ses ayarlarını alacağını doğrula. Mevcut 11 kapıyı, ardından yenilenmiş tek kapılı evi kontrol et.

### 8C.2 – Ayak sesleri

- Oyuncu için `VRAvatarController`, rehine için `HostageNavigation`, düşman için `EnemyNavigation` ve `EnemyAnimation` hareket durumlarını incele. Adımı animasyon fazı veya kat edilen yatay mesafeyle eşleştir. Baş hareketi, yerinde dönüş, çömelme ve bekleme tek başına ayak sesi üretmesin.
- Zemini mevcut collider ve malzemeden ayırt et. İç zemin ve dış yol için en az iki farklı ses grubu hedefle. Kısa sesleri tekrar kullan. NPC devre dışı kaldığında ve sahne yenilendiğinde eski sesleri durdur.
- `WeaponAudio` mevcut ses havuzunu yönetiyor. Silah ve adım seslerinin birbirini kesmediğini doğrula. `WeaponProjectileFlight` üzerinden gelen oyun içi algılama olaylarını ses oynatımından bağımsız tut.

### 8C.3 – Oda ortamı ve kabul

- Oda poligonlarından mevcut odayı belirle. İç ve dış ortam arasında yumuşak geçiş yap. Aynı anda en fazla iki ortam kaynağıyla başla. Her odaya sürekli çalışan ayrı bir kaynak ekleme.
- Editör testi tek ve çift NPC, kapalı/açık kapı, engellenen kapı, takip/bekle, tahliye, aynı/yeni senaryo ve sahne yenilemesini kapsamalı. Ses kaynağı sayısı ve aynı anda çalan ses sayısını kaydet. Kararlı durumda yeni tahsis ve tekrar eden abonelikleri kontrol et.
- Quest 2 kontrolünde proje sahibi ses yönü, uzaklık, anlaşılabilirlik, gecikme ve ses kesilmesini doğrular. Editör ölçümlerini cihaz kabulünden ayrı raporla.

## 8D – Oynanış ve performans

1. `CQB.Editor.ValidateHouseRefresh.Run` ile mevcut ve tek odalı planı dene. `CQB.Editor.ValidateHouseLighting.Run` geçici sahnede ışığı hesaplayıp tekrar açar. `CQB.Editor.ValidateNpcGrip.Run`, `CQB.Editor.ValidateRescueCombat.Run`, `CQB.Editor.ValidateRescueDoors.Run`, `CQB.Editor.ValidateScenarioLayout.Run` ve `CQB.Editor.ValidateMission.Run` ile oynanış regresyonlarını kontrol et. Play Mode girişlerini `-quit` olmadan çalıştır.
2. `CQB.Editor.AuditRescueRendering.RunVisual` ile grafik cihazı açıkken sabit kamera karşılaştırması yap. `-nographics` yalnızca grafik gerektirmeyen kontrollerde kullanılır. `ProfileRescueNpc` ile tek ve iki NPC maliyetini karşılaştır. Başlangıç hedefi iki NPC için AI/NavMesh toplamı 2 ms altında ve kararlı AI işinde 0 B GC.
3. Proje sahibi Quest 2'de aynı senaryo numarasıyla 60 saniyelik rotayı tek ve iki NPC için tekrarlar. Hedef 72 Hz ve 13,89 ms kare bütçesi. CPU/GPU sürelerini, düşen kareleri, bellek kullanımını ve ses maliyetini kaydet. Kapı geçişi, takip, bekle, yürüyerek tahliye, VR görev raporu ve iki yeniden oynama düğmesini doğrula.
4. Sonuçları sahne, cihaz, senaryo numarası ve commit ile birlikte devir rehberine işle. Cihaz sonuçları gelene kadar Faz 8 kabulü açık kalır.

## Faz 8 sonrası

- **Faz 9** İki Quest 2 için bağlantı, oyuncu kimlikleri, görev ve etkileşimlerin yetkili durumu, senkronizasyon ve bağlantı kopması ayrı planlanacak.
- **Faz 10** Mobilya algılama çevrimdışı masaüstü uygulamasında araştırılacak. Unity, JSON ve prefab eşleştirmesi kullanacak. Mevcut oda tipine göre seçim, mobilya tespit modelinden bağımsızdır.
