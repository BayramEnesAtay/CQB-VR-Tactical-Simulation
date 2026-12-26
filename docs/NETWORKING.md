# Çok Oyunculu Ağ Mimarisi ve Karar Kaydı (Faz 9)

Bu belge, `CQB-VR-Tactical-Simulation` (`Assets/_Project/Scenes/RescueEquipment.unity`) için Faz 9 çok oyunculu ağ yığını karar kaydını, performans bütçelerini, faz bazlı replikasyon/parite planını ve doğrulama kapısı kanıtlarını içerir.

> **Kapsam Notu (NGO Dalı):** Bu proje **Netcode for GameObjects (NGO)** yığınını kullanır. Doğrulama kapısındaki Netcode for Entities'e özgü maddeler (Ghost authoring API taraması, rollback tahmin bellek tablosu ve doğrudan ECS yönlendirmesi) uygulanmaz. Unity Pipeline `1.0.1` sürümü `netcode.gameobjects` CLI alt komutlarını açmadığı için çalışma zamanı doğrulaması **MPPM** + **`script eval`** üzerinden canlı `NetworkManager`, `UnityTransport`, `RescueSessionManager` ve `RescueCoopPlayer` nesneleri okunup değiştirilerek yürütülmüştür.

---

## 1. Ortam ve Sürüm Bilgileri

Aşağıdaki sürümler ve proje ayarları doğrudan diskteki kaynak dosyalardan birebir alıntılanmıştır.

### Unity Sürümü — `ProjectSettings/ProjectVersion.txt`
```yaml
m_EditorVersion: 6000.3.11f1
m_EditorVersionWithRevision: 6000.3.11f1 (3000ef702840)
```

### Proje ve Bulut Bağlantısı — `ProjectSettings/ProjectSettings.asset`
```yaml
# Satır 86 (PlayerSettings.runInBackground == true; çok oyunculu pencere odak kaybı koruması)
  runInBackground: 1

# Satır 1012-1016 (Unity Cloud proje bağlantısı)
  cloudProjectId: 91cb8d42-1a43-4f5c-afa1-77ad2727ab62
  projectName: CQB_Tactical_Sim
  organizationId: bayramenesatay
```

### Yüklü Ağ Paketleri — `Packages/manifest.json` ve `Packages/packages-lock.json`

`Packages/manifest.json` (doğrudan bağımlılıklar):
```json
"com.unity.multiplayer.playmode": "2.0.2",
"com.unity.netcode.gameobjects": "2.14.0",
"com.unity.services.multiplayer": "2.6.0"
```

`Packages/packages-lock.json` (çözümlenmiş kilitli sürümler):

| Paket | Kilitli Sürüm | Kaynak / Derinlik | Rol |
| --- | --- | --- | --- |
| `com.unity.netcode.gameobjects` | `2.14.0` | `registry` (`depth: 0`) | Birincil ağ yığını (temiz NGO 2.x) |
| `com.unity.transport` | `2.7.4` | `registry` (`depth: 1`) | Alt taşıma katmanı (`UnityTransport` / Relay) |
| `com.unity.services.multiplayer` | `2.6.0` | `registry` (`depth: 0`) | Sessions + Relay birleşik oturum akışı |
| `com.unity.services.authentication` | `3.9.1` | `registry` (`depth: 1`) | Anonim oturum kimlik doğrulaması |
| `com.unity.services.core` | `1.19.1` | `registry` (`depth: 1`) | Unity Gaming Services çekirdek başlatma |
| `com.unity.multiplayer.playmode` | `2.0.2` | `registry` (`depth: 0`) | Editör içi süreçler arası (MPPM) doğrulama |

- **Temiz yığın doğrulaması:** `com.unity.netcode` (Netcode for Entities) paketi ne `Packages/manifest.json` ne de `Packages/packages-lock.json` içinde yüklüdür; Entities/ECS veya Burst netcode çakışması yoktur.

---

## 2. Mimari Karar Kaydı

### Ağ Yığını Seçimi
- **Seçilen yığın:** **Netcode for GameObjects (`com.unity.netcode.gameobjects` `2.14.0`)**.
- **Kararı belirleyen gereksinim:** Mevcut `RescueEquipment.unity` mimarisi tamamen GameObject bileşenleri, `XR Interaction Toolkit` (`3.3.1`), `Animator` / `Animation Rigging` (`1.4.1`) ve `AI Navigation` (`NavMeshAgent`, `2.0.17`) üzerine kuruludur. Hedef platform mobil VR (Meta Quest 2, 72 Hz / 13,89 ms kare bütçesi) olup oyun modeli **güvenilir eşli (trusted co-op)** taktik eğitim simülasyonudur. ECS ve Unity Physics'e tam yeniden yazım gerektirmeden mevcut tek oyunculu sistemlerle temiz bütünleştiği için NGO seçilmiştir.

### Topoloji ve Otorite Modeli
- **Topoloji:** **Host + Client (Listen Server)**. İlk oyuncu oturumu açarak hem sunucu hem yerel istemci (Host) rolünü üstlenir; diğer oyuncular istemci (Client) olarak bağlanır.
- **Otorite kuralı:** **Host-yetkili (Host-authoritative)** ve **her değer için tek yazıcı (one writer per value)**.
  - Oturum durumu, oyuncu yuva ataması (`SlotIndex`) ve paylaşılan dünya/görev kararları yalnızca Host (Sunucu) tarafından yazılır.
  - Yerel VR izleme verisi (`Head`, `LeftHand`, `RightHand` pozları) yalnızca ilgili oyuncunun sahibi (Owner) tarafından yazılır ve diğer eşlere yayınlanır; uzaktaki eşlerde yumuşatma/enterpolasyon uygulanır.
  - İstemci tarafında rollback/tahmin (client-side prediction) kullanılmaz; doğrudan yerel XR gövde kontrolü ve düşük frekanslı poz replikasyonu esastır.

### Oturum ve Bağlantı Mimarisi
- **Birincil yol (Unity Multiplayer Services — Sessions + Relay):**
  - `RescueSessionManager` üzerinden `HostByCodeAsync` (oda oluşturma ve oda kodu üretimi) ve `JoinByCodeAsync` (oda koduyla katılım) akışları kullanılır.
  - Oyuncu kapasitesi esnek **2–4 oyuncu** olacak şekilde tasarlanmıştır (`RescueMultiplayerConfig.maxPlayers = 4`; ilk doğrulama 2 oyuncu ile yapılır).
  - NAT geçişi ve port yönlendirme gerektirmeden farklı ağlardaki iki VR başlığının bağlanabilmesi için Relay taşıması (`RelayUnityTransport`) kullanılır.
- **Doğrudan LAN yedek yolu (`StartDirectHost` / `StartDirectClient`):**
  - Yalnızca çevrimdışı geliştirme veya Unity Cloud Dashboard / Relay servisinin henüz etkinleştirilmediği durumlarda yerel ağ testleri için yedek yol olarak tutulur. Birincil ürün bağlantı yolu Sessions + Relay'dir.

---

## 3. Performans Bütçeleri

Her sayısal bütçe, ilgili yapılandırma alanı veya kod sembolüyle eşlenmiştir ve otomatik/çalışma zamanı doğrulamalarında denetlenir.

| Bütçe Kalemi | Hedef / Sınır | Uygulayan Yapılandırma / Kod Sembolü | Not |
| --- | --- | --- | --- |
| **Azami Oyuncu Sayısı** | İlk doğrulama: `2`<br>Tavan: `4` | `RescueMultiplayerConfig.maxPlayers` (`= 4`) | 2–4 kişilik CQB takımı için esnek oturum limiti |
| **İlgili Ağ Nesnesi Sayısı** | ~`25` `NetworkObject` | 4 oyuncu (`CoopPlayer.prefab`) + 11 kapı + 1 rehine + 2 düşman + görev/havuz durumu | Küçük iç mekân sahnesi; agresif nesne sayısından kaçınılır |
| **Tick ve Poz Gönderim Hızı** | Ağ tick: `30 Hz`<br>VR poz gönderimi: `25 Hz` | `NetworkManager.NetworkConfig.TickRate = 30`<br>`RescueMultiplayerConfig.poseSendRateHz = 25`<br>`RescueMultiplayerConfig.positionEpsilon = 0.005`<br>`RescueMultiplayerConfig.angleEpsilon = 0.5` | Poz değişiklikleri `0,005 m` konum ve `0,5°` açı eşiği (epsilon) ile filtrelenir; durağan pozlar paket üretmez |
| **İstemci Başına Bant Genişliği** | ~`30–60 KB/s` | Kompakt `NetworkVariable` / RPC durum paketleri | Yalnızca temel durum (poz, kimlik, olay sinyali) taşınır; ses, görsel efekt (VFX) ve animasyon yerel olarak türetilir |

---

## 4. Replikasyon ve Faz Planı (9A–9D)

Tek oyunculu `RescueEquipment.unity` sahnesindeki tüm oynanış özelliklerinin çok oyunculu karşılığı (parite hesabı) aşağıda kayıt altına alınmıştır. Çok oyunculu modda sessizce devre dışı bırakılan hiçbir özellik yoktur; Faz 9A kapsamı dışındaki sistemler gerekçesiyle birlikte sonraki fazlara ertelenmiştir ve tek oyunculu akışa gerileme (regresyon) vermeyecek şekilde izole tutulur.

### Faz 9A — Bağlantı, Oturum ve VR Avatar İskeleti (**Tamamlandı ve Doğrulandı**)
- **Bileşenler ve Prefablar:** `RescueMultiplayerConfig`, `RescueSessionManager`, `RescueCoopLobbyPanel`, `CoopPlayer.prefab`.
- **Çoğaltılan (Replicated) Alanlar ve Yazıcı Sahipliği:**
  - `SlotIndex` — Host (Sunucu) yetkili atama; her oyuncuya benzersiz yuva ve doğma noktası verir.
  - `Head`, `LeftHand`, `RightHand` pozları — Owner (Sahip) yazıcı, `poseSendRateHz = 25`, `positionEpsilon = 0.005`, `angleEpsilon = 0.5` eşikli gönderim.
  - `ReadyPing` — Bağlı eşler arasında uçtan uca durum değişimini doğrulayan oynanış/hazırlık sinyali.
- **Bağlantı Yolları:** Sessions + Relay (`HostByCodeAsync`, `JoinByCodeAsync`) ve çevrimdışı/test yedek LAN yolu (`StartDirectHost`, `StartDirectClient`).
- **Tek Oyunculu Koruma:** Oturum başlatılmadığında mevcut tek oyunculu akış ve tüm Faz 8 regresyon testleri değişmeden çalışır.

### Faz 9B — Dünya Etkileşimi, Çatışma ve Görev Senkronizasyonu (**Tamamlandı ve Doğrulandı**)
- **Bileşenler ve Prefablar:** `RescueWorldSync.prefab` (`RescueWorldSync` + `RescueCombatSync`, tek `NetworkObject`, `destroyWithScene: false`), `RescueCoopLobbyPanel` (36 tuşlu VR oda kodu giriş tuş takımı), `RescueSessionManagerEditor` (Unity Inspector canlı Relay/LAN kontrolleri).
- **Tamamlanan Kapsam:**
  - 11 kapının açma/kapama ve engel durum senkronizasyonu (`RescueDoor`, `DoorOpenMask` bitmask, Host yetkili `ToggleInterceptor` ve ses olayları).
  - Host yetkili mermi uçuşu ve hasar otoritesi (`WeaponProjectileFlight.LaunchAuthoritative`/`LaunchCosmetic`/`DeferGameplayDamageToAuthority`, `Health.ApplyReplicatedDamage`, `RescueCombatSync` 4'lü 3D ses havuzu ve sabit boyutlu ateş hız sınırı).
  - Deterministik yerleşim ve görev durumu için paylaşılan `SharedSeed`, `SyncedMissionState`/`SyncedMissionDuration` ve `MissionReportPanel` ortak yeniden yükleme senkronizasyonu (`MissionController`, `ScenarioLayout`).
- **Tek Oyunculu Koruma:** Oturum kapalıyken tüm interceptor ve delegeler `null` kalır; 5 tek oyunculu regresyon testinin tamamı sıfır hatayla geçti.

### Faz 9C — 1–4 Oyunculu Çok Oyunculu AI, Rehine, Takım Skorlama ve Rigged Avatar (**Editörde Tamamlandı ve Doğrulandı**)
- **Uzak Oyuncu Avatar Düzeltmesi (`CoopPlayer.prefab`):**
  - Önceki ilkel `Sphere`/`Cube` yer tutucularının üzerine doğrudan UV atlas materyallerinin (`Swat_Head.mat`, `Swat_Body.mat`) atanmasından kaynaklanan "texture pack" görünümü giderildi.
  - Yerel oyuncuyla aynı `Assets/_Project/Characters/Mixamo/Swat_TPose.fbx` ve `VRPlayerAvatar.controller` (Base Layer `IK Pass` açık), `RigBuilder` + `Rig 1` + `LeftArm_IK`/`RightArm_IK` (`TwoBoneIKConstraint`), `LeftElbowHint`/`RightElbowHint` ve `LeftWristTarget`/`RightWristTarget` yapısı kuruldu (`Soldier_body` ve çift materyalli `Soldier_head` aktif, `headBone.localScale = Vector3.one`).
  - Yeni `RemoteCoopAvatarDriver` (`RescueCoopPlayer.LateUpdate` tarafından deterministik çağrılır) yürüme durum makinesini, çömelme IK'sını (`GroundY` ile), bakış yönelimini ve geçerli poz gelene kadar kol IK ağırlık korumasını yönetir. Yerel sahipte (`IsOwner`) `AvatarVisual` tamamen kapatılır.
- **1–4 Oyunculu Proxy, Algılama ve Çatışma (`RescueNpcSync` + `RemotePlayerProxy`):**
  - `RescueNpcSync`, mevcut `RescueWorldSync.prefab` üzerine eklendi; 4 oyuncu için toplam **`5` `NetworkObject`** (4 `CoopPlayer` + 1 `RescueWorldSync` ≤ 25 bütçe). NPC başına `NetworkObject` oluşturulmaz.
  - `RemotePlayerProxy`, `RescueCoopPlayer` (`DontDestroyOnLoad`) yerine aktif `RescueEquipment.unity` sahnesinde oluşturulur (`CapsuleCollider`, `Health`, dinamik `AimPoint`). Böylece `SceneTargetProvider`, `EnemyPerception`, `WeaponShotResolver` ve `RescueDoor.OverlapsPlayer` aynı sahne kuralını korur.
  - `SceneTargetProvider.TryGetTarget` tek oyunculu için değişmeden korunur; `GetActiveTargets` yeniden kullanılabilir tamponla (0 GC) 4 canlı hedefe kadar döner. `EnemyPerception.SampleVision` en yakın görünür canlı hedefi `0,75 m` yapışkanlık payıyla seçer.
  - `RescueCombatSync` 4 oyuncu yuvasına (`TargetIdPlayerBase + 0..3`) genişletildi, `ResolveShooterOwner` artık `CoopPlayer.transform` yerine `Health.transform` döndürür ve düşmüş oyuncuların atışlarını sunucuda reddeder.
- **Rehine ve Takım Başarısızlık / Skorlama Kuralları:**
  - `RescueNpcSync` düşman/rehine durumunu ~12 Hz kompakt `NpcPoseSnapshot` ve `HostageSnapshot` ile çoğaltır; `RequestHostageToggleServerRpc` `2,4 m` mesafe doğrulaması yapar ve takip eden lider düşerse/ayrılırsa rehineyi `Waiting` durumuna alır.
  - `MissionController` yalnızca **tüm aktif oyuncular düştüğünde** `PlayerLost` (`"TÜM TAKIM KAYBEDİLDİ"`) verir. Başarılı tahliyede `activePlayerCount > 1` iken her düşen takım üyesi puanı `downedTeammatePenalty` (`150`) düşürür ve `unharmedPlayer` bonusunu kapatır; tek oyunculu skor (`1000`) ve bitiş kuralları değişmemiştir.
  - Host, bitiş anında `BroadcastMissionReportClientRpc` ile özet raporu istemcilere gönderir.

### Faz 9D — Dayanıklılık, Editör Kabulü ve Cihaz Kabulü (**Editör / Dayanıklılık Tamamlandı; Fiziksel Quest 2 Kabulü Açık**)
- **Tamamlanan Kapsam:**
  - `RescueCoopPlayer`: `OnLoadEventCompleted` yeniden bağlama, `appliedSpawnOffset` sıfırlama ve ilk poz yeniden gönderimi/snap.
  - `RescueWorldSync`: `DoorOpenMask.OnValueChanged` eşlemesi, `MissionState.Running` sırasında `RequestSetSeedServerRpc` koruması, Direct LAN için `ConnectedPlayerCount` (`OnValueChanged` ile `RescueCoopLobbyPanel` anlık yenileme) ve `ReloadFailedClientRpc` ile `MissionReportPanel` düğme kilidinin açılması.
  - `RescueSessionManager` / `RescueCoopLobbyPanel`: Ana makine kopmasında temiz istemci sıfırlaması (`"Bağlantı koptu"`) ve kısa hata mesajının VR panelinde gösterimi.
  - Otomatik test paketi: `Assets/_Project/Scripts/Editor/Tests/ValidateCoopMultiplayer.cs` (`93` kontrol).
- **Faz 9.5–9.8 — Sunum Cilası, Dost Ateşi, Ölüm Animasyonları ve Yeni Silahlar (Tamamlandı ve Editörde Doğrulandı):**
  - **Uzak elde silah görselleri & reload (`M1911` / `AK74` / `M4_8` / `Uzi`):** `RescueCoopPlayer` üzerinde `LeftHeldWeapon` / `RightHeldWeapon` (`HeldWeaponKind`: `M1911`, `AK74`, `M4_8`, `Uzi`) ve olay tabanlı `XRGrabInteractable` (`SilahScript` / `AutomaticFire`) bağlama eklendi. `CoopPlayer.prefab` içine 8 yalnızca görsel (`MeshFilter` + `MeshRenderer`; `Mag`/`Magazin` alt meshleri korunur) kopya `attachTransform` ters ofsetiyle yerleştirildi ve uzak `ReloadPose` animasyonu tüm 4 silah türünü destekler.
  - **Yeni şarjörlü silahlar (`M4_8` & `Uzi`):** `WeaponArsenalSetup.cs` (`Tools → CQB VR → M4 ve Uzi silahlarını hazırla`) `Low Poly Weapons VOL.1` paketindeki **`M4_8.prefab`** (`Mag`, 30 mermi, 2.4s reload) ve **`Uzi.prefab`** (`Magazin`, 32 mermi, 2.1s reload) prefablarını oluşturup **`TirShootingRange_Scene.unity`** duvar ızgarasına (`Rear Wall Weapon Rack`, `TrainingShotReporter` bağlı) ekledi.
  - **4 kişilik büyütülmüş ekipman masası, lobi paneli ve `Mission Start` konumu:** `RescueMultiplayerSetup.Build()` artık idempotent olarak `Equipment Table` genişliğini **`3.60 m`**'ye büyütüyor (`x: -12.60..-9.00, z: -18.04..-17.26`), üzerine toplam **2 AK74 + 2 M4_8 + 2 Uzi + 4 M1911 = 10 silah** yerleştirip tüm soket `WeaponRackSocketFilter` listelerini güncelliyor. `CoopLobbyPanel` masanın batı kenarının hemen yanına, `Mission Start` + `Mission status` ise masanın ortasına (`localX = -1.15, y = 1.38, z = -0.22`) taşındı.
  - **Uzak el takip maskesi (`HandTrackingMask`):** `RescueCoopPlayer` 1 baytlık `HandTrackingMask` (`Owner` yazıcı) yayınlar; Editör simülatörde (`XRSimulatedHMD`) veya kontrolcü takibi koptuğunda boş ellerin IK ağırlığı `0`'da kalarak bel hizasında doğal durur (silah tutulurken aktifleşir).
  - **Tüm proje kapsamında VR koşma + koşu animasyonu:** `VRSprintController` (`Left Thumbstick Click` / Editörde `Left Shift`) `RescueEquipment`, `TirShootingRange_Scene` ve `SampleScene` sahnelerine eklendi; `Health.LegSpeedMultiplier` ile bacak yaralanmasına uyumludur. `player-run.anim` ve `VRPlayerAvatar.controller` (`Running` / `RunRate`) hem yerel hem uzak avatarda `>= 3.05 m/s` hızda devreye girer.
  - **Dost ateşi (Friendly Fire) cezası ve raporu:** `MissionScoreRules.friendlyFirePenalty = 100` eklendi. `MissionReport.RecordInjury` bir oyuncunun başka bir takım arkadaşını vurmasını `FriendlyFireHits` olarak sayar (kendine hasar sayılmaz), başarılı görevde puanı `-100 / isabet` düşürür ve `BroadcastMissionReportClientRpc` ile istemcilere aktarır. `MissionReportPanel` dost ateşi varsa sarı uyarı satırını (`"Dost ateşi: X isabet (-Y puan)"`) gösterir.
  - **5 yönlü Mixamo Humanoid ölüm animasyonları:** `DeathAnimationSetup.cs` (`Tools → CQB VR → Ölüm animasyonlarını hazırla`) ile 5 Mixamo klibi (`CombatDefeated`, `DeathFromBack`, `DeathFromRight`, `DeathHeadshotFront`, `DeathHeadshotBack`) 1D `BlendTree` (`DeathType` `0..4`) olarak `VRPlayerAvatar.controller` (`Death`), `ScenarioNpc.controller` (`Defeated`) ve `Hostage.controller` (`Death`, `Posture == 3` geçişi) içine bağlandı. `Health.ComputeDeathVariant` vuruş bölgesi ve atış yönüne göre animasyonu seçer; `RescueCoopPlayer.DeathVariant` (`Server` yazıcı) ağ üzerinden `IsDowned` öncesi eşitlenir.
  - **Dış ortam sesi ve APK ağ izni:** `RescueAmbienceProfile.asset` içinde `outdoorVolume: 0.22 → 0.07`, `outdoorBleedWhenIndoors: 0.15 → 0.10` olarak düşürüldü. `RescueQuestBuild.cs` derleme sırasında `PlayerSettings.Android.forceInternetPermission = true` güvencesini ayarlar.
  - **Düşen takım arkadaşı geri bildirimi:** `RescueCoopPlayer.IsDowned` (`Server` yazıcı) `RescueCombatSync` tarafından oyuncu ölünce `true` yapılır ve ortak sahne yeniden yüklemede sıfırlanır. Uzak avatar `RemoteCoopAvatarDriver.SetDowned(true)` ile kol IK'sını ve yürümeyi kapatıp yerde sırtüstü (`groundY + 0.14`, `-85°`) poz alır ve silah görsellerini gizler.
  - **Yerel VR bilgi bandı (`CoopDownedHud`):** `RescueWorldSync.prefab` üzerinde eklenir (`NetworkObject` sayısı değişmedi: `5 <= 25`). Yalnızca görev `Running` iken yerel oyuncu düştüğünde `1.35 m` önde `"ETKİSİZLEŞTİRİLDİN / TAKIM GÖREVE DEVAM EDİYOR"` banner'ını gösterir; görev bitince (`MissionReportPanel` ile çakışmadan) veya sahne yenilenince gizlenir ve gizliyken `enabled = false` kalır (0 `Update` maliyeti).
- **Açık Adımlar:**
  - İki (ve 4'e kadar) fiziksel Quest 2 başlığında gerçek Relay bağlantısı, 72 Hz / 13,89 ms kare bütçesi ve sunum öncesi saha kabulü.
  - **APK Notu:** Proje Quest gözlüklere APK olarak yüklendiğinde Unity Cloud Relay + Sessions altyapısı sayesinde internet üzerinden oda koduyla çok oyunculu oynanabilir (`RescueQuestBuild` bu turda çalıştırılmadı; son aşamada ayrıca alınacaktır).

---

## Doğrulama Kanıtları

> **Durum:** **Tamamlandı ve Doğrulandı (Faz 9A).** Aşağıdaki çıktılar canlı Unity `6000.3.11f1` + MPPM (`Main Editor` Host + `Player 2` Client) ve batch Play Mode tek oyunculu regresyon koşularından birebir alınmıştır.

### 1. Kurulum ve Sahne Entegrasyonu (`CQB.Editor.RescueMultiplayerSetup.Build()`)
```text
MULTIPLAYER SETUP PASS: NGO 2.14.0, maxPlayers=4, tickRate=30, CoopPlayer registered
```

### 2. Süreçler Arası Canlı Unity Cloud Relay Oturumu (`DFDTR9`, MPPM)
- **Host (`Main Editor`, `pid: 22784`):** `HostByCodeAsync(4)` sonrası ilk bağlantı durumu:
```text
"status=Oda Hazır, code=DFDTR9, isHost=True, isClient=True, isConnected=True, tr=Relay, players=1, clients=1, err="
```
- **Bağlı 2 Eş — İlk Durum (`eval_inspect_peers.cs`):**
  - `Main Editor`:
```text
mgr: status=Oda Hazır, code=DFDTR9, isHost=True, isClient=True, isConnected=True, tr=Relay, players=2, err=
nm: isHost=True, isServer=True, isConnectedClient=True, isListening=True, localClientId=0, clients=2
utp: protocol=RelayUnityTransport, rttMs(1)=111
coopPlayers.Length=2
  player: objId=2, owner=1, isOwner=False, isSpawned=True, slot=1, readyPing=0, headPos=(-12.69, 1.64, -17.67)
  player: objId=1, owner=0, isOwner=True, isSpawned=True, slot=0, readyPing=0, headPos=(-6.45, 1.64, -15.72)
```
  - `Player 2` (`pid: 8864`, `Library/VP/mppm223db8a9`):
```text
mgr: status=Bağlandı, code=DFDTR9, isHost=False, isClient=True, isConnected=True, tr=Relay, players=2, err=
nm: isHost=False, isServer=False, isConnectedClient=True, isListening=True, localClientId=1, clients=2
utp: protocol=RelayUnityTransport, rttMs(0)=133
coopPlayers.Length=2
  player: objId=2, owner=1, isOwner=True, isSpawned=True, slot=1, readyPing=0, headPos=(-12.69, 1.64, -17.67)
  player: objId=1, owner=0, isOwner=False, isSpawned=True, slot=0, readyPing=0, headPos=(-6.45, 1.64, -15.72)
```

### 3. İki Yönlü Durum Eşleşmesi (`ReadyPing` ve `HeadPosition`)
- **Mutasyonlar:**
  - `Player 2`: `ReadyPing` → `1`, yerel `XROrigin` kaydırması `(+0.75, 0, -0.50)`:
```text
"P2 mutated: slot=1 readyPing=1 camBefore=(-12.69, 1.64, -17.67) camAfter=(-11.94, 1.64, -18.17)"
```
  - `Main Editor`: `ReadyPing` → `1`:
```text
"Host mutated: slot=0 readyPing=1 headPos=(-6.45, 1.64, -15.72)"
```
- **Geri Okuma (`eval_inspect_peers.cs`):**
  - `Main Editor` çıktısı (`Player 2`'nin yeni `readyPing=1` ve `headPos=(-11.94, 1.64, -18.17)` değerleri eşleşti):
```text
mgr: status=Oda Hazır, code=DFDTR9, isHost=True, isClient=True, isConnected=True, tr=Relay, players=2, err=
nm: isHost=True, isServer=True, isConnectedClient=True, isListening=True, localClientId=0, clients=2
utp: protocol=RelayUnityTransport, rttMs(1)=107
coopPlayers.Length=2
  player: objId=2, owner=1, isOwner=False, isSpawned=True, slot=1, readyPing=1, headPos=(-11.94, 1.64, -18.17)
  player: objId=1, owner=0, isOwner=True, isSpawned=True, slot=0, readyPing=1, headPos=(-6.45, 1.64, -15.72)
```
  - `Player 2` çıktısı (`Main Editor`'ün `readyPing=1` değeri eşleşti):
```text
mgr: status=Bağlandı, code=DFDTR9, isHost=False, isClient=True, isConnected=True, tr=Relay, players=2, err=
nm: isHost=False, isServer=False, isConnectedClient=True, isListening=True, localClientId=1, clients=2
utp: protocol=RelayUnityTransport, rttMs(0)=112
coopPlayers.Length=2
  player: objId=2, owner=1, isOwner=True, isSpawned=True, slot=1, readyPing=1, headPos=(-11.94, 1.64, -18.17)
  player: objId=1, owner=0, isOwner=False, isSpawned=True, slot=0, readyPing=1, headPos=(-6.45, 1.64, -15.72)
```
- **Gerçek WAN RTT altında ek `ReadyPing` artışı (`Player 2` → `2`):**
```text
"P2 ping mutated: slot=1 readyPing=2"
```
  - `Main Editor` geri okuması (`rttMs(1)=113`, `readyPing=2`, `consoleErrors=0`):
```text
utp: protocol=RelayUnityTransport, rttMs(1)=113
coopPlayers.Length=2
  player: objId=2, owner=1, isOwner=False, isSpawned=True, slot=1, readyPing=2, headPos=(-11.94, 1.64, -18.17)
  player: objId=1, owner=0, isOwner=True, isSpawned=True, slot=0, readyPing=1, headPos=(-6.45, 1.64, -15.72)
```

### 4. Temiz Oturum Çıkışı (`LeaveAsync` + `stop_scenario`)
- `Main Editor`:
```text
"status=Tek Oyunculu, code=, isHost=False, isClient=False, isConnected=False, tr=None, players=0, clients=0, err="
```
- `Player 2`:
```text
"status=Tek Oyunculu, code=, isHost=False, isClient=False, isConnected=False, tr=None, players=0, clients=0, err="
```
- `editor.playmode stop_scenario`:
```json
{"state":"Idle"}
```

### 5. Tek Oyunculu Regresyon Testleri (Batch Play Mode, `-quit` olmadan)
- `CQB.Editor.ValidateMission.Run` (`EXIT=0`, 31 s):
```text
MISSION PASS complete
```
- `CQB.Editor.ValidateRescueAudioAcceptance.Run` (`EXIT=0`, 31 s):
```text
DOOR ACCEPTANCE PASS: door=west, startDelta=3, blockedDelta=1, closeDelta=1
HOSTAGE FLOW PASS: state=Rescued, mission=Success
SAME SCENARIO RELOAD PASS: seed=0, activeEnemies=1, totalAudioSources=76
AUDIO ACCEPTANCE PASS: singleNpc=True, doubleNpc=True, twoNpcSeed=1, doors=OK, blockedDoor=OK, hostageFlow=OK, ambienceCrossfade=OK, sameAndNewReload=OK, duplicateSubs=0, totalAudioSources=76, activeNonAmbientAtRest=0, activeAmbient<=2, gcAvgBytes=591,2, gcPeakBytes=640 (Editor overhead; measure Quest 2 device separately)
```

### 6. Kronolojik Notlar ve Bilinen Kısıtlar (Faz 9A)
1. **Yeniden başlatma öncesi Burst JIT hatası (Çözüldü):** Paketler çalışır haldeki Editör'e dinamik eklendikten hemen sonra `Main Editor`'de `InvalidOperationException: Burst failed to compile the function pointer Void Receive(...)` görüldü. Editör temiz yeniden başlatıldığında (`pid: 22784`) hata tamamen ortadan kalktı; doğrulanan koşu boyunca `Main Editor`'de `consoleErrors=0` kaldı.
2. **UTP 2.7.4 yapay gecikme simülatörü uyarısı:** `eval_p2_latency.cs` içinde `StartClient()` sonrasında çağrılan `UnityTransport.SetDebugSimulatorParameters(60, 10, 1)` `CS0618` (obsolete / etkisiz) uyarısı verdi ve `SetDebugSimulatorParameters() must be called before StartClient() or StartServer().` hatası üretti (uygulama kodundan değil, eval çağrısından kaynaklandı). Gerçek Unity Cloud Relay bağlantısı zaten canlı WAN RTT (`107–133 ms`) ile doğrulandı; sentetik paket kaybı testleri için Faz 9D'de Multiplayer Tools `NetworkSimulator` değerlendirilebilir.
3. **Başlangıç `XROrigin` konumu farkı:** İlk doğrulamada `Main Editor` (`-6.45, 1.64, -15.72`) ve `Player 2` (`-12.69, 1.64, -17.67`) farklı başlangıç noktalarında açıldı; Faz 9A'da sahne yerleşimi her eşte yerel ve seed'siz çalıştığı için bu fark beklenen durumdur. Paylaşılan deterministik `seed` senkronizasyonu Faz 9B kapsamında eklendi.

---

### Faz 9B Doğrulama Kanıtları (**Tamamlandı ve Doğrulandı**)

1. **Derleme ve Kurulum (`CQB.Editor.RescueMultiplayerSetup.Build()`):**
   - Batch derleme kontrolü (`compile_9b.log`): `0` `error CS`, dönüş kodu `0`.
```text
MULTIPLAYER SETUP PASS: NGO 2.14.0, maxPlayers=4, tickRate=30, CoopPlayer+WorldSync registered
```

2. **VR Oda Kodu Tuş Takımı Kontrolü (`eval_9b_keypad.cs`):**
```text
"keys=36 afterAppend=AB1234|GİRİŞ: AB1234 afterBack=AB123|GİRİŞ: AB123_ afterClear=|GİRİŞ: ______"
```

3. **Canlı Unity Cloud Relay Oturumu (`FGF8HM`, MPPM `Main Editor` + `Player 2`):**
   - İlk bağlantı (her iki eşte `worldSync=spawned=True`, `combatSync=spawned=True`, `doors=11`, `door[0]: opening-0001`):
     - `Main Editor`: `nm: isHost=True, isServer=True, isConnectedClient=True, isListening=True, localClientId=0, clients=2` / `utp: protocol=RelayUnityTransport, rttMs(1)=109` / `suppressLocal=False`
     - `Player 2`: `nm: isHost=False, isServer=False, isConnectedClient=True, isListening=True, localClientId=1, clients=2` / `utp: protocol=RelayUnityTransport, rttMs(0)=120` / `suppressLocal=True`
   - **Ortak Seed (`42` — `Player 2` `RequestSetSeedServerRpc(42)` → her iki eşte birebir eşleşti):**
     - `Main Editor`: `worldSync=spawned=True seed=42 missionState=Ready doorMask=0x0 doors=11` / `layout: ready=True seed=42 hostage=H4 primary=N3 optional=N4`
     - `Player 2`: `worldSync=spawned=True seed=42 missionState=Ready doorMask=0x0 doors=11` / `layout: ready=True seed=42 hostage=H4 primary=N3 optional=N4`
   - **Görev Başlangıç Senkronu (`Player 2` `mission.Begin()` → `"mission.Begin()=True localState=Ready"` → Host onayıyla her iki eş):**
     - `Main Editor`: `mission: state=Running label=GÖREV AKTİF suppressLocal=False`
     - `Player 2`: `mission: state=Running label=GÖREV AKTİF suppressLocal=True`
   - **İki Yönlü Kapı Senkronu (`door[0]=opening-0001`):**
     - `Player 2` açtı: her iki eşte `doorMask=0x1`, `door[0]: name=opening-0001 isOpen=True isSwinging=False` (`rttMs` `110` / `152`).
     - `Main Editor` kapattı: her iki eşte `doorMask=0x0`, `door[0]: name=opening-0001 isOpen=False isSwinging=False` (`rttMs` `109` / `152`).
   - **Host Yetkili Ateş ve Hasar Senkronu (`Player 2` → `RequestShotServerRpc` → Host `LaunchAuthoritative` → `ApplyDamageClientRpc`):**
     - İlk atışta `Player 2` kendi yerel devriye kopyasına ateş etti (`(-0.77, 0.88, -2.17)`); Host tarafındaki gerçek düşman farklı konumda olduğundan (`(-0.03, 0.00, -0.38)`) Host isabet saymadı (`injuries=0`). Bu durum Host yetkisinin çalıştığını doğruladı (AI devriye/konum senkronu **Faz 9C** kapsamındadır).
     - Host üzerindeki gerçek düşman durdurulup (`(-0.51, 0.88, -1.53)`) `Player 2`'den ateş edildiğinde (`origin=(-0.51, 0.88, -1.95)`):
       - `Main Editor`: `primaryHealth: state=Stable injuries=1 lastZone=RightArm isAlive=True` (`consoleErrors=0`)
       - `Player 2`: `primaryHealth: state=Stable injuries=1 lastZone=RightArm isAlive=True` (`consoleErrors=0`)
   - **Temiz Çıkış:** Her iki eş `"status=Tek Oyunculu, code=, isHost=False, isClient=False, isConnected=False, tr=None, players=0, clients=0, err="`, `stop_scenario` → `{"state":"Idle"}`.

4. **Tek Oyunculu Regresyon Testleri (Batch Play Mode, `-quit` olmadan, 5/5 `EXIT=0`, `FAIL_COUNT=0`):**
```text
ValidateMission EXIT=0 — MISSION PASS complete
ValidateRescueCombat EXIT=0 — RESCUE COMBAT PASS
ValidateRescueDoors EXIT=0 — PASS swing opening-0007 ((-5.06, 0.00, 1.12)), direct route closed/open/closed: True
ValidateScenarioLayout EXIT=0 — SCENARIO PASS Disabled starts trigger fallback
ValidateRescueAudioAcceptance EXIT=0 — AUDIO ACCEPTANCE PASS: singleNpc=True, doubleNpc=True, twoNpcSeed=1, doors=OK, blockedDoor=OK, hostageFlow=OK, ambienceCrossfade=OK, sameAndNewReload=OK, duplicateSubs=0, totalAudioSources=76, activeNonAmbientAtRest=0, activeAmbient<=2, gcAvgBytes=591,2, gcPeakBytes=640 (Editor overhead; measure Quest 2 device separately)
```

---

### Uzak Avatar Düzeltmesi, Faz 9C & 9D Editör Doğrulama Kanıtları (**Tamamlandı ve Doğrulandı**)

1. **Kurulum ve Prefab Üretimi (`CQB.Editor.RescueMultiplayerSetup.Build()`):**
```text
EXIT_CODE: 0
MULTIPLAYER SETUP PASS: NGO 2.14.0, maxPlayers=4, tickRate=30, CoopPlayer+WorldSync registered
```

2. **Çok Oyunculu Doğrulama (`CQB.Editor.Tests.ValidateCoopMultiplayer.RunBatch`, `-quit` ile):**
```text
EXIT=0
COOP MULTIPLAYER VALIDATION PASS (93 checks)
```
Kapsam: `CoopPlayer.prefab` (eski ilkel yer tutucular yok, 8 pasif kozmetik silah görselinde yalnızca `MeshFilter`/`MeshRenderer` + korunmuş `Mag`/`Magazin`, aktif `Soldier_body` + çift materyalli `Soldier_head`, `RigBuilder`, 2 `TwoBoneIKConstraint`, `RemoteCoopAvatarDriver` `SetDowned` ve takipsiz el IK koruma testi), 4 oyuncu yapılandırması ve `5 <= 25` `NetworkObject` bütçesi, `RescueWorldSync.prefab` (`RescueWorldSync` + `RescueCombatSync` + `RescueNpcSync` + `CoopDownedHud`), `Equipment Table` (`width=3.60m`) + **10 silah** (`2 AK74 + 2 M4_8 + 2 Uzi + 4 M1911`) + `CoopLobbyPanel` + `Mission Start` ile `Police_Blockout Collision` sıfır çakışma doğrulaması, `TirShootingRange_Scene` `Rear Wall Weapon Rack` (`M4_8 Socket` + `Uzi Socket` + `TrainingShotReporter`), `VRSprintController` + `player-run.anim` + `VRPlayerAvatar.controller` (`Running`/`RunRate`), `outdoorVolume <= 0.10`, dost ateşi puan cezası ve `ApplyNetworkSummary` koruması, 5 Mixamo Humanoid ölüm klibi + `DeathType` `BlendTree` (`VRPlayerAvatar`, `ScenarioNpc`, `Hostage` `Posture==3`) + `Health.ComputeDeathVariant` yön hesaplaması, çoklu hedef `SceneTargetProvider`, takım başarısızlık & puanlama (`1000` / `750` / `600` / `0` ve `"TÜM TAKIM KAYBEDİLDİ"`), `HostageDecision.CommandInterceptor`.

3. **Tek Oyunculu Regresyon Testleri (Batch Play Mode, 10/10 `EXIT=0`, sıfır uygulama/derleme hatası):**
```text
ValidateMission EXIT=0 — MISSION PASS complete
ValidateRescueCombat EXIT=0 — RESCUE COMBAT PASS
ValidateRescueDoors EXIT=0 — PASS swing opening-0007 ((-5.06, 0.00, 1.12)), direct route closed/open/closed: True
ValidateScenarioLayout EXIT=0 — SCENARIO PASS Disabled starts trigger fallback
ValidateEnemyPerception EXIT=0 — ENEMY PERCEPTION PASS: scene binding, visibility, memory, sound, lifecycle
ValidateEnemyBehavior EXIT=0 — BEHAVIOR PASS: Terminal decision
ValidateRescueAudioAcceptance EXIT=0 — AUDIO ACCEPTANCE PASS: singleNpc=True, doubleNpc=True, twoNpcSeed=1, doors=OK, blockedDoor=OK, hostageFlow=OK, ambienceCrossfade=OK, sameAndNewReload=OK, duplicateSubs=0, totalAudioSources=127, activeNonAmbientAtRest=0, activeAmbient<=2, gcAvgBytes=587.7, gcPeakBytes=640 (Editor overhead; measure Quest 2 device separately)
ValidateRescueDoorAudio EXIT=0 — DOOR AUDIO PASS: 11/11 doors, shared clips, mono=true, 3D=1.0, spam=blocked, obstacle-reversal closeCount=0, full-close closeCount=1, activeDoorSourcesAtRest=0, speakerMode=Stereo, weaponsChecked=7, gcAvgBytes=568.5, gcPeakBytes=584 (includes Editor overhead)
ValidateRescueFootsteps EXIT=0 — FOOTSTEP AUDIO PASS: 4/4 actors, 4 indoor + 4 outdoor mono clips, idle/head/turn/crouch steps=0, outdoorSteps=2, indoorSteps=2, enemySteps=1, weaponCoexist=True, perceptionIsolated=True, speakerMode=Stereo
ValidateAvatarCrouch EXIT=0 — WALK CHECK PASS
```
*(Not: Başsız batch ortamında OpenXR başlığı bağlı olmadığından Unity'nin standart `XR_ERROR_FORM_FACTOR_UNAVAILABLE` iletisi loglanmıştır; derleme/çalışma zamanı hatası ve assertion yoktur.)*
