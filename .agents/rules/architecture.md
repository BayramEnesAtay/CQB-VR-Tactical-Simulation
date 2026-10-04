# Architecture Rules
- **Separation of Concerns:** Sistemleri olabildiğince birbirinden izole tut. Görüntü işleme (Computer Vision/YOLO) ve oyun motoru (Unity) kesinlikle ayrı çalışmalıdır.
- **Data Flow:** 2B krokilerden elde edilen veriler çevrimdışı (offline) olarak işlenmeli ve Unity tarafındaki `MapGenerator` sadece bu hazır veriyi (JSON, txt veya Image) okuyup sahnede prefab'ları oluşturmalıdır.
- **Modularity:** Yeni özellikler eklerken mevcut core sistemleri değiştirmek yerine, onları genişleten (extension) veya onlara abone olan (event-driven) modüller yaz.
