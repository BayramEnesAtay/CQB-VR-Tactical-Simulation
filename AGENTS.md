# Project Engineering Rules

## General
- Mevcut sistemlerin bağımlılıklarını tam olarak anlamadan kodları değiştirme.
- Büyük refactor işlemleri yerine artımlı (incremental) geliştirmeyi tercih et.
- Yeni bir bağımlılık (dependency) eklemeden önce mutlaka nedenini açıkla.
- Açıkça istenmediği sürece mevcut çalışan sistemleri bozma.

## Unity & Architecture
- Projenin mevcut URP ve VR (Meta Quest) mimarisine sadık kal.
- MonoBehaviour sorumluluklarını odaklı tut (Single Responsibility).
- Gereksiz Update() döngülerinden kaçın, uygun olan yerlerde olay güdümlü (event-driven) iletişimi tercih et.

## Tactical AI
- Yapay zeka ajanlarında 'Algılama' (Perception), 'Karar Verme' (Decision - Behavior Tree) ve 'Eylem' (Action) katmanlarını kesinlikle birbirinden izole et.
- Genişletilebilir bir mimari mümkünken taktiksel davranışları hard-code olarak yazma.

## Computer Vision (2D to 3D Generation)
- YOLO ve görüntü işleme (model çıkarımı) işlemleri Unity dışında (offline) kalacaktır.
- Unity, sadece dışarıda analiz edilmiş verileri/çıktıları (MapGenerator üzerinden) okumakla sorumludur. C# içerisine model çıkarım yükü bindirme.

## Development Workflow
Önemli bir özelliği kodlamaya başlamadan önce her zaman şu adımları izle:
1. Mevcut mimariyi ve dosyaları analiz et.
2. Önerilen yaklaşımı açıkla ve bir uygulama planı (implementation plan) sun (gerektiğinde /plan kullanarak).
3. İnsan onayı (benim onayımı) bekle.
4. Onay aldıktan sonra parçalar halinde (incrementally) uygula.
5. Test et ve değiştirilen dosyaları özetleyerek süreci bitir.
