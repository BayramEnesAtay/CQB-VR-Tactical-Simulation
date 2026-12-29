using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using CQB.Rescue;

public static class CheckDeathPose
{
    public static void Run()
    {
        EditorSceneManager.OpenScene("Assets/_Project/Scenes/RescueEquipment.unity");
        var seen = new System.Collections.Generic.HashSet<string>();
        foreach (var model in Object.FindObjectsByType<Animator>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (!model.isHuman || !model.runtimeAnimatorController || !seen.Add(model.runtimeAnimatorController.name)) continue;
            var copy = Object.Instantiate(model.gameObject, new Vector3(100,0,100), Quaternion.identity).GetComponent<Animator>();
            copy.gameObject.SetActive(true);
            copy.enabled = true;
            copy.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            copy.Rebind();
            for (int layer = 0; layer < copy.layerCount; layer++)
            {
                foreach (var state in new[]{"Death","Defeated"})
                {
                    if (!copy.HasState(layer, Animator.StringToHash(state))) continue;
                    for (int i=0; i<5; i++)
                    {
                        copy.SetFloat("DeathType", i);
                        copy.Play(state,layer,1f);
                        copy.Update(0);
                        Debug.Log($"POSE {model.runtimeAnimatorController.name} {i} shift={DeathGrounding.MeasureOffset(copy):F3} foot={copy.GetBoneTransform(HumanBodyBones.LeftFoot).position.y:F3}");
                    }
                }
            }
            Object.DestroyImmediate(copy.gameObject);
        }
        EditorApplication.Exit(0);
    }
}
