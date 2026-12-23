# Faz 4 – Düşman NPC ve oyun içi çatışma planı

Durum: İlk Faz 4 uygulama planı. Başlangıç commit'i `e2b96bf`, sahne `Assets/_Project/Scenes/RescueEquipment.unity`. İlk sürüm tek oyunculu ve Quest 2 hedeflidir. Güncel uygulama durumu ve kabul kayıtları `FAZ4_DEVAM_PLANI.md` ile `FAZ4_UYGULAMA_RAPORU.md` dosyalarındadır.

## Oynanış hedefi

Evde rehine ile birlikte bir düşman NPC bulunur. Başlangıçta ikinci NPC isteğe bağlı olarak başka bir odada yerleştirilebilir. NPC'ler ortamı algılar, oyuncunun görünmesine veya oyun içi ses olaylarına tepki verir, mevcut NavMesh üzerinde hareket eder ve oyun durumuna göre bekleme, araştırma, hareket, korunma, ateş etme veya etkisiz hale gelme animasyonları gösterir. Rehine mevcut komut, korku, takip ve kurtarma akışını sürdürür. İlk oyun testi için çatışma ve hasar değerleri yapılandırılabilir olmalıdır.

## Mimari

- `EnemyPerception` sahneye ait oyuncu referansını, görüş ve olay tabanlı ses verisini toplar. Kapı ve duvarlar görüşü keser. Algılama bileşeni doğrudan hareket veya ateşleme başlatmaz.
- `EnemyBlackboard` son algılanan oyun durumunu, hedef referansını, hedef görünürlüğünü, zaman bilgilerini ve navigasyon sonucunu saklar.
- `EnemyDecision` küçük, C# tabanlı ve test edilebilir Behavior Tree kullanır. Öncelikler Inspector'da düzenlenebilen veriyle belirlenir. Karar katmanı fizik sorgusu, Animator ve silah erişimi yapmaz.
- `EnemyNavigation`, `EnemyAnimation`, `EnemyCombat` ayrı eylem bileşenleridir. Mevcut AI Navigation 2.0.17 ve `RescueNavMesh` yeniden kullanılır. NPC silahı XR tutuş bağımlılığı olmadan çalışır ve ortak mermi havuzuyla uyumlu bir adaptörden geçer.
- Ortak hedef ve hasar sözleşmesi (`ITargetable`, `IDamageable`, `DamageInfo`), `WeaponProjectileFlight` ve mevcut poligon `TrainingTarget` davranışını koruyarak geliştirilir. NPC hasarı ve etkisizleşme oyun durumlarıdır. Rehine ve oyuncu referansları sahne üzerinden açıkça atanır. İlk aşamada tek oyuncuya hizmet eden sahne kapsamlı hedef sağlayıcısı gelecekte iki oyuncu eklendiğinde genişletilebilir. Ortaklaştırma yalnızca güvenli biçimde doğrulanmış kodla sınırlıdır.
- İlk sürümde ML eğitimi veya ek paket gerekmez. Karar ağacı girdileri ve animasyon koşulları Inspector üzerinden değiştirilebilir, oyun verileriyle test edilebilir.

## Uygulama sırası

1. Mevcut `Dusman_TPose.fbx` ve `Bot_TPose.fbx` karakterlerinin Humanoid rig, dokular, materyal ve mesh maliyetini incele. `Swat_RifleAimingIdle_noskin.fbx` ve `Animations/` içindeki yürüyüş/ölüm kliplerinin uyumluluğunu kontrol et. Eksik klip gerekirse ücretsiz ve lisans bilgisi doğrulanmış varlık kullan.
2. Bir düşman prefabı, kapsül collider, NavMeshAgent, Animator ve sahneye özel referanslarını oluştur. NavMeshAgent hareket kaynağı olur, Animator root motion kapalı çalışır. Mevcut ev, kapılar ve rehine prefabı ile birlikte geçişi doğrula.
3. Algılama, Blackboard ve Behavior Tree katmanlarını birbirinden bağımsız uygula. Önce bekleme, algılama ve hareket geçişlerini gerçek silah entegrasyonu olmadan test et.
4. Silah tutuşu, ateşleme ve hasar olaylarını oyun içi NPC davranışına bağla. Mevcut mermi havuzunu ve atış poligonu sözleşmelerini koru. Animasyon geçişleri, etkisizleşme ve kurtarma olaylarını doğrula.
5. İkinci NPC eklemeden önce tek NPC ile doğruluğu ve performansı ölç. İkinci NPC yapılandırılabilir senaryo seçeneği olarak sınanır. Görev raporu, çeşitlilik ve multiplayer sonraki fazlarda genişletilir.

## Quest 2 kabul hedefleri

- 72 Hz hedefi, toplam 13,89 ms kare bütçesi. CPU/GPU süreleri cihaz üzerinde ölçülür. AI ve NavMesh için başlangıç profilleme hedefi iki NPC toplamında kare başına 2 ms altında, kararlı durumda AI kaynaklı 0 B GC allocation.
- Algılamayı zaman dilimlerine dağıt, silah olaylarını olay güdümlü dinle, collider ve raycast katmanlarını sınırla. Yol sorgusunu hedef veya yol durumu anlamlı değiştiğinde yenile. Ajan başına her kare yol hesaplama ve obje üretiminden kaçın.
- Ortak materyaller, Android ASTC sıkıştırma, uygun doku boyutu, gerektiğinde LOD ve animasyon culling kullan. Kamera, animator, fizik, mermi havuzu ve NavMesh maliyetlerini ayrı ölç.

## Test kapıları

- Edit Mode: algılama, Blackboard ve karar geçişleri, geçersiz ve eksik hedef, durum sonlanması, sahne izolasyonu.
- Play Mode: tek ve iki NPC, kapalı/açık 11 kapı, ulaşılamayan hedef, yol tekrar açılması, art arda oyun içi atış olayları, mermi havuzunun kararlılığı, düşmanın etkisizleşmesi ve rehinenin kesintisiz kurtarılması.
- Regresyon: `ValidateAvatarWalk`, `ValidateAvatarCrouch`, mevcut mermi doğrulaması ve rehine takip/kurtarma akışı. Poligon sahnesi korunur.
- Gerçek Quest 2: kullanıcı tarafından gözlükte hareket, görünüm, etkileşim ve performans ölçümü. Cihaz ölçümü olmadan FPS hedefinin sağlandığı kabul edilmez.

## Görev paylaşımı

- Carbon mimari, katman sınırları ve bağımlılıkları inceler.
- Neon onay sonrası prefab, animasyon ve kod entegrasyonunu üstlenir.
- Hydrogen testleri çalıştırır ve ölçümleri raporlar.
- Codex değişiklikleri birleştirir, kapsamı ve regresyon kanıtlarını kontrol eder.

Planlama sırasında Neon varlık ve sistem entegrasyonu önerilerini, Hydrogen test ve Quest 2 kabul ölçütlerini tamamladı. Carbon çağrısı 120 saniyelik süre sınırında sonuç vermedi. Mimari önerisi mevcut proje kuralları ve diğer iki inceleme üzerinden tamamlandı; uygulama öncesinde Carbon incelemesi tekrar değerlendirilebilir.

Plan onaylanınca uygulama 1. adımdan başlar.
