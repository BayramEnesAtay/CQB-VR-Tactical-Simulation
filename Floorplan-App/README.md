# 2D-to-3D Floor Plan Desktop Application

[![Python Version](https://img.shields.io/badge/python-3.10%2B-blue.svg)](https://www.python.org/)
[![GUI Toolkit](https://img.shields.io/badge/GUI-PySide6%20%28Qt%206%29-brightgreen.svg)](https://wiki.qt.io/Qt_for_Python)
[![Test Suite](https://img.shields.io/badge/tests-28%20passed-success.svg)](tests/)
[![Architecture](https://img.shields.io/badge/architecture-Service--Oriented-orange.svg)]()

Modern, duyarlı ve mühendislik odaklı masaüstü uygulaması: 2 boyutlu mimari kat planı ve eskiz görsellerini içe aktarma, detaylı inceleme, doğrulama ve 3B modellere dönüştürme süreçlerini yönetir.

---

## 🌟 Temel Özellikler

- **Gelişmiş 2B Kat Planı Tuvali (`PlanCanvas`):**
  - Akıcı yakınlaştırma/uzaklaştırma (Cursor-centered smooth zoom: %5 - %2000).
  - Mouse ile sürükleyerek serbest kaydırma (Pan & Drag).
  - Tek tıkla görünüme sığdırma ve sıfırlama (**Reset View / Fit to View**).
  - Sürükle-bırak desteği (**Drag-and-Drop** dosya yükleme).
- **Girdi Doğrulama ve Güvenlik Servisi (`ImageValidationService`):**
  - Dosya formatı, bozukluk/bütünlük ve çözünürlük sınırları (örn. min. 200x200 px, maks. 16000x16000 px) kontrolleri.
  - Hatalı veya desteklenmeyen dosyalarda anlaşılır ve yönlendirici hata mesajları.
- **Asenkron Dönüştürme Hattı (`PipelineWorker` + `QThreadPool`):**
  - UI donmasını engelleyen çok iş parçacıklı (multi-threaded) arka plan yürütme.
  - İlerleme adımları ve durum bildirimleri (segmentasyon, duvar tespiti, 3B mesh üretimi).
  - Güvenli işlem iptali (**Safe Cancellation**).
- **Çıktı & Dosya Yönetimi (`FileManagerService`):**
  - Üretilen 3B model (`.obj`), segmentasyon görseli (`.png`) ve metadata (`.json`) dosyalarının listelenmesi.
  - Çıktı klasörünü işletim sistemi dosya yöneticisinde açma (**Open in File Manager**).
  - Orijinal dosyaları asla ezmeyen, güvenli dışa aktarma (**Safe Collision-Free Export**).
- **Modern Arayüz & Tasarım Sistemi:**
  - Özel QSS tabanlı Slate/Dark modern tema.
  - Responsive, esnek grid ve panel yerleşimi.

---

## 📋 Sistem Gereksinimleri

- **İşletim Sistemi:** Linux (X11 / Wayland) veya Windows (10 / 11) / macOS
- **Python:** 3.10 veya üzeri
- **Grafik Arayüz (GUI):** PySide6 (Qt 6.5+)

---

## 🚀 Kurulum ve Çalıştırma

### 1. Depoyu Klonlayın

```bash
git clone https://github.com/<kullanici_adiniz>/<repo_adiniz>.git
cd bitirmeqt
```

### 2. Sanal Ortam (Virtual Environment) Oluşturun ve Aktif Edin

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

### 3. Bağımlılıkları Yükleyin

Temel uygulama bağımlılıkları:
```bash
pip install -r requirements.txt
```

Geliştirici ve test araçları (pytest, pytest-qt vb.):
```bash
pip install -r requirements-dev.txt
```

---

## 💻 Uygulamayı Başlatma

Aşağıdaki yöntemlerden herhangi biri ile uygulamayı başlatabilirsiniz:

```bash
python3 -m src.floorplan_app.main
```
veya:
```bash
PYTHONPATH=src python3 -m floorplan_app.main
```

Paket modunda (`pip install -e .` yapılmışsa):
```bash
floorplan-app
```

---

## 🧪 Testlerin Çalıştırılması

Tüm UI bileşenleri, validatörler, arka plan iş parçacıkları ve dosya yöneticisi testlerini çalıştırmak için:

```bash
pytest
```

Ayrıntılı test çıktısı için:
```bash
pytest -v
```

> **Not:** 28 adet otomatikleştirilmiş birim ve entegrasyon testi `pytest-qt` eklentisiyle birlikte sorunsuz şekilde çalışmaktadır.

---

## 📁 Proje Dizin Yapısı

```text
bitirmeqt/
├── .gitignore                     # Git tarafından takip edilmeyecek dosya kuralları
├── AGENTS.md                      # Proje mimari ve teknik kuralları kılavuzu
├── README.md                      # Proje dokümantasyonu ve kullanım rehberi
├── pyproject.toml                 # Paket ve proje yapılandırması
├── requirements.txt               # Çekirdek çalışma zamanı bağımlılıkları
├── requirements-dev.txt           # Test ve geliştirme ortamı bağımlılıkları
├── logs/
│   └── .gitkeep                   # Çalışma zamanı log dizini (Git için korunur)
├── outputs/
│   └── .gitkeep                   # Üretilen 3B modeller ve çıktılar dizini
├── sample_data/
│   └── sample_floorplan.png       # Test ve demo için örnek mimari kat planı
├── src/
│   └── floorplan_app/
│       ├── __init__.py
│       ├── main.py                # Uygulama giriş noktası ve olay döngüsü
│       ├── sample_generator.py    # Örnek mimari plan görseli oluşturucu
│       ├── core/                  # Yapılandırma, temalar, loglama ve durumlar
│       │   ├── config.py          # Genel sabitler ve yol tanımları
│       │   ├── logger.py          # Dosya ve konsol loglama altyapısı
│       │   ├── states.py          # Uygulama durum modeli (AppState enum)
│       │   └── theme.py           # Renk paleti ve tasarım belirteçleri (Tokens)
│       ├── services/              # İş mantığı ve soyutlama katmanı
│       │   ├── validator.py       # Görsel doğrulama servisi
│       │   ├── file_manager.py    # Güvenli dışa aktarma ve OS entegrasyonu
│       │   └── pipeline/          # 3B dönüşüm hattı adaptör arayüzü & mock motor
│       ├── ui/                    # Qt tabanlı kullanıcı arayüzü
│       │   ├── main_window.py     # Ana pencere ve panel koordinasyonu
│       │   ├── components/        # Yeniden kullanılabilir widget bileşenleri
│       │   │   ├── header_toolbar.py
│       │   │   ├── left_panel.py
│       │   │   ├── plan_canvas.py
│       │   │   ├── right_panel.py
│       │   │   ├── status_bar.py
│       │   │   └── workspace_panel.py
│       │   └── styles/            # QSS stil şablonları
│       └── workers/               # Arka plan iş parçacıkları
│           └── pipeline_worker.py # QThreadPool üzerinde çalışan işçi sınıfı
└── tests/                         # Otomatikleştirilmiş testler
    ├── conftest.py
    ├── test_conversion_flow.py
    ├── test_file_manager.py
    ├── test_main_window.py
    ├── test_main_window_phase2.py
    ├── test_pipeline_interface.py
    ├── test_pipeline_worker.py
    ├── test_plan_canvas.py
    └── test_validator.py
```

---

## 📖 Kullanım Kılavuzu

1. **Plan Yükleme:**
   - **"Open Floor Plan..."** butonuna tıklayın veya masaüstünden herhangi bir görseli (PNG, JPG, BMP, TIFF) doğrudan pencereye sürükleyip bırakın.
   - Hızlı deneme yapmak için `sample_data/sample_floorplan.png` dosyasını seçebilirsiniz.
2. **Görseli İnceleme:**
   - Mouse sol tuşuyla plan üzerinde kaydırma yapın.
   - Mouse tekerleğiyle dilediğiniz noktaya yakınlaşın/uzaklaşın.
   - Görünümü sıfırlamak için araç çubuğundaki **"Reset View"** butonunu kullanın.
3. **Dönüştürme Süreci:**
   - Sol paneldeki **"Start Conversion"** butonuna basarak işlemi başlatın.
   - İlerleme çubuğunu ve durum mesajını takip edin. Gerekirse **"Cancel"** ile işlemi güvenle durdurabilirsiniz.
4. **Sonuçları İnceleme ve Dışa Aktarma:**
   - Sağ panelde listelenen çıktıları (`.obj`, `.png`, `.json`) inceleyin.
   - **"Open Folder"** ile çıktıların bulunduğu dizini doğrudan dosya yöneticinizde açın.
   - **"Export All..."** butonuna tıklayarak çıktıları dilediğiniz bir klasöre güvenli şekilde yedekleyin.
