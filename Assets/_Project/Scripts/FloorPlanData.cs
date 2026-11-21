using System;
using UnityEngine;

namespace FloorPlan3D
{
    // =========================================================================
    // TEMEL GEOMETRİ VE VEKTÖR YAPILARI
    // =========================================================================

    [Serializable]
    public class Vec2
    {
        public float x;
        public float z;

        public Vector3 ToVector3(float y = 0f) => new Vector3(x, y, z);
    }

    [Serializable]
    public class Bounds2
    {
        public Vec2 min;
        public Vec2 max;
        public Vec2 size;
    }

    [Serializable]
    public class Ring
    {
        public Vec2[] points;
    }

    // =========================================================================
    // ÜST BİLGİ (METADATA) VE AYARLAR
    // =========================================================================

    [Serializable]
    public class GeneratorInfo
    {
        public string app;
        public string appVersion;
        public string pipeline;
        public int checkpointEpoch;
        public float threshold;
        public string createdAt;
    }

    [Serializable]
    public class SourceInfo
    {
        public string imageName;
        public int widthPx;
        public int heightPx;
    }

    [Serializable]
    public class UnitsInfo
    {
        public string length;
        public float metersPerPixel;
        public string upAxis;
        public string handedness;
        public string planeMapping;
        public string polygonWinding;
    }

    [Serializable]
    public class SceneSettings
    {
        public float wallHeight;
        public float planScale;
        public float doorHeight;
        public float windowSillHeight;
        public float windowHeight;
        public float railingHeight;
        public string floorMaterial;
    }

    [Serializable]
    public class SceneStats
    {
        public int wallCount;
        public int railingCount;
        public int doorCount;
        public int windowCount;
        public int roomCount;
        public int fixtureCount;
        public float totalFloorArea;
    }

    [Serializable]
    public class FileRefs
    {
        public string objModel;
        public string overlayImage;
        public string sourceImage;
    }

    // =========================================================================
    // MİMARİ ELEMANLAR (DUVARLAR, AÇIKLIKLAR, ODALAR, EŞYALAR)
    // =========================================================================

    [Serializable]
    public class Wall
    {
        public string id;
        public string kind;          // "wall" veya "railing"
        public int classId;          // CubiCasa sınıf kodu (2 = Duvar, 8 = Korkuluk)
        public Vec2 start;
        public Vec2 end;
        public Vec2 center;
        public float length;         // Metre (Duvarın boyu)
        public float thickness;      // Metre (Duvarın et kalınlığı)
        public float height;         // Metre (Duvarın tavan yüksekliği)
        public float rotationY;      // Derece cinsinden Y dönüş açısı
        public Vec2[] polygon;
    }

    [Serializable]
    public class Opening
    {
        public string id;
        public string kind;          // "door" veya "window"
        public int classId;          // 2 = Kapı, 1 = Pencere
        public string hostWallId;    // Bağlı olduğu duvarın ID'si
        public Vec2 center;
        public float width;          // Kapı/Pencere genişliği
        public float depth;          // Duvar kalınlığı yönündeki derinlik
        public float rotationY;      // Duvara paralel dönüş açısı
        public float bottom;         // Zeminden yükseklik (Kapı = 0, Pencere = Denizlik)
        public float height;         // Açıklık yüksekliği
        public Vec2[] polygon;
    }

    [Serializable]
    public class Room
    {
        public string id;
        public int classId;
        public string className;     // Örn: "LivingRoom", "Kitchen", "Bath"
        public string displayName;   // Örn: "Oturma Odası", "Mutfak", "Banyo"
        public float area;           // Metrekare (m²)
        public float perimeter;      // Çevre uzunluğu (metre)
        public Vec2 center;          // Odanın ağırlık merkezi
        public Vec2[] polygon;       // Zemin dış poligonu
        public Ring[] holes;         // İç boşluklar / kolonlar
    }

    [Serializable]
    public class Fixture
    {
        public string id;
        public int classId;
        public string className;     // Örn: "Toilet", "Sink", "Closet"
        public string displayName;   // Örn: "Klozet", "Lavabo", "Dolap"
        public Vec2 center;
        public float width;
        public float depth;
        public float rotationY;
        public Vec2[] polygon;
    }

    // =========================================================================
    // ANA SAHNE KÖK VERİSİ
    // =========================================================================

    [Serializable]
    public class FloorPlanScene
    {
        public string schemaVersion;
        public GeneratorInfo generator;
        public SourceInfo source;
        public UnitsInfo units;
        public SceneSettings settings;
        public Bounds2 bounds;
        public SceneStats stats;
        public Wall[] walls;
        public Opening[] openings;
        public Room[] rooms;
        public Fixture[] fixtures;
        public FileRefs files;
        public string[] warnings;
    }
}
