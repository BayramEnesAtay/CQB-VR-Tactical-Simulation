# Unity & VR Engineering Rules
- **Performance:** Meta Quest 2 hedef platform olduğu için performansa kritik önem ver. Yeni nesne üretmek (Instantiate) yerine Object Pooling kullan.
- **Update Loop:** `Update()`, `FixedUpdate()` ve `LateUpdate()` metodlarını sadece zorunlu durumlarda kullan. Olay güdümlü (Action/Delegate/UnityEvent) yapıları tercih et.
- **Graphics:** URP (Universal Render Pipeline) standartlarına bağlı kal. Gölgeler, shader'lar ve materyaller mobil VR limitlerine uygun olmalı.
- **VR Interactions:** Etkileşimler için Unity XR Interaction Toolkit (XRI) mimarisini kullan, kendi tekerleğini yeniden icat etme.
