using System.Security.Cryptography.X509Certificates;
using UnityEngine;

public class PlayerMovement : MonoBehaviour
{
    [SerializeField] private float moveSpeed = 5f;
    [SerializeField] private Transform visualRoot;
    [SerializeField] private float turnSpeed = 360f;

    private Rigidbody rb;
    private Vector3 movement;

    private void Awake()
    {
        rb = GetComponent<Rigidbody>();
    }

    private void Update()
    {
        if (BlocksPlayerWhileOpen.IsBlocked)
        {
            movement = Vector3.zero;
            return;
        }


        float horizontal = Input.GetAxisRaw("Horizontal");
        float vertical = Input.GetAxisRaw("Vertical");

            Camera activeCamera = Camera.main;
            Vector3 cameraForward = activeCamera != null
                ? Vector3.ProjectOnPlane(activeCamera.transform.forward, Vector3.up).normalized
                : Vector3.forward;
            Vector3 cameraRight = activeCamera != null
                ? Vector3.ProjectOnPlane(activeCamera.transform.right, Vector3.up).normalized
                : Vector3.right;

            movement = (cameraRight * horizontal + cameraForward * vertical).normalized;
    }

    private void FixedUpdate()
    {
        if (movement.sqrMagnitude > 0.01f)
        {
            Quaternion targetRotation = Quaternion.LookRotation(movement, Vector3.up);

            visualRoot.rotation = Quaternion.RotateTowards(
                visualRoot.rotation,
                targetRotation,
                turnSpeed * Time.fixedDeltaTime
            );
        }
        Vector3 velocity = movement * moveSpeed;
        velocity.y = rb.linearVelocity.y;   // keep gravity working
        rb.linearVelocity = velocity;
    }
}