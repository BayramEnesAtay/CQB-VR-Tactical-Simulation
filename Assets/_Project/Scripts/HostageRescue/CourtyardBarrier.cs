using UnityEngine;

namespace CQB.Rescue
{
    public sealed class CourtyardBarrier : MonoBehaviour
    {
        // Garden Collision in RescueEquipment has two posts at X = +/-1.36.
        [SerializeField] Vector3 opening = new(0, 1.5f, -14f);
        [SerializeField] Vector3 size = new(2.72f, 3f, 0.12f);
        [SerializeField] float warningDistance = 2.5f;
        MissionController mission;
        GameObject gate;
        GameObject warning;
        Material material;

        void Start()
        {
            mission = GetComponent<MissionController>();
            gate = GameObject.CreatePrimitive(PrimitiveType.Cube);
            gate.name = "Mission entry barrier";
            gate.transform.SetParent(transform, false);
            gate.transform.position = opening;
            gate.transform.localScale = size;
            material = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            material.SetFloat("_Surface", 1);
            material.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_ZWrite", 0);
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            material.color = new Color(0.12f, 0.7f, 1f, 0.24f);
            gate.GetComponent<MeshRenderer>().sharedMaterial = material;

            warning = new GameObject("Start mission warning");
            warning.transform.SetParent(transform, false);
            warning.transform.position = opening + Vector3.back * (size.z * 0.5f + 0.02f);
            var label = warning.AddComponent<TextMesh>();
            label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            label.GetComponent<MeshRenderer>().sharedMaterial = label.font.material;
            label.anchor = TextAnchor.MiddleCenter;
            label.alignment = TextAlignment.Center;
            label.fontSize = 56;
            label.characterSize = 0.0035f;
            label.text = "Görevi başlatmadınız.\nGörev panelinden başlatın.";
            Refresh();
        }

        void LateUpdate() => Refresh();

        void Refresh()
        {
            bool closed = mission.State == MissionState.Ready;
            if (gate.activeSelf != closed) gate.SetActive(closed);
            bool near = false;
            if (closed && mission.player)
            {
                var offset = mission.player.transform.position - opening;
                near = Mathf.Abs(offset.x) < size.x * 0.5f + 0.5f && Mathf.Abs(offset.z) < warningDistance;
            }
            if (warning.activeSelf != near) warning.SetActive(near);
        }

        void OnDestroy()
        {
            if (material) Destroy(material);
        }
    }
}
