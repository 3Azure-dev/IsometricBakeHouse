using UnityEngine;
using UnityEngine.InputSystem;

// Switches between the 3 Bakery cameras (C = next, 1 / 2 / 3 = pick one).
// Instead of a hard cut, the new camera glides from the old camera's view to its own.
// Runs late so it works on top of CameraFollow3D without fighting it.
[DefaultExecutionOrder(1000)]
public class BakeryCameraSwitcher : MonoBehaviour
{
    [SerializeField] private Camera[] cameras;
    [SerializeField] private Key switchKey = Key.C;

    [Header("Blend")]
    [Tooltip("Seconds the glide between two cameras takes. 0 = instant cut")]
    [SerializeField] private float blendTime = 0.6f;

    private int activeIndex;

    // Blend state
    private bool blending;
    private float blendTimer;
    private Vector3 fromPosition;
    private Quaternion fromRotation;
    private float fromSize;

    // The target camera's real pose and size, so we can put them back each frame
    private Vector3 realPosition;
    private Quaternion realRotation;
    private float realSize;

    private void Start()
    {
        if (cameras == null || cameras.Length == 0)
        {
            Debug.LogWarning("BakeryCameraSwitcher: Assign the three bakery cameras in the Inspector.", this);
            enabled = false;
            return;
        }

        ActivateCamera(0, false);
    }

    private void Update()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null)
        {
            if (keyboard[switchKey].wasPressedThisFrame) ActivateCamera((activeIndex + 1) % cameras.Length, true);
            if (keyboard.digit1Key.wasPressedThisFrame) ActivateCamera(0, true);
            if (keyboard.digit2Key.wasPressedThisFrame) ActivateCamera(1, true);
            if (keyboard.digit3Key.wasPressedThisFrame) ActivateCamera(2, true);
        }

        // Give the target camera back its real pose before its own scripts (e.g. CameraFollow3D) run
        if (blending) RestoreReal();
    }

    private void LateUpdate()
    {
        if (!blending) return;

        Camera cam = cameras[activeIndex];

        // Save where the camera really wants to be this frame
        realPosition = cam.transform.position;
        realRotation = cam.transform.rotation;
        realSize = cam.orthographicSize;

        blendTimer += Time.unscaledDeltaTime;
        float t = Mathf.Clamp01(blendTimer / blendTime);
        t = t * t * (3f - 2f * t); // smoothstep: slow start, slow end

        cam.transform.SetPositionAndRotation(
            Vector3.Lerp(fromPosition, realPosition, t),
            Quaternion.Slerp(fromRotation, realRotation, t));
        cam.orthographicSize = Mathf.Lerp(fromSize, realSize, t);

        if (t >= 1f)
        {
            RestoreReal();
            blending = false;
        }
    }

    private void ActivateCamera(int index, bool smooth)
    {
        index = Mathf.Clamp(index, 0, cameras.Length - 1);
        if (smooth && index == activeIndex) return;

        Camera previous = cameras[activeIndex];

        // If we switch again mid-blend, start the new glide from what is on screen right now
        if (blending) RestoreRealAfterSnapshot(previous);
        else if (previous != null) Snapshot(previous);

        activeIndex = index;

        for (int i = 0; i < cameras.Length; i++)
        {
            Camera cam = cameras[i];
            if (cam == null) continue;

            bool isActive = i == activeIndex;
            cam.enabled = isActive;
            cam.gameObject.tag = isActive ? "MainCamera" : "Untagged"; // keeps Camera.main pointing at the camera on screen

            AudioListener listener = cam.GetComponent<AudioListener>();
            if (listener != null) listener.enabled = isActive;
        }

        Camera next = cameras[activeIndex];
        blending = smooth && blendTime > 0f && previous != null && next != null && previous != next;
        blendTimer = 0f;

        if (blending)
        {
            realPosition = next.transform.position;
            realRotation = next.transform.rotation;
            realSize = next.orthographicSize;
        }
    }

    private void Snapshot(Camera cam)
    {
        fromPosition = cam.transform.position;
        fromRotation = cam.transform.rotation;
        fromSize = cam.orthographicSize;
    }

    // Mid-blend: the old camera is showing a blended pose. Take that as the new start, then fix the old camera.
    private void RestoreRealAfterSnapshot(Camera cam)
    {
        Snapshot(cam);
        RestoreReal();
    }

    private void RestoreReal()
    {
        Camera cam = cameras[activeIndex];
        if (cam == null) return;

        cam.transform.SetPositionAndRotation(realPosition, realRotation);
        cam.orthographicSize = realSize;
    }
}
