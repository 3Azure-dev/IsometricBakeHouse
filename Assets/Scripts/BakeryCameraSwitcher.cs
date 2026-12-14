using UnityEngine;

public class BakeryCameraSwitcher : MonoBehaviour
{
    [SerializeField] private Camera[] cameras;
    [SerializeField] private KeyCode cycleKey = KeyCode.C;

    private int activeIndex;

    private void Start()
    {
        if (cameras == null || cameras.Length == 0)
        {
            Debug.LogWarning("BakeryCameraSwitcher: Assign the three bakery cameras in the Inspector.", this);
            enabled = false;
            return;
        }

        ActivateCamera(0);
    }

    private void Update()
    {
        if (Input.GetKeyDown(cycleKey))
            ActivateCamera((activeIndex + 1) % cameras.Length);

        if (Input.GetKeyDown(KeyCode.Alpha1)) ActivateCamera(0);
        if (Input.GetKeyDown(KeyCode.Alpha2)) ActivateCamera(1);
        if (Input.GetKeyDown(KeyCode.Alpha3)) ActivateCamera(2);
    }

    private void ActivateCamera(int index)
    {
        if (cameras == null || cameras.Length == 0) return;

        activeIndex = Mathf.Clamp(index, 0, cameras.Length - 1);
        for (int i = 0; i < cameras.Length; i++)
        {
            Camera cam = cameras[i];
            if (cam == null) continue;

            bool isActive = i == activeIndex;
            cam.enabled = isActive;
            AudioListener listener = cam.GetComponent<AudioListener>();
            if (listener != null) listener.enabled = isActive;
        }
    }
}
