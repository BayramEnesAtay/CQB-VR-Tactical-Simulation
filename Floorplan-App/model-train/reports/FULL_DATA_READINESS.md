# Tam veri durumu

Kullanıcının Colab çıktısında paket restore ve dosya doğrulamaları tamamlandı.
Manifest SHA-256:
`d83b7aadc4fda4e1d24b813057d0fedde6fde76b8da91d94ae522c8dfd242d9b`

- Düzenlenmiş ayrım: 4195 eğitim, 400 doğrulama, 400 test.
- Tam taramada bulunan beş eğitim kopyası dışlandı; held-out örnekler korundu.
- Eğitim piksel dağılımı: Background %42.102, Wall %9.150; ikonlarda Empty
  %93.601, Window %1.483, Door %0.677, Chimney %0.008 (gösterimde yuvarlanmış).
- Reçete ağırlıkları bu yuvarlanmış yüzdelerden değil paket audit'indeki gerçek
  train pixel sayılarından üretilecek.
- İki modelin 8 örnek / 2 epoch GPU smoke çalışması ve kayıt yükleme kontrolleri
  kullanıcı tarafından tamamlandı. Bu sonuçlar doğruluk karşılaştırması değildir.
- Ortak bounded inverse-square-root ağırlıklı CE, 512 girdi ve veri kimliği
  korumaları eklendi. Tam eğitim bugün başlatılmadı.
- Yeni Colab başlatıcısında eğitim açıkça etkinleştirilene kadar kapalıdır.

Yarın: GPU oturumunda restore, CPU preflight, kısa GPU probe ve ilk tam epoch.
GPU belleği, mixed precision davranışı ve gerçek epoch süresi bu noktada
doğrulanacak; bugün için bunlara başarı garantisi verilmez.
