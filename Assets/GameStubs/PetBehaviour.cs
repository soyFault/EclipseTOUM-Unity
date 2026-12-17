using UnityEngine;

public class PetBehaviour : MonoBehaviour
{
    public PowerTools.SpriteAnim animator;

    public new Rigidbody2D rigidbody;

    public new Collider2D collider;

    public float yOffset = -0.1f;

    public Transform pettingHandPosition;

    public AnimationClip idleClip;

    public AnimationClip sadClip;

    public AnimationClip scaredClip;

    public AnimationClip walkClip;

    public AnimationClip petClip;

    public SpriteRenderer[] renderers;

    public SpriteRenderer[] shadows;
}