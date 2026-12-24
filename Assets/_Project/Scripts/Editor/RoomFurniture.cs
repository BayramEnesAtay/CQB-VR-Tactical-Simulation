using System;

namespace CQB.Editor
{
    internal static class RoomFurniture
    {
        private static readonly string[][] Fallback =
        {
            new[] { "TV", "Rug" },
            new[] { "Bookshelf", "Rug" },
            new[] { "Bedroom", "Rug" },
            new[] { "Bookshelf", "TV" }
        };

        public static string[] Select(string roomClass, string displayName, float area, int roomIndex)
        {
            if (!(area >= 2.5f)) return Array.Empty<string>();
            string key = $"{roomClass} {displayName}".Replace('İ', 'i').Replace('I', 'i').Replace('ı', 'i').ToLowerInvariant();
            if (Has(key, "hall", "corridor", "foyer", "entry", "passage", "stair", "balcon", "koridor", "hol", "antre", "giri", "merdiven", "balkon"))
                return Array.Empty<string>();
            if (Has(key, "bed", "sleep", "yatak", "cocuk", "çocuk", "genc", "genç", "master"))
                return Pick(area >= 8f, "Bedroom", (roomIndex & 1) == 0 ? "Rug" : "Bookshelf");
            if (Has(key, "living", "lounge", "salon", "oturma"))
                return Pick(area >= 8f, "TV", "Rug");
            if (Has(key, "kitchen", "mutfak"))
                return Pick(area >= 5f, "Fridge", "Stove");
            if (Has(key, "bath", "toilet", "wc", "restroom", "banyo", "tuvalet", "dus", "duş"))
                return Pick(area >= 3.5f, "Toilet", "Basin");
            if (Has(key, "study", "office", "library", "cali", "çali", "ofis", "kutuphane", "kütüphane"))
                return Pick(area >= 7f, "Bookshelf", "Rug");
            if (Has(key, "dining", "yemek"))
                return Pick(area >= 8f, "Rug", "Bookshelf");

            string[] pair = Fallback[((roomIndex + (int)Math.Min(area, 999f)) & 0x7FFFFFFF) % Fallback.Length];
            return Pick(area >= 7f, pair[0], pair[1]);
        }

        private static string[] Pick(bool two, string a, string b) => two ? new[] { a, b } : new[] { a };

        private static bool Has(string text, params string[] terms)
        {
            for (int i = 0; i < terms.Length; i++)
                if (text.Contains(terms[i])) return true;
            return false;
        }
    }
}
