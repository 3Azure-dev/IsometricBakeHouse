using System.Collections.Generic;
using UnityEngine;

// Moves between its start and an end point, waits, and comes back. Carries the player.
// Launcher: set Return Speed high. It loads slowly, snaps back fast and the push throws whoever is on it.
[DefaultExecutionOrder(50)] // Apply the platform's push after the character's own movement.
[RequireComponent(typeof(Rigidbody2D))]
public class MovingPlatform : MonoBehaviour
{
    [SerializeField] private Vector2 _offset = new Vector2(0f, 3f); // end point, from the start
    [SerializeField] private float _speed = 2f;
    [SerializeField] private float _waitTime = 1f;

    [Header("Launcher (0 = normal platform)")]
    [SerializeField] private float _returnSpeed = 0f; // speed back to the start

    private const float Clearance = 0.04f;
    private const float PushSpeed = 7f;
    private const float ShoulderProbe = 0.55f;

    private Rigidbody2D _rb;
    private Collider2D _platformCollider;
    private Rigidbody2D _rider;
    private Transform _riderParent;
    private Vector2 _start;
    private Vector2 _end;
    private Vector2 _target;
    private float _waitTimer;
    private readonly List<RaycastHit2D> _platformHits = new();
    private readonly List<RaycastHit2D> _characterHits = new();
    private readonly HashSet<Rigidbody2D> _charactersInExit = new();

    private bool IsLauncher => _returnSpeed > 0f;

    private void Awake()
    {
        _rb = GetComponent<Rigidbody2D>();
        _platformCollider = GetComponent<Collider2D>();
        _rb.bodyType = RigidbodyType2D.Kinematic;
        _start = _rb.position;
        _end = _start + _offset;
        _target = _end;
    }

    private void FixedUpdate()
    {
        if (_waitTimer > 0f)
        {
            _waitTimer -= Time.fixedDeltaTime;
            return;
        }

        float speed = (IsLauncher && _target == _start) ? _returnSpeed : _speed;
        Vector2 next = Vector2.MoveTowards(_rb.position, _target, speed * Time.fixedDeltaTime);
        Vector2 step = next - _rb.position;
        if (step.y < 0f && ClearCharactersBelow(step, out float lift))
        {
            _rb.MovePosition(_rb.position + Vector2.up * Mathf.Min(lift, PushSpeed * Time.fixedDeltaTime));
            return;
        }
        _rb.MovePosition(next);

        if (Vector2.Distance(next, _target) < 0.01f)
        {
            _target = _target == _end ? _start : _end;
            _waitTimer = _waitTime;
        }
    }

    private bool ClearCharactersBelow(Vector2 step, out float lift)
    {
        lift = 0f;
        if (!_platformCollider || !_platformCollider.enabled)
            return false;

        Bounds platform = _platformCollider.bounds;
        ContactFilter2D filter = SolidContacts(_platformCollider.gameObject.layer);
        // A platform corner can reach a capsule's rounded shoulder later than its head.
        // Probe further and use the full head height when deciding whether to descend.
        _platformCollider.Cast(step.normalized, filter, _platformHits, step.magnitude + Clearance + ShoulderProbe);

        bool holdPlatform = false;
        foreach (RaycastHit2D contact in _platformHits)
        {
            Collider2D character = contact.collider;
            Rigidbody2D body = contact.rigidbody;
            if (!IsHuntCharacter(body) || character.bounds.center.y >= platform.center.y
                || Physics2D.GetIgnoreCollision(_platformCollider, character))
                continue;

            Bounds bounds = character.bounds;
            float safeBottom = bounds.max.y + Clearance;
            if (platform.min.y + step.y > safeBottom)
                continue;

            ContactFilter2D characterFilter = SolidContacts(character.gameObject.layer);
            if (!TryGetSupportDistance(character, characterFilter, -step.y + Clearance, out float supportDistance))
                continue;

            holdPlatform = true;
            float headroomNeeded = safeBottom - platform.min.y;
            bool needsLift = headroomNeeded > Clearance * 0.25f;
            if (needsLift)
                lift = Mathf.Max(lift, headroomNeeded);

            // A creature can keep hopping into the platform while it lifts. Check the
            // exit at floor height and keep the creature grounded during the push.
            body.TryGetComponent(out IngredientCreature1 creature);
            if (!needsLift || creature != null)
                PushSideways(character, body, characterFilter, platform, step.x, creature, supportDistance);
        }
        return holdPlatform;
    }

    private bool TryGetSupportDistance(Collider2D character, ContactFilter2D filter, float distance, out float supportDistance)
    {
        character.Cast(Vector2.down, filter, _characterHits, distance);
        foreach (RaycastHit2D hit in _characterHits)
        {
            if (hit.normal.y >= 0.5f && hit.rigidbody != _rb
                && !Physics2D.GetIgnoreCollision(character, hit.collider))
            {
                supportDistance = hit.distance;
                return true;
            }
        }
        supportDistance = 0f;
        return false;
    }

    private void PushSideways(Collider2D character, Rigidbody2D body, ContactFilter2D filter,
        Bounds platform, float platformStepX, IngredientCreature1 creature, float supportDistance)
    {
        Bounds bounds = character.bounds;
        if (creature != null)
            bounds.center += Vector3.down * supportDistance;
        float left = bounds.max.x - (platform.min.x + Mathf.Min(platformStepX, 0f)) + Clearance;
        float right = platform.max.x + Mathf.Max(platformStepX, 0f) - bounds.min.x + Clearance;
        float nearer = left <= right ? -left : right;
        float farther = left <= right ? right : -left;

        // Prefer an empty exit. If characters share the only exit, allow ordinary
        // body contact to move them along it together once there is room for both.
        if (!TryFindExit(character, bounds, filter, nearer, farther, false, out float displacement)
            && !TryFindExit(character, bounds, filter, nearer, farther, true, out displacement))
            return;

        float speed = Mathf.Clamp(displacement / Time.fixedDeltaTime, -PushSpeed, PushSpeed);
        if (creature != null)
            creature.ApplyPlatformPush(speed);
        else
            body.linearVelocity = new Vector2(speed, body.linearVelocity.y);
    }

    private bool TryFindExit(Collider2D character, Bounds bounds, ContactFilter2D filter,
        float nearer, float farther, bool canMoveCharacters, out float displacement)
    {
        displacement = nearer;
        if (SideIsClear(character, bounds, filter, nearer, canMoveCharacters))
            return true;

        displacement = farther;
        return SideIsClear(character, bounds, filter, farther, canMoveCharacters);
    }

    private bool SideIsClear(Collider2D character, Bounds bounds, ContactFilter2D filter,
        float displacement, bool canMoveCharacters)
    {
        // Exclude the floor and wall already touching the character from the start
        // of the sweep. Extend the cast to cover the original leading edge.
        Vector2 size = new(Mathf.Max(Clearance, bounds.size.x - 2f * Clearance),
            Mathf.Max(Clearance, bounds.size.y - 2f * Clearance));
        Vector2 direction = Vector2.right * Mathf.Sign(displacement);
        float distance = Mathf.Abs(displacement) + (bounds.size.x - size.x) * 0.5f;
        float checkedDistance;
        _charactersInExit.Clear();
        do
        {
            checkedDistance = distance;
            Physics2D.BoxCast(bounds.center, size, 0f, direction, filter, _characterHits, checkedDistance);
            foreach (RaycastHit2D hit in _characterHits)
            {
                Rigidbody2D obstacle = hit.rigidbody;
                if (obstacle == character.attachedRigidbody || obstacle == _rb
                    || Physics2D.GetIgnoreCollision(character, hit.collider))
                    continue;

                if (!canMoveCharacters || !IsHuntCharacter(obstacle)
                    || (obstacle.constraints & RigidbodyConstraints2D.FreezePositionX) != 0)
                    return false;

                // Check that the exit has space beyond the platform for this body as well.
                if (_charactersInExit.Add(obstacle))
                    distance += hit.collider.bounds.size.x + Clearance;
            }
        }
        while (distance > checkedDistance);
        return true;
    }

    private static bool IsHuntCharacter(Rigidbody2D body) => body && body.bodyType == RigidbodyType2D.Dynamic
        && (body.CompareTag("Player") || body.TryGetComponent<IngredientCreature1>(out _));

    private static ContactFilter2D SolidContacts(int layer)
    {
        ContactFilter2D filter = new() { useTriggers = false };
        filter.SetLayerMask(Physics2D.GetLayerCollisionMask(layer));
        return filter;
    }

    private void OnCollisionEnter2D(Collision2D hit) => UpdateRider(hit);
    private void OnCollisionStay2D(Collision2D hit) => UpdateRider(hit);

    private void UpdateRider(Collision2D hit)
    {
        // Normal platforms carry players standing on top. Launchers use physics to launch them.
        if (IsLauncher || !hit.rigidbody || !hit.rigidbody.CompareTag("Player") || !_platformCollider)
            return;

        Bounds platform = _platformCollider.bounds;
        Bounds player = hit.collider.bounds;
        if (player.center.y > platform.center.y)
        {
            for (int i = 0; i < hit.contactCount; i++)
            {
                ContactPoint2D contact = hit.GetContact(i);
                if (contact.point.y < platform.max.y - Clearance || Mathf.Abs(contact.normal.y) < 0.5f)
                    continue;

                if (_rider != hit.rigidbody)
                {
                    ReleaseRider();
                    _rider = hit.rigidbody;
                    _riderParent = _rider.transform.parent;
                    _rider.transform.SetParent(transform);
                }
                return;
            }
        }

        if (_rider == hit.rigidbody)
            ReleaseRider();
    }

    private void OnCollisionExit2D(Collision2D hit)
    {
        if (_rider == hit.rigidbody)
            ReleaseRider();
    }

    private void OnDisable() => ReleaseRider();

    private void ReleaseRider()
    {
        if (_rider && _rider.transform.parent == transform)
            _rider.transform.SetParent(_riderParent);
        _rider = null;
        _riderParent = null;
    }

    private void OnDrawGizmos()
    {
        Vector3 from = Application.isPlaying ? (Vector3)_start : transform.position;
        Gizmos.color = IsLauncher ? Color.magenta : Color.cyan;
        Gizmos.DrawLine(from, from + (Vector3)_offset);
        Gizmos.DrawWireCube(from + (Vector3)_offset, new Vector3(1f, 0.2f, 0f));
    }
}
