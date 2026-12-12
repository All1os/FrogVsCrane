using System.Collections.Generic;
using UnityEngine;

namespace DuelPrep
{
    public enum Team { Player, Boss }

    /// <summary>A live attack hitbox for one fighter.</summary>
    public class ActiveHitbox
    {
        public Team team;
        public AttackSpec spec;
        public Vector2 origin;
        public float facing;
        public int remainingFrames;
        public bool hasHitTarget;
        public bool clashed;
        public bool followOwner;
        public bool isAirDown;
        public bool fxEmitted; // ArenaParticles burst already spawned for this hitbox

        public Rect WorldRect => spec.hitboxPx.ToWorldRect(origin, facing, BossFightDatabase.PPU);
    }

    /// <summary>Boss projectile.</summary>
    public class EnergyOrb
    {
        public Team team;
        public Vector2 pos;
        public Vector2 vel;
        public AttackSpec spec;
        public int lifeFrames;
        public SpriteRenderer sr;
        public BoxCollider2D hitCollider;

        public static EnergyOrb Launch(BossFightDatabase db, Team team, Vector2 position, float facing)
        {
            bool hostile = team == Team.Boss;
            var renderer = new GameObject(hostile ? "BossOrb" : "PlayerOrb").AddComponent<SpriteRenderer>();
            renderer.sortingOrder = 14;
            if (db.playerSkillThrowOrb?.frames?.Length > 0)
                renderer.sprite = db.playerSkillThrowOrb.frames[0];
            renderer.flipX = facing < 0f;
            renderer.transform.position = position;
            if (hostile)
            {
                // The orb's artwork is green. Swap its channels to keep even the dark outline visible in red.
                renderer.sharedMaterial = db.bossMaterial;
                var properties = new MaterialPropertyBlock();
                properties.SetFloat("_SwapRedGreen", 1f);
                properties.SetFloat("_UsePalette", 0f);
                renderer.SetPropertyBlock(properties);
            }
            else renderer.color = new Color(0.65f, 0.98f, 1f);

            // Projectile: kinematic Rigidbody2D + trigger box; ResolveOrbs queries it.
            var body = renderer.gameObject.AddComponent<Rigidbody2D>();
            body.bodyType = RigidbodyType2D.Kinematic;
            body.gravityScale = 0f;
            var trigger = renderer.gameObject.AddComponent<BoxCollider2D>();
            trigger.isTrigger = true;
            trigger.size = new Vector2(0.70f, 0.50f);

            return new EnergyOrb
            {
                team = team, pos = position, vel = new Vector2(facing * 11f * CombatMath.PxToWorld, 0f),
                spec = db.atkPlayerSkillThrow, lifeFrames = 180, sr = renderer, hitCollider = trigger
            };
        }

        public Rect WorldRect => new Rect(pos.x - 0.35f, pos.y - 0.25f, 0.70f, 0.50f);
    }

    /// <summary>60 Hz sprite player with hit-frame checks.</summary>
    public class FrameAnimator
    {
        public SpriteClip clip;
        public float index;
        public float prevIndex;
        public float speed = 1f;
        public bool loop = true;
        public bool ended;
        // Fired on clip change (AnimatorBridge listens)
        public System.Action<SpriteClip> onClipChanged;

        public void SetClip(SpriteClip newClip, float startFrame = 0f, float playSpeed = 1f, bool shouldLoop = true)
        {
            if (clip == newClip && !ended)
            {
                speed = playSpeed;
                loop = shouldLoop;
                return;
            }
            ForceClip(newClip, startFrame, playSpeed, shouldLoop);
        }

        public void ForceClip(SpriteClip newClip, float startFrame = 0f, float playSpeed = 1f, bool shouldLoop = true)
        {
            clip = newClip;
            index = startFrame;
            prevIndex = startFrame - 0.001f;
            speed = playSpeed;
            loop = shouldLoop;
            ended = false;
            onClipChanged?.Invoke(newClip);
        }

        public int FrameCount => (clip != null && clip.frames != null) ? clip.frames.Length : 1;

        public void Step60Hz()
        {
            prevIndex = index;
            if (clip == null || clip.frames == null || clip.frames.Length == 0) { ended = true; return; }
            index += speed;
            if (index >= clip.frames.Length)
            {
                if (loop)
                {
                    index %= clip.frames.Length;
                }
                else
                {
                    index = clip.frames.Length - 0.001f;
                    ended = true;
                }
            }
        }

        public bool HitFrame(float targetFrame)
        {
            return prevIndex < targetFrame && index >= targetFrame;
        }

        public bool BeforeFrame(float targetFrame) => index < targetFrame;
        public bool AfterFrame(float targetFrame) => index >= targetFrame;
        public bool InFrameRange(float startFrame, float endFrame) => index >= startFrame && index <= endFrame;
        public bool Ended => ended;

        public Sprite CurrentSprite
        {
            get
            {
                if (clip == null || clip.frames == null || clip.frames.Length == 0) return null;
                int i = Mathf.Clamp(Mathf.FloorToInt(index), 0, clip.frames.Length - 1);
                return clip.frames[i];
            }
        }
    }

    /// <summary>Pixel/world unit conversion and small helpers.</summary>
    public static class CombatMath
    {
        public const float PPU = BossFightDatabase.PPU;
        public const float PxToWorld = 1f / PPU;

        // Arena horizontal bounds (1312px = 41 units -> -20.5 .. +20.5)
        public const float ArenaLeft = -20.5f;
        public const float ArenaRight = 20.5f;

        // Speeds in px/frame, converted to world units
        public const float Gravity = 0.25f * PxToWorld;
        public const float RunAccel = 0.8f * PxToWorld;
        public const float RunFric = 0.8f * PxToWorld;
        public const float AirAccel = 0.8f * PxToWorld;
        public const float AirFric = 0.8f * PxToWorld;
        public const float JumpSpeed = 6.0f * PxToWorld;     // +Y up in Unity
        public const float DoubleJumpSpeed = 6.0f * PxToWorld;
        public const float MaxFallSpeed = 14.0f * PxToWorld;

        public static float Approach(float current, float target, float delta)
        {
            if (current < target) return Mathf.Min(current + delta, target);
            if (current > target) return Mathf.Max(current - delta, target);
            return target;
        }
    }
}
