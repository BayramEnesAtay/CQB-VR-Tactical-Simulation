using System;
using System.IO;
using System.Linq;
using CQB.Training;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using Object = UnityEngine.Object;

namespace CQB.Editor
{
    public static class WeaponArsenalSetup
    {
        public const string M4SourcePrefabPath = "Assets/ThirdParty/Low Poly Weapons VOL.1/Prefabs/M4_8.prefab";
        public const string UziSourcePrefabPath = "Assets/ThirdParty/Low Poly Weapons VOL.1/Prefabs/Uzi.prefab";
        public const string M4PrefabPath = "Assets/_Project/Prefabs/M4_8.prefab";
        public const string UziPrefabPath = "Assets/_Project/Prefabs/Uzi.prefab";
        public const string ShootingRangeScenePath = "Assets/_Project/Scenes/TirShootingRange_Scene.unity";

        const string RifleAudioPath = "Assets/_Project/Voice/Sound_Ideas,_AK-47_Single_Shot_01_-_Single_shot_from_an_AK-47_assault_rifle.mp3";
        const string SmgAudioPath = "Assets/_Project/Voice/freesound_community-9mm-pistol-shot-6349.mp3";
        const string BulletPrefabGuid = "ff66c61827f55b940be95703159f1bd6";

        [MenuItem("Tools/CQB VR/M4 ve Uzi silahlarını hazırla")]
        public static void Build()
        {
            GameObject m4Prefab = BuildWeaponPrefab(
                M4SourcePrefabPath,
                M4PrefabPath,
                "M4_8",
                RifleAudioPath,
                pitch: 1.12f,
                fireRate: 0.09f,
                range: 100f,
                bulletSpeed: 65f,
                magazineCapacity: 30,
                reloadSeconds: 2.4f,
                addSecondaryGrip: true,
                gripOffsetFromTrigger: new Vector3(0f, -0.065f, 0.035f));

            GameObject uziPrefab = BuildWeaponPrefab(
                UziSourcePrefabPath,
                UziPrefabPath,
                "Uzi",
                SmgAudioPath,
                pitch: 1.18f,
                fireRate: 0.075f,
                range: 65f,
                bulletSpeed: 55f,
                magazineCapacity: 32,
                reloadSeconds: 2.1f,
                addSecondaryGrip: false,
                gripOffsetFromTrigger: new Vector3(0f, -0.065f, 0.025f));

            PlaceWeaponsOnShootingRangeRack(m4Prefab, uziPrefab);
            AssetDatabase.SaveAssets();
            Debug.Log("WEAPON ARSENAL SETUP PASS: M4_8 + Uzi prefabs created and placed on TirShootingRange rear wall rack");
        }

        static GameObject BuildWeaponPrefab(
            string sourcePath,
            string outputPath,
            string weaponName,
            string audioPath,
            float pitch,
            float fireRate,
            float range,
            float bulletSpeed,
            int magazineCapacity,
            float reloadSeconds,
            bool addSecondaryGrip,
            Vector3 gripOffsetFromTrigger)
        {
            GameObject source = AssetDatabase.LoadAssetAtPath<GameObject>(sourcePath);
            if (source == null) throw new InvalidOperationException($"Missing source weapon prefab: {sourcePath}");

            AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>(audioPath);
            string bulletPath = AssetDatabase.GUIDToAssetPath(BulletPrefabGuid);
            GameObject bulletPrefab = !string.IsNullOrEmpty(bulletPath)
                ? AssetDatabase.LoadAssetAtPath<GameObject>(bulletPath)
                : null;

            string dir = Path.GetDirectoryName(Path.GetFullPath(outputPath));
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);

            GameObject root = (GameObject)PrefabUtility.InstantiatePrefab(source);
            try
            {
                root.name = weaponName;
                root.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                root.transform.localScale = Vector3.one;

                Bounds localBounds = ComputeCombinedLocalBounds(root.transform);

                Transform trigger = FindDeepChild(root.transform, "Trigger");
                Transform sight = FindDeepChild(root.transform, "Sight");
                Vector3 triggerPos = trigger != null ? root.transform.InverseTransformPoint(trigger.position) : new Vector3(0f, localBounds.center.y, localBounds.center.z + 0.06f);
                Vector3 sightPos = sight != null ? root.transform.InverseTransformPoint(sight.position) : new Vector3(0f, localBounds.max.y, localBounds.min.z);

                Rigidbody rb = GetOrAdd<Rigidbody>(root);
                rb.mass = 1f;
                rb.useGravity = true;
                rb.isKinematic = false;

                BoxCollider box = GetOrAdd<BoxCollider>(root);
                box.center = localBounds.center;
                box.size = new Vector3(
                    Mathf.Max(0.03f, localBounds.size.x),
                    Mathf.Max(0.06f, localBounds.size.y),
                    Mathf.Max(0.15f, localBounds.size.z));

                // Preserve Mag / Magazin children verbatim so WeaponMagazine reload animation works.
                Transform primaryGrip = EnsureChild(root.transform, "TutmaNoktasi");
                primaryGrip.localPosition = new Vector3(0f, triggerPos.y + gripOffsetFromTrigger.y, triggerPos.z + gripOffsetFromTrigger.z);
                primaryGrip.localRotation = Quaternion.Euler(0f, 180f, 0f);

                Transform secondaryGrip = null;
                if (addSecondaryGrip)
                {
                    secondaryGrip = EnsureChild(root.transform, "TutmaNoktasi2");
                    secondaryGrip.localPosition = new Vector3(0f, localBounds.center.y - 0.02f, localBounds.min.z * 0.45f);
                    secondaryGrip.localRotation = Quaternion.Euler(0f, 180f, 0f);
                }

                Transform muzzle = EnsureChild(root.transform, "NamluUcu");
                float muzzleY = sight != null ? (sightPos.y - 0.048f) : (localBounds.max.y - 0.042f);
                muzzle.localPosition = new Vector3(0f, muzzleY, localBounds.min.z - 0.01f);
                muzzle.localRotation = Quaternion.Euler(0f, 180f, 0f);

                XRGrabInteractable grab = GetOrAdd<XRGrabInteractable>(root);
                grab.selectMode = InteractableSelectMode.Multiple;
                grab.movementType = XRBaseInteractable.MovementType.VelocityTracking;
                grab.farAttachMode = UnityEngine.XR.Interaction.Toolkit.Attachment.InteractableFarAttachMode.Near;
                rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                grab.useDynamicAttach = false;
                grab.matchAttachPosition = true;
                grab.matchAttachRotation = true;
                grab.snapToColliderVolume = true;
                grab.attachTransform = primaryGrip;
                grab.secondaryAttachTransform = secondaryGrip;

                AudioSource audio = GetOrAdd<AudioSource>(root);
                audio.clip = clip;
                audio.playOnAwake = false;
                audio.loop = false;
                audio.spatialBlend = 1f;
                audio.priority = 128;
                audio.minDistance = 1f;
                audio.maxDistance = 500f;
                audio.pitch = pitch;

                WeaponAudio weaponAudio = GetOrAdd<WeaponAudio>(root);
                weaponAudio.source = audio;
                weaponAudio.maxVoices = 24;
                weaponAudio.shotVolume = 0.18f;

                AutomaticFire fire = GetOrAdd<AutomaticFire>(root);
                fire.weaponAudio = audio;
                fire.fireRate = fireRate;
                fire.range = range;
                fire.bulletPrefab = bulletPrefab;
                fire.barrelTip = muzzle;
                fire.bulletSpeed = bulletSpeed;

                SerializedObject soFire = new SerializedObject(fire);
                SerializedProperty capProp = soFire.FindProperty("magazineCapacity");
                SerializedProperty reloadProp = soFire.FindProperty("reloadSeconds");
                if (capProp != null) capProp.intValue = magazineCapacity;
                if (reloadProp != null) reloadProp.floatValue = reloadSeconds;
                soFire.ApplyModifiedPropertiesWithoutUndo();

                GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, outputPath);
                if (saved == null) throw new InvalidOperationException($"Failed to save prefab: {outputPath}");
                Debug.Log($"[WeaponArsenalSetup] Saved {outputPath} (size={localBounds.size}, hasMag={FindDeepChild(saved.transform, "Mag") != null || FindDeepChild(saved.transform, "Magazin") != null})");
                return saved;
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        static void PlaceWeaponsOnShootingRangeRack(GameObject m4Prefab, GameObject uziPrefab)
        {
            Scene scene = EditorSceneManager.OpenScene(ShootingRangeScenePath, OpenSceneMode.Single);
            if (!scene.IsValid()) throw new InvalidOperationException($"Could not open scene: {ShootingRangeScenePath}");

            GameObject rackGo = GameObject.Find("Rear Wall Weapon Rack");
            if (rackGo == null)
            {
                throw new InvalidOperationException("Rear Wall Weapon Rack not found in TirShootingRange_Scene.unity");
            }
            Transform rack = rackGo.transform;

            // Idempotent cleanup of prior M4_8/Uzi placements and empty spare slots.
            DestroyChildByName(rack, "M4_8 Socket");
            DestroyChildByName(rack, "Uzi Socket");
            DestroyChildByName(rack, "AK74 Spare Socket");
            DestroyChildByName(rack, "M1911 Spare Socket");
            DestroySceneObjectByName(scene, "M4_8");
            DestroySceneObjectByName(scene, "Uzi");

            Transform weaponsParent = FindWeaponsParent(scene);
            TrainingSessionController session = Object.FindFirstObjectByType<TrainingSessionController>(FindObjectsInactive.Include);

            PlaceOnRack(rack, weaponsParent, m4Prefab, "M4_8", "M4_8 Socket", 2.05f, 1.05f, session);
            PlaceOnRack(rack, weaponsParent, uziPrefab, "Uzi", "Uzi Socket", 3.17f, 0.65f, session);

            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene))
            {
                throw new InvalidOperationException($"Failed to save scene: {ShootingRangeScenePath}");
            }
        }

        static void PlaceOnRack(
            Transform rack,
            Transform weaponsParent,
            GameObject prefab,
            string weaponName,
            string socketName,
            float zOffset,
            float width,
            TrainingSessionController session)
        {
            GameObject weaponGo = (GameObject)PrefabUtility.InstantiatePrefab(prefab, weaponsParent);
            weaponGo.name = weaponName;
            XRGrabInteractable grab = weaponGo.GetComponent<XRGrabInteractable>();

            if (session != null)
            {
                TrainingShotReporter reporter = GetOrAdd<TrainingShotReporter>(weaponGo);
                reporter.session = session;
                EditorUtility.SetDirty(reporter);
            }

            GameObject holder = new GameObject(socketName);
            holder.transform.SetParent(rack, false);
            holder.transform.localPosition = new Vector3(0.21f, 0f, zOffset);

            weaponGo.transform.SetPositionAndRotation(holder.transform.position, rack.rotation);
            MeshRenderer[] meshes = weaponGo.GetComponentsInChildren<MeshRenderer>(true)
                .Where(r => r.enabled && r.TryGetComponent<MeshFilter>(out _))
                .ToArray();
            Bounds bounds = meshes[0].bounds;
            for (int i = 1; i < meshes.Length; i++) bounds.Encapsulate(meshes[i].bounds);

            Vector3 center = holder.transform.position;
            Vector3 wallClearance = rack.TransformPoint(new Vector3(0.15f, 0f, zOffset));
            Vector3 correction = rack.InverseTransformVector(center - bounds.center);
            correction.x = Vector3.Dot(wallClearance - bounds.center, rack.right) + bounds.extents.x;
            weaponGo.transform.position += rack.TransformVector(correction);

            BoxCollider volume = holder.AddComponent<BoxCollider>();
            volume.isTrigger = true;
            volume.size = new Vector3(0.42f, 0.35f, width);

            XRSocketInteractor socket = holder.AddComponent<XRSocketInteractor>();
            Transform grip = grab.attachTransform != null ? grab.attachTransform : weaponGo.transform;
            Transform attach = new GameObject("Attach").transform;
            attach.SetParent(holder.transform, false);
            attach.SetPositionAndRotation(grip.position, grip.rotation);
            socket.attachTransform = attach;
            socket.startingSelectedInteractable = grab;
            socket.interactionLayers = grab.interactionLayers;

            WeaponRackSocketFilter filter = holder.AddComponent<WeaponRackSocketFilter>();
            SerializedObject serializedFilter = new SerializedObject(filter);
            SerializedProperty allowed = serializedFilter.FindProperty("allowedWeapons");
            allowed.arraySize = 1;
            allowed.GetArrayElementAtIndex(0).objectReferenceValue = grab;
            serializedFilter.ApplyModifiedPropertiesWithoutUndo();
            socket.startingHoverFilters.Add(filter);
            socket.startingSelectFilters.Add(filter);

            EditorUtility.SetDirty(weaponGo);
            EditorUtility.SetDirty(holder);
        }

        static Transform FindWeaponsParent(Scene scene)
        {
            AutomaticFire existingAk = Object.FindFirstObjectByType<AutomaticFire>(FindObjectsInactive.Include);
            if (existingAk != null && existingAk.gameObject.scene == scene)
            {
                return existingAk.transform.parent;
            }
            return null;
        }

        static Bounds ComputeCombinedLocalBounds(Transform root)
        {
            MeshFilter[] filters = root.GetComponentsInChildren<MeshFilter>(true);
            bool hasBounds = false;
            Bounds combined = default;

            for (int i = 0; i < filters.Length; i++)
            {
                MeshFilter mf = filters[i];
                if (mf == null || mf.sharedMesh == null) continue;
                Bounds mb = mf.sharedMesh.bounds;
                Vector3 c = mb.center;
                Vector3 e = mb.extents;
                for (int sx = -1; sx <= 1; sx += 2)
                for (int sy = -1; sy <= 1; sy += 2)
                for (int sz = -1; sz <= 1; sz += 2)
                {
                    Vector3 worldCorner = mf.transform.TransformPoint(c + new Vector3(e.x * sx, e.y * sy, e.z * sz));
                    Vector3 localCorner = root.InverseTransformPoint(worldCorner);
                    if (!hasBounds)
                    {
                        combined = new Bounds(localCorner, Vector3.zero);
                        hasBounds = true;
                    }
                    else
                    {
                        combined.Encapsulate(localCorner);
                    }
                }
            }

            return hasBounds ? combined : new Bounds(Vector3.zero, new Vector3(0.05f, 0.18f, 0.65f));
        }

        static Transform EnsureChild(Transform parent, string name)
        {
            Transform existing = parent.Find(name);
            if (existing != null) return existing;
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            return go.transform;
        }

        static Transform FindDeepChild(Transform parent, string name)
        {
            if (parent == null) return null;
            if (parent.name == name) return parent;
            for (int i = 0; i < parent.childCount; i++)
            {
                Transform found = FindDeepChild(parent.GetChild(i), name);
                if (found != null) return found;
            }
            return null;
        }

        static void DestroyChildByName(Transform parent, string name)
        {
            if (parent == null) return;
            for (int i = parent.childCount - 1; i >= 0; i--)
            {
                Transform child = parent.GetChild(i);
                if (child != null && child.name == name)
                {
                    Object.DestroyImmediate(child.gameObject);
                }
            }
        }

        static void DestroySceneObjectByName(Scene scene, string name)
        {
            XRGrabInteractable[] grabs = Object.FindObjectsByType<XRGrabInteractable>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < grabs.Length; i++)
            {
                if (grabs[i] != null && grabs[i].gameObject.scene == scene && grabs[i].name == name)
                {
                    Object.DestroyImmediate(grabs[i].gameObject);
                }
            }
        }

        static T GetOrAdd<T>(GameObject target) where T : Component =>
            target.TryGetComponent<T>(out var existing) ? existing : target.AddComponent<T>();
    }
}
