using UnityEngine;

public class CreatureAnimationDriver : MonoBehaviour
{
    Animator anim;
    SpriteRenderer spriteRenderer;

    public void PlaySpecial() { if (anim) anim.SetTrigger("Special"); }

    void Awake()
    {
        anim = GetComponentInChildren<Animator>();
        spriteRenderer = GetComponentInChildren<SpriteRenderer>();
    }

    public void SetRunning(bool v) { if (anim) anim.SetBool("IsRunning", v); }
    public void SetJumping(bool v) { if (anim) anim.SetBool("IsJumping", v); }
    public void SetStunned(bool v) { if (anim) anim.SetBool("Stunned", v); }

    public void SetFacing(float horizontalDirection)
    {
        if (spriteRenderer && Mathf.Abs(horizontalDirection) > 0.05f)
            spriteRenderer.flipX = horizontalDirection < 0f;
    }

    public void PlayCaught()
    {
        if (!anim) return;
        anim.SetBool("Stunned", false);
        anim.SetBool("IsJumping", false);
        anim.SetTrigger("Caught");
    }
}
