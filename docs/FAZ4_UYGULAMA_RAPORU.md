# Faz 4 – Uygulama ve doğrulama raporu

> Güncel durum: 4A–4C ve 4D editör doğrulaması tamamlandı. Güncel uygulama ve ölçümler 7–8. bölümlerdedir. 1–6. bölümler ilk NPC prototipinin tarihsel kaydıdır. Quest 2 cihaz kabulü açıktır.

## 1. Çalışmanın kapsamı ve mevcut durum

- Proje: CQB-VR-Tactical-Simulation_old.
- Dal: `dev/hostage-rescue`.
- Başlangıç commit'i: `e2b96bf` (Faz 3'ün devredildiği sürüm).
- Son yerel commit: `d1dc622`. Dal, son kontrol sırasında uzak daldan dört commit ilerideydi.
- Unity: 6000.3.11f1, URP, XR Interaction Toolkit 3.3.1, OpenXR.
- Geliştirme sahnesi: `Assets/_Project/Scenes/RescueEquipment.unity`.
- Hedef cihaz: Meta Quest 2, ilk sürüm tek oyunculu.
- Kaynak plan: `FAZ4_DUSMAN_AI_PLANI.md` (proje klasörünün bir üst dizininde). Devir rehberi: `docs/REHINE_KURTARMA_DEVIR.md`.

**Sonuç:** Temel NPC prototipi, isteğe bağlı ikinci NPC ve editör seviyesindeki hareket, kapı, tahliye, yeniden yükleme ve performans doğrulamaları tamamlandı. Orijinal Faz 4 bütün olarak tamamlanmadı. Cihaz kabulü ve belgedeki bazı davranış özellikleri açık.

Faz 4 öncesinde oluşturulmuş bina, çevre, XR ekipmanları, kapılar, NavMesh ve rehinenin takip/kurtarma davranışları mevcut sistem olarak kullanıldı. Bu çalışmaların üzerine artımlı geliştirme yapıldı. Orijinal Faz 4 MD dosyası değiştirilmedi. Atış poligonu sahnesi, ortak mermi altyapısının kaynak kodu, proje ayarları ve 2B–3B üretim altyapısı dört commit'in değişiklik listesinde yer almıyor.

## 2. Gerçekleştirilen geliştirmeler

### 2.1 NPC modeli, prefabı ve animasyonu

- Mevcut `Dusman_TPose.fbx` modeli seçildi ve import ayarında Humanoid avatar oluşturma etkinleştirildi. `Bot_TPose.fbx` aday olarak incelendi. Mevcut Bot modelinin ortak kullanımına dokunulmadı.
- `ScenarioNpc.prefab` oluşturuldu. Kökünde CapsuleCollider, NavMeshAgent ve NPC bileşenleri yer alıyor. Karakter modelinin Animator bileşeninde root motion kapalı ve culling modu `CullUpdateTransforms`.
- `ScenarioNpc.controller` mevcut animasyon varlıklarından bekleme, yürüme, tepki ve son poz için dört durum kullanıyor. Yeni animasyon paketi eklenmedi. Son poz, kontrollü devre dışı bırakma davranışını gösteriyor.
- Mevcut sahnenin bake edilmiş NavMesh verisi kullanıldı. Yeni bir navigasyon paketi eklenmedi.

### 2.2 Algılama, durum belleği ve karar katmanı

Yeni C# bileşenleri `Assets/_Project/Scripts/HostageRescue/` altında ayrı sorumluluklarla oluşturuldu.

| Bileşen | Gerçekleştirilen sorumluluk |
| --- | --- |
| `EnemyPerception.cs` | Mevcut oyun içi ses olayına abone olur ve sahneye ait yakın olay için tepki bildirimi üretir. Etkinlik değişimlerinde aboneliği yönetir. |
| `EnemyBlackboard.cs` | NPC başına üç durum bayrağını tutar: devre dışı, bekleyen tepki, bekleyen hareket. |
| `EnemyDecision.cs` | Blackboard okuyan sabit öncelikli küçük bir karar ağacı seçicisi. Devre dışı, tepki, hareket ve bekleme durumları bulunur. |
| `EnemyNavigation.cs` | Önceden belirlenmiş sahne işaretine hareketi NavMeshAgent aracılığıyla yürütür ve eylem sonucunu bildirir. |
| `EnemyAnimation.cs` | NPC'nin animasyon durumları arasındaki geçişi uygular. |
| `EnemyScenarioActor.cs` | Algılama olayları, Blackboard, karar seçimi, navigasyon ve animasyon arasındaki koordinasyonu yürütür. |
| `NpcEditorTiming.cs` | Yalnızca Unity Editor'da derlenen zaman ve yönetilen bellek ölçüm kapsamlarını sağlar. |

Karar katmanına fizik sorgusu veya Animator erişimi eklenmedi. Her NPC kendi Blackboard nesnesine sahip. Mevcut prototip olay geçmişi ya da ayrıntılı hedef verisi biriktirmiyor.

### 2.3 Hareket, kapılar ve rehine akışı

NPC'nin işaret noktasına yürüyüp durması, tepki animasyonu ve devre dışı bırakıldığında hareketinin sonlandırılması Play Mode'da doğrulandı. Navigasyon testleri sırasında yeni yol isteğinin sonucu erken okunabildiği ve boş yolun yanlışlıkla varış kabul edilebildiği görüldü. Bu iki durum mevcut navigasyon bileşeninde düzeltildi.

Sahnedeki 11 hareketli kapı, kendi XR seçim olayları üzerinden açılıp kapatıldı. Her kapı için doğrudan NavMesh geçişinin kapalı, açık ve tekrar kapalı durumları doğrulandı. Ek olarak bir kapıda NPC hareketinin kapı kapalıyken durması ve kapı açıldıktan sonra belirlenmiş hedefine ulaşması uçtan uca test edildi.

Mevcut rehine akışına yeni bir davranış eklenmedi. Testlerde takip komutu verilip rehine tahliye alanına yerleştirildi ve Unity fizik tetikleyicisiyle kurtarma olayının tek kez çalıştığı doğrulandı. Sahne yeniden yüklendiğinde eski NPC ve tahliye nesnelerinin kaldırıldığı, yeni rehinenin `Waiting`, yeni NPC'nin `Idle` durumunda başladığı görüldü.

### 2.4 İsteğe bağlı ikinci NPC

`RescueEquipment` içinde aynı prefabın iki sahne örneği bulunuyor:

- `Scenario NPC` varsayılan olarak etkin.
- `Scenario NPC (Optional)` varsayılan olarak devre dışı.
- Her örneğin ayrı bir sahne işaret noktası var.

Unity Inspector'daki GameObject etkinlik kutusu seçenek olarak kullanıldı. İkinci örneğin etkinleştirilmesi için ayrı bir çalışma zamanı yönetim bileşeni eklenmedi. Tek ve iki NPC yapılandırmaları, ayrı hareket noktaları, tahliye olayı ve sahne yeniden yükleme davranışı test edildi.

## 3. Performans incelemesi

### 3.1 NPC CPU ve yönetilen bellek ölçümleri

`ProfileRescueNpc.cs` ve `NpcEditorTiming.cs` ile Unity Editöründe tek ve iki NPC için bekleme, yürüme, kapalı yol ve sentetik ses bildirimi durumları ölçüldü. İkinci sahne örneği eklendikten sonra profil testi gerçek sahne nesneleri üzerinden tekrar çalıştırıldı.

Son iki NPC ölçümünden:

| Ölçüm durumu | Yönetilen AI kodu tepe süresi | Ölçülen AI GC tahsisi |
| --- | ---: | ---: |
| Bekleme | 0,0045 ms | 0 B |
| Yürüme | 0,0526 ms | 0 B |
| Kapalı yol | 0,0569 ms | 0 B |
| Sentetik bildirim | 0,0399 ms | 0 B |

- İki NPC profil koşusunda sahne genelindeki ölçülen AI motor kapsamlarının en yüksek toplam örnek süresi 0,7880 ms oldu.
- Tek NPC ve iki NPC koşularından sonra sahne tekrar yüklendi. Her yenilemede önceki nesneler kaldırıldı ve sahnede iki NPC örneğinden yalnızca biri etkin kaldı.
- Yönetilen bellek ölçümü belirli AI kod bölgelerini kapsıyor. Unity genelindeki bellek tahsisi veya cihazdaki toplam bellek kullanımı bu sonuçtan çıkarılamaz.
- Başlangıç cihaz hedefi iki NPC'nin AI/NavMesh maliyetinin kare başına 2 ms altında, kararlı durumda AI kaynaklı GC tahsisinin 0 B olması. Editör ölçümleri başlangıç değerlendirmesidir. Quest 2 ölçümü yapılmadı.

### 3.2 Karakter ve sahne varlık incelemesi

`AuditRescueRendering.cs` adında tekrar kullanılabilir editör inceleme aracı eklendi. Mesh, materyal, doku, animasyon ayarları ve sahne CPU kapsamları incelendi.

| Varlık | Renderer | Üçgen | Benzersiz materyal |
| --- | ---: | ---: | ---: |
| Bir NPC | 1 | 41.532 | 1 |
| Rehine | 6 | 47.867 | 1 |
| Varsayılan sahnedeki etkin renderer'lar | 110 | 276.099 | 64 |

- NPC'nin bir mesh ve bir URP Lit materyali var. Materyal incelemesinde atanmış doku kaydedilmedi. Görsel kalitesi cihazda ayrıca kontrol edilmeli.
- Rehinenin iki dokusu 2K renk ve 1K normal haritası olarak Android ASTC 6×6 kullanıyor.
- Kurtarma çevresi ve iç mekân doku import ayarlarında Android ASTC 6×6 kullanımı kontrol edildi.
- NPC Animator culling ve SkinnedMeshRenderer offscreen güncelleme ayarları zaten mevcut.
- Varsayılan etkin sahnede 75 farklı mesh, 92 doku, bir kamera ve bir gerçek zamanlı gölge üreten ışık raporlandı. Editörün doku belleği ölçümü yaklaşık 186 MiB. Bu değer Quest 2 Android doku belleği ölçümü değildir.
- Üçgen ve renderer sayıları varlık envanteridir. Ekranda çizilen üçgen, draw call veya GPU süresi olarak yorumlanmamalıdır.

| Sahne CPU kapsamı (varsayılan tek NPC) | Örnek ortalaması | Tepe |
| --- | ---: | ---: |
| Animator güncelleme başlangıcı | 0,043970 ms | 0,756800 ms |
| Fizik fixed update | 0,163415 ms | 0,605400 ms |
| AI update | 0,034913 ms | 0,781300 ms |

Headless Unity koşusunda grafik cihazı `Null` olarak raporlandı. Kamera ve render pipeline için örnek alınamadı. GPU, render ve gerçek XR kare bütçesi ölçülmedi. Mevcut CPU ve varlık incelemesinde ek değişikliği gerektiren belirgin bir sorun tespit edilmediği için mesh, materyal, doku çözünürlüğü veya ortak URP ayarlarında yeni optimizasyon değişikliği yapılmadı.

## 4. Son regresyon ve test kanıtları

Son dört Play Mode koşusu çıkış kodu 0 ile tamamlandı.

| Test | Sonuç | Kapsam |
| --- | --- | --- |
| `ValidateAvatarWalk` | Geçti | Poligon avatarının yürümesi |
| `ValidateAvatarCrouch` | Geçti | Kurtarma sahnesi avatarının çömelmesi |
| `ValidateRescueNpc` | Geçti | Karar seçimi, NPC hareketi ve poz geçişleri, tahliye fizik olayı, sahne yenilemesi |
| `ValidateOptionalNpc` | Geçti | 1 ve 2 etkin NPC, ayrı işaretler, tek kurtarma olayı ve varsayılan ayara dönüş |
| `ValidateRescueDoors` | Geçti | 11/11 açma-kapama, 11/11 NavMesh geçiş kontrolü, bir kapıda gerçek NPC hareketinin devam etmesi |
| `ProfileRescueNpc` | Geçti | Tek ve iki NPC CPU/GC ölçümleri ve sahne yenilemeleri |
| `AuditRescueRendering` | Geçti | Varlık envanteri ve headless CPU örnekleri |

Son test kayıtları (yerel `Logs/` klasörü):
- `rescue-final-avatar.log`
- `rescue-final-npc.log`
- `rescue-final-optional.log`
- `rescue-final-doors.log`
- `rescue-optional-profile.log`
- `rescue-render-audit.log`
- `rescue-render-cpu.log`

Tahliye testi rehinenin konumunu test içinde güvenli bölgeye yerleştirir. Oyuncunun bütün evi dolaşarak rehineyi fiziksel XR kontrolcüleriyle tahliye etmesi bu testte canlandırılmadı. Sentetik ses profili, gerçek XR tetik kullanımı veya mermi havuzu regresyonunun yerine geçmez. Mevcut mermi regresyonu bu sohbetin son test koşularında yeniden çalıştırılmadı.

## 5. Dosya değişiklikleri ve Git geçmişi

| Commit | İçerik |
| --- | --- |
| `1bccc7b` | NPC prefabı, temel karar ve eylem katmanları, hareket/kapı testleri |
| `632925c` | Fizik tetikleyicisiyle tahliye ve sahne yenileme testi |
| `3fe594b` | Editör CPU/GC profilleme aracı |
| `d1dc622` | İsteğe bağlı ikinci NPC, iki yapılandırma ve güncellenmiş performans testi |

Dört yerel commit'te toplam 30 dosya değişti (Unity `.meta` dosyaları dahil). Push yapılmadı.

Diğer ana dosyalar:

- `Assets/_Project/Characters/Mixamo/Dusman_TPose.fbx.meta`
- `Assets/_Project/HostageRescue/ScenarioNpc.prefab` ve `.meta`
- `Assets/_Project/HostageRescue/ScenarioNpc.controller` ve `.meta`
- `Assets/_Project/Scenes/RescueEquipment.unity`
- `Assets/_Project/Scripts/Editor/RescueNpcSetup.cs` ve `.meta`
- `Assets/_Project/Scripts/Editor/Tests/ValidateRescueNpc.cs`
- `Assets/_Project/Scripts/Editor/Tests/ValidateRescueDoors.cs`
- `Assets/_Project/Scripts/Editor/Tests/ValidateOptionalNpc.cs`
- `Assets/_Project/Scripts/Editor/Tests/ProfileRescueNpc.cs`
- `Assets/_Project/Scripts/Editor/Tests/AuditRescueRendering.cs` ve `.meta` (rapor hazırlandığında yerel ve commit edilmemiş)

Git durumunda ayrıca üç Tirgames materyal değişikliği, ShootingRange2, başka materyal/animasyon metaları ve `_Recovery` dosyaları bulunuyor. Bunlar Faz 4 commit'lerine dahil edilmedi. Kaynağı ve içeriği bu rapor kapsamında doğrulanmadı. Bu rapor da ayrı bir Markdown dosyası olarak oluşturuldu ve commit edilmedi.

## 6. Orijinal Faz 4 MD'si ile karşılaştırma

| MD adımı | Durum | Değerlendirme |
| --- | --- | --- |
| 1. Karakter, rig, materyal, animasyon değerlendirmesi | Kısmen tamamlandı | Seçilen modelin Humanoid avatarı, mevcut animasyonları ve maliyeti doğrulandı. Bot modeliyle tam bir mesh/doku karşılaştırması ve belgede anılan tüm animasyon kliplerinin uyumluluk değerlendirmesi tamamlanmadı. |
| 2. NPC prefabı, NavMesh, Animator ve sahne | Editörde tamamlandı | Prefab ve sahne referansları mevcut. Hareket, 11 kapı ve rehine akışı için testler geçti. Görsel ve XR kabulü cihazda açık. |
| 3. Algılama, Blackboard ve Behavior Tree | Kısmen tamamlandı | Olay temelli ses tepkisi, üç bayraklı bireysel Blackboard ve temel karar ağacı hazır. Görüş ve hedef hafızası yok. Karar öncelikleri kod içinde sabit, Inspector üzerinden düzenlenebilir öncelik verisi uygulanmadı. |
| 4. Oyun içi çatışma ve hasar | Açık | Kontrollü devre dışı bırakma ve ilgili poz geçişi test edildi. Belgede tarif edilen çatışma ve hasar bütünleşmesi uygulanmadı. |
| 5. İkinci NPC ve performans | Editörde büyük ölçüde tamamlandı | İsteğe bağlı ikinci sahne örneği ve profil testleri hazır. Quest 2 performans/etkileşim kabulü ve gerçek render ölçümü açık. |

### 6.1 Yapılmamış işlerin envanteri

- Görüş algısı, görüşü sınırlayan çevre engellerinin değerlendirilmesi ve hedef hafızası.
- Belgede belirtilen hedef referansı, görünürlük, zaman bilgileri ve navigasyon sonucunun Blackboard'da birlikte temsil edilmesi.
- Inspector'dan düzenlenebilir karar öncelikleri ve belirtilen ek animasyon durumları.
- `EnemyCombat`, NPC silah/ateşleme bağlantısı, ortak hasar sözleşmeleri (`ITargetable`, `IDamageable`, `DamageInfo`) ve hasara bağlı durum geçişleri.
- Sahne hedef sağlayıcısı ve NPC'lerin oyuncu/rehine hedef referanslarıyla ilgili belge maddeleri.
- Belgenin eksik/ geçersiz hedef, sahneler arası algılama izolasyonu, art arda gerçek oyun içi atışlar ve mermi havuzu kararlılığına ilişkin kalan kabul testleri.
- Karakter adayları ve tüm önerilen klipler için ayrıntılı görsel/varlık incelemesi. Gerekli olursa LOD değerlendirmesi.
- Quest 2'de 72 Hz hedefi (13,89 ms kare bütçesi), CPU/GPU süreleri, tek/iki NPC maliyeti, fiziksel XR görünüm/etkileşim, kararlı bellek kullanımı ve oynanış doğrulaması.

İlk NPC prototipi üzerinde çalışıldı. Orijinal plandaki düşmanın oyuncuyu izleme, hedef hafızası ve silahlı çatışma bütünleşmesi bu sohbet kapsamında uygulanmadı. Maddeler durum takibi için burada listelenmiştir.

APK oluşturulmadı. Kullanıcı fiziksel cihaz testini daha sonra kendi ortamında gerçekleştirecek. Mevcut build sahne listesinde kurtarma sahnesi varsayılan başlangıç olarak ayarlanmış değildi.

**Kapanış durumu:** NPC prototipinin editör kabulü başarılı. Faz 4'ün MD kapsamındaki bütün maddeleri ve cihaz kabulü tamamlanmadığı için Faz 4 açık olarak kalmalıdır.

## 7. Faz 4C uygulaması ve güncel doğrulama (23 Aralık 2026)

`dev/hostage-rescue` dalında `46e9d0b` ve yerel sabit kamera ölçüm commit'i `99816a8` üzerinden devam edildi. Başlangıçta `ValidateEnemyPerception` ve `ValidateEnemyBehavior` tekrar başarılı oldu. Önceki 1280×720 Intel Iris Xe ölçümü başlangıç görünümünde 68 draw call ve 106.214 üçgen, izole bir NPC için 1 draw call ve 41.532 üçgen, iki NPC için 2 draw call ve 83.064 üçgen gösterdi. Başlangıç görüşünde iki NPC de kamera dışında bulunuyordu.

### 7.1 Çatışma ve hasar

- `Health` karakter başına değiştirilebilir sağlık, tek terminal bildirimi ve hasar olayını sağlar. `IDamageable` çarpışma alıcısı, `DamageInfo` ve `ShotEvent` atış kimliği, sahne, kaynak ve çarpışma bilgisini taşır. Rehinenin `Incapacitated` durumu takip ve tahliyeyi durdurur. Kurtarılan rehine hasardan korunur.
- `WeaponDamageSource` sadece kurtarma senaryosundaki üç oyuncu silahına ve NPC prefabına eklendi. `WeaponProjectileFlight` başarılı atıştan sonra mevcut iki ses olayının yanında tipli oyun atış olayı yayınlar. Kurtarma mermisi kendi sahibinin collider'larını ve farklı sahnelerin collider'larını eler, XR Origin'in mevcut CharacterController'ını hedef olarak kabul eder. Mermi ilk geçerli çarpışmada havuza döner ve alıcıya tek hasar bildirimi verir.
- `EnemyCombat` hareket ve karar katmanlarından ayrı kalır. `EnemyScenarioActor` çatışma eylemini başlatır ve keser. NPC'nin kendi atışı ve varsayılan müttefik NPC atışı korunma tepkisi oluşturmaz. Rehine ses tepkisi çalışmaya devam eder. NPC'nin sağlığı tükenince ateşleme, hareket ve karar döngüsü sona erer. Oyuncunun sağlığı tükenince hedef sağlayıcısı hedefi geçersiz kılar ve oyuncu silahları yeni atış kabul etmez.
- Mevcut Mixamo kaynaklarından `CombatAim`, `CombatWalk`, `CombatDefeated` Humanoid klipleri ayrıştırıldı. Orijinal FBX import ayarları ve ortak poligon animasyonları korundu. Düşman silah modeli mevcut AK74 görsel varlığından alınmıştır. Tutuş ve namlu sahne prefabı üzerinden yapılandırılmıştır; silah geri tepmesi kısa, tahsissiz bir animasyonla uygulanır. `RescueCombatSetup.Build` kurulumu tekrar üretebilir.

### 7.2 Play Mode doğrulamaları

| Test | Sonuç |
| --- | --- |
| `ValidateRescueCombat` | Başarılı: engel, tek hasar, farklı sahne, XR karakter collider'ı, iki yakın NPC, nişan/etkisizleşme, oyuncu ve rehine sağlık sonlanması, sahne yenileme |
| `ValidateEnemyPerception` | Başarılı: görüş, engel, hafıza, ses, sahne ve yaşam döngüsü |
| `ValidateEnemyBehavior` | Başarılı: otonom hareket, araştırma, korunma ve terminal durum |
| `ValidateAvatarCrouch` | Başarılı: yürüyüş regresyonu dahil; ayak yüksekliği sapması en fazla 4 mm |
| `ValidateRescueNpc` / `ValidateOptionalNpc` | Başarılı: tek/iki NPC, ayrı belirteçler, tahliye, yeniden yükleme |
| `ValidateRescueDoors` | Başarılı: 11/11 kapalı/açık/tekrar kapalı NavMesh geçişi doğrulaması |
| `ValidateProjectileFlight.RunBatch` | Başarılı: poligon skor/mermi akışı, havuz 4 nesnede sabit |
| `ProfileRescueNpc` | Başarılı: tek ve iki NPC bekleme, yürüyüş, kapalı yol ve ses örnekleri, ölçülen GC 0 B |

Yeni çatışma testinde 7 eşzamanlı görsel nesneyle ısınan kurtarma havuzu tekrar kullanımda büyümedi. İki NPC, işitme yarıçapları içinde ayrı hedeflerle dört/dört oyun atışı gerçekleştirdi. 54 AI karar örneğinde yönetilen kapsamın kare tepe süresi 0,5162 ms, AI/animasyon motor kapsamı tepe örneği 0,7106 ms ve ölçülen AI GC tahsisi 0 B idi. Yalıtılmış çatışma testinde ajan hareketi kapalıdır; yürüyüş/NavMesh profilinin kanıtı ayrıca `ProfileRescueNpc` koşusundadır.

Ölçüm kayıtları yerel `Logs/phase4-final-ValidateRescueCombat.log`, `Logs/phase4-regression-ValidateRescueDoors.log`, `Logs/phase4-regression-ValidateProjectileFlight.log` ve `Logs/phase4-regression-ProfileRescueNpc.log` dosyalarıdır.

## 8. Faz 4D editör sonuçları

- `Dusman_TPose` geçerli Humanoid rig ve 41.532 üçgen ile korundu. `Bot_TPose` mevcut import ayarlarıyla 55.320 üçgen ve iki renderer içeriyor, geçerli Humanoid avatarı bulunmuyor.
- NPC'nin mevcut FBX dosyasındaki renk ve normal dokuları ortak URP materyaline bağlandı. Android için renk 2K, normal 1K ve her iki doku ASTC 6×6 olarak yapılandırıldı. Tüfeğin dört parçası tek mesh'e birleştirildi ve 5.130 üçgen korundu.
- Nişan sırasında görsel rig'in yatay hizası düzeltildi. Kontrollü ilk atışta silah modeli ile mermi yönü arasındaki ölçülen açı 48,5°'den 0,8°'ye indi. Namluya kadar olan yol engellendiğinde NPC atış üretmez.
- Son `ValidateRescueCombat` koşusu geçti. İki yakın NPC dörder atış yaptı. 54 karar örneğinin yönetilen AI kare tepe süresi 0,6093 ms, sahne AI/animasyon motor kapsamı tepe süresi 0,9822 ms ve ölçülen AI GC tahsisi 0 B idi.

Intel Iris Xe, Direct3D 11, 1280×720 mono sabit kamera. Her görünüm 60 kare örneği içerir.

| Görünüm | Draw call önce → sonra | Son üçgen sayısı |
| --- | ---: | ---: |
| Başlangıç görünümü, NPC'ler kadraj dışında | 68 → 68 | 106.214 |
| İç mekân, tek NPC etkin | 79 → 73 | 258.871 |
| İç mekân, iki NPC etkin | 84 → 75 | 305.533 |
| İzole tek silahlı NPC | 5 → 2 | 46.662 |
| İzole iki silahlı NPC | 10 → 4 | 93.324 |

İç mekân koşularında bir NPC çatışma durumundaydı ve her koşuda iki oyun içi atış kaydedildi. İki NPC'nin aynı anda ateşlemesi ayrı Play Mode testinde doğrulandı. Yerel ölçüm kayıtları `Logs/phase4-final-AuditRescueRendering.log`, `Logs/phase4-accepted-AuditRescueRendering.log` ve `Logs/phase4-accepted-ValidateRescueCombat.log` dosyalarındadır.

**Açık kabul** — APK üretimi ertelendi. Fiziksel Quest 2'de tek ve iki NPC ile XR oynanışı, 72 Hz hedefi, 13,89 ms kare bütçesi, CPU/GPU ve AI/NavMesh maliyeti doğrulanacak. `RescueQuestBuild.Run` komutu cihaz testine hazırlık için eklendi. `CQB.Rescue.Enemy.*` işaretçileri cihaz profili için kullanılabilir.

