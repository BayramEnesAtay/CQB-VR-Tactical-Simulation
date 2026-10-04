# System Map & Data Flow

Projede yer alan bileşenler ve birbirleriyle olan ilişkileri aşağıdaki gibidir:

## Görsel İlişki (Mermaid Diagram)

```mermaid
graph TD
    %% Offline Data Flow
    subgraph Data Input / Generation
        A(2D Kroki / Sketch) -->|Offline AI / CV| B(Color-Coded Image)
        B -->|Import| C[Texture2D katKrokileri]
    end

    %% Unity Architecture
    subgraph Unity Environment
        C -->|Reads Pixels| D(MapGenerator.cs)
        D -->|Instantiates| E[Zemin Prefab]
        D -->|Instantiates| F[Duvar Prefab]
        D -->|Instantiates| G[Merdiven Prefab]
        D -->|Instantiates| H[Dusman Prefab / HedefScript]
        D -->|Instantiates| I[Esya Prefablar]
    end

    %% Gameplay Systems
    subgraph Gameplay Loop
        J(XR Controller Input) -->|Trigger Button| K(AutomaticFire.cs / SilahScript.cs)
        K -->|Instantiate| L(YeniMermi.cs - Optional/Visual)
        K -->|Physics.Raycast| H
        H -->|Destroy / Change Color| M[Enemy Eliminated]
    end
```

## Veri Akışı Detayları

1. **Map Generation Akışı:**
   Görüntü (`katKrokileri`) $\rightarrow$ `MapGenerator` $\rightarrow$ Pikseller okunarak $X$ ve $Z$ koordinatlarına dönüştürülür $\rightarrow$ Uygun prefab, $X$, $Z$ ve $Kat \times KatYuksekligi$ koordinatlarında Instatiate edilir. (Örn: Siyah renkli pikseller Duvara dönüşür).
   
2. **Silah Ateşleme Akışı:**
   `XR Controller Trigger Input` $\rightarrow$ `AutomaticFire.Update` içerisinde input denetlenir $\rightarrow$ `Shoot()` metodu çağrılır $\rightarrow$ Görsel amaçlı mermi Instantiate edilir $\rightarrow$ Hedefe doğru `Raycast` yollanır $\rightarrow$ `Dusman` layer'ına sahip bir obje vurulursa `HedefScript.Vuruldu()` tetiklenir.

## Sıkı (Tightly) ve Gevşek (Loosely) Bağlı Sistemler
- Silahın hedefe hasar vermesi **gevşek bağlıdır**, hedef objesinde belirli bir component (`HedefScript`) arar. 
- MapGenerator'ın prefablara olan bağlılığı **sıkı bağlıdır**, eğer prefab referansları Inspector üzerinden verilmezse harita düzgün çalışmaz.
