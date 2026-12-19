using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Pool;
using System;

[RequireComponent(typeof(WandAim))]
public class WandFire1 : MonoBehaviour
{
    // Automatically calculates how much time is left based on _nextFireTime
    public float CooldownRemaining => Mathf.Max(0f, _nextFireTime - Time.time);

    // Tracks the maximum duration for the UI bar's "100%" mark
    public float CooldownMax { get; private set; }

    public static event Action<float> WandFired;

    [SerializeField] private WandData _data;   // SO_Wand goes here
    [SerializeField] private Bolt1 _boltPrefab;
    [SerializeField] private Transform _firePoint;
    [SerializeField] private int _poolSize = 20;

    [Header("Sticky sauce")]
    [SerializeField] private SpriteRenderer _wandSprite; // optional, turns red
    [SerializeField] private Color _sauceColor = new Color(0.9f, 0.2f, 0.15f);

    private float _sauceUntil;
    private float _sauceExtra;
    private Color _normalColor;

    private bool IsSticky => Time.time < _sauceUntil;

    private WandAim _aim;
    private PlayerController _playerController;
    private PlayerRigAnimation _playerRigAnimation;
    private IObjectPool<Bolt1> _pool;
    private float _nextFireTime;   // earliest time we can shoot again

    private void Awake()
    {
        _aim = GetComponent<WandAim>();
        _playerController = GetComponentInParent<PlayerController>();
        if (_playerController != null)
            _playerRigAnimation = _playerController.GetComponentInChildren<PlayerRigAnimation>(true);

        if (_data == null)
            Debug.LogWarning("WandFire1: no WandData set, so there is no cooldown.", this);

        _pool = new ObjectPool<Bolt1>(
            createFunc: CreateBolt,
            actionOnGet: bolt => bolt.gameObject.SetActive(true),
            actionOnRelease: bolt => bolt.gameObject.SetActive(false),
            actionOnDestroy: bolt => Destroy(bolt.gameObject),
            defaultCapacity: _poolSize,
            maxSize: 50);

        if (_wandSprite != null) _normalColor = _wandSprite.color;
    }

    private Bolt1 CreateBolt()
    {
        Bolt1 bolt = Instantiate(_boltPrefab);
        bolt.SetPool(_pool);
        return bolt;
    }

    private void Update()
    {
        if (LevelState.IsComplete || Time.timeScale == 0f) return;

        if (_wandSprite != null)
            _wandSprite.color = IsSticky ? _sauceColor : _normalColor;

        if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)
            TryFire();
    }

    private void TryFire()
    {
        if (Time.time < _nextFireTime) return;

        Fire();

        float cooldown = _data != null ? _data.cooldown : 0f;

        // Preserve the extra cooldown caused by sticky Tomato Sauce.
        if (IsSticky)
            cooldown += _sauceExtra;

        _nextFireTime = Time.time + cooldown;

        // Tell the cooldown UI how big the bar should be.
        CooldownMax = cooldown;

        // Notify the cooldown UI using the final cooldown duration.
        WandFired?.Invoke(cooldown);
    }

    private void Fire()
    {
        Bolt1 bolt = _pool.Get();
        float range = _data != null ? _data.range : Mathf.Infinity;
        Vector2 dir = _aim.AimDirection;

        

        bolt.Launch(_firePoint.position, dir, range);
        _aim.PlayAttack();
        if (CanPlayCharacterAttack())
            _playerRigAnimation?.PlayAttack();

        if (BreadSFX.Instance != null)
            BreadSFX.Instance.PlayWandZap();
    }

    private bool CanPlayCharacterAttack()
    {
        if (_playerController == null || !_playerController.IsGrounded)
            return false;

        bool movingInput = Keyboard.current != null &&
            (Keyboard.current.aKey.isPressed || Keyboard.current.dKey.isPressed);
        return !movingInput && _playerController.CurrentState == PlayerController.PlayerState.Idle;
    }

    public void AddStickySauce(float extraCooldown, float duration)
    {
        _sauceExtra = extraCooldown;
        _sauceUntil = Time.time + duration; // restarts, doesn't stack
    }
}
