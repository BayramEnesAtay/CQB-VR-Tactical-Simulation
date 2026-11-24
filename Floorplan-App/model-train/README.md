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
