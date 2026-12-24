# Faz 4 – Düşman davranışları ve oyun içi çatışma devam planı

**Durum:** 4A–4C ve 4D editör doğrulaması tamamlandı. APK üretimi ertelendi ve fiziksel Quest 2 kabulü açık. Başlangıç `89122cf`, dal `dev/hostage-rescue`, sahne `Assets/_Project/Scenes/RescueEquipment.unity`. Uygulama kanıtları `FAZ4_UYGULAMA_RAPORU.md` dosyasındadır.

## 1. Mevcut durum ve kalan kapsam

Temel NPC prefabı, Humanoid avatar, dört animasyon durumu, NavMesh hareketi, 11 XR kapı, olay tabanlı ses tepkisi, isteğe bağlı ikinci NPC, rehine tahliyesi ve sahne yenileme kontrolleri hazır. `EnemyDecision` mevcut üç bayrak üzerinden dört eylem seçiyor. `EnemyPerception` yakın `ShotLaunched` olayını dinliyor. `EnemyScenarioActor` 0,15 saniye aralıklarla karar işletiyor. Hareket şu anda sahnedeki sabit `marker` noktasına istek üzerine yapılıyor.

4A görüş, hedef hafızası ve sahne hedef sağlayıcısını ekledi. 4B yapılandırılabilir kararları, otomatik davranışı ve korunma animasyonlarını, 4C ise oyun içi çatışma ve hasar bağlantısını tamamladı. 4D kapsamında görsel kalite ve editör regresyonu doğrulandı. Fazın kapanışı için fiziksel Quest 2 kabulü bekliyor.

## 2. Oyun davranışı

İlk oynanabilir sürümde NPC, sahnedeki işaretlere bağlı bekleme ve dolaşma, yakın ses olayına tepki, oyuncu görünürken uyarılma, oyun içi hareket ve çatışma, hedef kaybolunca araştırma ve beklemeye dönüş, etkisizleşme davranışları gösterir. Korunma ve diğer animasyonlar mevcut klip uygunluğuna göre eklenir. Zorluk, tepki gecikmesi ve oyun içi davranış tercihleri Inspector'dan yapılandırılabilir. Rehine takip, korku ve kurtarma akışında kalır. İkinci NPC aynı prefabın isteğe bağlı sahne örneğidir.

## 3. Artımlı uygulama adımları

### 4A – Algılama, hafıza ve hedef sağlayıcısı

- `EnemyPerception` mevcut ses aboneliğini korur. NPC için sahne kapsamlı hedef sağlayıcısından oyuncu referansını alır, oyun görüşünü engelleyen collider'ları dikkate alır ve sınırlı aralıklarla algılama verisi üretir. Kendi ses olayını ayırt eder, ayrı sahneden gelen olayları yok sayar.
- `EnemyBlackboard` mevcut üç bayrağın yanında hedef, görünürlük, son algılanan konum/zaman ve navigasyon sonucunu tutar. `TargetMemory` değer tipi hedef kimliği ve süre sonunu içerir. Geçersiz referans ve süre dolumunda veri temizlenir. Algılanan bilgi ile karar arasında tek veri kaynağı olur.
- Bir oyuncu ile çalışır, ileride birden fazla oyuncuya genişletilebilecek sahneye özel sağlayıcı kullanır. Global kamera bağımlılığı eklenmez.

Kabul: Eksik hedefte hata oluşmaz, kapı ve duvar görüşü etkiler, ses ve görüş ayrı algılanır, hedef hafızası sona erer, yeniden yüklemede eski olaylar kalmaz.

Uygulama sonucu: `ValidateEnemyPerception` 31/31; NPC, iki NPC, kapılar, profil ve poligon mermi regresyonları geçti. İki NPC yönetilen AI profilinde 0,1823 ms tepe, 0 B ölçülen GC; AI motor kapsamı tepe örneği 0,4183 ms. İzole görünür/engelli görüş testinde 500'er örnek, 2,791/2,624 µs ortalama ve 0 B GC. Neon'un genel Unity görüş kodu uyarlanarak entegre edildi, Hydrogen genel test taslağı üretti; Carbon zaman aşımına uğradı. Unity koşuları Codex tarafından yerelde çalıştırıldı. Gerçek Quest 2 performansı henüz ölçülmedi.

### 4B – Karar, hareket ve animasyon

- Mevcut `EnemyDecision` seçicisi genişletilir. Guard'lar yalnızca Blackboard okur. Sıralama ve ayarlar `ScriptableObject` üzerinden verilebilir. `EnemyScenarioActor` eylem başlangıcı, devamı, bitişi ve kesintilerini yönetir. Mevcut `RequestMove`, `React` ve `Deactivate` kontrol noktaları ve ilgili eski testler korunur.
- Bekleme, dolaşma, olay tepkisi, hedef algılama, oyun içi hareket ve korunma, etkisizleşme gibi davranışlar yapılandırılabilir öncelik ve sürelerle seçilir. Etkisizleşme terminal durumdur.
- `EnemyNavigation` mevcut NavMeshAgent ve kapı carving altyapısını kullanır. Eylem sonucuna göre sınırlı yeniden deneme yapılır. Yeni bir hedef veya anlamlı değişiklik olmadan her kare yeni yol sorgusu açılmaz. Animasyon hareket verisini ajandan alır, root motion kapalı kalır.
- `ScenarioNpc.controller` ve mevcut `Dusman_TPose.fbx` korunarak klipler ve materyal kontrol edilir. Gerekli durumlar için proje içindeki tüfek tutuşu, yürüyüş ve tepki animasyonları incelenir. Eksik varlıkların ücretsiz lisansı ve maliyeti doğrulanır. Silahın elde görünümü, oyuncu görüşünde animasyon geçişleri ve karakterin gölge maliyeti kontrol edilir.

Kabul: Tek ve iki NPC bağımsız karar verir, kapalı yol ve sahne yenilemesinde takılma oluşmaz, hareket ve animasyon birbirine uyumlu kalır, terminal durumda eylem sürmez.

Uygulama sonucu: Carbon mimari incelemesini, Neon saf karar seçicisi kodunu, Hydrogen test tasarımını tamamladı. Codex entegrasyonu ve Unity test koşularını gerçekleştirdi. `ValidateEnemyBehavior` 30/30 kontrol geçti. Gerçek oyun içi ses olayı, devriye, gözlem, hedef kaybı/araştırma, koruma animasyonları, iki NPC bağımsızlığı ve terminal durum doğrulandı. Humanoid `Duck`, `Crouch`, `Recover` klipleri mevcut CMU mocap varlıklarından kullanıldı. İki NPC için yönetilen AI kare tepe süresi 0,1473 ms, 0 B ölçülen GC; sahne geneli AI ve animasyon motor örneğinin tepe süresi 0,4511 ms. Önceki NPC, algılama, kapı ve profil testleri tekrar başarılı. Cihaz kabulü açık.

### 4C – Oyun içi atış, hasar ve etkisizleşme

- `EnemyCombat` NPC oyun silahı ve animasyon koordinasyonundan sorumlu olur. XR tutuş ve oyuncu kontrol scriptlerine bağımlı değildir. Mevcut mermi havuzu üzerinden sınırlı ve yapılandırılabilir simülasyon atış olayları üretir.
- `WeaponProjectileFlight` mevcut `Launch` girişini, `ShotLaunched` olayını ve poligon `TrainingShotReporter`/`TrainingTarget` skor akışını korur. Gerektiğinde ayrı, sahne kapsamlı bir oyun hasarı bağdaştırıcısı eklenir. `ShotEvent` ve `DamageEvent` değer tipleri atış kimliği, kaynak, hedef, sahne ve konum bilgilerini taşır. Hasar yalnızca oyun nesnelerine yapılandırılmış sözleşme üzerinden iletilir; bir mermi aynı hedefe iki kez hasar vermemelidir.
- `IDamageable` ve basit oyun sağlığı, oyuncu, düşman ve rehine durumlarının birbirinden bağımsız işlenmesini sağlar. Etkisiz NPC hareketini ve ateşlemeyi durdurur, son animasyonunu gösterir. Oyuncu ve rehinenin oyun içi sağlık durumları için geçici durum bildirimi sağlanır; tam görev sonucu, süre, puan ve UI Faz 5'te tamamlanır.
- İlk entegrasyon tek NPC ile yapılır. Sonra isteğe bağlı ikinci örnek etkinleştirilip ortak havuz, sahne izolasyonu ve yeniden yükleme sınanır.

Kabul: Oyun içi mermi çarpışması doğru alıcıya en fazla bir kez bildirilir, engel çarpışmaları hasarı önler, terminal durum ve sahne yenilemesi aktif eylemleri temizler, poligon skor/mermi akışı değişmez.

Uygulama sonucu: `EnemyCombat`, `Health`, `IDamageable`, `DamageInfo`, `ShotEvent` ve sahneye özel `WeaponDamageSource` tamamlandı. `EnemyDecision` görünür ve geçerli hasar hedefi için `Engage` seçer. Ateşleme mevcut 96 kapasiteli sahne mermi havuzundan yapılır. Oyuncu, rehine ve iki NPC'nin sağlığı bağımsızdır. Inspector'dan ayarlanabilir başlangıç değerleri karakter başına 100 sağlık, NPC atışı 15, oyuncu tüfeği 30 ve tabanca 25 oyun hasarıdır. NPC için ilk tepki gecikmesi 0,75 s, ateş aralığı 0,9 s'dir. Yakın müttefik NPC atışlarının korunma davranışını tetiklemesi Inspector'dan ayarlanabilir ve varsayılan olarak kapalıdır. NPC'nin Humanoid silahla yürüme, nişan ve etkisizleşme klipleri mevcut kaynaklardan türetildi. Ateşleme sırasında kısa silah geri tepme animasyonu uygulanır. Mevcut poligon testleri başarılıdır. `ValidateRescueCombat` iki yakın NPC'nin dört/dört atış yaptığı profilde 54 karar örneği, 0,5162 ms yönetilen AI tepe süresi, 0 B GC ve 0,7106 ms sahne AI/animasyon motor kapsamı kaydetti. Bu değerler editör verisidir.

### 4D – Kalite, Quest 2 ve kapanış

Editör sonucu. NPC'nin orijinal dokuları bağlandı ve silah mesh'i birleştirildi. Intel Iris Xe ölçümünde izole tek silahlı NPC 5'ten 2, iki NPC 10'dan 4 draw call'a indi. Son çatışma koşusunda iki NPC dörder atış yaptı ve AI karar döngülerinde 0 B GC ölçüldü. Ayrıntılar uygulama raporunun 8. bölümündedir.

- Rapor başlangıç ölçümünde NPC başına 41.532 üçgen, tek renderer ve tek materyal; varsayılan sahnede 276.099 üçgen ve 64 benzersiz materyal bildiriyor. İki NPC için ölçülen yönetilen AI tepe süresi 0,0569 ms ve ölçülen GC 0 B, motor kapsamı tepe örneği 0,7880 ms. Bunlar headless editör ölçümleri; grafik ve cihaz maliyeti henüz bilinmiyor.
- Algılama ve karar aralıkları, NPC'lerin işlerini farklı zamanlara dağıtma, önbelleğe alınmış referanslar, tahsissiz sorgular ve mevcut havuz kullanılır. Sıklık, yola erişim ve animasyon maliyeti profiler sonuçlarına göre ayarlanır. NPC prefabına materyal çoğaltıcı işlemler eklenmez. LOD, gölge ve doku kararları ölçümle alınır.
- Hedef 72 Hz ve 13,89 ms toplam kare bütçesi; iki NPC için AI/NavMesh toplamı başlangıç hedefi kare başına 2 ms altında, kararlı durumda AI kaynaklı 0 B GC. Unity Profiler ile CPU/GPU, skinned mesh, fizik, draw call, mermi havuzu ve bellek ölçülür. Quest 2 gerçek cihaz kontrolü kullanıcı tarafından yapılır. Headless CPU ölçümü cihaz kabulü yerine geçmez.

## 4. Test sırası

1. Edit Mode: karar önceliği, görünürlük ve hafıza geçişi, geçersiz hedef, terminal durum, sahne izolasyonu, tek hasar olayı.
2. Play Mode: gerçek atış olayları, oyuncu/rehine/NPC oyun hasarı, engel, tek ve iki NPC, 11 kapı, ulaşılamayan hedef, animasyon ve tahliye, eylem kesilmesi, NPC'nin yol üzerindeyken devre dışı bırakılıp tekrar etkinleştirilmesi, sahnenin tekrar yüklenmesi.
3. Regresyon: `ValidateRescueNpc`, `ValidateOptionalNpc`, `ValidateRescueDoors`, `ValidateAvatarWalk`, `ValidateAvatarCrouch`, mevcut mermi ve rehine testleri. `ProfileRescueNpc` ve `AuditRescueRendering` yeni oyun durumlarını kapsayacak biçimde gerektiğinde genişletilir.
4. Performans: boşta, hareket, kapı, oyun içi atış, iki NPC ve tekrarlanan sahne yüklemesi karşılaştırılır. CPU, GC ve havuz sayısı kaydedilir. Unity Editor'da gerçek render örneği ve Quest cihaz ölçümü ayrı raporlanır.

## 5. İş paylaşımı

Carbon mimari ve bağımlılık incelemesini, Neon onaylanan uygulama adımlarını, Hydrogen otomatik test ve profil çalıştırmalarını üstlenir. Codex kapsam, entegrasyon, kanıt kontrolü ve devir güncellemesini yürütür. Her adımın doğrulaması tamamlanınca sonraki adıma geçilir.

Bu devam planı için üç Antigravity incelemesi de başarıyla tamamlandı. Carbon'un sahneye ait hedef sağlayıcı, değer tipi olaylar ve uyumlu arayüz önerileri; Neon'un animasyon, terminal durum ve mevcut havuz entegrasyonu; Hydrogen'ın yeniden etkinleştirme, sahne yenileme, çoklu NPC ve profil önerileri plana dahil edildi. Hasar geçişinin sahibi ayrı oyun sağlık bileşenidir, algılama katmanı yalnızca ortam olaylarını işler.

İlk oynanabilir sürümün kabulü: NPC'ler oyun içinde doğal tepki verir, mevcut rehine tahliyesi ve XR akışı çalışır, tek ve iki NPC yapılandırması test edilir. Fiziksel Quest 2 kabulü ayrıca kaydedilir.
