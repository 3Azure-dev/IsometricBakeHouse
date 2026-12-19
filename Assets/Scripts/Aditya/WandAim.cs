using UnityEngine;
using UnityEngine.InputSystem;

public class WandAim : MonoBehaviour
{
    [SerializeField] private Camera _camera;
    [SerializeField] private Transform _wandBone;
    [SerializeField] private float _attackDuration = 0.48f;
    [SerializeField] private float _attackStartAngle = -15f;
    [SerializeField] private float _attackThrustAngle = -5f;

    // other scripts (the fire script) read this to know where to shoot
    public Vector2 AimDirection { get; private set; } = Vector2.right;
    private float _attackStartedAt = float.NegativeInfinity;
    private Quaternion _wandBoneRestRotation;
    private PlayerController _player;

    private void Awake()
    {
        if (_camera == null) _camera = Camera.main;

        _player = transform.root.GetComponent<PlayerController>();
        PlayerRigAnimation rig = transform.root.GetComponentInChildren<PlayerRigAnimation>(true);
        if (_wandBone == null && rig != null)
            _wandBone = rig.transform.Find("Hips/Torso/RightArm/RightForearm/WandBone");

        if (_wandBone != null)
            _wandBoneRestRotation = _wandBone.localRotation;
    }

    private void Update()
    {
        if (Time.timeScale == 0f) return;


        if (Mouse.current == null) return;

        // mouse is in screen pixels -> convert to world position
        Vector2 mouseScreen = Mouse.current.position.ReadValue();
        Vector2 mouseWorld = _camera.ScreenToWorldPoint(mouseScreen);

        Vector2 direction = mouseWorld - (Vector2)transform.position;
        if (direction.sqrMagnitude < 0.0001f) return; // mouse exactly on player, skip

        AimDirection = direction.normalized;

        // Aim the shot pivot at the cursor. The visible PSD wand is attached to
        // WandBone, so its attack motion stays separate from projectile aiming.
        float angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;
        transform.rotation = Quaternion.Euler(0f, 0f, angle);
    }

    private void LateUpdate()
    {
        // While moving, the upper-body attack layer is muted so the run and
        // jump clips keep their arm motion. Apply the same smooth wand swing
        // directly to its skin bone during those shots.
        if (_wandBone == null || _player == null ||
            _player.CurrentState == PlayerController.PlayerState.Idle)
            return;

        float attackOffset = GetAttackAngleOffset();
        _wandBone.localRotation = _wandBoneRestRotation *
            Quaternion.AngleAxis(attackOffset, Vector3.forward);
    }

    public void PlayAttack()
    {
        _attackStartedAt = Time.time;
    }

    private float GetAttackAngleOffset()
    {
        float duration = Mathf.Max(0.01f, _attackDuration);
        float t = (Time.time - _attackStartedAt) / duration;
        if (t < 0f || t >= 1f) return 0f;

        if (t < 0.22f)
            return Mathf.Lerp(0f, _attackStartAngle, Mathf.SmoothStep(0f, 1f, t / 0.22f));
        if (t < 0.56f)
            return Mathf.Lerp(_attackStartAngle, _attackThrustAngle,
                Mathf.SmoothStep(0f, 1f, (t - 0.22f) / 0.34f));
        return Mathf.Lerp(_attackThrustAngle, 0f,
            Mathf.SmoothStep(0f, 1f, (t - 0.56f) / 0.44f));
    }
}
