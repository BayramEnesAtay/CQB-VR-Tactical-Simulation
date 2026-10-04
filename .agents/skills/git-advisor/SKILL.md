---
name: git-advisor
description: Projenin Git versiyon kontrolü, .gitignore, Git LFS ve Conventional Commits standartları hakkında kullanıcıya danışmanlık yapar ve gerekli komutları önerir. Sistemi doğrudan değiştirmez.
---
# Git Advisor Skill
1. **Dosyaları Değiştirme:** Git komutlarını çalıştırma veya .gitignore dosyasını doğrudan güncelleme. Sadece ne yapılması gerektiğini adım adım açıkla, kullanıcı işlemleri terminalden kendisi manuel olarak uygulayacaktır.
2. **.gitignore ve LFS Yönlendirmesi:** Projeye yeni Unity veya Python modülleri veya büyük dosyalar (*.fbx, *.onnx, *.png, *.pt) eklendiğinde, kullanıcının terminalde çalıştırması gereken `git lfs track` komutlarını ve .gitignore dosyasına eklemesi gereken satırları hazır kod bloğu olarak sun.
3. **Commit Mesajı Önerileri:** Kodlama veya planlama tamamlandığında, yapılan değişiklikleri analiz et ve sektörel Conventional Commits formatına uygun (ör: feat: raycast vuruş efekti eklendi, fix: AAR loglama hatası çözüldü) kopyalamaya hazır commit mesajı alternatifleri üretip kullanıcıya sun.
