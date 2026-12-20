using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(Animator))]
public sealed class PlayerRigAnimation : MonoBehaviour
{
    private PlayerController player;
    private Animator animator;
    private int attackLayerIndex = -1;
    private static readonly int Running = Animator.StringToHash("IsRunning");
    private static readonly int Grounded = Animator.StringToHash("IsGrounded");
    private static readonly int Attack = Animator.StringToHash("Attack");

    private void Awake()
    {
        animator = GetComponent<Animator>();
        attackLayerIndex = animator.GetLayerIndex("Upper Body Attack");
        // The imported rig may contain a disabled controller of its own.
        player = transform.parent != null ? transform.parent.GetComponentInParent<PlayerController>() : null;
    }

    private void Update()
    {
        if (attackLayerIndex >= 0)
        {
            bool idle = player != null && player.CurrentState == PlayerController.PlayerState.Idle;
            animator.SetLayerWeight(attackLayerIndex, idle ? 1f : 0f);
        }

        if (player == null) return;
        animator.SetBool(Running, player.CurrentState == PlayerController.PlayerState.Running);
        animator.SetBool(Grounded, player.IsGrounded);
    }

    public void PlayAttack()
    {
        if (animator != null) animator.SetTrigger(Attack);
    }
}
