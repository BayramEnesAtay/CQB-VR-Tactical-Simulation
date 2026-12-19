# CubiCasa5k runtime paketi

Bu klasör başka bir Python uygulamasına taşınabilecek temiz model paketidir.
Dataset, LMDB ve test koleksiyonu içermez.

## İçerik

- `official/floortrans/`: model ve post-processing kodu
- `official/model_best_val_loss_var.pkl`: pretrained CubiCasa ağırlığı
- `run_inference.py`: tek görselden oda/duvar polygon çıktısı
- `requirements.txt`: bağımlılıklar

## Kurulum

```bash
python3 -m venv .venv
.venv/bin/python -m pip install -r requirements.txt
```

## Çalıştırma

```bash
.venv/bin/python run_inference.py --image input/kroki.png --threshold 0.2
```

Çıktılar `output/` altında oluşur. Başka uygulamada yalnızca bu klasörün
tamamını kopyalamak ve `run_inference.py` yerine kendi çağrı katmanını yazmak
yeterlidir. Model ağırlığını değiştirmeyin; fine-tuning için ayrı checkpoint
kullanın.

## Hybrid model ve Unity çıktısı

Masaüstünde kullanılan model MiT-U-Net-B2 Hybrid + Guarded'dır.
Hybrid ağırlıkları yerel
`runtime/weights/mit-base.zip` ve `runtime/weights/best-joint.pt` yollarında
olmalıdır. ZIP içinde özgün `checkpoints.json` ve en iyi MiT checkpoint'i
bulunur. Her iki ağırlığın SHA-256 değeri çalışma sırasında doğrulanır.

Windows üzerinde doğrudan örnek çalıştırma:

```powershell
.venv\Scripts\python.exe run_inference.py --image input/kroki.png --model hybrid --meters-per-grid-pixel 0.02
```

Hybrid motor 512 pikselde segmentasyonu ve öğrenilmiş uçları kullanır.
`*_unity.json` çıktısı `FloorPlanScene` yapısında, metre cinsinden ve
plan merkezi Unity koordinat başlangıcı olacak şekilde üretilir.
Masaüstündeki "Plan uzun kenarı" alanı bilinen fiziksel ölçüye göre
ayarlanabilir. Varsayılan 10,24 m tahmindir. Duvar parçaları açıklık
poligonlarıyla kesilir. Mevcut Unity üreticisi, açıklığın üstündeki lento
ve pencere altındaki denizlik geometrisini henüz üretmiyor. JSON,
açıklık yüksekliğini ve alt kotunu sonraki sahne entegrasyonu için taşır.

### Masaüstünde dönüşüm sonrası düzeltme

Duvar fırçasıyla yapılan değişiklikler, model çıkarımı tekrar çalıştırılmadan
`rebuild_geometry.py` ile oda ve ikon maskelerine, 3B OBJ'ye, Unity JSON'una,
etiket taslağına ve dönüşüm özetine uygulanır. Özgün tahmin etiketleri
`initial_prediction` alanında korunur. Manuel düzeltme yeniden incelenebilir
bir etiket taslağı oluşturur.

3B görünümdeki duvar yüksekliği ve plan boyutu ayarları OBJ ve Unity JSON'una
metre cinsinden yansır. Sadece boyut değiştiğinde mevcut kapı ve pencere
geometrisi korunur. Bir fırça düzeltmesi ise düzenlenmiş maskelerden yeniden
geometri üretir. Güncelleme sürerken uygulama dışa aktarma ve plan değiştirme
işlemlerini bekletir. Bir yazma hatasında önceki çıktı dosyaları geri yüklenir;
işlem sırasında uygulamanın veya sistemin zorla kapatılması için kalıcı bir
çökme kurtarma mekanizması henüz bulunmuyor.
