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

### Faz 9B — Dünya Etkileşimi, Çatışma ve Görev Senkronizasyonu (**Ertelendi — Planlı**)
- **Erteleme Gerekçesi:** Önce Faz 9A'da süreçler arası bağlantı, oturum yaşam döngüsü ve VR poz replikasyonu bağımsız olarak doğrulanır; ardından dünya durumu bu kararlı katmanın üzerine eklenir.
- **Planlanan Kapsam:**
  - 11 kapının açma/kapama ve engel durum senkronizasyonu (`RescueDoor`).
  - Mermi uçuşu ve hasar otoritesi (`WeaponProjectileFlight`, `Health`).
  - Deterministik yerleşim ve görev durumu için paylaşılan `seed` ve görev döngüsü senkronizasyonu (`MissionController`, `ScenarioLayout`).

### Faz 9C — Çok Oyunculu AI ve Rehine Hedefleme (**Ertelendi — Planlı**)
- **Erteleme Gerekçesi:** Mevcut AI ve rehine mantığı tek oyuncu hedefi varsayar; çok oyunculu hedeflerin güvenilir çalışması için önce 9A oyuncu kaydı ve 9B görev/hasar otoritesinin tamamlanması gerekir.
- **Planlanan Kapsam:**
  - Çoklu oyuncu hedef sağlayıcısı (`SceneTargetProvider`).
  - Rehine takip/bekleme/tahliye kararlarının Host yetkili senkronizasyonu (`HostageDecision`).
  - Düşman algı, hedef seçimi ve çatışma durumlarının Host yetkili yönetimi (`EnemyScenarioActor`).

### Faz 9D — Dayanıklılık, Ağ Koşulları ve Cihaz Kabulü (**Ertelendi — Planlı**)
- **Erteleme Gerekçesi:** Uçtan uca oturum, çatışma ve AI senkronizasyonu (9A–9C) tamamlanmadan son kullanıcı cihaz kabulü ve kopma kurtarma senaryoları anlamlı olarak kapatılamaz.
- **Planlanan Kapsam:**
  - İstemci kopma / yeniden bağlanma ve temiz oturum çıkışı senaryoları.
  - Gecikme, titreşim (jitter) ve paket kaybı altında kabul testleri.
  - İki fiziksel mobil VR cihazda (Quest 2) 72 Hz / 13,89 ms kare bütçesi ve gerçek Relay bağlantısı ile son kabul.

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
3. **Başlangıç `XROrigin` konumu farkı:** İlk doğrulamada `Main Editor` (`-6.45, 1.64, -15.72`) ve `Player 2` (`-12.69, 1.64, -17.67`) farklı başlangıç noktalarında açıldı; Faz 9A'da sahne yerleşimi her eşte yerel ve seed'siz çalıştığı için bu fark beklenen durumdur. Paylaşılan deterministik `seed` senkronizasyonu Faz 9B kapsamında eklenecektir.
