# 2D-to-3D Floor Plan Desktop Application (Floor Plan 3D Studio)

[![Python Version](https://img.shields.io/badge/python-3.10%2B-blue.svg)](https://www.python.org/)
[![GUI Toolkit](https://img.shields.io/badge/GUI-PySide6%20%28Qt%206%29-brightgreen.svg)](https://wiki.qt.io/Qt_for_Python)
[![Deep Learning](https://img.shields.io/badge/AI%20Pipeline-CubiCasa5k%20CNN-red.svg)](https://github.com/CubiCasa/CubiCasa5k)
[![3D Engine](https://img.shields.io/badge/3D%20Engine-Viewport3D%20%28Projected%29-orange.svg)]()
[![Test Suite](https://img.shields.io/badge/tests-53%20passed-success.svg)](tests/)

Modern, duyarlı ve mühendislik odaklı masaüstü uygulaması: 2 boyutlu mimari kat planı ve eskiz görsellerini içe aktarma, derin öğrenme modeli (CubiCasa5k) ile analiz etme, duvar/oda poligonlarını çıkarma ve anında etkileşimli 3 boyutlu modellere (`.obj`) dönüştürme süreçlerini yönetir.

---

## 🌟 Temel Özellikler

### 1. Gelişmiş 2B Kat Planı Tuvali (`PlanCanvas`)
- **İmleç Odaklı Yakınlaştırma (Smooth Zoom):** Fare imlecinin bulunduğu noktaya göre %5 ile %2000 arasında akıcı yakınlaştırma/uzaklaştırma.
- **Serbest Kaydırma (Pan & Drag):** Mouse sol tuşu ile plan üzerinde serbest dolaşım.
- **Görünüme Sığdırma (Fit to View):** Tek tıkla kat planını pencere boyutuna göre tam ortalayarak sığdırma.
- **Sürükle-Bırak (Drag-and-Drop):** Görselleri doğrudan masaüstünden uygulama alanına sürükleyerek yükleme.

### 2. Gerçek Zamanlı 3B Model Görüntüleyici (`Viewport3D`)
- **İnteraktif Kamera Kontrolleri:**
  - **Orbit (Döndürme):** Sol tık ile 360 derece serbest model açısı inceleme.
  - **Pan (Kaydırma):** Sağ tık ile kamerayı yatay/dikey kaydırma.
  - **Zoom (Yakınlaşma):** Fare tekerleği ile modele yaklaşma ve uzaklaşma.
  - **Sıfırlama:** Çift tıklama ile standart izometrik kamera açısına dönme.
- **Dinamik Duvar Yüksekliği Ayarı:** `1.0 m` ile `6.0 m` arasında duvar yüksekliğini anlık olarak değiştirme.
- **Dengeli Plan Boyutlandırma (Ölçek):** Kat planını ve mimari zeminini her iki yatay yönde de orantılı olarak büyütüp küçültme.
- **Mimari Zemin Platformu (Slab):** Binanın oturduğu temeli ayırt eden ve 3 farklı doku sunan mimari zemin:
  - *Ahşap Parke (Warm Oak)*
  - *Açık Mermer / Karo (Tile)*
  - *Modern Mimari Beton (Concrete)*
- **Vektörel Aydınlatma & Estetik Renk Paleti:** Traverten duvar üstü kapakları ve sıcak terracotta tonlarında gölgelendirilmiş duvar yüzeyleri.

### 3. CubiCasa5k Derin Öğrenme Hattı (`CubiCasaRuntimeAdapter`)
- **Model Mimarisi:** Stacked Hourglass Convolutional Neural Network (CNN).
- **Çok Görevli Çıkarım (Multi-Task):** Duvar köşeleri ve bağlantı noktaları için 21 kanal ısı haritası, 12 farklı oda sınıfı ve 11 farklı mimari ikon sınıfı tahmini.
- **Dönüş Değişmezliği (Test-Time Augmentation):** 4 farklı rotasyon (0°, 90°, 180°, 270°) üzerinden çıkarım ortalaması alarak maksimum doğruluk.
- **Otomatik 3B Ekstrüzyon:** Tespit edilen 2B duvar poligonlarından standart Wavefront `.obj` 3B mesh modeli üretimi.

### 4. Asenkron & Donmayan Mimari (`PipelineWorker` + `QThread`)
- Derin öğrenme modeli GPU/CPU üzerinde çalışırken masaüstü arayüzünün donmasını engelleyen çok iş parçacıklı (`QThread`) yapı.
- Konsol üzerinden iletilen yüzdelik canlı ilerleme takibi (`[PROGRESS:xx]`).
- Kullanıcı dostu durum bildirimleri ve hata yakalama mekanizması.

### 5. Güvenli Çıktı & Dosya Yönetimi (`FileManagerService`)
- Üretilen 3B model (`.obj`), segmentasyon görselleri (`.png`), katman maskeleri ve özet metadata (`.json`) dosyalarının yönetimi.
- Çıktı klasörünü sistem dosya yöneticisinde açma (**Open Folder**).
- Orijinal girdi görsellerini asla ezmeyen, güvenli dışa aktarma (**Safe Collision-Free Export**).

---

## 📋 Sistem Gereksinimleri

- **İşletim Sistemi:** Linux (Ubuntu 20.04+, Fedora vb.) / Windows 10/11 / macOS
- **Python:** 3.10 veya üzeri
- **Grafik Arayüz (GUI):** PySide6 (Qt 6.5+)
- **Yapay Zeka Çalışma Zamanı:** PyTorch, TorchVision, OpenCV, NumPy (CUDA destekli GPU önerilir, CPU üzerinde de çalışır).

---

## 🚀 Kurulum

### 1. Depoyu Klonlayın

```bash
git clone --branch feature/floorplan-desktop-app https://github.com/BayramEnesAtay/CQB-VR-Tactical-Simulation.git
cd CQB-VR-Tactical-Simulation/Floorplan-App
```

### 2. Sanal Ortam Oluşturun ve Aktif Edin

**Linux / macOS:**
```bash
python3 -m venv .venv
source .venv/bin/activate
```

**Windows:**
```cmd
python -m venv .venv
.venv\Scripts\activate
```

### 3. Masaüstü Uygulama Bağımlılıklarını Yükleyin

```bash
pip install -r requirements.txt
pip install -r requirements-dev.txt
pip install -e .
```

---

## 🧠 Model Ağırlıkları (Weights) ve Yapılandırma

> **Önemli Not:** `model_best_val_loss_var.pkl` ağırlık dosyası yaklaşık **208 MB** boyutunda olduğu için GitHub'ın 100 MB tekil dosya sınırını aşmaktadır. Bu nedenle ikili (binary) model dosyaları `.gitignore` ile depodan hariç tutulmuştur.

Modelin çalışabilmesi için eğitilmiş CubiCasa5k checkpoint ağırlık dosyasını şu konuma yerleştiriniz:
```text
runtime/official/model_best_val_loss_var.pkl
runtime/official/floortrans/models/model_1427.pth
```

Model çıkarım ortamı bağımlılıkları `runtime/requirements.txt` dosyasında listelenmiştir:
```bash
pip install -r runtime/requirements.txt
```

---

## 💻 Uygulamayı Başlatma

Masaüstü uygulamasını çalıştırmak için:

```bash
floorplan-app
```

veya modül olarak:
```bash
python -m floorplan_app.main
```

Windows'ta proje ortamları hazırlandıktan sonra masaüstü kısayolunu oluşturmak için:

```powershell
.\Create-DesktopShortcut.ps1
```

Kısayol, arayüzü launch.pyw üzerinden konsol penceresi açmadan başlatır.

---

## 🧪 Testlerin Çalıştırılması

Proje kapsamındaki 53 otomatik test; dönüşüm entegrasyonu, etiketleme, maske dışa aktarımı, tema tercihi ve arayüz davranışlarını kontrol eder. Gerçek model testleri için runtime ortamı ve model ağırlıkları hazır olmalıdır.

```bash
pytest
```

Ayrıntılı test raporu almak için:
```bash
pytest -v
```

---

## 📁 Proje Dizin Yapısı

```text
Floorplan-App/
├── .gitignore                     # Git tarafından takip edilmeyecek kurallar (model ağırlıkları, önbellekler vb.)
├── AGENTS.md                      # Proje mimari standartları ve kuralları
├── README.md                      # Proje dokümantasyonu ve kullanım rehberi
├── pyproject.toml                 # Paket ve proje yapılandırması
├── requirements.txt               # Çekirdek masaüstü uygulama bağımlılıkları
├── requirements-dev.txt           # Test ve geliştirme bağımlılıkları
├── logs/                          # Çalışma zamanı logları (.gitkeep ile korunur)
├── outputs/                       # Üretilen 3B modeller ve segmentasyon çıktıları
├── sample_data/                   # Test ve denemeler için örnek mimari planlar
│   └── kroki.png
├── runtime/                       # CubiCasa5k derin öğrenme çıkarım paketi
│   ├── README.md
│   ├── requirements.txt
│   ├── run_inference.py           # Çok açılı çıkarım ve 3B OBJ ekstrüzyon scripti
│   └── official/                  # CubiCasa5k kütüphane kodları (floortrans)
│       └── model_best_val_loss_var.pkl  # [Yerel Checkpoint - 208MB]
├── src/
│   └── floorplan_app/
│       ├── main.py                # Uygulama giriş noktası
│       ├── core/                  # Yapılandırma, renk paleti, loglama ve durumlar
│       │   ├── config.py
│       │   ├── logger.py
│       │   ├── states.py
│       │   └── theme.py
│       ├── services/              # İş mantığı ve servis katmanı
│       │   ├── annotations.py     # Etiket belgesi, fırça geometrisi ve maske çıktısı
│       │   ├── validator.py       # Görsel doğrulama servisi
│       │   ├── file_manager.py    # Dışa aktarma ve dosya yöneticisi entegrasyonu
│       │   └── pipeline/          # Dönüşüm hattı adaptörleri
│       │       ├── base.py
│       │       ├── cubicasa_runtime.py  # Gerçek CubiCasa5k adaptörü
│       │       └── mock.py
│       ├── ui/                    # Kullanıcı arayüzü bileşenleri
│       │   ├── main_window.py     # Ana pencere koordinatörü
│       │   ├── annotation_panel.py # Etiketleme işlemleri ve geri alma geçmişi
│       │   ├── annotation_layout.py # Etiketleme ekranı yerleşimi
│       │   ├── components/
│       │   │   ├── plan_canvas.py   # 2B interaktif plan tuvali
│       │   │   ├── viewport_3d.py   # 3B interaktif model görüntüleyici
│       │   │   ├── workspace_panel.py # 2B/3B mod ve parametre çubuğu
│       │   │   ├── left_panel.py    # Kontrol paneli ve dönüştürme butonu
│       │   │   ├── right_panel.py   # Çıktı listesi ve dışa aktarma butonları
│       │   │   ├── header_toolbar.py
│       │   │   └── status_bar.py
│       │   └── styles/
│       │       └── style_sheet.py   # QSS tasarım şablonu
│       └── workers/
│           └── pipeline_worker.py # QThread asenkron model yürütücüsü
└── tests/                         # Otomatikleştirilmiş test paketi
    ├── test_conversion_flow.py
    ├── test_annotations.py
    ├── test_themes.py
    ├── test_cubicasa_runtime.py
    ├── test_file_manager.py
    ├── test_main_window.py
    ├── test_main_window_phase2.py
    ├── test_pipeline_interface.py
    ├── test_pipeline_worker.py
    ├── test_plan_canvas.py
    ├── test_validator.py
    └── test_viewport_3d.py
```

---

## 📖 Kullanım Kılavuzu

1. **Kat Planı Yükleme:**
   - **"Open Floor Plan..."** butonuna tıklayın veya herhangi bir plan görselini (PNG, JPG, BMP) doğrudan arayüze sürükleyip bırakın.
   - Hızlı deneme için `sample_data/kroki.png` dosyasını seçebilirsiniz.
2. **2B Planda İnceleme:**
   - Mouse sol tuşuyla kaydırma (Pan) yapın, fare tekerleğiyle yakınlaşın.
3. **Dönüştürmeyi Başlatma:**
   - Sol paneldeki **"Start Conversion"** butonuna basın.
   - Canlı ilerleme çubuğundan model çıkarımını takip edin.
4. **3B Görünüm ve Etkileşim:**
   - Model çıkarımı tamamlandığında otomatik olarak üretilen `_post_overlay.png` gösterilir ve **"3D Görünüm"** sekmesi aktifleşir.
   - **"3D Görünüm"** sekmesine geçerek:
     - Sol tık ile modeli çevirin.
     - Üstteki parametre çubuğundan **Duvar Yüksekliği** ve **Plan Boyutu (Ölçek)** değerlerini canlı olarak ayarlayın.
     - **Zemin Kaplama** seçeneğinden ahşap, mermer veya beton döşemeyi belirleyin.
5. **Çıktıları Dışa Aktarma:**
   - Sağ paneldeki dosya listesinden `.obj` 3B modelini ve segmentasyon maskelerini görüntüleyin.
   - **"Open Folder"** ile çıktı dizinini açın veya **"Export All..."** ile dosyaları istediğiniz bir klasöre dışa aktarın.

### Mimari Atölye görünümü ve tema

Sağ üstteki **Açık tema / Koyu tema** menüsü iki çalışma alanını, 2B tuvali ve 3B görüntüleyiciyi birlikte değiştirir. Tercih işletim sisteminin kullanıcı ayarlarında saklanır ve sonraki açılışta geri yüklenir. Varsayılan görünüm sıcak taş ve kiremit renkli açık temadır. Tema değiştirmek açık planı, etiketleri veya geri alma geçmişini değiştirmez.

Etiketleme ekranında çizim araçları, fırça çapı ve renkli sınıflar solda; çalışma alanı ortada; **Bölgeler / Katmanlar / Bilgi** sekmeleri sağdadır. **Katmanlar** görünürlük ve saydamlığı, **Bilgi** kaynak ve proje alanlarını içerir. **Kaydet** sağ üsttedir; farklı kaydetme, inceleme onayı ve maskeleri dışa aktarma sağ panelin altındadır.

### Etiketleme adımları

1. **Etiketleme → Plan aç → Tahmin oluştur** ile model önerisini yükleyin. İsterseniz tahmin almadan da çizebilirsiniz.
2. Renkli sınıf menüsünden sınıfı seçin. **Fırça** ile sol tuşa basılı tutarak boyayın; **Dikdörtgen çiz** ile köşeden köşeye sürükleyin. Fırça/silgi çapı **1–200 özgün görsel pikseli** arasında ayarlanabilir; yakınlaştırma bu değeri değiştirmez. **Esc** devam eden çizimi iptal eder.
3. **Silgi**, seçilen sınıfın grubunu temizler: odalar, duvar/korkuluk, kapı/pencere ve incelenecek alanlar ayrı gruplardır. Fırça aynı gruptaki diğer bölgelerin üstüne yazabilir; farklı grupları korur. Seçili bölge aynı sınıftaysa boyama o bölgeyi genişletir. Seçim yoksa ilk temas edilen aynı sınıftaki bölge kullanılır. Ayrı bir oda için **Yeni bölge** seçin; bu, aynı sınıfta olsa da ayrı oda kimliği oluşturur.
4. **Seç / düzenle** ile bölgeyi seçip **Seçili bölgeye sınıfı uygula** veya **Seçili bölgeyi sil** kullanın. Eski çokgenlerin sınır noktaları da düzenlenebilir; çokgen çizme aracı kaldırılmıştır. **Geri al / Yinele** veya **Ctrl+Z / Ctrl+Y**, her fırça sürüklemesini tek işlem olarak geri alır. Katman ve saydamlık kontrolleriyle planı inceleyin; kaynak ve proje/bina bilgisini girin.
5. **Kaydet** ile JSON çalışmasını saklayın; **Etiket aç** ile devam edin. İlk model önerisi, düzenlenmiş bölgeler, iç boşluklar ve görselin SHA-256 kimliği korunur. Koordinatlar özgün görsel boyutundadır.
6. Tüm planı kontrol edip **İncelendi olarak onayla → Maskeleri dışa aktar** seçin. Örtüşen odalar ve incelenecek alanlar onayı engeller; sonraki düzenleme onayı kaldırır.

Dışa aktarım önceki sonuçları değiştirmeyen yeni bir klasöre `rooms.png`, `walls.png`, `openings.png`, 16 bit `room_instances.png`, `annotations.json` ve `manifest.json` yazar. Sınıflar CubiCasa kimliklerini kullanır. İşaretlenmemiş semantik pikseller **255 (ignore)**, oda örnek maskesinde etiketsiz pikseller **0** değerindedir. Semantik maskeler ayrı başlıklara aittir; doğrudan tam CubiCasa eğitim hedefi olarak kullanılamaz. Eğitim veri yükleyicisi ve junction heatmap üretimi henüz eklenmedi.

Eski sürüm 1 JSON etiketleri açılabilir. Fırça/silgi düzeltmeleri sürüm 2 JSON içinde sıralı işlemler olarak saklanır; özgün model önerisi korunur. Ekran ve maske çıktısı aynı düzeltilmiş bölge geometrisini kullanır. Sınıf renkleri yalnız görselleştirme içindir, maske sınıf kimliklerini değiştirmez.

Fırça ile düzeltilen bölgeler kontursuz ve saydam gösterilir; etiket saydamlığı ayarı fırça önizlemesi ve tüm etiketler için geçerlidir. Maske çıktısındaki sınıf değerleri bu ayardan etkilenmez. Canlı çizim doğrudan kalemle önizlenir, tamamlanan bölge geometrileri önbellekte tutulur ve yeni darbeler önceki geometriye eklenir.

Bu sekme etiket verisi hazırlar. Otomatik eğitim, aktif öğrenme sıralaması ve düzenlemelerden yeniden 3B üretim bu sürümde bulunmaz. Görselin erişilebilir olması kullanım izni anlamına gelmez; kaynak ve kullanım iznini ayrıca kaydedin.
