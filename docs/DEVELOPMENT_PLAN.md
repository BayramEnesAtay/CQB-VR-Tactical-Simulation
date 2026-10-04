# Development Plan Options

Bu doküman, projede herhangi bir kod değişikliği yapılmadan önce hazırlanmış olup, nihai yol haritasını dikte etmez. Sadece farklı geliştirme seçeneklerini kategorize ederek bir karar tabanı (baseline) sunar.

## Kategori A — Core / Mevcut Sistemin Doğal Devamı
*Bunlar, mevcut mimarinin üzerine doğrudan inşa edilebilecek en öncelikli, riski düşük teknik gereksinimlerdir.*

1. **Object Pooling Entegrasyonu:**
   Sürekli Instantiate/Destroy olan silah mermileri ve muhtemelen gelecekte düşmanlar için pooling yapısı kurulmalıdır.
2. **Mesh Combine / Map Performans İyileştirmesi:**
   `MapGenerator` ile oluşturulan yüzlerce ufak duvar bloğunun, harita inşası bitince tek bir statik Mesh altında birleştirilmesi.
3. **Merkezi Oyun Yöneticisi (GameManager):**
   Oyuncunun oyuna başlaması, ölmesi, tüm hedefleri temizlemesi (Clear) gibi durumları takip edecek bir `GameStateManager` eklenmesi.

## Kategori B — Plausible / Kapsamı Kesin Olmayan (Mantıklı Eklemeler)
*Bu özellikler oyunun kalitesini çok artıracak ancak efor ve tasarım kararı gerektiren özelliklerdir.*

1. **Runtime NavMesh & Düşman Yapay Zekası:**
   Harita çalışma zamanında (prosedürel) oluştuğu için düşmanlar hareket edemez. Prosedürel üretim bittikten sonra haritaya `NavMeshSurface` aracılığıyla runtime navmesh örülmesi ve basit AI ajanları (devriye, oyuncuyu görünce saldırma) yazılması.
2. **Dynamic UI ve Skor Sistemi:**
   Vurulan hedeflerin, süre tabanlı skorların XR bileğinde (Watch UI) veya havada (Canvas) oyuncuya gösterilmesi.
3. **Refactor: XR Input System:**
   Silah scriptindeki karmaşık / hacky input çözümünün, stabil ve modern XR Interaction Toolkit (Action-based) yapısına çekilmesi.

## Kategori C — Large / Opsiyonel Büyük Değişiklikler
*Bunlar mimaride çok büyük değişiklik veya ciddi efor gerektirir.*

1. **Entegre Görüntü İşleme Pipeline (Python -> Unity runtime):**
   Offline çalışan kroki okuma yapay zekasının Unity içine gömülmesi. (Örn: ONNX, Unity Barracuda veya Local Python Server üzerinden canlı haberleşme).
2. **Gelişmiş Senaryolar (Rehine, Rules of Engagement):**
   Vurulmaması gereken dost/sivil NPC'ler, rehineler, hedef tanıma algoritmaları ve senaryo/görev yaratma araçları (ScenarioEditor).
3. **Multiplayer / Co-Op Desteği:**
   Bu oyunun networking mimarisi hiç olmadığı için eklenecek bir co-op sistemi tüm objelerin (düşman, silah, oyuncu) senkronize edilmesini (Mirror veya Netcode) gerektirecektir.

## Kategori D — Çıkarılabilecek (Scope Dışı Kalabilecek) Rapor Özellikleri
*Projenin ilk planlarında (raporda) olup da mevcut sürede veya mevcut kapsamda geliştirilmesi elzem olmayan özellikler.*

- Silah tutukluk mekaniği (Weapon Maintenance)
- Çok gelişmiş ve dallanan senaryo yapıları
- Giyilebilir sensör donanımlarının entegrasyonu (Eğer raporda fiziksel haptic yeleklerden vs. bahsediliyorsa).

---

## Önerilen Sonraki Adım
Karar verici (Müşteri/Kullanıcı) olarak öncelikle "A Kategorisini" temel bir gereksinim olarak onaylayıp onaylamadığınıza karar vermeniz; ardından "B Kategorisi"nden hangilerinin projenin *Minimum Viable Product (MVP)* veya *Final Sürüm* kapsamına gireceğini seçmeniz önerilir.
