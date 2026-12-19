using UnityEngine;

public class WorldSpaceBillboard : MonoBehaviour
{
    [SerializeField] private Camera cam;
    private Camera targetCam;
    private Transform lookTarget;

    public void SetLookTarget(Transform target)
    {
        lookTarget = target;
        Apply();
    }

    private void OnEnable() { Refresh(); Apply(); }
    private void LateUpdate() { Apply(); }

    private void Apply()
    {
        Refresh();

        if (lookTarget != null)
        {
            Vector3 toTarget = lookTarget.position - transform.position;
            if (toTarget.sqrMagnitude > 0.0001f)
            {
                transform.rotation = Quaternion.LookRotation(toTarget, Vector3.up);
                return;
            }
        }

        if (targetCam != null)
            transform.rotation = targetCam.transform.rotation;
    }

    private void Refresh()
    {
        if (targetCam == null)
            targetCam = cam != null ? cam : Camera.main;
    }
}