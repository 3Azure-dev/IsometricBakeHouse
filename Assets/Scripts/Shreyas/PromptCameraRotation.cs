using UnityEngine;

// Keeps a world-space prompt facing the camera so it is readable from every side.
public class PromptFaceCamera : MonoBehaviour
{
    private Camera cam;
    private Transform lookTarget;   // optional

    public void SetLookTarget(Transform target)
    {
        lookTarget = target;
        Face();
    }

    private void OnEnable()
    {
        cam = Camera.main;
        Face();
    }

    private void OnDisable()
    {
        lookTarget = null;          // no stale target the next time it shows
    }

    private void LateUpdate()
    {
        Face();
    }

    private void Face()
    {
        if (lookTarget != null)
        {
            // a world-space canvas reads correctly when its forward points AWAY from the viewer
            Vector3 awayFromTarget = transform.position - lookTarget.position;
            if (awayFromTarget.sqrMagnitude > 0.0001f)
            {
                transform.rotation = Quaternion.LookRotation(awayFromTarget, Vector3.up);
                return;
            }
        }

        if (cam == null || !cam.isActiveAndEnabled) cam = Camera.main;
        if (cam != null) transform.rotation = cam.transform.rotation;
    }
}