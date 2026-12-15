using UnityEngine;
using UnityEngine.InputSystem;

public class WandAim : MonoBehaviour
{
    [SerializeField] private Camera _camera;

    // other scripts (the fire script) read this to know where to shoot
    public Vector2 AimDirection { get; private set; } = Vector2.right;

    public bool LockToFacing { get; set; } = false;
    public bool FacingRight { get; set; } = true;
    public bool BoltFollowsFacing { get; set; } = false;

    [SerializeField] private float _minAimAngle = -30f;  // lowest the gem can point
    [SerializeField] private float _maxAimAngle = 80f;   // highest the gem can point

    public float MinAimAngle => _minAimAngle;
    public float MaxAimAngle => _maxAimAngle;

    private void Awake()
    {
        if (_camera == null) _camera = Camera.main;
    }

    private void Update()
    {
        if (Time.timeScale == 0f) return;
        if (Mouse.current == null) return;

        Vector2 mouseScreen = Mouse.current.position.ReadValue();

        Ray ray = _camera.ScreenPointToRay(mouseScreen);
        Plane plane = new Plane(Vector3.forward, transform.position);
        if (!plane.Raycast(ray, out float enter)) return;

        Vector2 mouseWorld = ray.GetPoint(enter);
        Vector2 direction = mouseWorld - (Vector2)transform.position;
        if (direction.sqrMagnitude < 0.0001f) return;

        if (LockToFacing)
        {
            float side = FacingRight ? 1f : -1f;
            float angle = Mathf.Atan2(direction.y, Mathf.Abs(direction.x)) * Mathf.Rad2Deg;
            angle = Mathf.Clamp(angle, MinAimAngle, MaxAimAngle);
            float rad = angle * Mathf.Deg2Rad;
            direction = new Vector2(side * Mathf.Cos(rad), Mathf.Sin(rad));
        }

        AimDirection = direction.normalized;

        float aimAngle = Mathf.Atan2(AimDirection.y, AimDirection.x) * Mathf.Rad2Deg;
        transform.rotation = Quaternion.Euler(0f, 0f, aimAngle);
    }
}