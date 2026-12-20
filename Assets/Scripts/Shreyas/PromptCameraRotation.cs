using UnityEngine;

// Keeps a world-space prompt facing the camera, no matter how the table is rotated.
public class PromptFaceCamera : MonoBehaviour
{
    private Camera cam;
    private Transform lookTarget;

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

    private void LateUpdate()
    {
        Face();
    }

    private void Face()
    {
        if (lookTarget != null)
        {
            Vector3 toTarget = lookTarget.position - transform.position;
            if (toTarget.sqrMagnitude > 0.0001f)
            {
                transform.rotation = Quaternion.LookRotation(toTarget, Vector3.up);
                return;
            }
        }

        cam = Camera.main; // every frame, so it follows camera switches
        if (cam != null) transform.rotation = cam.transform.rotation;
    }
}