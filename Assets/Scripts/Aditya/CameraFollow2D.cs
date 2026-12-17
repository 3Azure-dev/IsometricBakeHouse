using UnityEngine;

public class CameraFollow2D : MonoBehaviour
{
    public static CameraFollow2D Instance { get; private set; }

    [Header("Target")]
    [SerializeField] private Transform _target;
    [SerializeField] private Vector2 _offset = new Vector2(0f, 1.5f);

    public Transform Target => _target;

    [Header("Smoothing")]
    [SerializeField] private float _smoothTime = 0.2f;

    [Header("Level Edges")]
    [SerializeField] private float _minX = 0f;
    [SerializeField] private float _maxX = 100f;
    [SerializeField] private float _minY = 0f;

    [Header("Look Down")]
    [Tooltip("Y of the level's main ground. Height is measured from here.")]
    [SerializeField] private float _groundY = 0f;
    [Tooltip("How high the player must be above the ground before the camera starts looking down.")]
    [SerializeField] private float _startHeight = 2f;
    [Tooltip("How far the camera moves down for every unit the player is above Start Height.")]
    [SerializeField] private float _lookDownPerUnit = 0.5f;
    [Tooltip("Max look down from height.")]
    [SerializeField] private float _maxLookDown = 2.5f;
    [Tooltip("Extra look down while the player is falling.")]
    [SerializeField] private float _fallLookDown = 1.5f;
    [Tooltip("How smoothly the look down eases in and out.")]
    [SerializeField] private float _lookDownSmoothTime = 0.35f;

    private Vector3 _velocity;
    private Vector3 _followPos;   // smooth follow position, without shake
    private float _shakeTime;
    private float _shakeStrength;

    private Rigidbody2D _targetRb;
    private float _lookDown;
    private float _lookDownVelocity;

    private void Awake()
    {
        Instance = this;
        _followPos = transform.position;
    }

    void LateUpdate()
    {
        if (_target == null) return;

        _lookDown = Mathf.SmoothDamp(_lookDown, GetLookDownGoal(), ref _lookDownVelocity, _lookDownSmoothTime);

        Vector3 goal = new Vector3(
            _target.position.x + _offset.x,
            _target.position.y + _offset.y - _lookDown,
            _followPos.z);

        goal.x = Mathf.Clamp(goal.x, _minX, _maxX);
        goal.y = Mathf.Max(goal.y, _minY);

        _followPos = Vector3.SmoothDamp(_followPos, goal, ref _velocity, _smoothTime);

        Vector3 shake = Vector3.zero;
        if (_shakeTime > 0f)
        {
            _shakeTime -= Time.deltaTime;
            shake = Random.insideUnitCircle * _shakeStrength;
        }

        transform.position = _followPos + shake;
    }

    private float GetLookDownGoal()
    {
        float height = _target.position.y - _groundY;
        float goal = Mathf.Clamp((height - _startHeight) * _lookDownPerUnit, 0f, _maxLookDown);

        if (_targetRb == null) _targetRb = _target.GetComponent<Rigidbody2D>();
        if (_targetRb != null && _targetRb.linearVelocity.y < -0.1f && height > _startHeight)
            goal += _fallLookDown;

        return goal;
    }

    public void Shake(float time, float strength)
    {
        _shakeTime = time;
        _shakeStrength = strength;
    }
}
