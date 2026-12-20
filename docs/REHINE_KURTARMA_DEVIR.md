# Rehine kurtarma senaryosu – ekip devir ve geliştirme rehberi

## Çalışma ortamı

- Unity 6000.3.11f1, URP, XR Interaction Toolkit 3.3.1, OpenXR.
- Hedef Meta Quest 2. İlk prototip tek oyunculu. İleride iki Quest 2 ile ortak oturum hedefleniyor.
- Dal `dev/hostage-rescue`. Bu belgenin hazırlandığı anda son gönderilen temel commit `b0e2e927075e78aa84d7275dc2b70c5a39c96a23`. Geliştirmeye bu dalın güncel commit'inden devam edin.
- Master ve atış poligonu sahnesi ayrı geliştirme kapsamıdır. Değişiklik öncesi `AGENTS.md` okunmalı. Önemli yeni özellikler için mimari inceleme, plan ve insan onayı gerekir.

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
| 2.1. Silah başlangıç düzeni | Sıradaki iş | Mevcut uzun silah rafının yerini değiştirmek ve doğal bir ekipman alma noktası tasarlamak |
| 3. Rehine | Bekliyor | Model, rig, animasyon, etkileşim, takip et / bekle |
| 4. Navigasyon ve kurtarma | Bekliyor | Unity AI Navigation paketini gerekçesiyle planlamak, geçişleri doğrulamak, tahliye alanını işlevsel yapmak |
| 5. Görev yönetimi | Bekliyor | Başarı, başarısızlık, süre, rehinenin sağlığı, olay kaydı ve görev raporu |
| 6. Düşman AI | Bekliyor | Algılama, hafıza, Behavior Tree, eylemler ve oyun içi çatışma |
| 7. Senaryo çeşitliliği | Bekliyor | Birden fazla karakter, yapılandırılabilir spawn noktaları, tekrar edilebilir rastgele seçimler |
| 8. Son kalite | Bekliyor | İç mekân detayları, sesler, aydınlatma, performans profili ve Quest 2 testleri |
| 9. Multiplayer | Gelecek | İki Quest 2, oyuncu kimliği ve yetkili görev durumu, senkronize karakter ve etkileşimler |
| 10. Mobilya algılama | Gelecek araştırması | Ayrı offline mobilya tespit modeli, JSON ve prefab eşleştirmesi |

## Sahne ve dosya haritası

| Dosya / klasör | Kullanım |
| --- | --- |
| `Assets/_Project/Scenes/RescueEquipment.unity` | En güncel geliştirme sahnesi. Dış çevre, mobilyalar, ahşap kapılar, XR rig ve silahlar |
| `Assets/_Project/Scenes/RescueFurnished.unity` | XR aktarmadan önceki döşenmiş ev kontrol noktası |
| `Assets/_Project/Scenes/RescueInterior.unity` | İlk iç mekân ve fiziksel kapı prototipi |
| `Assets/_Project/Scenes/RescueStreet.unity` | Hazır çevre modelleri ve dokularla dış mekân |
| `Assets/_Project/Scenes/RescueGarden.unity` | İlk düşük maliyetli çevre prototipi |
| `Assets/_Project/Scenes/HostageRescue_Scene.unity` | Kroki üretimi ile ilk oluşturulan temel sahne |
| `Assets/_Project/Scenes/TirShootingRange_Scene.unity` | Çalışan atış poligonu |
| `Assets/_Project/FloorPlans/kroki_unity.json` | Orijinal plan |
| `Assets/_Project/FloorPlans/RescueGarden.json` | Senaryo için ayrı plan kopyası. Dış giriş 110 cm, bağlantısız oda geçidi 100 cm |
| `Assets/_Project/RescueArt/` | Dış çevre dokuları, materyaller ve kaynak lisansları |
| `Assets/_Project/InteriorKit/` | Hazır iç mekân prefabları, mesh varlıkları, dokular, materyaller ve krediler |
| `Assets/_Project/Scripts/RescueDoor.cs` | XR seçim olayıyla açılıp kapanan kapının çalışma zamanı bileşeni |
| `Assets/_Project/Scripts/FloorPlanGenerator.cs` | JSON'dan metre tabanlı harita üretimi, collider ve UV |
| `Assets/_Project/Scripts/WeaponProjectileFlight.cs` | Mevcut sahne bazlı mermi havuzu ve fizik adımları |
| `Assets/_Project/Scripts/SilahScript.cs`, `AutomaticFire.cs`, `HeldWeaponTrigger.cs` | Mevcut yarı otomatik ve otomatik ateşleme |

Sahnelerin içinde gömülü mesh verileri ve proje varlığına referanslar bulunur. Unity'nin `.meta` dosyaları GUID bağlantıları için zorunludur. Hazır mobilya kütüphanesinde 16 prefab vardır. Ahşap kapılar görsel olarak yenilendi, mevcut kinematik menteşe, collider ve XR etkileşim referansları korundu. Perde ve çift kanatlı endüstriyel kapı kütüphanede bulunuyor ancak en güncel evde kullanılmıyor.

## 2B–3B sınırı

Model çıkarımı Unity dışında, masaüstü uygulamasında çalışır. Unity yalnızca JSON ve yerel 3B prefabları kullanır. Orijinal plan ve modelin çıktısı korunur. `RescueGarden.json` senaryo için düzenlenmiş bir kopyadır. Hazır mobilyalar ayrı `Furniture_Root` altında, kapılar `Doors_Root` altında, dış çevre `Environment_Root` altında tutulur.

Şu an mobilya yerleşimi manuel. Donatı JSON verileri doğrulanmadan otomatik nesne oluşturmak hatalı yerleşime neden olabilir. Daha sonra ayrı offline tespit modeli, sınıf → prefab eşleştirmesi ve geçiş doğrulaması eklenebilir. Mobilya model ağırlıkları Git'e eklenmeyecek.

## Silah yerleşimi kararı

Şu anki sahnede poligonun uzun rafı bahçede bulunuyor. XR, socket ve mermi sistemi test edildi ancak rafın konumu gerçekçi senaryoya uygun görülmedi.

Öneri, oyuncunun ön bahçeye girmeden önce polis aracının yanında hazırlık yapmasıdır. Başlangıç noktasına yakın, kaldırım geçişini kapatmayan küçük bir ekipman kasası veya taşıma çantası içinde bir uzun silah ve bir tabanca bulunabilir. Oyuncu tercih ettiği silahı XR ile alır. İleride açılabilir bagaj veya XR avatarındaki taşıma noktaları ayrı bir geliştirme olabilir.

Önce mevcut polis SUV ölçüsünü, yaya geçişini ve XR erişimini sahnede kontrol edin. Mevcut XRGrabInteractable, WeaponRackSocketFilter ve socket attach referanslarını yeniden kullanın. Silah sistemi çalışır durumdayken sadece konum, görsel destek ve seçim düzeni değiştirilmeli. Bu yerleşim henüz uygulanmadı.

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

Algılama, karar ve eylem katmanları ayrı olmalı. Blackboard algılanan bilgileri tutar. Behavior Tree kararları yönetir, hareket ve animasyon eylemleri bağımsız bileşenlerde kalır. Utility AI daha sonra kişilik ve durum çeşitliliği için değerlendirilebilir. İlk prototipte düşman ML eğitimi planlanmıyor. Unity AI Navigation paketi henüz eklenmedi.

Multiplayer öncesi oyuncu referansını doğrudan tek bir global kamera üzerinden dağıtmayın. Oyuncu kimliği, görev durumu, etkileşim ve karakter kontrolü bağımsız olmalı. Ağ paketi ve senkronizasyon mimarisi ayrı onaylı fazda ele alınacak.

## Test durumu

- Önceki temel FloorPlanGenerator ve importer doğrulaması 36/36 kontrol.
- Dış çevre sahnesi yeniden açma, XR başlangıç, collider geçişi ve materyal referansları geçti.
- İç mekân ve ahşap kapı sahnelerinde 11 kapının açılma alanı ve 60 cm çaplı kapsülün geçişi kontrol edildi. Son döşeme testi 11 kapı, 0 raporlanan hata. Bu test bütün mobilya çiftlerinin ayrıntılı penetrasyon incelemesi değildir.
- Önceki Play Mode kapı testi, 90 derece açılma, kapanma ve önündeki CharacterController ile engellenince geri dönmeyi doğruladı.
- En güncel `RescueEquipment` sahnesinde 23/23 kontrol geçti. Tek XR Origin, Interaction Manager, EventSystem ve AudioListener; iki M1911 ve bir AK74, socket başlangıç seçimi, namlu/ses referansları, locomotion XR referansları, test namlusu ile her silah için mermi havuzu ve duvar çarpışması doğrulandı. Gerçek XR tetik/başlık testi yapılmadı. Editor batch ortamında OpenXR cihazı bulunmadığı mesajı görüldü.
- Atış poligonu sahnesinin SHA256 değeri `DA7CFF544C7476C3BF151F6352E42C02C1A62189F1730D413EBD6C730EBF49CB` olarak korundu.
- Quest 2 oynanış ve performans testi kullanıcı tarafından yapılacak.

Testler ve geçici üretim araçları yerel `Floorplan-App/tmp/faz1/` içinde. Bu klasör ignore edilir ve arkadaşın klonunda bulunmaz. Kaydedilmiş Unity sahneleri ve varlıkları çalışmak için yerel üretim araçlarına ihtiyaç duymaz. Yeni önemli geliştirmelerde tekrar üretilebilir Editor doğrulamalarını proje içinde kalıcı ve temiz şekilde hazırlayın.

## Git ve varlıkların paylaşılması

Git'e Unity sahneleri, `.meta` dosyaları, hazır prefablar, materyal ve mesh varlıkları, dokular ve kaynak lisans bilgileri birlikte eklenmelidir. Projenin `.gitattributes` dosyası PNG, JPG, FBX, GLB ve benzeri ikili formatları Git LFS ile izler. Unity YAML ve `.meta` normal Git dosyasıdır.

Kaynak Sketchfab GLB dosyaları yerel Downloads klasöründeydi. Unity'de dönüştürülmüş mesh, doku ve prefablar proje içerisindedir. Arkadaşının aynı GLB dosyalarını tekrar indirmesi veya Sketchfab hesabı açması gerekmez.

Krediler `Assets/_Project/RescueArt/Credits.txt`, `Assets/_Project/InteriorKit/Credits.txt` ve `AdditionalCredits.txt` dosyalarında. Ücretsiz Sketchfab modellerinin CC BY 4.0 atıf koşullarını dağıtımda koruyun. Poly Haven dokuları CC0.

Model ağırlıkları `Floorplan-App/runtime/weights/`, geçici test çıktıları, Library, Logs, UserSettings ve yerel araştırma verileri Git'e gönderilmemeli. Kullanıcıya ait mevcut sahne, ayar ve materyal değişiklikleri commit kapsamı belirlenmeden dahil edilmemeli. Push öncesi change list ve Git LFS nesneleri kontrol edilmeli.

### Gönderim öncesi kontrol

- Önerilen kapsam, yeni beş sahne ve meta dosyaları, yeni iki sanat klasörü ve klasör metaları, RescueGarden JSON, RescuePalette materyali, RescueDoor, RescueExterior, RescueVehicles ve bu belgedir. 330 dosyalık varlık listesi yaklaşık 106,89 MiB çalışma kopyası verisi içerir; iki klasör metası ve bu belge de eklenmelidir. En büyük dosya güncel sahne (10,67 MiB). Git LFS nesneleri de uzak sunucuya ulaşmalıdır.
- Yeni sahnedeki doğrudan GUID referansları incelendi. 42 yeni varlık referansı önerilen kapsam içindedir. Dört eksik UI sprite GUID'i orijinal atış poligonundan da geliyor (aynı sekiz sprite referansı). Bunların hangi kontrolcü göstergelerinde kullanıldığını ileride inceleyin. Bu eksikler yeni mobilya, dış çevre veya silah mesh'leriyle ilgili değildir.
- Unity çalışırken bazı ortak Tirgames materyallerindeki eski `_MainTex` ve `_Color` alanları yeniden serileştirilmiş. Bu değişiklikler mevcut poligonla ortak olduğu için önerilen yeni dosya commit'inden hariç tutulmalı. Önceden mevcut olan kullanıcı sahnesi ve ayar değişiklikleri de ayrı inceleme gerektirir.
- Son başarılı uzak commit `b0e2e92`. Yeni aşamalar henüz commit/push edilmedi. Paylaşmadan önce onaylanmış dosya listesi ve uzak dal doğrulanmalı.
