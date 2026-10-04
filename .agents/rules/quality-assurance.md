# Quality Assurance & Version Compatibility

- **Self-Correction & Rule Check:** Herhangi bir kod yazmadan veya `/plan` sunmadan önce yazdığın çözümün `AGENTS.md` ve `.agents/rules/` altındaki tüm kısıtlamalara tam uyduğundan emin ol. Kodunda mimariyi bozan bir durum varsa kendi kendini düzelt.
- **Version Compatibility:** Projede Meta Quest 2 hedef alınmaktadır. VR etkileşimleri için kesinlikle XR Interaction Toolkit (XRI 3.0.0) standartlarına uygun, güncel API'leri kullan. Eski (deprecated) Unity XR kütüphanelerini veya SteamVR kodlarını kullanma.
- **Error Prevention (No Hallucination):** Emin olmadığın, var olmayan veya Unity'nin mevcut sürümünden kaldırılmış C# metodlarını uydurma. Null Reference hatalarını önlemek için bileşen atamalarında `[RequireComponent]` ve `[SerializeField]` gibi güvenlik önlemlerini standart olarak kullan.
- **Compilation Guarantee:** Ürettiğin kodun projenin geri kalanını bozmayacak şekilde, derlenebilir (compilable) ve hatasız olduğundan emin ol.
