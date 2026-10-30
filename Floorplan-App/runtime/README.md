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
