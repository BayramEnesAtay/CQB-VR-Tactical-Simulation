# Tactical AI Behavior Rules
- **PDA Architecture:** AI sistemlerini daima Perception (Algılama), Decision (Karar Verme - Behavior Tree) ve Action (Eylem) olarak 3 farklı katmanda yaz.
- **Navigation:** Düşman hareketleri Unity NavMesh sistemine dayanmalıdır. Odadan odaya geçişlerde (CQB) dinamik engelleri hesaba kat.
- **No Hardcoding:** Düşman reaksiyon süreleri, görüş açıları (FOV) ve mermi hasarları gibi değişkenleri kod içine gömme, ScriptableObject veya Inspector üzerinden ayarlanabilir yap.
