# Current Implementation State

Bu dosya projenin **`dev/hostage-rescue`** dalındaki güncel ve doğrulanmış durumunu özetler. (Son güncelleme: Faz 9.7 — Dost Ateşi, 5 Yönlü Ölüm Animasyonları, VR Koşma, 1–4 Oyunculu Co-op).

## Genel Özet

Proje artık erken prototip aşamasından çıkmış; **`RescueEquipment.unity`** (Rehine Kurtarma — tek oyunculu ve 1–4 oyunculu Co-op) ile **`TirShootingRange_Scene.unity`** (Atış Poligonu) sahnelerini içeren, Unity `6000.3.11f1` / URP / OpenXR / XRI `3.3.1` / NGO `2.14.0` tabanlı çalışır bir taktiksel VR simülasyonudur.

| Alan / Özellik | Kod / Varlık Kanıtı | Güncel Durum | Notlar |
| --- | --- | --- | --- |
| **VR Başlık, Kontrolcü & Avatar** | OpenXR, XRI `3.3.1`, `VRAvatarController`, `VRPlayerAvatar.controller`, `player-run.anim` | Editörde Tamamlandı | Baş yüksekliğinden çömelme IK, el IK ve yürüyüş animasyonu; Quest 2 saha testi açık. |
| **VR Koşma + Koşu Animasyonu** | `VRSprintController.cs`, `PlayerSprintSetup.cs`, `Health.LegSpeedMultiplier` | Editörde Tamamlandı | `Left Thumbstick Click` (Editörde `Left Shift`); `RescueEquipment`, `TirShootingRange_Scene` ve `SampleScene` sahnelerine bağlı. Çift bacak yaralıyken koşma engellenir. |
| **2B→3B Harita Üretimi** | `FloorPlanGenerator.cs`, `RescueGarden.json`, `RescueHouseBuilder` | Tamamlandı (Offline CV) | Görüntü işleme / model çıkarımı Unity dışında (offline) kalır; Unity yalnızca JSON çıktısını okur. |
| **Rehine Kurtarma & Navigasyon (Faz 3)** | `HostagePerception`, `HostageDecision`, `HostagePoseController`, `HostageNavigation`, `RescueZone` | Editörde Tamamlandı | NavMesh (11 etkileşimli kapı, stationary carving), diz çökme/korku/takip/bekleme/tahliye döngüsü. |
| **Taktiksel Düşman AI (Faz 4A–4D)** | `SceneTargetProvider`, `EnemyPerception`, `EnemyBlackboard`, `EnemyDecision`, `EnemyScenarioActor`, `EnemyNavigation`, `EnemyCombat`, `EnemyAnimation` | Editörde Tamamlandı | Algılama/Karar/Eylem izole; devriye, gözlem, araştırma, korunma, oyun içi çatışma, 0 B kararlı durum GC. |
| **Hasar, Yaralanma & Ölüm Animasyonları** | `Health.cs`, `WeaponProjectileFlight.cs`, `DeathAnimationSetup.cs`, 5 Mixamo Humanoid `.anim` (`CombatDefeated`, `DeathFromBack`, `DeathFromRight`, `DeathHeadshotFront`, `DeathHeadshotBack`) | Editörde Tamamlandı | Vuruş yönü ve bölgeye göre (Ön/Arka/Sağ/Kafadan Ön-Arka) ölüm animasyonu uzak oyuncular, düşman NPC'ler ve rehinede çalışır. |
| **Görev Yönetimi, Puanlama & Dost Ateşi (Faz 5 + 9C + 9.7)** | `MissionController.cs`, `MissionReport.cs`, `MissionReportPanel.cs` | Editörde Tamamlandı | Başarılı tahliye `600`, yaralanmamış rehine `300`, yaralanmamış takım `100` (maks `1000`). Düşen takım üyesi cezası `-150`, dost ateşi cezası `-100/isabet`. Tüm takım düştüğünde `PlayerLost` (`0` puan). |
| **Senaryo Çeşitliliği (Faz 7)** | `ScenarioLayout.cs` (`0–999999` seed) | Editörde Tamamlandı | Tekrarlanabilir yerleşim, 1 veya 2 düşman, rapordan aynı/yeni senaryo yeniden yükleme. |
| **Görsel Kalite & Ses (Faz 8A–8D)** | `RescueDoorAudio`, `RescueFootstepAudio`, `RescueRoomAmbience`, `RescueAmbienceProfile.asset` | Editörde Tamamlandı | 11 kapı 3B sesi, 4/4 aktör ayak sesi, iç/dış ortam geçişi (`outdoorVolume = 0.07` ile dengelendi). |
| **1–4 Oyunculu Co-op (Faz 9A–9D, 9.5–9.8)** | `RescueSessionManager`, `RescueCoopPlayer`, `RemoteCoopAvatarDriver`, `RemotePlayerProxy`, `RescueWorldSync`, `RescueCombatSync`, `RescueNpcSync`, `CoopDownedHud`, `RescueCoopLobbyPanel`, `WeaponArsenalSetup` | Editörde Tamamlandı (9A–9B canlı Relay doğrulandı) | NGO `2.14.0` + Relay/Sessions + LAN yedek, rigged SWAT uzak avatar, elde `M1911`/`AK74`/`M4_8`/`Uzi` görselleri + uzak şarjör animasyonu (`Mag`/`Magazin`), `HandTrackingMask`, `DeathVariant` + düşen oyuncu HUD'u, `3.60 m` büyütülmüş ekipman masası (`2 AK74 + 2 M4_8 + 2 Uzi + 4 M1911 = 10 silah`), araçla sıfır çakışma. Toplam `5` `NetworkObject` (bütçe ≤ 25). |
| **Atış Poligonu (`TirShootingRange_Scene`)** | `TrainingSessionController`, `TrainingSessionData`, `TrainingSessionPanel`, `RailTargetMover`, `BoothTargetManager`, `BoothTargetControlPanel`, `WeaponArsenalSetup` | Editörde Tamamlandı | Ray hedef mesafe kontrolü, atış/isabet/tepki süresi metrikleri ve duvar ızgarasında `AK74 + 2× M1911 + M4_8 + Uzi` (`TrainingShotReporter` bağlı). |
| **Mobilya Algılama (Faz 10)** | — | **İptal Edildi** | Proje kapsamından çıkarıldı. |
| **Silah Bakımı / Tutukluk** | Kod kanıtı yok | Kapsam Dışı | Planlanmıyor. |

## Açık Kalan Tek Doğrulama Adımı
- **Canlı MPPM (2–4 oyuncu) ve Fiziksel Meta Quest 2 APK Kabulü:** Tüm otomatik Editör / Play Mode testleri (`ValidateCoopMultiplayer` **83/83** + 10 tek oyunculu regresyon) sıfır hatayla geçmiştir. Kalan tek adım, `RescueQuestBuild` (`forceInternetPermission = true` dahil) ile APK üretimi ve gerçek Quest 2 başlıklarında 72 Hz performans, Relay bağlantısı ve saha kabul testidir.

Detaylı ağ mimarisi ve doğrulama günlükleri için [NETWORKING.md](NETWORKING.md), geliştirici devir rehberi için [REHINE_KURTARMA_DEVIR.md](REHINE_KURTARMA_DEVIR.md) belgelerine bakın.
