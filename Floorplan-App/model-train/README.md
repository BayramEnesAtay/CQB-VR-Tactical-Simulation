# Model training workspace

## Tam eğitim reçetesi — güncel başlatıcı

İki GPU smoke testi ve tam paket doğrulamasından sonra
`notebooks/train_full_colab.ipynb` kullanılır. Bugün CPU'da bağlantı, restore ve
`recipe.py create/check` adımları yeterlidir; `RUN_GPU_CHECK=False` ve
`START_TRAINING=False` kalır. Yarın GPU seçilip aynı üst hücreler tekrar
çalıştırılır, kısa `probe.py` kontrolünden sonra bir model başlatılır.

Ortak başlangıç loss'u iki ağırlıklı cross-entropy toplamıdır. Her başlıkta
eğitim piksel frekansının ters karekökü alınır, ağırlıklar sınıflar üzerindeki
ortalamalarına bölünür ve [0.25,5] ile sınırlandırılır. Bu deneysel başlangıç
reçetesidir, en iyi loss olduğu ölçülmemiştir. İki aday aynı ağırlıkları kullanır;
test ve validation dağılımları ağırlık hesabında kullanılmaz. Eski smoke
reçeteleri ağırlıksız olarak korunur.

Reçeteler Drive `recipes/weighted-ce-v1/` altında veri manifesti ve audit
SHA-256 kimliklerine bağlı olarak üretilir. Başka veriyle eğitim reddedilir.
Tam eğitim varsayılanı: 512 girdi, batch 2, accumulation 4, 50 epoch,
AdamW lr=6e-5, mixed precision, cosine scheduler. GPU maliyetini ve yakınsamayı
görmeden 50 epoch'un yeterli/optimal olduğu söylenmez. Ayar değişirse yeni
reçete/run sürümü açılır; smoke checkpoint'i tam eğitimde resume edilmez.

`probe.py` yedi adımda tek batch üzerinde geçici güncellemeler yapar, ilk ikisini
ısınma sayar ve kalan adımların süre/bellek ölçümünü yazdırır. Bu ölçüm model
kalitesini veya gerçek veri yüklemeli epoch hızını ölçmez. Tam epoch süresi
eğitimin ilk epoch'unda görülecek. GPU seçimi ve 512 CUDA/mixed-precision yolu
Colab'da henüz bu reçeteyle doğrulanmadı.

## Kalıcı veri paketi (smoke testlerinden sonraki aşama)

Tam taramada beş eğitim görselinin held-out bölümlerde birebir kopyaları bulundu.
`prepare.py --deduplicate` yalnız bu beş eğitim ID'sini dışarıda bırakır ve her
çiftin kaynak görsel SHA-256 eşitliğini tekrar doğrular. Ham split dosyaları ve
hazırlanmış örnek klasörleri silinmez. Manifest/paket yalnız kalan 4195 eğitim,
400 doğrulama, 400 test kaydını içerir; dışlanan ID, korunan karşılık ve SVG
özetleri manifest ve audit içinde kaydedilir. Yeni veya beklenmeyen bölümler arası
kopya bulunursa işlem durmaya devam eder. Bu düzenlenmiş ayrım, orijinal
CubiCasa benchmark'ıyla birebir aynı eğitim ayrımı olarak raporlanmamalıdır.

Orijinal 4200/400/400 sayıları aşağıdaki eski hazırlık açıklamalarının başlangıç
ayrımıdır; güncel tam veri notebook'u `--deduplicate` kullanır ve toplam 4995
örneği paketler. Sınıf dağılımı yalnız 4195 eğitim kaydından hesaplanır.

`notebooks/prepare_full_data_colab.ipynb` dosyasını Drive'a kopyalayıp CPU'da
çalıştırın. Token yalnız Colab Secrets'taki `GITHUB_READ_TOKEN` üzerinden okunur.
İlk sefer ham arşiv açılır, 4200/400/400 örnek hazırlanır ve denetlenir.
Hazırlık aynı oturumda kesilirse `--resume` tamamlanan dosyaları doğrular.
Tam VM kaybında paket yayınlanmadıysa hazırlık tekrarlanır.

Paket `datasets/cubicasa-prepared-v1.zip` ve `.json` checksum kaydıyla Drive'a
yayınlanır. Audit her görsel ve maskenin SHA-256 özetini, boyut/sınıf denetimini,
bölüm sayılarını ve yalnız **train** maskelerinin 512 letterbox piksel dağılımını
içerir. Restore arşivi ve açılan her dosyayı yeniden doğrular. Paket versiyonu
üzerine yazılmaz; değiştirilmiş veriler için yeni isim kullanın.

Paketleme için ham veri + hazırlanmış veri + geçici ZIP'e; ilk restore testi için
ek açılmış kopyaya yer gerekir. Drive'ın arayüzündeki gerçek kotayı kontrol edin.
`disk_usage` Drive hesabı kotasını her zaman doğru yansıtmayabilir.

Yeni GPU oturumunda `train_colab.ipynb` bağlantı/kurulum hücrelerinden sonra
`USE_PREPARED_PACKAGE=True` hücresini çalıştırın. Ham indirme ve SVG hazırlama
hücrelerini atlayın. İki model aynı paket manifestini kullanır. Henüz sınıf
dağılımı görülmediği için loss otomatik değiştirilmez: mevcut iki cross-entropy
başlangıç reçetesidir. Dağılımı inceleyip ortak reçeteyi sabitledikten sonra
yeni run isimleriyle uzun eğitim başlatın. Smoke checkpoint'lerini tam veriyle
resume etmeyin.

Status: training and Colab scaffolding implemented. Full dataset download and GPU
training have not yet been run. Local synthetic checks do not establish model accuracy.

Candidates: SegFormer-B2 and a precisely specified MiT + U-Net decoder model. The
second model must not be described as an exact reproduction of published MiT-UNet
until its architecture and training recipe have been checked against the paper.

## Planned source layout

- `configs/`: model and experiment settings.
- `src/`: data preparation, training, evaluation and inference modules.
- `notebooks/`: thin Colab launchers calling the source modules.
- `tests/`: dataset alignment, class mapping and checkpoint resume checks.
- `reports/`: small metrics and experiment summaries suitable for Git.

Data, full run directories and model weights are ignored.
Store training artifacts in Drive for the Colab phase, rather than Git or LFS.

## Colab setup

- Python 3; initially keep the current recommended runtime version.
- Preparation: CPU. Training smoke test: T4 GPU if available.
- Longer runs: benchmark the available L4 or A100 against T4 before spending
  compute units. Do not select a premium GPU solely because it is available.
- High RAM: off initially. It increases host RAM, not GPU VRAM.
- Record the actual GPU, Python/PyTorch/CUDA versions and dependency versions for
  every run. Pin a verified environment before the full comparison.
- Run the two candidate models sequentially on the same fixed dataset splits.

Suggested manual Drive layout: `Floorplan-Training/datasets/`,
`Floorplan-Training/runs/segformer-b2/` and
`Floorplan-Training/runs/mit-unet/`. Train from data copied to the VM's local disk;
use Drive for durable archives, checkpoints and logs.

## Required recovery contract for later implementation

- Save a resumable checkpoint at each epoch and approximately every 10 minutes
  at a completed optimizer step; retain latest, previous and best-validation saves.
- A resume checkpoint includes model, optimizer, scheduler, mixed-precision scaler,
  epoch/global step, random generator states, configuration, code commit and data
  split identity. Record sampler/progress state if promising mid-epoch recovery.
- Write locally, copy to a new versioned Drive file, verify its size/hash, then
  publish it as a usable checkpoint. Keep the previous verified version.
- Saving model weights alone is insufficient to resume the training state.
- A killed runtime resumes from the last verified checkpoint; exact replay of
  intervening batches is not promised. A new GPU session requires environment and
  local dataset setup again.
- CUDA out-of-memory: reduce micro-batch size and use mixed precision / gradient
  accumulation as supported. Record effective batch size and changes. Reducing
  input resolution changes the experiment and must be recorded explicitly.
- Exhausted compute units / unavailable GPU: stop and resume later or use another
  compatible GPU provider. High RAM and cache clearing do not replenish GPU quota.
- Check available VM disk and Drive space before starting. Limit retained periodic
  checkpoints so saves cannot silently fill persistent storage.

## Evaluation decisions

Use the official CubiCasa5K train/validation/test split. Select settings and best
checkpoints on validation data, not test data. Hold Turkish test families apart
before any adaptation. Initial targets are semantic masks; separately predicting
boundaries or junction heatmaps is a future explicit architecture decision.

Record per-class IoU/F1, boundary quality with a fixed documented tolerance,
room separation and inference cost. Studio integration also requires converting
masks into usable room/wall/opening geometry; pixel scores alone do not validate it.

Colab limits and GPU availability are dynamic, including paid plans:
https://research.google.com/colaboratory/faq.html

## Kullanım sırası

1. `dev/model-train` dalındaki kodlar commit/push edildikten sonra
   `notebooks/train_colab.ipynb` dosyasını Colab'a yükleyin.
2. CPU'da Drive bağlantısı, paket kurulumu, arşiv indirme ve smoke veri hazırlama
   hücrelerini çalıştırın. Arşiv Zenodo API'sindeki checksum ile doğrulanır.
3. Üretilen önizlemede görsel/etiket hizasını kontrol edin. Yüksek çözünürlüklü SVG
   dönüşümü CPU'da zaman alabilir; önce 8 örneklik smoke alt kümesi kullanılır.
4. GPU seçin; çalışma zamanı sıfırlanırsa kurulum/veri hücrelerini tekrar çalıştırın.
5. `MODEL`, `RUN_NAME`, `RESUME` alanlarıyla kısa eğitim ve kesintiden devamı deneyin.
6. Tam eğitimde `SMOKE=False` yapın ve yeni run adı seçin. İki model sırayla çalışır.
7. Ayarlar sabitlendikten sonra final test hücresini etkinleştirin.

İki aday aynı ImageNet MiT-B2 encoder başlangıcını, ImageNet normalizasyonunu,
512 letterbox girdisini, döndürme artırmasını ve ayrı iki cross-entropy kaybını
kullanır. Bu bir başlangıç reçetesidir; 50 epoch veya mevcut batch ayarlarının
optimal olduğu iddia edilmez. İkinci aday, scSE içeren **proje MiT-U-Net-B2
varyantıdır**; yayımlanan modelin birebir reprodüksiyonu değildir.

Periyodik checkpoint bir epoch ortasındaysa kayıtlı güncel ağırlıklardan devamda
o epoch yeniden dolaşılır. Böylece bazı örnekler tekrar görülebilir ve scheduler
epoch ilerlemesi gecikir. Bu davranış bilinçlidir; tam mid-epoch replay yoktur.
Config veya veri manifesti değişen çalışmada resume reddedilir; yeni run açın.
Checkpoint dosyaları pickle içerir: yalnız kendi güvendiğiniz run kayıtlarını yükleyin.

Boundary F1 tüm semantik sınıf geçişlerinde, yeniden boyutlandırılmış letterbox
alanında 2 piksel toleransla hesaplanır; özgün çözünürlükte duvar veya oda-instance
metriği değildir. Oda-instance ve 3B kalite kontrolleri Studio entegrasyonunda
ayrıca eklenecektir. Test setini ayar seçimi için tekrar tekrar kullanmayın.

Local checks (isolated environment with torch and requirements installed):

```text
python -m unittest discover -s tests -v
```

## İki eğitilmiş modeli görsel olarak inceleme

`notebooks/review_models_colab.ipynb` dosyasını bilgisayarınıza indirin ve Colab'da
**Dosya → Not defterini yükle** ile açın. L4 seçip hücreleri sırayla çalıştırın.
Notebook yeni inceleme aracını içerir; GitHub'a bu değişikliği push etmeden de
mevcut özel eğitim deposu ve Drive kayıtlarıyla çalışır. `GITHUB_READ_TOKEN`
sırrına yeni notebook için erişim verilmelidir. Yeni bağımlılık eklenmedi.

Gerekli Drive kayıtları: her iki modelin `runs/<model>/full-weighted-ce-v1/`
klasöründeki checkpoint'ler, `checkpoints.json`, `config.json`, `metrics.jsonl`
ve daha önce üretilmiş `test-metrics.json`. Hazır veri ZIP'i de aynı Drive
yerleşiminde kalır. Notebook eğitim veya 400 planlık yeni test başlatmaz.

`src/review_predictions.py` şunları yapar:

- Test planlarının kimliklerini sıralayıp seed=42 ile 10 benzersiz plan seçer.
  Görsellerin başarısı seçimi etkilemez. İstenirse `--selection selection.json`
  ile aynı seçim başka bir incelemede kullanılır.
- Her modelin best dosyasını hash, veri manifesti, config, tam veri kullanımı,
  validation'daki en iyi skor ve epoch bilgisiyle doğrular. Yeni ağırlık indirmez.
- Aynı 512 model-girdi alanında özgün görüntü, GT ve iki tahmini yan yana çizer.
  Odalar ve ikonlar ayrı satırlardadır; sınıf paletleri tüm panellerde aynıdır.
  Arka plan/boş alan saydamlığı sıfırdır; dolgu alanları değerlendirme dışıdır.
- Mevcut test JSON'larının confusion matrix'inden sınıf IoU/F1 değerlerini
  kontrol eder. İki modelin gerçek sınıf piksel sayılarının eşleşmesini ister.
  `comparison.md`, `class-metrics.csv`, `selection.json`, `provenance.json`
  ve 10 adet PNG'yi benzersiz bir `Floorplan-Training/reviews/` klasörüne yazar.
  CSV oranları 0–1 aralığındadır; Markdown yüzdeleri gösterir.

Görüntüler orijinal çözünürlükte poligon veya 3B çıktı değildir. Bu test
görsellerinden hareketle ayar değiştirilecekse bağımsız son değerlendirme verisi
ayrılmalıdır. Tek seed ile yapılan sonuçlar mimarilerin istatistiksel olarak
üstünlüğünü kanıtlamaz.

Eski `test-metrics.json` biçimi checkpoint kimliği içermediği için mevcut metrik
dosyasının hangi ağırlıktan üretildiği sonradan kesin ispatlanamaz. İnceleme
aracı, doğruladığı best dosyası ve mevcut metrik dosyasının hash'lerini ayrı ayrı
kaydeder; ikisini ilişkilendiren yeni bir ölçüm yapmış gibi sunmaz.

### Eski Studio modeliyle karşılaştırmanın durumu

Studio `hg_furukawa_original` ve resmi `model_best_val_loss_var.pkl` ağırlığını
kullanır: residual bloklu CNN/hourglass modelidir. Önceki 391 planlık raporun
ham makro F1 ve poligon sınır F1 değerlerini doğrulayacak deney çıktıları bu
checkout'ta bulunmadı. Bu sayılar yeni 400 planlık testle doğrudan karşılaştırılmaz.
Ortak baseline değerlendirmesi için `notebooks/evaluate_studio_colab.ipynb`
eklendi. Aynı manifest, sınıf eşlemesi, geçersiz piksel politikası ve 2 piksel
maske sınır toleransı kullanılır. Poligon kalitesi ayrıca ölçülmelidir.

### Studio baseline notebook'unu çalıştırma

1. Notebook'u Colab'a yükleyin, L4 seçin; mevcut `GITHUB_READ_TOKEN` sırrına erişim verin.
2. Hazır veri paketini açma/doğrulama hücresini çalıştırın. Ham veri yeniden hazırlanmaz.
3. Yerel `Floorplan-App/runtime/official/model_best_val_loss_var.pkl` dosyasını
   Drive'daki `Floorplan-Training/baselines/` klasörüne aynı adla yükleyin.
   Yaklaşık 209 MB'dir. Bu klasörde yoksa notebook dosya seçimi açar.
4. Değerlendirme hücresi yalnız Studio modelini 400 planda çalıştırır. Planların
   maskeleri `baseline-evaluations/studio-512-tta4-v1/predictions/` altında atomik
   dosyalarla saklanır. Aynı hücre `--resume` ile tamamlananları yeniden kullanır.
   Veri, ağırlık veya kod değişmişse devam reddedilir; yeni sürüm dizini gerekir.
5. Son hücre mevcut yeni-model test JSON'larını okuyup sınıf desteklerini
   karşılaştırır. Yalnız 10 görsel örnekte yeni modelleri çalıştırır, Studio
   tahminlerini önbellekten okur. `reviews/three-models-...` klasörüne üç modelin
   tablosunu ve özgün/GT/üç tahmin panellerini yazar. Paylaşılacak klasör budur.

Ağırlık kimliği, Studio'da fiilen bulunan dosyadan sabitlendi:
`dd20b4e1bf1d670f2125107b079df06958b1ccd36e49a464ab739aeb00b8e7a2`.
Checkpoint açılmadan önce kontrol edilir. Final state tüm parametre/buffer'ları
strict yüklediği için gereksiz pose-estimation başlangıç ağırlığı yüklenmez.
Kendi başına mimari rastgele bırakılmaz; eksik anahtarda işlem durur.

Studio girişinde OpenCV INTER_AREA, RGB `2*x/255-1`, dört döndürmenin geri
çevrilmiş logit ortalaması ve `align_corners=True` korunur. Yeni modellerin
PIL bilinear/ImageNet normalizasyonu/TTA=1 akışı korunur. Bu nedenle sonuçlar
mevcut ürün ve yeni adayların boru hatlarını karşılaştırır, yalnız mimari farkını
izole etmez. Isı haritası kanalları semantik metriklere katılmaz: 44 çıktı
kanalının 21:33 arası odalar, 33:44 arası ikonlardır. Argmax, resmi softmax'ın
argmax'ıyla aynıdır. Sınır F1 bu ham maskelerde hesaplanır.

Eski resmi checkpoint'in tüm eğitim geçmişi yeniden doğrulanmış değildir.
Orijinal split'teki `colorful/6296` / `high_quality/5836` görsel tekrarı yeni
eğitim setinden çıkarılmıştı; eski checkpoint'in bu test örneğini eğitimde görmüş
olması dışlanamaz. Bu sınırlama sonuç metadatasında da bulunur.

Yerel doğrulama: 18 test geçti; Studio giriş hazırlığı ve TTA döngüsü mevcut
`runtime/run_inference.py` kodundan çıkarılan referansla karşılaştırıldı.
Kesinti/önbellek devamı, GT eşitliği, yanlış checkpoint'in açılmadan reddi ve
üç modelin ortak görselleri kontrol edildi. Gerçek Studio ağırlığı (checkpoint
epoch 430), yerel `deneme2.jpg` örneğinde CPU'da çalıştı. Bu bir çalıştırma
kontrolüdür; 400 planlık testin sonucu değildir. Yeni bağımlılık eklenmedi.
