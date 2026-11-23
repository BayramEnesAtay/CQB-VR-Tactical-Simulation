# CQB eğitim odası

`TirShootingRange_Scene` içindeki yan oda 20 × 25 metredir. Giriş kapısı odanın
enine merkezindedir; hazır ortamın gerçek kapı açıklığı korunur. Altı ek siper
sabit yerleşimlidir. Gelecekteki karakter, dost–düşman ve hareket sistemleri bu
aşamada uygulanmamıştır.

## Kullanım

Unity'de Play Mode'a girin. Yan odanın girişindeki panelde **BAŞLAT** ile üç
saniyelik geri sayımı başlatın. Varsayılan oturum 60 saniye ve dört geçici
hedeften oluşur. Hedefe ilk geçerli isabet hedefi devre dışı bırakır. Tüm hedefler
tamamlandığında, süre dolduğunda veya **BİTİR** seçildiğinde sonuç sabitlenir.
**SIFIRLA** hedefleri ve sayaçları başlangıç durumuna getirir. Tamamlanan bir
oturumdan **BAŞLAT** ile de yeni oturum başlatılabilir.

Panel, mevcut XRUIInputModule ve Near-Far Interactor bileşenlerini kullanır.
Fiziksel Quest 2 kontrolcü doğrulaması ve cihaz Profiler ölçümü ayrıca yapılmalıdır.

## Sorumluluklar

- `TrainingSessionController`: durumlar, geri sayım, süre, oda sınırı ve hedef kaydı.
- `TrainingSessionData`: saf C# atış/isabet ve benzersiz hedef sayımı.
- `TrainingTarget`: karakterden bağımsız hedef bileşeni; tekrar kullanım için gizleme/açma.
- `TrainingShotReporter`: sahnedeki silahı ilgili oturuma bağlar.
- `TrainingSessionPanel`: duruma abone olur; paneli günceller ve komutları iletir.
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

`Assets/_Project/Scripts/Editor/SetupTrainingRoom.cs` kurulum kaynağıdır; mevcut kurulumu yeniden
oluşturmaya çalışırsa durur. Eski `TirShootingRangeSceneBuilder` yeniden kurma
menüleri yan odayı eski başlangıç düzenine döndürebilir; güncel sahneyi korumak
için bu menüleri çalıştırmayın. Yerleşimi doğrudan Inspector üzerinden düzenleyin.

Yeni paket bağımlılığı eklenmedi. Siperler BoxCollider ve ortak materyal
kullanır; mevcut iki oda ışığının gerçek zamanlı gölgeleri kapalıdır. UV düzeltmeleri
küçük mesh asset'leri olarak saklanır; collider sayısı gereksiz dekorlarla artırılmaz.
