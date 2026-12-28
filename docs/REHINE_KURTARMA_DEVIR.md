# Rehine kurtarma senaryosu – ekip devir ve geliştirme rehberi

## Çalışma ortamı

- Unity 6000.3.11f1, URP, XR Interaction Toolkit 3.3.1, OpenXR.
- Hedef Meta Quest 2. İlk prototip tek oyunculu. İleride iki Quest 2 ile ortak oturum hedefleniyor.
- Dal `dev/hostage-rescue`. Geliştirmeye bu dalın güncel commit'inden devam edin.
- Master ve atış poligonu sahnesi ayrı geliştirme kapsamıdır. Değişiklik öncesi `AGENTS.md` okunmalı. Önemli yeni özellikler için mimari inceleme, plan ve insan onayı gerekir.

## Ölüm animasyonlarında zemin teması

- Düşmanın beş ölüm klibinde dikey hareket poza işlendi ve `RootT.y` eğrisi modelin zemine temasına göre düzeltildi. `ScenarioNpc.controller` ve oyuncu kontrolcüsü aynı beş klibi kullanıyor. Rehine için `Hostage.controller` içindeki `Death` ağacı artık `Hostage` önekli beş ayrı klibe bağlı. `DeathAnimationSetup` bu klipleri yeniden kurulumda da seçiyor.
- `HostagePoseController` yalnızca ölüm pozuna geçiş sırasında modelin en alt noktasını ölçüyor. Gömülme varsa görsel modeli yükseltiyor ve geçiş sonunda yerel konumunu geri yüklüyor. Bu ölçüm için kullanılan ağ ve köşe listesi yeniden kullanılıyor.
- Unity Play Mode'da `RescueEquipment` sahnesinde her klip 801 noktada ölçüldü. Düşmanın son pozunda zemin mesafesi 3–5,5 mm, rehinenin beş son pozunda 4 mm. Rehinenin bir ara karesinde 0,3 mm gömülme ölçüldü. Ayakta, yürürken, diz çökmüş ve çömelmiş pozlardan beşer geçiş doğrulandı. Diz çökmüş pozdan ölüm geçişindeki 6,3 cm gömülme giderildi.
- Quest 2 kontrolü bekliyor. Özellikle diz çökmüş rehinenin düşüşünü, düşmanın son pozunu ve geçiş sırasında kare süresini kontrol edin.

## Projeyi açma

Git LFS kurulu olmalı. Projeyi klonladıktan sonra şu komutlarla dalı ve büyük dosyaları alın.

```powershell
git switch dev/hostage-rescue
git pull --ff-only
git lfs install
git lfs pull
```

Unity Hub üzerinden proje kökünü Unity 6000.3.11f1 ile açın. İlk import tamamlanınca `Assets/_Project/Scenes/RescueEquipment.unity` sahnesini açın. Build Settings/Build Profiles içindeki hedef sahne ve Android platformu cihaz testi öncesinde kontrol edilmeli. Yeni sahne henüz cihaz üzerinde test edilmedi.

## Senaryo hedefi

Oyuncu polis aracının yanında göreve başlar. Evin ön bahçesinden ve ana kapıdan içeri girer, rehineyi bulup onunla XR etkileşimi kurar. Rehineyi canlı olarak tahliye eder ve ambulans yanındaki güvenli bölgeye teslim eder. İlerleyen aşamada bir veya birkaç düşman, değişken karakter konumları, oyun içi çatışma, teslim olma ve görev sonu değerlendirmesi eklenecek. Hedef başarı ölçütü rehinenin güvenliği.

## Güncel durum ve fazlar

| Faz | Durum | İçerik |
| --- | --- | --- |
| 0. 2B–3B | Mevcut | Masaüstü MiT-U-Net-B2 Hybrid + Guarded çıkarımı, JSON aktarımı, Unity FloorPlanGenerator |
| 1. Dış çevre | Prototip tamamlandı | Sokak, bahçe, polis SUV, ambulans, çatı, pencereler, çevre evleri ve bitkiler |
| 2. Fiziksel ortam ve XR | Prototip tamamlandı | Hazır mobilyalar, ahşap etkileşimli kapılar, XR rig, avatar, hareket ve silahlar |
| 2.1. Silah başlangıç düzeni | Yerleşim hazır | Polis aracının arkasında kompakt ekipman masası ve yakında oyuncu başlangıç noktası |
| 3. Rehine | İlk oynanabilir sürüm | Mixamo karakteri, humanoid rig, diz çökme, ayağa kalkma, korku/eğilme, yürüme, XR komutu, takip et / bekle |
| 3.1. Navigasyon ve kurtarma | İlk oynanabilir sürüm | AI Navigation 2.0.17, editörde bake edilmiş NavMesh, 11 hareketli kapı, tek seferlik kurtarma olayı |
| 4. Düşman AI | 4A, 4B ve 4C editörde tamamlandı | Sahne hedef sağlayıcısı, görüş/işitme, hedef hafızası, devriye, araştırma, korunma, oyun içi silah, sağlık ve etkisizleşme. 4D cihaz kabulü açık |
| 4A. Algılama ve hafıza | Editörde tamamlandı | Sahne kapsamlı hedef, görüş, ses, engeller ve hedef hafızası |
| 4B. Davranış ve animasyon | Editörde tamamlandı | Devriye, gözlem, araştırma, korunma ve hareket yakalama pozları |
| 4C. Oyun içi çatışma ve hasar | Editörde tamamlandı | NPC oyun silahı, ortak hasar sözleşmesi, oyuncu/rehine/NPC sağlığı ve etkisizleşme |
| 4D. Kalite ve kabul | Editör doğrulaması tamamlandı | NPC dokuları, silah mesh'i ve masaüstü render ölçümü doğrulandı. APK üretimi ertelendi, fiziksel Quest 2 kabulü açık |
| 5. Görev yönetimi | 5A–5E editörde doğrulandı | Görev sonuçları, yaralanma, rapor ve yeniden başlatma regresyonları geçti. Fiziksel XR kabulü açık |
| 6. Düşman AI (eski numara) | Faz 4'e taşındı | Güncel kapsam ve kabul durumu için 4A–4D satırlarına bakın. |
| 7. Senaryo çeşitliliği | Editör doğrulaması | Tek rehine, bir veya iki düşman, numarayla tekrarlanabilir yerleşimler ve VR raporundan yeniden seçim. [Krokiye göre ev yenileme](DINAMIK_KROKI_PLANI.md) ve [tahliye sonuçları](FAZ7_DURUM_VE_DEVIR.md) |
| 8. Son kalite | 8A–8D editörde tamamlandı, Quest 2 kabulü açık | Otomatik oda aydınlatması, NPC el hizası, mobilya çeşitliliği, 8C kapı/ayak/oda ortam sesleri ve 8D editör regresyon ile performans ölçümleri tamamlandı. [Faz 8 testleri ve devam planı](FAZ8_KALITE_PLANI.md). Fiziksel Quest 2 kabulü açık |
| 9. Multiplayer | 9A–9B canlı Relay; 9C–9D + 9.5–9.7 editörde doğrulandı, Quest 2 kabulü açık | 1–4 oyunculu NGO 2.14.0 + Relay/Sessions; rigged SWAT uzak avatar (`RemoteCoopAvatarDriver`), uzak elde `M1911`/`AK74` görselleri, `HandTrackingMask`, VR koşma (`VRSprintController` + `player-run.anim`), düşen takım arkadaşı için 5 yönlü Mixamo Humanoid ölüm animasyonları + `CoopDownedHud`, dost ateşi cezası (`-100/isabet`), düşen üye cezası (`-150`), `RescueWorldSync`/`RescueCombatSync`/`RescueNpcSync`, `RemotePlayerProxy`, çoklu hedef AI, rehine lider takibi. [Ağ mimarisi ve doğrulama kanıtları](NETWORKING.md). Fiziksel Quest 2 kabulü ve APK üretimi açık |
| 10. Mobilya algılama | İptal edildi | Kapsam dışı bırakıldı; offline mobilya tespit modeli geliştirilmeyecek |

### Faz 6 neden görünmüyordu?

[İlk devir tablosunda](https://github.com/BayramEnesAtay/CQB-VR-Tactical-Simulation/blob/2baaa4476b60f8f8d34d3622fba8e7522936bfb7/docs/REHINE_KURTARMA_DEVIR.md#L36-L39) navigasyon 4, görev yönetimi 5, düşman AI 6 ve senaryo çeşitliliği 7 idi. [e2b96bf değişikliğinde](https://github.com/BayramEnesAtay/CQB-VR-Tactical-Simulation/commit/e2b96bf54b51eb00eb0884d13aa6ba5e8c0da3a8) navigasyon rehine aşamasına 3.1 olarak bağlandı. Düşman AI 4'e alındı. Görev yönetimi ve senaryo çeşitliliği eski numaralarını korudu. Yukarıdaki 6 satırı tarihsel eşleştirmedir.

Faz 7 mevcut rehine örneğini taşır. RescueZone.hostage ve MissionController aynı rehineyi izler. Birden fazla rehine eşzamanlı etkin olacaksa önce kaç kişinin tahliye edilmesi gerektiğini tanımlayın. Senaryo hedefinde geçen teslim olma davranışı da ayrıca kapsam kararı bekliyor. İlk tabloda buna ayrı bir faz verilmemiştir.

Faz 4'e devam edecek geliştirici [Faz 4 devam planını](FAZ4_DEVAM_PLANI.md) ve güncel [Faz 4 uygulama raporunu](FAZ4_UYGULAMA_RAPORU.md) okuyup 4D cihaz kabulünden devam etmeli. İlk plan [Faz 4 düşman AI planı](FAZ4_DUSMAN_AI_PLANI.md) dosyasında. 4A, 4B ve 4C test girişlerini yeniden çalıştırmak için `ValidateEnemyPerception`, `ValidateEnemyBehavior` ve `ValidateRescueCombat` sınıfları kullanılabilir.

## Sahne ve dosya haritası

| Dosya / klasör | Kullanım |
| --- | --- |
| `Assets/_Project/Scenes/RescueEquipment.unity` | En güncel geliştirme sahnesi. Dış çevre, mobilyalar, ahşap kapılar, XR rig ve silahlar |
| `Assets/_Project/Scenes/HostageRescue_Scene.unity` | Kroki üretimi ile ilk oluşturulan temel sahne |
| `Assets/_Project/Scenes/TirShootingRange_Scene.unity` | Çalışan atış poligonu |
| `Assets/_Project/FloorPlans/kroki_unity.json` | Orijinal plan |
| `Assets/_Project/FloorPlans/RescueGarden.json` | Senaryo için ayrı plan kopyası. Dış giriş 110 cm, bağlantısız oda geçidi 100 cm |
| `Assets/_Project/RescueArt/` | Dış çevre dokuları, materyaller ve kaynak lisansları |
| `Assets/_Project/InteriorKit/` | Hazır iç mekân prefabları, mesh varlıkları, dokular, materyaller ve krediler |
| `Assets/_Project/Audio/` | Faz 8C kapı, ayak ve oda ortam sesleri (CC0 1.0), profiller ve `Credits.txt` kaynak kayıtları |
| `Assets/_Project/Scripts/RescueDoor.cs` | XR seçim olayıyla açılıp kapanan kapının çalışma zamanı bileşeni |
| `Assets/_Project/Scripts/FloorPlanGenerator.cs` | JSON'dan metre tabanlı harita üretimi, collider ve UV |
| `Assets/_Project/Scripts/WeaponProjectileFlight.cs` | Mevcut sahne bazlı mermi havuzu ve fizik adımları |
| `Assets/_Project/Scripts/SilahScript.cs`, `AutomaticFire.cs`, `HeldWeaponTrigger.cs` | Mevcut yarı otomatik ve otomatik ateşleme |

Sahnelerin içinde gömülü mesh verileri ve proje varlığına referanslar bulunur. Unity'nin `.meta` dosyaları GUID bağlantıları için zorunludur. Hazır mobilya kütüphanesinde 16 prefab vardır. Ahşap kapılar görsel olarak yenilendi, mevcut kinematik menteşe, collider ve XR etkileşim referansları korundu. Perde ve çift kanatlı endüstriyel kapı kütüphanede bulunuyor ancak en güncel evde kullanılmıyor.

## 2B–3B sınırı

Model çıkarımı Unity dışında, masaüstü uygulamasında çalışır. Unity yalnızca JSON ve yerel 3B prefabları kullanır. Orijinal plan ve modelin çıktısı korunur. `RescueGarden.json` senaryo için düzenlenmiş bir kopyadır. Hazır mobilyalar ayrı `Furniture_Root` altında, kapılar `Doors_Root` altında, dış çevre `Environment_Root` altında tutulur.

Şu an mobilya yerleşimi manuel. Donatı JSON verileri doğrulanmadan otomatik nesne oluşturmak hatalı yerleşime neden olabilir. Daha sonra ayrı offline tespit modeli, sınıf → prefab eşleştirmesi ve geçiş doğrulaması eklenebilir. Mobilya model ağırlıkları Git'e eklenmeyecek.

## Silah yerleşimi kararı

Uzun poligon rafı kaldırıldı. Oyuncu polis SUV'nun arkasında kaldırımda başlıyor. 4 oyunculu sunum düzeni için ekipman masası `3.60 m` genişliğe büyütüldü (`-12.60..-9.00`) ve üzerinde **2 AK74 + 2 M4_8 + 2 Uzi + 4 M1911** (10 silah) yatay duruyor. `M4_8` (`Mag`) ve `Uzi` (`Magazin`) ayrıca `TirShootingRange_Scene` duvar ızgarasına (`Rear Wall Weapon Rack`) eklendi. `CoopLobbyPanel`, polis aracının yanından masanın batı kenarının hemen yanına, `Mission Start` + `Mission status` ise masanın ortasına (`localX = -1.15, y = 1.38, z = -0.22`) taşındı. Mevcut XRGrabInteractable, WeaponRackSocketFilter ve socket attach referansları yeniden kullanıldı. Tüm oyuncu sahnelerine (`RescueEquipment`, `TirShootingRange_Scene`, `SampleScene`) `VRSprintController` (`Left Thumbstick Click` / `Left Shift`) ve `player-run.anim` eklendi.

## Quest 2 performans kuralları

Hedef stabil 72 FPS, yaklaşık 13,89 ms kare bütçesi. 90 FPS için 11,11 ms. Bunlar hedeflerdir. CPU/GPU süreleri gerçek cihaz ölçümü ile doğrulanmalıdır.

- Statik geometriyi ortak materyaller ve uygun bölge bazlı mesh birleşimiyle yönetin. Tüm evi tek mesh halinde birleştirmenin occlusion culling etkisini ölçün. Mesh ve materyal sayısı doğrudan draw call sayısı anlamına gelmez.
- Ağaç, çalı ve çevre modellerinde mesh tekrar kullanımı, gerektiğinde LODGroup ve GPU instancing. Detay seviyelerini Quest ölçümüne göre ayarlayın.
- Android dokuları çoğunlukla 1K, yakın ve önemli modellerde gerekirse 2K. ASTC 6×6, mipmap ve normal map import ayarlarını kontrol edin. Alpha clip bitkilerde overdraw ölçün.
- Statik çevrede mevcut gölge dokusunu koruyun. Baked lighting, Light Probe ve Reflection Probe optimizasyonları henüz tamamlanmadı. Gerçek zamanlı ışık ve gölge sayısını kontrollü tutun.
- Dış çevre için son ölçülen statik mesh toplamı 95.851 üçgen ve 26 benzersiz materyaldi. Bu sayı tüm görünür sahne, karakterler veya gerçek GPU maliyeti için bir ölçüm değildir.
- Karmaşık MeshCollider yerine uygun olan yerlerde BoxCollider veya CapsuleCollider kullanın. Fizik sorgularında LayerMask, QueryTriggerInteraction ve tekrar kullanılan tamponlar kullanın.
- Kapılar olay tabanlı hareket eder, sürekli Update çalıştırmaz. Kapı başına önceki görseller 3 mesh'e birleştirilmişti. Güncel ahşap prefabın ortak mesh ve materyalleri tüm kapılarda yeniden kullanılır.
- Mermi ve çizgi efektleri mevcut `WeaponProjectileFlight` havuzunu kullanır. Havuz kapasitesi 96. Sürekli Instantiate/Destroy veya yeni mermi fiziği döngüsü eklemeyin.
- AI görme sorgularını zaman aralıklarına bölün, işitmeyi olay tabanlı kurun, NavMesh yolunu hedef anlamlı değiştiğinde hesaplatın. Uzak NPC animasyon ve karar sıklığını profil sonucuna göre azaltın.
- Unity Profiler, Frame Debugger ve Memory Profiler ile CPU, GPU, GC ve çizim maliyetini ölçün. Android build sonrası Quest 2 cihazında 72 Hz profili ile doğrulayın. Projektin ortak URP ayarlarını değiştirmeden önce iki sahneyi de kontrol edin.

## AI ve multiplayer mimarisi

Algılama, karar ve eylem katmanları ayrı olmalı. Blackboard algılanan bilgileri tutar. Behavior Tree kararları yönetir, hareket ve animasyon eylemleri bağımsız bileşenlerde kalır. Utility AI daha sonra kişilik ve durum çeşitliliği için değerlendirilebilir. İlk prototipte düşman ML eğitimi planlanmıyor. Unity AI Navigation 2.0.17 eklendi.

Rehine için `Assets/_Project/Scripts/HostageRescue/` altında HostagePerception (XR komut algısı ve yakın silah sesi), HostageDecision (Waiting / Following / Rescued), HostagePoseController (poz ve korku geçişleri), HostageNavigation (hareket), RescueZone (tek seferlik tahliye) bileşenleri bulunur. `Assets/_Project/HostageRescue/` altında prefab, kontrolcü, materyal, özgün FBX'ten çıkarılan dokular ve bake edilmiş NavMeshData var. Rehine oyuncudan yaklaşık 1,4 m mesafe korur, kapalı yol bulduğunda bekler, açılınca yeniden yol arar. NavMesh fizik collider'larından editörde oluşturuldu; kapılar stationary carving kullanır. Scene içindeki prefab oyuncu referansları instance override olarak atanır. Yeni harita veya mobilya düzeni değiştiğinde NavMesh tekrar bake edilmeli. 47.867 üçgenli model tek materyal, 2K renk, 1K normal ve ASTC 6×6 ile kullanılıyor.

CMU hareket yakalama kayıtları (23_03, 139_09, 142_16) Humanoid'e dönüştürülerek `Mocap/` altında 7 klip oluşturuldu. Özgün 120 Hz BVH verisi 30 Hz'e örneklendi ve animasyon anahtarı sayısı 28.968'den 9.503'e düşürüldü. İlk poz diz çökmedir, XR takip komutu ayağa kalkma animasyonu tamamlandıktan sonra hareketi açar. Yakında silah atışı gerçekleştiğinde korku, eğilme, korunma ve ayağa kalkma dizisi çalışır; tekrarlanan atış korku süresini uzatır. Kurtarıldıktan sonra bu komutlar durumu değiştirmez. WeaponProjectileFlight yalnızca başarılı atışta sahne ve konum bilgisi içeren olay yayınlar; rehine algısı kendi sahnesindeki 8 m yarıçaplı olayları dinler. Bu ilk işitme prototipi akustik engel/duvar zayıflatması içermez. CMU kaynak ve lisans bilgileri `Mocap/Credits.txt` dosyasındadır.

Multiplayer öncesi oyuncu referansını doğrudan tek bir global kamera üzerinden dağıtmayın. Oyuncu kimliği, görev durumu, etkileşim ve karakter kontrolü bağımsız olmalı. Ağ paketi ve senkronizasyon mimarisi ayrı onaylı fazda ele alınacak.

Faz 4A'da `SceneTargetProvider` XR Origin ve takip edilen kameraya açık referans taşır. `RescueEquipment` içindeki iki `EnemyPerception` örneği aynı sahne sağlayıcısını kullanır. Algılayıcı, 0,30 s varsayılan örnekleme aralığıyla sahne fizik verisinden görüş alanı, mesafe ve engel bilgisini toplar. Sabit 16 elemanlı raycast tamponu taşarsa görüş kabul edilmez. Kendi collider'ları ve diğer sahne nesneleri elenir. `EnemyBlackboard` son görülen hedef, konum, zaman, geçerlilik süresi (varsayılan 4 s), görünürlük, ayrı ses konumu/zamanı ve son navigasyon sonucunu saklar. Mevcut `ShotLaunched` olayı korunmuştur; `ShotSourceLaunched` kaynak Transform'u taşıyarak NPC'nin kendi atışını ayırt etmesine imkân verir. Ayrıntılı kapsam `docs/FAZ4_DEVAM_PLANI.md` dosyasındadır.

Faz 4B'de `EnemyDecision` saf öncelik seçicisi, `EnemyScenarioActor` eylem yaşam döngüsü, `EnemyNavigation` hareket ve `EnemyAnimation` görsel pozları yönetir. `ScenarioNpc.prefab` otomatik davranışları etkin başlatır ve Inspector'da devriye beklemesi, ses hafızası, korunma süresi, araştırma deneme sınırı ve öncelikler ayarlanabilir. NPC başlangıç ve işaret noktası arasında hareket eder; hedef görünürken durup bakar, görünürlük kaybolduğunda geçerli son konumu bir defa araştırır. Ses olayı Duck, Crouch, Recover hareket yakalama kliplerini çalıştırır ve geçerli ses konumunu araştırabilir. NavMeshAgent hızı `WalkRate` animasyon parametresini sürer. Görsel dönüş yalnızca gerektiğinde kare güncellemesi kullanır. Manuel testler `SetAutonomousEnabled(false)` ile aynı hareket/tepki arayüzlerini doğrular.

Faz 4C'de `EnemyCombat` eklendi. `Engage` kararı görünür, canlı ve hasar alabilen hedefe nişan alır ve mevcut mermi havuzunu kullanır. `Health`, `WeaponDamageSource`, `DamageInfo` ve `ShotEvent` NPC, rehine ve oyuncu sağlığını ayrı işler. NPC, kendi ve varsayılan müttefik atış seslerini eleyebilir. Faz 5A–5B ile puan tabanlı can sistemi kaldırıldı. Güncel yaralanma kuralları aşağıdadır. Sağlığı tükenen oyuncu yeni mermi ateşleyemez; NPC terminal animasyonla durur; rehine `Incapacitated` olduğunda takip ve tahliye edilemez. `Deactivate()` manuel kontrolü eski `Inactive` animasyonuyla kullanılabilir. `RescueCombatSetup.Build` prefab ve sahne bağlantılarının tekrar oluşturulmasını sağlar.

## Test durumu

- Önceki temel FloorPlanGenerator ve importer doğrulaması 36/36 kontrol.
- Dış çevre sahnesi yeniden açma, XR başlangıç, collider geçişi ve materyal referansları geçti.
- İç mekân ve ahşap kapı sahnelerinde 11 kapının açılma alanı ve 60 cm çaplı kapsülün geçişi kontrol edildi. Son döşeme testi 11 kapı, 0 raporlanan hata. Bu test bütün mobilya çiftlerinin ayrıntılı penetrasyon incelemesi değildir.
- Önceki Play Mode kapı testi, 90 derece açılma, kapanma ve önündeki CharacterController ile engellenince geri dönmeyi doğruladı.
- En güncel `RescueEquipment` sahnesinde 23/23 kontrol geçti. Tek XR Origin, Interaction Manager, EventSystem ve AudioListener; iki M1911 ve bir AK74, socket başlangıç seçimi, namlu/ses referansları, locomotion XR referansları, test namlusu ile her silah için mermi havuzu ve duvar çarpışması doğrulandı. Gerçek XR tetik/başlık testi yapılmadı. Editor batch ortamında OpenXR cihazı bulunmadığı mesajı görüldü.
- Atış poligonu sahnesinin SHA256 değeri `DA7CFF544C7476C3BF151F6352E42C02C1A62189F1730D413EBD6C730EBF49CB` olarak korundu.
- Rehine prototipinde 14/14 Play Mode kontrolü geçti. Geçerli humanoid avatar, NavMesh üzerinde başlangıç, XR seçim olayları ile takip/bekleme, 11 kapı engeli, kapalı yol ve açık yol, hareket ve durma, ambulans bölgesine ulaşma ve tek kurtarma olayı doğrulandı. Fiziksel XR kontrolcü testi yapılmadı.
- Animasyon geliştirmesinin son Unity Play Mode testinde 25/25 kontrol geçti. Diz çökme, ayağa kalkarken hareketin engellenmesi, XR takip/bekleme, silah sesiyle korku ve çömelme, tekrarlanan atışla korunma süresinin uzaması, toparlanma ve tahliye doğrulandı. Atış poligonunda mermi regresyon testi de geçti; testte mermi görsel havuzu 4 nesnede sabit kaldı. Animasyon pozları Unity kamerasından ayrıca görüntülendi.
- Faz 4D editör ölçümünde silahlı tek NPC 2 draw call ve 46.662 üçgen, iki NPC 4 draw call ve 93.324 üçgen çizdi. Son çatışma testinde iki NPC için 0,6093 ms AI kare tepe süresi ve 0 B AI GC ölçüldü. Ölçüm ayrıntıları uygulama raporunun 8. bölümündedir.
- Fiziksel Quest 2 kabulü için tek ve iki NPC ile XR etkileşimleri, 72 Hz hedefi ve CPU/GPU kare süreleri ölçülecek. APK üretimi ertelendi. Hazırlanan editör komutu `CQB.Editor.RescueQuestBuild.Run`.
- XR oyuncu avatarında `RescueEquipment` için baş yüksekliğinden türetilen çömelme etkin. `VRAvatarController` humanoid Animator IK ile kalçayı indirip animasyondaki ayak hedeflerini korur; avatar kökü zemin yüksekliğinde kalır. `VRPlayerAvatar` kontrolcüsünde IK Pass etkin, poligon avatarında da çömelme etkinleştirildi. `ValidateAvatarCrouch` Play Mode testinde 1,60 m'den 0,90 m'ye kadar baş yüksekliği ve ayağa kalkma doğrulandı; ayak yüksekliği sapması en fazla 4 mm. Mevcut `ValidateAvatarWalk` regresyon testi geçti. Gerçek Quest 2 testi bekliyor.
- Poligon (TirShootingRange_Scene) için VRAvatarController, baş kemiği gizlenmeden önce iki gözün orta noktasını kaydeder. Gövde bu noktaya göre hizalanır. Gerçek XR cihazında ilk geçerli 1,40–2,10 m göz yüksekliği ayakta duruş ölçüsü olarak kullanılır. Sahne açılırken dik durun. Çömelme sınırı 0,80 m, kök yüksekliği sıfırdır. Unity Play Mode ValidateAvatarCrouch.RunRange geçti. 1,60 → 0,90 → 1,60 m ve 1,80 → 1,10 → 1,80 m denemelerinde göz merkezi ile kamera farkı 1 mm altında, ölçekli ayak tabanı yüksekliği XR zemin referansının 7–9 mm üzerinde ölçüldü. Kalibrasyon testte doğrudan çağrıldı. Quest 2 üzerinde gerçek takip ve görüş kontrolü bekleniyor.
- Faz 4A `ValidateEnemyPerception` son Play Mode koşusunda 31/31 kontrol geçti. `ValidateRescueNpc`, `ValidateOptionalNpc`, `ValidateRescueDoors`, `ProfileRescueNpc` ve `ValidateProjectileFlight.RunBatch` başarılı. İki NPC profilinde ölçülen yönetilen AI tepe süresi 0,1823 ms, AI motor kapsamı tepe örneği 0,4183 ms ve ölçülen GC tahsisi 0 B. İzole fizik sahnesinde 500 görünür ve 500 engellenmiş örneğin ortalama sorgu süresi sırasıyla 2,791 ve 2,624 µs, her iki koşuda 0 B GC. Mermi görsel havuzu 4 nesnede sabit kaldı. Ölçümler headless Unity Editor'a aittir; cihaz FPS/GPU sonucu değildir.
- Faz 4B `ValidateEnemyBehavior` son koşusu 30/30 kontrol, 4A algılama, NPC, ikinci NPC, 11 kapı ve profil regresyonları başarılı. Çömelme ölçümünde baş kemiği köke göre 1,542 m'den 0,767 m'ye indi; ayak kemiklerinin yerden yüksekliği tolerans içinde kaldı. İki otomatik NPC profilinde 80 karar örneğinin kare bazlı yönetilen bölüm tepe süresi 0,1473 ms, 0 B ölçülen GC, sahne geneli AI/animasyon motor örneği tepe süresi 0,4511 ms. Headless Editor ölçümleri gerçek Quest 2 cihaz kabulü değildir. Fiziksel görünüm ve animasyon kalitesi cihazda doğrulanmalıdır.

Testler ve geçici üretim araçları yerel `Floorplan-App/tmp/faz1/` içinde. Bu klasör ignore edilir ve arkadaşın klonunda bulunmaz. Kaydedilmiş Unity sahneleri ve varlıkları çalışmak için yerel üretim araçlarına ihtiyaç duymaz. Yeni önemli geliştirmelerde tekrar üretilebilir Editor doğrulamalarını proje içinde kalıcı ve temiz şekilde hazırlayın.

## Git ve varlıkların paylaşılması

Git'e Unity sahneleri, `.meta` dosyaları, hazır prefablar, materyal ve mesh varlıkları, dokular ve kaynak lisans bilgileri birlikte eklenmelidir. Projenin `.gitattributes` dosyası PNG, JPG, FBX, GLB ve benzeri ikili formatları Git LFS ile izler. Unity YAML ve `.meta` normal Git dosyasıdır.

Kaynak Sketchfab GLB dosyaları yerel Downloads klasöründeydi. Unity'de dönüştürülmüş mesh, doku ve prefablar proje içerisindedir. Arkadaşının aynı GLB dosyalarını tekrar indirmesi veya Sketchfab hesabı açması gerekmez.

Krediler `Assets/_Project/RescueArt/Credits.txt`, `Assets/_Project/InteriorKit/Credits.txt`, `AdditionalCredits.txt` ve `Assets/_Project/Audio/Credits.txt` dosyalarında. Ücretsiz Sketchfab modellerinin CC BY 4.0 atıf koşullarını dağıtımda koruyun. Poly Haven dokuları ve Faz 8C ses klipleri CC0.

Model ağırlıkları `Floorplan-App/runtime/weights/`, geçici test çıktıları, Library, Logs, UserSettings ve yerel araştırma verileri Git'e gönderilmemeli. Kullanıcıya ait mevcut sahne, ayar ve materyal değişiklikleri commit kapsamı belirlenmeden dahil edilmemeli. Push öncesi change list ve Git LFS nesneleri kontrol edilmeli.

### Gönderim öncesi kontrol

- Paylaşılan güncel sahne yalnızca RescueEquipment'dır. Dört geçici sahne ve eski prototip üretim araçları kaldırıldı. İki sanat klasörü, klasör metaları, RescueGarden JSON (güncel sahneye bağlı), RescueDoor ve bu belge korunur. En büyük sahne dosyası 10,67 MiB'dir. Git LFS nesneleri de uzak sunucuya ulaşmalıdır.
- Yeni sahnedeki doğrudan GUID referansları incelendi. 42 yeni varlık referansı önerilen kapsam içindedir. Dört eksik UI sprite GUID'i orijinal atış poligonundan da geliyor (aynı sekiz sprite referansı). Bunların hangi kontrolcü göstergelerinde kullanıldığını ileride inceleyin. Bu eksikler yeni mobilya, dış çevre veya silah mesh'leriyle ilgili değildir.
- Unity çalışırken bazı ortak Tirgames materyallerindeki eski `_MainTex` ve `_Color` alanları yeniden serileştirilmiş. Bu değişiklikler mevcut poligonla ortak olduğu için önerilen yeni dosya commit'inden hariç tutulmalı. Önceden mevcut olan kullanıcı sahnesi ve ayar değişiklikleri de ayrı inceleme gerektirir.
- İlk ortak geliştirme commit'i `2baaa44`. Güncel sahneyle devam etmek için dalın son commit'ini çekin.

## Faz 5A–5B — Görev ve yaralanma durumu

Ekipman istasyonundaki **GÖREVE BAŞLA** düğmesi XR seçiminde süreyi başlatır. Canlı ve takip eden rehinenin tahliyesi başarıdır. Oyuncu veya rehine kaybı başarısızlıktır. Görev sonucu LateUpdate içinde bir kez belirlenir. Aynı karede oyuncu kaybı tahliyeye önceliklidir. Tahliye anında rehine korunur. Görev öncesinde sahne etkileşimleri çalışmaya devam eder.

- Oyun mermisinin çarpma noktası mevcut collider üzerinde yaklaşık bir vücut bölgesine dönüştürülür. Kapsül tabanlı bu yöntem hareketli el ve dirsekleri ayrı ayrı izlemez.
- Yaralı tarafta avatar kolunun IK ağırlığı azalır, elde tutulan kurtarma silahının hareketi yavaşlar. Silah bırakılınca önceki takip ayarları geri yüklenir. Fiziksel başlık takibi korunur.
- Tek bacak yaralanmasında sanal hareket hızı başlangıcın %55’ine, iki bacakta yaklaşık %30’una iner. Tekrarlanan uzuv yaralanmaları bir can havuzunu tüketmez.
- Göğüs ve karın isabeti kritik durum başlatır. Varsayılan 30 saniyelik oyun süresi içinde ikinci gövde isabeti veya sürenin dolması ölüm durumuna geçiş yapar. Baş isabeti doğrudan terminaldir. Bu kurallar oynanış varsayımlarıdır ve tıbbi öngörü sağlamaz.
- Test girişleri **CQB.Editor.ValidateMission.Run** ve **CQB.Editor.ValidateRescueCombat.Run**. Fiziksel XR düğme erişimi, kol tutuşu ve hareket konforu cihaz kabulünde kontrol edilecek.

## Faz 5C — Olay kaydı ve puanlama

Görev başlarken MissionController.Report açılır. Başlangıç, atış, kabul edilmiş yaralanma, tahliye ve bitiş olayları sahneye ait bellekte zaman damgasıyla tutulur. Görev bittiğinde rapor son hâlini alır ve Finished olayı yayınlanır. Sahne yenilenince kayıt sıfırlanır. Görevden önceki yaralanmalar koruma bonuslarını etkiler. Görev öncesi atışlar atış istatistiğine girmez.

Başarılı tahliye 600, yaralanmamış rehine 300, yaralanmamış oyuncu 100 puan getirir. Başarısız görev sıfır puandır. Değerler ekipman istasyonundaki MissionController bileşeninden ayarlanabilir. İsabet oranı oyuncunun NPC yaralanmasına neden olan atışlarının toplam oyuncu atışlarına oranıdır. Atış yoksa sıfır döner. Süre ve isabet oranı bilgilendirme amaçlıdır.

ValidateMission ve ValidateRescueCombat Play Mode koşuları geçti. İki oyuncu atışından bir isabet %50 olarak doğrulandı.

## Faz 5D — VR sonuç paneli ve yeniden başlatma

MissionController.Finished sonrasında MissionReportPanel, XR kameranın önüne dünya koordinatlarında bir kez yerleşir. Sonuç, puan, dakika ve saniye, atış, isabet, oyuncu ve rehine yaralanmaları ve tahliye durumu görüntülenir. Atış yoksa panel bunu açıkça belirtir.

Yeniden Başlat düğmesi aynı sahneyi asenkron olarak yükler. Yükleme sırasında ikinci seçim engellenir. ValidateMission, başarı ve iki kayıp durumunda paneli ve düğme olayını Play Mode’da doğruladı. Yerel kayıt Logs/phase5-report.log dosyasındadır. Quest 2 üzerinde kontrolcü ışını, yazı okunabilirliği ve dar alanlarda panel görünürlüğü ayrıca kontrol edilecek.


## Faz 5E — Editör regresyonu

RescueEquipment sahnesinde ValidateMission başarı, rehine kaybı ve oyuncu kaybını, sonuçların sabit kalmasını, raporu ve çift yeniden başlatma korumasını doğruladı. ValidateOptionalNpc tek ve iki aktif NPC ile fizik tetikleyicisinden gelen tahliyede birer sonuç ve varsayılan ayarlarla 1.000 puan kaydetti. Yeniden yüklemede tek NPC, boş kayıt, sıfır puan ve kapalı rapor doğrulandı. Bu tahliye testi rehineyi NavMesh üzerinde bölgeye taşır. Başlangıçtan tahliyeye kadar fiziksel XR yürüyüşü ayrıca denenmelidir.

ValidateRescueCombat, ValidateRescueNpc, ValidateRescueDoors (11/11), ValidateEnemyBehavior, ValidateEnemyPerception, ValidateAvatarCrouch (yürüyüş dahil) ve ValidateProjectileFlight geçti. İki NPC çatışma örneğinde 54 AI karar döngüsü, 0,3669 ms yönetilen AI kare tepe süresi, 0 B ölçülen AI GC tahsisi ve NPC başına dört atış kaydedildi. Poligon havuzu dört görsel nesnede sabit kaldı. Yerel kanıtlar Logs/5E-Validate*.log ve Logs/5E-EvacuationReport.log dosyalarındadır. Fiziksel Quest 2 kabulü açık.

## Faz 7 — Senaryo çeşitliliği

[Güncel durum, 7C devriye testi ve açık kabul adımları](FAZ7_DURUM_VE_DEVIR.md)

RescueEquipment açılışında **000000** önceki tek NPC düzenini korur. Ekipman istasyonundaki ScenarioLayout bileşeninin Initial Seed alanına 1–999999 arasında bir numara girilebilir. Raporun **Aynı Senaryoyu Tekrarla** seçeneği son numarayı, **Yeni Senaryo** ise farklı bir yerleşimi yükler. Görev puanı ve yaralanmalar sıfırlanır. Tekrar garantisi aynı sahne, aynı sıralı nokta listesi ve aynı geçerlilik koşulları için geçerlidir. Hareket ve oyuncu kararları kayıtlı oynatılmaz.

Hierarchy içindeki **Scenario Points** altında H1–H5 rehine, N1–N7 NPC başlangıcı ve P1–P7 devriye hedefi olarak kullanılır. Inspector içindeki Routes dizisi her başlangıcı kendi devriye hedefiyle eşleştirir. Başlangıç adları rapor kimliği olarak kullanıldığı için benzersiz olmalıdır. Sahnedeki noktaları düzenlemek için mevcut Transform değerlerini değiştirin. RescueLayoutSetup.Build yalnızca ilk kurulum içindir.

Sahne yüklenirken NavMesh yakınlığı, devriye yolunun tam olması, kapsül boşluğu, kapı menteşelerine uzaklık ve karakterlerin başlangıç/hedef ayrımı denetlenir. Uygun kombinasyon kalmazsa varsayılan düzen kullanılır. Kapıların o anki konumu yüzünden rehinenin dışarıya kesintisiz yolu olması şart koşulmaz. Oda değişikliklerinde kapıların açılmasıyla tahliye yolunun yeniden kurulabildiğini ayrıca sınayın.

ValidateScenarioLayout.Run için 100 numara iki kez seçildi. 83 farklı düzen, 17 tek ve 83 çift NPC seçimi görüldü. Seçilen rotalar NavMesh üzerinde ve kapılardan uzaktaydı. Unity rastgele sayı dizisi korundu. Sahne yenilemesiyle yeni düzen, aynı düzenin tekrarı, canlı tahliye, temiz görev kaydı ve geçersiz başlangıçların elenmesi geçti. 100 numara seçim ve yol doğrulamasını kapsar. Tam görev akışı örnek yerleşimlerle çalıştırıldı. Yerel kanıt Logs/7-final.log dosyasındadır. Quest 2 cihaz kabulü açık.

Yerleşim entegrasyonundan sonra ValidateMission, ValidateOptionalNpc, ValidateEnemyBehavior, ValidateRescueDoors (11/11) ve ValidateRescueCombat geçti. İki NPC çatışma testinde dört/dört atış ve karar döngülerinde 0 B GC ölçüldü. Bu ölçüm sahne açılışındaki yerleşim oluşturma maliyetini kapsamaz.

## Faz 8 — Görsel kalite, ses ve editör kabulü

[Faz 8 kalite planı ve ayrıntılı sonuçlar](FAZ8_KALITE_PLANI.md). Aşağıdaki 8C–8D sonuçları Unity `6000.3.11f1` Editör / Play Mode'da, `dev/hostage-rescue` dalında `515b1ab5` tabanı üzerindeki yerel (henüz commit/push edilmemiş) değişikliklerle `Assets/_Project/Scenes/RescueEquipment.unity` sahnesinde doğrulandı.

### 8C — Kapı, ayak ve oda ortam sesleri

- **8C.1 Kapı sesleri:** Kenney RPG Audio kaynaklı 3 CC0 1.0 klibi (`DoorLatch.ogg` 0,261 s, `DoorHinge.ogg` 0,661 s, `DoorClose.ogg` 0,603 s; Mono, `DecompressOnLoad`, Vorbis 0.7, Android `22050 Hz`). `RescueDoor` olayları (`SwingStarted`, `SwingCompleted`, `SwingBlocked`), `RescueDoorAudioProfile.asset` (öncelik `160`), olay tabanlı `RescueDoorAudio` (kapı `leaf` üzerinde 3B, `Update()` yok) ve `RescueDoorAudioSetup` (`Tools → CQB VR → Kapı seslerini hazırla`) mevcut 11 kapıya bağlandı ve `RescueHouseBuilder.CreateDoor` tarafından kopyalanıyor. `ValidateRescueDoorAudio.Run` **PASS** (`11/11` kapı, spam koruması, engelde `closeCount=0`, tam kapanmada `closeCount=1`, `activeDoorSourcesAtRest=0`, `speakerMode=Stereo`, `weaponsChecked=4`, Editör GC 15 boş kare ort. `568,5 B`, tepe `584 B`).
- **8C.2 Ayak sesleri:** Kenney Impact Sounds kaynaklı 8 CC0 1.0 klibi (4 iç `FootstepIndoor_01..04.ogg` ~0,11 s, 4 dış `FootstepOutdoor_01..04.ogg` ~0,59–0,69 s; Mono, `DecompressOnLoad`, Vorbis 0.7, Android `22050 Hz`). `VRAvatarController`, `HostageNavigation` ve `EnemyAnimation` üzerinden `1,5 m` ışınlanma korumalı `PlanarMoved` / `MotionStopped` olayları ile `RescueFootstepAudioProfile.asset` (`strideMeters=0.68`, öncelik `180`), `RescueFootstepAudio` (statik `RaycastHit[4]` + `SurfaceCache`, xorshift32, 0 B kararlı durum GC) ve `RescueFootstepAudioSetup` (`Tools → CQB VR → Ayak seslerini hazırla`) sahnedeki 4 aktöre (`Hostage.prefab`, `ScenarioNpc.prefab`, oyuncu) bağlandı. `ValidateRescueFootsteps.Run` **PASS** (`4/4` aktör, `weapon < door < footstep`, bekleme/baş/dönüş/çömelme `0` adım, `outdoorSteps=2`, `indoorSteps=2`, `enemySteps=1`, `weaponCoexist=True`, `perceptionIsolated=True`).
- **8C.3 Oda ortamı ve ses kabulü:** 2 adet 14,0 s kesintisiz mono CC0 1.0 döngü (`AmbienceOutdoor.wav` `-14 dBFS`, `AmbienceIndoor.wav` `-24 dBFS`; `CompressedInMemory`, Vorbis 0.65, Android `22050 Hz`). `RescueAmbienceProfile.asset` (öncelik `220` → `silah 128 < kapı 160 < ayak 180 < ortam 220`), `RescueRoomAmbience` (en fazla 2 ortam kaynağı `OutdoorAmbience` / `IndoorAmbience`, `FloorPlanGenerator` oda poligonları, `SceneTargetProvider`, `0,12 s` yoklama, `0,85 s` geçiş) ve `RescueAmbienceSetup` (`Tools → CQB VR → Oda ortam seslerini hazırla`) yenileme/geri almada `RescueHouseBuilder` ile yeniden bağlanıyor. `RescueAmbienceSetup.Run` **PASS** (`2` mono klip, `2` ortam kaynağı, `10` iç oda). `ValidateRescueAudioAcceptance.Run` **PASS** (`singleNpc=True`, `doubleNpc=True`, `twoNpcSeed=1`, `doors=OK`, `blockedDoor=OK`, `hostageFlow=OK`, `ambienceCrossfade=OK` — `room-0002` iç `blend=1.0` `activeAmbient=2`, dış `blend=0.0` `activeAmbient=1`, `sameAndNewReload=OK`, `duplicateSubs=0`, `totalAudioSources=76`, `activeNonAmbientAtRest=0`, Editör GC 15 boş kare ort. `591,2 B`, tepe `640 B`). Tüm 8C kaynak/lisans bilgileri `Assets/_Project/Audio/Credits.txt` dosyasındadır.

### 8D — Editör regresyon, performans ve açık cihaz kabulü

- **Editör / Play Mode regresyonları (tümü PASS):** `ValidateHouseRefresh.Run` (10 oda / 11 kapı yenileme + geri alma + 1 oda / 1 kapı alternatif plan; aydınlatma, kapı sesi ve oda ortamı dahil), `ValidateHouseLighting.Run` (`maps=1 probes=65 size=512`, `LightTest_*` temizlendi), `ValidateNpcGrip.Run` (`Aim` `0,036/0,030 m`, `Walk` `0,036/0,017 m`, `Idle` `0,036/0,544 m`), `ValidateRescueCombat.Run`, `ValidateRescueDoors.Run` (`11/11` açılış ve doğrudan rota, `NPC retry: True`, iki NPC ayrı hedeflerde), `ValidateScenarioLayout.Run`, `ValidateMission.Run` ve `ValidateAvatarCrouch.Run` (`ValidateAvatarWalk.Run` dahil).
- **Render ölçümü (`AuditRescueRendering.RunVisual`, 60 örnek, PASS):** `scene` (1 ve 2 NPC) `drawCalls=71`, `setPass=12`, `triangles=106.260`, `submitMeanMs=1,349 / 1,221`; `interior-combat` 1 NPC `drawCalls=73`, `setPass=20`, `triangles=258.871`, `submitMeanMs=0,710`; 2 NPC `drawCalls=75`, `setPass=21`, `triangles=305.533`, `submitMeanMs=0,621`; `character-preview` 1 / 2 NPC `drawCalls=2 / 4`, `setPass=2`, `triangles=46.662 / 93.324`.
- **NPC AI profili (`ProfileRescueNpc.Run`, PASS):** Tüm 1 ve 2 NPC fazlarında (`idle`, `walk`, `blocked`, `synthetic-cue`) **`GCBytes=0`**. İki NPC (`n=2`): `idle` yönetilen tepe `0,0215 ms` (motor ort. `0,037 ms` / tepe `0,226 ms`), `walk` yönetilen tepe `0,0822 ms` / eşli tepe `0,0822 ms` (motor ort. `0,053 ms` / tepe `0,250 ms`), `blocked` yönetilen tepe `0,0594 ms` (motor ort. `0,039 ms` / tepe `0,204 ms`), `synthetic-cue` yönetilen tepe `0,0237 ms` (motor ort. `0,039 ms` / tepe `0,194 ms`).
- **Fiziksel Quest 2 cihaz kabulü (AÇIK):** Proje sahibi tarafından gerçek cihazda doğrulanacak (72 Hz / 13,89 ms kare bütçesi, 1 ve 2 NPC ile 60 sn rota, ses yönü/uzaklığı/kesilme, XR etkileşimleri, görev raporu ve iki yeniden oynama düğmesi). Yukarıdaki ölçümler Editör verisidir; cihaz sonucu değildir.
