using UnityEngine;
using UnityEngine.XR;
using System.Collections.Generic;

public class VRYurume : MonoBehaviour
{
    public float hiz = 3f;
    private List<InputDevice> solEl = new List<InputDevice>();

    void Update()
    {
        if (solEl.Count == 0)
            InputDevices.GetDevicesAtXRNode(XRNode.LeftHand, solEl);
        if (solEl.Count == 0) return;

        solEl[0].TryGetFeatureValue(CommonUsages.primary2DAxis, out Vector2 axis);
        if (axis.magnitude < 0.1f) return;

        Camera cam = Camera.main;
        Vector3 ileri = cam.transform.forward; ileri.y = 0; ileri.Normalize();
        Vector3 sag = cam.transform.right; sag.y = 0; sag.Normalize();

        // CharacterController YOK — direkt transform.position
        Vector3 hareket = (ileri * axis.y + sag * axis.x) * hiz * Time.deltaTime;
        transform.position += hareket;
        Debug.Log("Hareket: " + hareket + " Axis: " + axis);
    }
}