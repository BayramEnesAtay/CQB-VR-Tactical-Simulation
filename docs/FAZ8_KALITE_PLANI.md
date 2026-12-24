# Faz 8 – Dinamik evlerde görsel kalite ve performans

Başlangıç sürümü `e4250e4`, 8C–8D taban commit'i `515b1ab5` (yerel 8C–8D değişiklikleri henüz commit/push edilmedi). Dal `dev/hostage-rescue`. Sahne `Assets/_Project/Scenes/RescueEquipment.unity`, Unity `6000.3.11f1`. 8A, 8B, 8C ve 8D editör doğrulamaları tamamlandı. **Fiziksel Quest 2 cihaz kabulü açık**; cihaz testlerini proje sahibi yapacak.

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

**Durum:** 8C.1, 8C.2 ve 8C.3 Unity `6000.3.11f1` Editör / Play Mode'da tamamlandı ve doğrulandı. Tüm kaynak ve lisans kayıtları `Assets/_Project/Audio/Credits.txt` dosyasındadır. Fiziksel Quest 2 ses kabulü açık.

### 8C.1 – Kapı hareketi

- **Varlıklar ve içe aktarma:** Kenney RPG Audio kaynaklı 3 CC0 1.0 klibi (`Assets/_Project/Audio/Doors/DoorLatch.ogg` = `metalLatch.ogg` 0,261 s, `DoorHinge.ogg` = `creak1.ogg` 0,661 s, `DoorClose.ogg` = `doorClose_4.ogg` 0,603 s). Mono (`forceToMono`), `DecompressOnLoad`, Vorbis 0.7, Android geçersiz kılma `22050 Hz`.
- **Uygulama:** `RescueDoor` olayları (`SwingStarted`, `SwingCompleted`, `SwingBlocked`), `RescueDoorAudioProfile.asset` (öncelik `160`), `RescueDoorAudio` (olay tabanlı, `Update()` yok, kapı kanadı `leaf` üzerinde konumsal `AudioSource`, `spatialBlend=1.0`, `dopplerLevel=0`), `RescueDoorAudioSetup` (`Tools → CQB VR → Kapı seslerini hazırla`). `RescueEquipment.unity` içindeki 11 mevcut kapıya bağlandı ve `RescueHouseBuilder.CreateDoor` tarafından otomatik kopyalanıyor.
- **Doğrulama (`ValidateRescueDoorAudio.Run`):** **PASS** — `11/11` kapı, paylaşılan klipler, mono, 3B; tekrarlanan XR seçim spam'i engellendi, engelle geri dönüşte `closeCount=0`, tam kapanmada `closeCount=1`, `activeDoorSourcesAtRest=0`, `speakerMode=Stereo`, `weaponsChecked=4`, Editör GC 15 boş kare ort. `568,5 B`, tepe `584 B`.

### 8C.2 – Ayak sesleri

- **Varlıklar ve içe aktarma:** Kenney Impact Sounds kaynaklı 8 CC0 1.0 klibi (`Assets/_Project/Audio/Footsteps/Indoor/FootstepIndoor_01..04.ogg` = `footstep_concrete_000..003.ogg` ~0,11 s; `Outdoor/FootstepOutdoor_01..04.ogg` = `footstep_grass_001..004.ogg` ~0,59–0,69 s). Mono, `DecompressOnLoad`, Vorbis 0.7, Android `22050 Hz`.
- **Uygulama:** `VRAvatarController`, `HostageNavigation` ve `EnemyAnimation` içine `1,5 m` ışınlanma korumalı `PlanarMoved` / `MotionStopped` olayları eklendi (`SampleMotion` / `UpdateArm` imzaları korundu, `UnityEngine.Random` kullanılmadı). `RescueFootstepAudioProfile.asset` (`strideMeters=0.68`, öncelik `180`), `RescueFootstepAudio` (olay tabanlı, statik `RaycastHit[4]` + `SurfaceCache`, xorshift32, 0 B kararlı durum GC), `RescueFootstepAudioSetup` (`Tools → CQB VR → Ayak seslerini hazırla`). `Hostage.prefab`, `ScenarioNpc.prefab` ve oyuncu `VRAvatarController` (sahnede toplam 4 aktör) bağlandı.
- **Doğrulama (`ValidateRescueFootsteps.Run`):** **PASS** — `4/4` aktör, paylaşılan profil, 4 iç + 4 dış mono klip, öncelik sırası `weapon < door < footstep`; bekleme/baş hareketi/dönüş/çömelme `0` adım, `outdoorSteps=2`, `indoorSteps=2`, `enemySteps=1`, `weaponCoexist=True`, `perceptionIsolated=True`.

### 8C.3 – Oda ortamı ve kabul

- **Varlıklar ve içe aktarma:** 2 adet kesintisiz 14,0 s mono CC0 1.0 döngü (1,5 s eşit güç geçişi, müzik/konuşma yok): `Assets/_Project/Audio/Ambience/AmbienceOutdoor.wav` (*Red Library: Nature Wind*, `R22-15-Noisy Dull Wind.wav`, tepe `-14 dBFS`) ve `AmbienceIndoor.wav` (*The Designer's Choice UCS Collection - AMBIENCES*, Nicholas A. Judy, oda tonu, tepe `-24 dBFS`). Mono, `CompressedInMemory`, Vorbis 0.65, Android `22050 Hz`.
- **Uygulama:** `RescueAmbienceProfile.asset` (öncelik `220` → `silah 128 < kapı 160 < ayak 180 < ortam 220`), `RescueRoomAmbience` (en fazla 2 ortam kaynağı `OutdoorAmbience` / `IndoorAmbience`, `FloorPlanGenerator` kaynaklı önbelleklenmiş iç oda poligonları, `SceneTargetProvider` oyuncu konumu, `0,12 s` yoklama, `0,85 s` geçiş, sessiz kaynağı duraklatır), `RescueAmbienceSetup` (`Tools → CQB VR → Oda ortam seslerini hazırla`), yenileme ve geri almada `RescueHouseBuilder` yeniden bağlaması.
- **Doğrulama:** `RescueAmbienceSetup.Run` **PASS** (`2` mono klip, `2` ortam kaynağı, `10` iç oda önbelleklendi). `ValidateRescueAudioAcceptance.Run` **PASS** (`singleNpc=True`, `doubleNpc=True`, `twoNpcSeed=1`, `doors=OK`, `blockedDoor=OK`, `hostageFlow=OK`, `ambienceCrossfade=OK` — `room-0002` iç `blend=1.0` `activeAmbient=2`, dış `blend=0.0` `activeAmbient=1`, `sameAndNewReload=OK`, `duplicateSubs=0`, `totalAudioSources=76`, `activeNonAmbientAtRest=0`, Editör GC 15 boş kare ort. `591,2 B`, tepe `640 B`).
- **Quest 2 kabulü (açık):** Proje sahibi cihazda ses yönü, uzaklık, anlaşılabilirlik, gecikme ve ses kesilmesini doğrular. Editör ölçümleri cihaz kabulünden ayrı raporlanır.

## 8D – Oynanış ve performans

1. `CQB.Editor.ValidateHouseRefresh.Run` ile mevcut ve tek odalı planı dene. `CQB.Editor.ValidateHouseLighting.Run` geçici sahnede ışığı hesaplayıp tekrar açar. `CQB.Editor.ValidateNpcGrip.Run`, `CQB.Editor.ValidateRescueCombat.Run`, `CQB.Editor.ValidateRescueDoors.Run`, `CQB.Editor.ValidateScenarioLayout.Run` ve `CQB.Editor.ValidateMission.Run` ile oynanış regresyonlarını kontrol et. Play Mode girişlerini `-quit` olmadan çalıştır.
2. `CQB.Editor.AuditRescueRendering.RunVisual` ile grafik cihazı açıkken sabit kamera karşılaştırması yap. `-nographics` yalnızca grafik gerektirmeyen kontrollerde kullanılır. `ProfileRescueNpc` ile tek ve iki NPC maliyetini karşılaştır. Başlangıç hedefi iki NPC için AI/NavMesh toplamı 2 ms altında ve kararlı AI işinde 0 B GC.
3. Proje sahibi Quest 2'de aynı senaryo numarasıyla 60 saniyelik rotayı tek ve iki NPC için tekrarlar. Hedef 72 Hz ve 13,89 ms kare bütçesi. CPU/GPU sürelerini, düşen kareleri, bellek kullanımını ve ses maliyetini kaydet. Kapı geçişi, takip, bekle, yürüyerek tahliye, VR görev raporu ve iki yeniden oynama düğmesini doğrula.
4. Sonuçları sahne, cihaz, senaryo numarası ve commit ile birlikte devir rehberine işle. Cihaz sonuçları gelene kadar Faz 8 kabulü açık kalır.

### 8D editör doğrulama ve ölçüm sonuçları

Unity `6000.3.11f1` Editör / Play Mode koşuları (`515b1ab5` tabanı, yerel 8C–8D değişiklikleri, `Assets/_Project/Scenes/RescueEquipment.unity`):

- **Regresyon testleri (tümü PASS):**
  - `ValidateHouseRefresh.Run`: 10 oda / 11 kapı yenileme + geri alma + 1 oda / 1 kapı alternatif plan; aydınlatma, kapı sesleri ve oda ortamı doğrulandı.
  - `ValidateHouseLighting.Run`: `saved and reopened maps=1 probes=65 size=512`, geçici `LightTest_*` temizlendi.
  - `ValidateNpcGrip.Run`: `Aim` `0,036/0,030 m`, `Walk` `0,036/0,017 m`, `Idle` `0,036/0,544 m`.
  - `ValidateRescueCombat.Run`: `RESCUE COMBAT PASS`.
  - `ValidateRescueDoors.Run`: `11/11` açılış, `11/11` doğrudan rota, `NPC retry: True`, iki NPC ayrı işaret noktalarına ulaştı.
  - `ValidateScenarioLayout.Run`, `ValidateMission.Run`, `ValidateAvatarCrouch.Run` (`ValidateAvatarWalk.Run` dahil): **PASS**.
- **Görsel render ölçümü (`AuditRescueRendering.RunVisual`, 60 örnek — PASS):**
  - `scene` (1 ve 2 NPC): `drawCalls=71`, `setPass=12`, `triangles=106.260`, `submitMeanMs=1,349 / 1,221`
  - `interior-combat` (1 NPC): `drawCalls=73`, `setPass=20`, `triangles=258.871`, `submitMeanMs=0,710`
  - `interior-combat` (2 NPC): `drawCalls=75`, `setPass=21`, `triangles=305.533`, `submitMeanMs=0,621`
  - `character-preview` (1 / 2 NPC): `drawCalls=2 / 4`, `setPass=2`, `triangles=46.662 / 93.324`
- **NPC AI profili (`ProfileRescueNpc.Run` — PASS):** Tüm 1 NPC ve 2 NPC fazlarında (`idle`, `walk`, `blocked`, `synthetic-cue`) **`GCBytes=0`**:
  - `n=2 idle`: yönetilen tepe `0,0215 ms`, motor ort. `0,037 ms` / tepe `0,226 ms`
  - `n=2 walk`: yönetilen tepe `0,0822 ms`, eşli tepe `0,0822 ms`, motor ort. `0,053 ms` / tepe `0,250 ms` (`< 2 ms` hedefinin altında)
  - `n=2 blocked`: yönetilen tepe `0,0594 ms`, motor ort. `0,039 ms` / tepe `0,204 ms`
  - `n=2 synthetic-cue`: yönetilen tepe `0,0237 ms`, motor ort. `0,039 ms` / tepe `0,194 ms`
- **Fiziksel Quest 2 cihaz kabulü:** **AÇIK** — proje sahibi tarafından gerçek cihazda test edilecek (72 Hz / 13,89 ms kare bütçesi, 1 ve 2 NPC ile 60 sn rota, ses yönü/uzaklığı/kesilme, XR etkileşimleri, görev raporu ve iki yeniden oynama düğmesi). Yukarıdaki değerler editör ölçümleridir; cihaz sonucu değildir.

## Faz 8 sonrası

- **Faz 9** İki Quest 2 için bağlantı, oyuncu kimlikleri, görev ve etkileşimlerin yetkili durumu, senkronizasyon ve bağlantı kopması ayrı planlanacak.
- **Faz 10** Mobilya algılama çevrimdışı masaüstü uygulamasında araştırılacak. Unity, JSON ve prefab eşleştirmesi kullanacak. Mevcut oda tipine göre seçim, mobilya tespit modelinden bağımsızdır.
