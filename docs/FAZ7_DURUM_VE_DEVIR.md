# Rehine kurtarma — Faz 7 durum ve devir notu

**Kaldığımız yer:** Faz 7E yürüyerek tahliye editör testi geçti. [Dinamik kroki ve ev yenileme](DINAMIK_KROKI_PLANI.md) aynı sahnede çalışıyor. Sıradaki aşama Faz 8. Fiziksel Quest 2 kabulü açık. APK üretimi ertelendi.

Dal `dev/hostage-rescue` · Sahne `Assets/_Project/Scenes/RescueEquipment.unity` · Unity 6000.3.11f1

## Tamamlanan çalışmalar

| Aşama | Sonuç |
| --- | --- |
| 1–3.1 | Ev ve çevre, ekipman istasyonu, XR avatar, 11 kapı, rehine takip/bekle komutları ve tahliye bölgesi hazır. |
| 4A–4C | NPC görüş, işitme, hafıza, devriye, çatışma ve etkisizleşme davranışları editörde doğrulandı. |
| 4D | NPC dokuları bağlandı. İzole silahlı karakterin çizim çağrısı 5’ten 2’ye indi. Quest 2 performans kabulü bekliyor. |
| 5A–5E | Görev başlatma, bölgesel yaralanmalar, görev sonuçları, olay kaydı, puanlama, VR raporu ve yeniden başlatma editör testlerinden geçti. |
| 6 | İlk plandaki düşman AI çalışması Faz 4’e taşındı. [Numaralandırma geçmişi](REHINE_KURTARMA_DEVIR.md#faz-6-neden-görünmüyordu). |
| 7A–7B | Beş rehine noktası ve yedi NPC başlangıç/devriye çifti tanımlandı. Aynı numara aynı sahne koşullarında aynı yerleşimi seçiyor. |
| 7C | Tek ve iki NPC seçilen konumdan devriye hedefine gidip kendi başlangıcına döndü. Görev ve tahliye bölgesi aynı rehineyi izliyor. |
| 7D | Görev raporunda senaryo numarası ve aynı/yeni senaryo düğmeleri hazır. Editörde düğme olaylarıyla sahne yükleme doğrulandı. |
| 7E | Otomatik seçim, sahne yenileme ve örnek görev regresyonları geçti. Fiziksel oynanış doğrulaması açık. |

## Nasıl tekrar edilir?

1. RescueEquipment sahnesini açın. Ekipman istasyonundaki ScenarioLayout bileşeninde Initial Seed değerini ayarlayın. 000000 varsayılan düzeni korur.
2. 000002 ile tek NPC’nin N7 rotasını, 000001 ile iki NPC’nin N2 ve N6 rotalarını kontrol edin. Bu eşleştirmeler mevcut sahne düzeni içindir.
3. Görevi başlatıp rehineye takip komutu verin. Tahliye sonrası aynı senaryoyu tekrarlayın ve ardından yeni senaryo seçin. Süre, yaralanmalar, puan ve olay kaydı sıfırlanmalı.
4. Nokta listesini veya sahneyi değiştirirseniz senaryo numaralarının karşılıklarını yeniden doğrulayın. Geçerli kombinasyon kalmazsa varsayılan yerleşim açılır.

## Test kanıtları ve sınırlar

Unity Play Mode giriş noktası `CQB.Editor.ValidateScenarioLayout.Run`. 100 numaranın her biri iki kez seçildi. 83 farklı düzen görüldü. 17 seçimde bir, 83 seçimde iki düşman etkinleşti. Seçilen yollar, geçersiz noktaların elenmesi, varsayılan düzene dönüş ve tekrar oynatma geçti.

Tek ve iki NPC’li örneklerde gerçek NavMesh devriyesi sınandı. Tahliye tetikleyicisini doğrulamak için test rehineyi bölgeye Warp ile taşıdı. 100 ayrı tam görev oynanmadı. Yerel kayıt `Logs/7-patrol.log` dosyasındadır. Logs klasörü Git dışında tutulur.

Görev, isteğe bağlı NPC, davranış, 11 kapı ve çatışma regresyonları da geçti. Ayrıntılar [devir rehberinde](REHINE_KURTARMA_DEVIR.md) ve [Faz 4 raporunda](FAZ4_UYGULAMA_RAPORU.md).

## Sonraki çalışma sırası

- [x] **7E:** H1–H5 noktalarında kapalı kapı, açılma, takip/bekle ve yürüyerek tahliye doğrulandı. Testte oyuncu konumu simüle edildi ve NPC'ler devre dışıydı.
- [ ] **7D cihaz kontrolü:** XR kontrolcüyle iki rapor düğmesini deneyin. Dar odalarda okunabilirliği ve panelin duvar arkasında kalıp kalmadığını kontrol edin.
- [ ] **Quest 2:** APK üretimine yeniden karar verildiğinde tek ve iki NPC ile 72 Hz, 13,89 ms kare bütçesi, CPU/GPU, AI/NavMesh ve GC ölçümlerini kaydedin.
- [ ] **Faz 8:** İç mekân ayrıntıları, ses, aydınlatma ve cihaz ölçümlerine dayalı iyileştirmeler.
- [ ] **Sonraki kapsam:** Çoklu rehine için tahliye ve puanlama kuralı henüz belirlenmedi. Teslim olma davranışı, multiplayer ve mobilya algılama ayrıca planlanacak.
