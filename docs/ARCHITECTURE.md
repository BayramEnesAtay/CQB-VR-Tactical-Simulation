# Architecture

## Ana Sistemler
Projedeki mimari yapı oldukça basittir ve script'lerin prefab'lar üzerine doğrudan yerleştirildiği, Component-Based (Bileşen Tabanlı) standart bir Unity yaklaşımı benimsenmiştir.

1. **Map/Level Generation (Harita Üretimi):** `MapGenerator` sınıfı bu işi üstlenir.
2. **Player/Weapon Interaction (Oyuncu-Silah Etkileşimi):** XR Interaction Toolkit kullanılarak oluşturulmuştur. `AutomaticFire` ve `SilahScript` gibi sınıflar doğrudan `XRGrabInteractable` bileşenlerine dinleyiciler (listeners) ekleyerek input almaktadır.
3. **Enemy System (Düşman Sistemi):** Oldukça temel bir yapıdır. Sadece vurulma (damage alma) üzerine kurulu `HedefScript` mevcuttur.

## Sorumluluklar ve Tasarım Şablonları (Design Patterns)
- **Manager Sınıfları:** Ortada belirgin bir GameManager, GameManager Singleton'ı veya State Machine görünmemektedir. Level inşası bir MonoBehaviour (`MapGenerator`) üzerinden, `Start()` fonksiyonu ile yapılmaktadır.
- **Dependency Injection / Interface:** Herhangi bir DI framework veya Interface / Abstract class soyutlaması bulunamamıştır.
- **Event Sistemleri:** Silah ateşlemesi Unity'nin XR Toolkit event sistemini (`activated`, `deactivated`, vb.) kullanmaktadır. Ancak genel oyun döngüsü için (oyun başladı, düşman öldü vs.) bir event sistemi yoktur.

## Sistemler Arasındaki Bağ (Coupling)
Script'ler nispeten birbirinden bağımsız (decoupled) çalışmaktadır. 
- Silahlar, hedefleri vurmak için Raycast kullanarak düşmanın `HedefScript`'ine fiziksel veya collider temelli ulaşmaktadır (`hit.collider.GetComponentInParent<HedefScript>()`). Bu gevşek bir bağlılıktır ancak hiyerarşik yapıya sıkı sıkıya bağlıdır.
- `MapGenerator` prefab bağımlıdır, referansları Inspector üzerinden (SerializeField public değişkenler ile) alır.

## Scene ve Hierarchy Yapısı
- **Scenes:** `SampleScene`, `BasicScene`, `Ikinciscene` gibi sahneler mevcuttur.
- Scene yükleme (Additive scenes) veya geçiş mimarisi için belirgin bir manager tespit edilememiştir. Persistent objects (DontDestroyOnLoad) kullanımı görülmemiştir.

## AI Mimarisi
AI mimarisi (Behavior Tree, State Machine, NavMeshAgent vs.) tespit edilememiştir. Düşman objeleri sadece vurulabilir statik/pasif nesnelerdir.

## Görüntü İşleme Pipeline
Unity runtime içerisinde aktif bir yapay zeka/bilgisayarlı görü çıkarımı (inference) bulunmamaktadır. Akış şu şekildedir:
`Input Image (Offline)` -> `Segmentation (Offline)` -> `Color-Coded Image imported to Unity` -> `MapGenerator reads pixels` -> `Instantiate Prefabs`.
