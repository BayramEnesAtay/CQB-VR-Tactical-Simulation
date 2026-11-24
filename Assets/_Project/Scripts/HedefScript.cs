using UnityEngine;
using System.Collections;

public class HedefScript : MonoBehaviour
{
    public float flashSuresi = 0.3f;
    private bool vuruldu = false;

    public void Vuruldu(RaycastHit hit, Vector3 direction)
    {
        var rail = GetComponent<RailTargetInteractable>();
        if (rail != null)
        {
            rail.ReceiveHit(hit.point, hit.normal, direction);
            return;
        }
        Vuruldu();
    }

    public void Vuruldu()
    {
        RailTargetInteractable railInteractable = GetComponent<RailTargetInteractable>();
        if (railInteractable != null)
        {
            railInteractable.Vuruldu();
            return;
        }

        RailTarget rail = GetComponent<RailTarget>();
        if (rail != null)
        {
            rail.Vuruldu();
            return;
        }

        if (vuruldu) return;
        vuruldu = true;
        StartCoroutine(FlashVeYokOl());
    }

    IEnumerator FlashVeYokOl()
    {
        Renderer[] renderers = GetComponentsInChildren<Renderer>();
        foreach (Renderer r in renderers)
        {
            Material[] yeniMats = new Material[r.materials.Length];
            for (int i = 0; i < r.materials.Length; i++)
            {
                yeniMats[i] = new Material(r.materials[i]);
                yeniMats[i].SetColor("_BaseColor", Color.red);
            }
            r.materials = yeniMats;
        }

        yield return new WaitForSeconds(flashSuresi);
        Destroy(gameObject);
    }
}
