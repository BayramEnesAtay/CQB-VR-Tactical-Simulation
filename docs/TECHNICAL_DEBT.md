# Technical Debt & Risks

Bu doküman, projede gelecekteki geliştirmeleri veya mevcut performansı olumsuz etkileyebilecek teknik borçları, sorunları ve riskleri içerir.

## Mimari Eksiklikler
1. **GameManager / StateManager Eksikliği:**
   Oyunun başlangıcını, bitişini, oyuncunun ölmesini veya skor durumunu yöneten hiçbir merkezi veya olay tabanlı (event-driven) yönetici bulunmamaktadır. Seviye genişledikçe durum yönetimi (state management) çok zorlaşacaktır.

2. **Görüntü İşleme Pipeline Kopukluğu:**
   Unity içerisine doğrudan entegre bir AI/ML pipeline bulunmamaktadır. Resimler dışarıdan statik olarak okunmaktadır (`Texture2D`). Gelecekte uygulamanın içinde dinamik harita analizi veya kullanıcıdan anlık bir sketch alıp oyuna yansıtma istenirse, bu durum mimaride çok ciddi refactor gerektirecektir.

## Kod Seviyesindeki Riskler (Coupling / Hardcoding)
1. **Piksel Başına Düşman Ekleme:**
   `MapGenerator` içindeki `string key = $"{x / dusmanBlokBoyutu}_{z / dusmanBlokBoyutu}_{kat}";` mantığı ile HashSet kullanılarak düşman atanması geçici ve kırılgan (hacky) bir yaklaşımdır. Algoritma geniş çaplı haritalarda ölçeklenebilirlik sorunu yaşayabilir.

2. **Düşman Davranışı (AI Yokluğu):**
   Düşmanların mevcut durumu sadece statik olarak durmak ve hasar almaktır (`HedefScript`). Dinamik NavMesh, Pathfinding veya hedef arama algoritması yoktur. Düşmanların hareket ettirilmesi planlandığında, prosedürel üretilen zemin için dinamik `NavMeshSurface` (Runtime NavMesh Generation) entegre edilmesi zorunlu olacaktır.

3. **Input Çakışmaları ve Yedekleme (Hack):**
   `AutomaticFire.cs` içinde hem XR Event yolları hem de direkt input okuma (`InputDevices.GetDevicesAtXRNode`) bir arada kullanılmış. Bu, kod tekrarına ve input sisteminin "hangisi çalışırsa" mantığına bırakılmasına (yedekleme mantığına) sebep olmuştur. Input Action System'a (yeni giriş sistemi) tam anlamıyla veya stabil bir geçiş yapılmamış gibi görünmektedir.

4. **Magic Numbers (Hard-Coded Değerler):**
   MapGenerator içerisindeki renk doğrulama işlemleri (örneğin `r > 0.75f && g > 0.75f && b > 0.75f`) hard-coded değerlere sahiptir. Bu da farklı ışıkta veya formattaki kroki okumalarının tamamen bozulmasına sebep olabilir. Threshold değişkeni (`koyulukSiniri`) kullanılmış olsa da RGB renk toleransı çok kırılgandır.

## Performans Riskleri
1. **Prefab Instantiation (Pooling Eksikliği):**
   `MapGenerator`, çok büyük görseller için binlerce duvar (`wallPrefab`) parçasını tek tek `Instantiate` etmektedir. Ayrıca silah ateşlendiğinde sürekli mermi Instantiate/Destroy edilmektedir (Object Pooling kullanılmamıştır). Bu durum ileride ciddi Frame Drop ve Garbage Collection (Bellek sızıntısı ve atık temizleme) problemlerine yol açacaktır.

2. **Batching:**
   Onlarca ayrı duvar objesi oluşması yerine bunların tek bir mesh altında toplanması (Mesh Combine) uygulanmamıştır. Her biri için ayrı rendering maliyeti vardır.
