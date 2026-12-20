using UnityEngine;

// Keeps a world-space prompt readable from the player's side.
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

        // Find the player if no target was set (keeps the target across hide/show)
        if (lookTarget == null)
        {
            GameObject player = GameObject.FindWithTag("Player");
            if (player != null) lookTarget = player.transform;
        }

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
            // Forward points AWAY from the player, so the readable front faces the player
            Vector3 awayFromTarget = transform.position - lookTarget.position;
            awayFromTarget.y = 0f;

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