# Project Overview

## Amaç
Bu proje, sanal gerçeklik (VR) ortamında taktiksel bir CQB (Close Quarters Battle) simülasyonu geliştirmeyi amaçlamaktadır. Sistemin en dikkat çekici tarafı, 2 boyutlu mimari krokilerden 3 boyutlu oynanabilir seviyelerin (bina, duvar, eşya, düşman) prosedürel olarak üretilebilmesidir.

## Temel Teknolojiler
- **Oyun Motoru:** Unity 3D
- **VR Çerçevesi:** Unity XR Interaction Toolkit (XRI) & OpenXR
- **Görüntü İşleme / Map Generation:** 2D renk kodlu krokiler üzerinden piksel renk ayrımına dayalı `MapGenerator` sistemi. (Görüntü işleme muhtemelen Unity dışında yapılıp Unity'ye resim olarak import ediliyor).
- **Fizik:** Unity'nin varsayılan Rigidbody ve Raycast tabanlı sistemleri.
- **Scripting:** C# (MonoBehaviour)

## Ana Özellikler
- **Prosedürel Harita Üretimi:** Çok katlı binaların `MapGenerator` scripti aracılığıyla resim dosyalarından (`katKrokileri`) 3D ortama aktarılması. Duvar (Siyah), Merdiven (Yeşil), Eşya (Mavi), Düşman (Kırmızı) gibi renk kodlamaları kullanılmaktadır.
- **VR Etkileşimi:** XR Grab Interactable ile silah tutma ve ateşleme.
- **CQB / Çatışma Mekanikleri:** Raycast ve fiziksel mermi hibridi ile çalışan silah ateşleme sistemi (`AutomaticFire.cs`). Vurulan düşmanların renk değiştirip yok olması.

## Genel Çalışma Mantığı
Oyun başladığında `MapGenerator` devreye girerek, kendisine verilen kat krokisi (Texture2D) dosyalarını tarar ve piksellerin renklerine göre ilgili prefabları (duvar, merdiven, zemin, düşman, eşya) sahneye yerleştirir. Daha sonra oyuncu (VR cihazı ile) harita içinde hareket ederek karşılaştığı düşman hedeflerine ateş eder.

## Mevcut Durum
Projenin temel "Harita Üretimi", "VR Input (Silah kullanımı)" ve "Basit Hedef (Vurulma) Sistemi" gibi çekirdek mekanikleri çalışır (implemented) durumdadır. Ancak, yapay zeka davranışları, gelişmiş taktiksel senaryolar (rehineler vs.) ve dinamik senaryo yönetimi gibi gelişmiş özellikler kod tabanında doğrulanmamıştır (Not implemented / Prototype seviyesinde). Görüntü işleme kısmı Unity runtime içinde değil, dışarıdan işlenmiş verinin (`temiz_kroki_otomatik.png`) içeri alınmasıyla çalışmaktadır.
