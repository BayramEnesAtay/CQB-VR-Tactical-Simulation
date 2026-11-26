# CQB eğitim odası

`TirShootingRange_Scene` içindeki yan oda 20 × 25 metredir. Giriş kapısı odanın
enine merkezindedir; hazır ortamın gerçek kapı açıklığı korunur. Altı ek siper
sabit yerleşimlidir. Gelecekteki karakter, dost–düşman ve hareket sistemleri bu
aşamada uygulanmamıştır.

## Kullanım

Unity'de Play Mode'a girin. Yan odanın girişindeki panelde **BAŞLAT** veya sol
kontrolcüde **X** ile üç saniyelik geri sayımı başlatın. Varsayılan oturum 60
saniyedir. Dört geçici hedef arasından aynı anda bir hedef, 1–3 saniyelik
rastgele bekleme sonunda açılır. Aynı hedef art arda seçilmez. İlk geçerli isabet
hedefi kapatır. Altı saniyede vurulmayan hedef kapatılıp kaçırılan görünüm olarak
sayılır. Hedefler oturum boyunca yeniden kullanılabilir. Süre dolduğunda,
**BİTİR** seçildiğinde veya sol kontrolcüde **Y** bir saniye basılı tutulduğunda
sonuç sabitlenir.
**SIFIRLA** hedefleri ve sayaçları başlangıç durumuna getirir. Tamamlanan bir
oturumdan **BAŞLAT** ile de yeni oturum başlatılabilir.

Panel, mevcut XRUIInputModule ve Near-Far Interactor bileşenlerini kullanır.
`timedTargetMode` kapatılırsa önceki tüm hedefleri tamamlama modu kullanılabilir.
`TrainingShortcuts` giriş action'larını etkinleşirken açar, devre dışı kalınca
serbest bırakır. Atış sayımı ve durum geçişleri aynı oturum bileşeninden yürür.
Süre ölçümü hedefin etkinleştirilmesinden ilk geçerli isabete kadardır. Bu değer
göz takibiyle ölçülen algılama süresini veya ekranın gerçek sunum gecikmesini içermez.
Son ve ortalama süre ile kaçırılan hedef görünümü panelde gösterilir.
Fiziksel Quest 2 kontrolcü doğrulaması ve cihaz Profiler ölçümü ayrıca yapılmalıdır.

## Sorumluluklar

- `TrainingSessionController`: durumlar, geri sayım, süre, oda sınırı ve hedef kaydı.
- `TrainingSessionData`: saf C# atış/isabet ve benzersiz hedef sayımı.
- `TrainingTarget`: karakterden bağımsız hedef bileşeni; tekrar kullanım için gizleme/açma.
- `TrainingShotReporter`: sahnedeki silahı ilgili oturuma bağlar.
- `TrainingSessionPanel`: duruma abone olur; paneli günceller ve komutları iletir.
- `TrainingShortcuts`: X ile başlatma, Y basılı tutma ile bitirme.
- `WeaponShotResolver`: en yakın katı collider'a atış yapar; siper arkasındaki hedefi vurmaz.
- `HeldWeaponTrigger`: elde tutulma, seçen el ve dengeli XR olay abonelikleri.

`AutomaticFire` ve `SilahScript` mevcut Inspector alanlarını korur. Eğitim
hedefleri eski `HedefScript` yok etme yolundan geçirilmez. Hazır poligonun ray
hedefleri eski vurulma davranışını kullanır. Yalnızca aktif oturumda, namlu oda
sınırları içindeyken yapılan atışlar ölçülür. Hedef olmayan bir yüzeye, boşluğa
veya başka oturumun hedefine yapılan atış isabetsiz sayılır. Yüzde hesabı
`100 × isabet / atış`tır; sıfır atışta sonuç sıfırdır. Sonuçlar bellektedir;
kalıcı kayıt veya oturumlar arasında karşılaştırma bu kapsamda yoktur.

Süre ve geri sayım `CQB_TrainingSession` üzerindeki Inspector alanlarından
ayarlanır. Gelecekteki karakterlerin köküne `TrainingTarget` eklenip oturumun
`targets` listesine bağlanması yeterlidir; hareket/animasyon ayrı bileşenler olmalıdır.

## Doğrulama

`Assets/_Project/Scripts/Editor/Tests/ValidateTrainingRoom.cs`, açık sahnede Play Mode sırasında
çalıştırılan 23 davranış kontrolü içerir:

```powershell
unity command script eval --code 'return await ValidateTrainingRoom.Run();' --format json
```

Test, geçici bir atış probu ve engel oluşturur; sonunda bunları kaldırır,
oturum ayarlarını ve hedeflerini sıfırlar. Ölçü, merkezlenmiş kapı, 25 zemin
örneği, kapsül geçişi, engel önceliği, sayaçlar, süre ve panel komutları doğrulanır.
Bu, cihazda performans ölçümü veya fiziksel XR kontrolcü testi değildir.

`ValidateSequentialTraining.Run()` sanal bir sol XR kontrolcüsünün Input System
olaylarıyla X/Y davranışını, tek hedef tekrarını, yanıt süresini ve önceki
Instantaneous tutuş ayarını sınar. Test cihazı ve geçici oturum ayarları sonunda kaldırılır.
Silahlar önceki Instantaneous takip ve sabit tutuş noktalarını kullanır.
AK74 mevcut ikinci el noktasına sahiptir. Baş yönüne göre hareket
`HeadRelative` ayarını kullanır. Fiziksel tutuş hissi, iki el hizası ve titreşimin
şiddeti gerçek kontrolcüyle doğrulanmalıdır.

Atış görseli `ShotVisual` ile, silah başına sekiz kısa çizgiden oluşan sınırlı bir
havuzda üretilir. Görsel, raycast temas noktasında sonlanır. `showTracers` ile
kapatılabilir. Süre panelinde son isabet kaldırılmıştır; ortalama etkinleşme–isabet
süresi yalnızca geçerli isabetler olduğunda gösterilir. Sıfır atış/isabette ilgili
oran ve süre alanları sonuç yok işareti gösterir.

`Assets/_Project/Scripts/Editor/SetupTrainingRoom.cs` kurulum kaynağıdır; mevcut kurulumu yeniden
oluşturmaya çalışırsa durur. Eski `TirShootingRangeSceneBuilder` yeniden kurma
menüleri yan odayı eski başlangıç düzenine döndürebilir; güncel sahneyi korumak
için bu menüleri çalıştırmayın. Yerleşimi doğrudan Inspector üzerinden düzenleyin.

Yeni paket bağımlılığı eklenmedi. Siperler BoxCollider ve ortak materyal
kullanır; mevcut iki oda ışığının gerçek zamanlı gölgeleri kapalıdır. UV düzeltmeleri
küçük mesh asset'leri olarak saklanır; collider sayısı gereksiz dekorlarla artırılmaz.

XR kapsül ölçüsünü, Locomotion üzerindeki tek `XRBodyTransformer` ve bağlı
`TrackedBodyManipulator` yönetir. Başlangıçta geçersiz/sıfır baş yüksekliği
geldiğinde son güvenli kapsül yüksekliği korunur. `VRCameraCollision` kapsül
boyutunu değiştirmez; yatay baş çarpışması düzeltmesi yapar. Floor tracking,
0,2 m kapsül yarıçapı ve 0,1 m basamak toleransı kullanılır.

`ValidateTrackingStartup.Run()` sıfır yükseklik, takip geri gelmesi, eğilme ve
1,6/1,8/1,9 m boylarda gerçek rig ile iki yönlü kapı geçişini sınar.
`ValidateVRFixes.Run()` zıplama, kapı açıklığı ve sınırlı ses havuzunu;
`ValidatePresentation.Run()` tutuş, atış görseli ve paneli doğrular.
Bu kontroller gerçek Quest üzerindeki kullanım ve performans testinin yerine geçmez.

Editor'da başlık bağlı değilken `EditorXRSimulation`, Play başlangıcından yaklaşık
iki saniye sonra XR Interaction Simulator'ı açar. Game penceresine tıklayın:
WASD hareket, sağ fare tuşu basılıyken fareyle bakış, Tab ile FPS/cihaz modu,
`[` / `]` ile sol/sağ kumanda seçimi yapılır. Diğer tuşlar simülatör panelinde gösterilir.
Gerçek HMD algılandığında yalnızca bu yardımcının oluşturduğu simülatör ve sanal
cihazları kaldırılır. Başlık oturum içinde koparsa simülatör kendiliğinden devreye
girmez; klavyeyle test için Play'i yeniden başlatın. Yardımcı yalnızca Editor'da
derlenir; sahneye kaydedilen bir bileşen veya Quest build'ine eklenen kod yoktur.
