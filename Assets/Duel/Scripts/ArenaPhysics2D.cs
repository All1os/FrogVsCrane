using System.Collections.Generic;
using UnityEngine;

namespace DuelPrep
{
    /// <summary>
    /// Each fighter: kinematic Rigidbody2D, solid hurtbox collider, trigger hitbox.
    /// Hits are Physics2D overlap queries run inside the 60 Hz step: trigger callbacks
    /// run on FixedUpdate and could miss a hitbox that lasts one frame.
    /// </summary>
    public class ArenaPhysics2D : MonoBehaviour
    {
        public BossFightDirector director;

        public Rigidbody2D playerRb;
        public BoxCollider2D playerHurtCollider;
        public BoxCollider2D playerHitTrigger;

        public Rigidbody2D bossRb;
        public BoxCollider2D bossHurtCollider;
        public BoxCollider2D bossHitTrigger;

        public int triggerOverlapCount { get; private set; }

        readonly List<Collider2D> overlapResults = new List<Collider2D>();
        ContactFilter2D solidOnly;
        ContactFilter2D withTriggers; // blade vs projectile: both are triggers
        bool filterReady;

        /// <summary>Syncs colliders so the Scene view matches the fight.</summary>
        public void SyncAll()
        {
            if (!director || !director.player || !director.boss) return;
            SyncHurtboxes();
            ShowFirstActiveHitbox(playerHitTrigger, director.hitboxes, Team.Player);
            ShowFirstActiveHitbox(bossHitTrigger, director.hitboxes, Team.Boss);
        }

        /// <summary>Moves hurtbox colliders to the current poses.</summary>
        public void SyncHurtboxes()
        {
            if (!director || !director.player || !director.boss) return;
            SyncFighter(director.player.transform, playerHurtCollider, director.player.Hurtbox);
            SyncFighter(director.boss.transform, bossHurtCollider, director.boss.Hurtbox);
            // autoSyncTransforms is off by default: push the moved transforms into the physics world now.
            Physics2D.SyncTransforms();
        }

        /// <summary>Sword hitbox vs target hurtbox (Physics2D).</summary>
        public bool HitboxTouches(ActiveHitbox hb, Collider2D target)
        {
            var trigger = hb.team == Team.Player ? playerHitTrigger : bossHitTrigger;
            if (!trigger || !target || !target.enabled) return false;
            PlaceTrigger(trigger, hb.WorldRect);
            Physics2D.SyncTransforms();
            return Touches(trigger, target);
        }

        /// <summary>Sword hitbox vs a trigger collider such as a projectile (Physics2D).</summary>
        public bool HitboxTouchesTrigger(ActiveHitbox hb, Collider2D targetTrigger)
        {
            var trigger = hb.team == Team.Player ? playerHitTrigger : bossHitTrigger;
            if (!trigger || !targetTrigger || !targetTrigger.enabled) return false;
            PlaceTrigger(trigger, hb.WorldRect);
            Physics2D.SyncTransforms();
            EnsureFilter();
            overlapResults.Clear();
            trigger.Overlap(withTriggers, overlapResults);
            return overlapResults.Contains(targetTrigger);
        }

        /// <summary>Collider vs target (Physics2D).</summary>
        public bool ColliderTouches(Collider2D shape, Collider2D target)
        {
            if (!shape || !target || !target.enabled) return false;
            Physics2D.SyncTransforms();
            return Touches(shape, target);
        }

        /// <summary>Box query for lightning, which has no collider.</summary>
        public bool BoxTouches(Rect worldBox, Collider2D target)
        {
            if (!target || !target.enabled) return false;
            EnsureFilter();
            overlapResults.Clear();
            Physics2D.OverlapBox(worldBox.center, worldBox.size, 0f, solidOnly, overlapResults);
            return overlapResults.Contains(target);
        }

        bool Touches(Collider2D shape, Collider2D target)
        {
            EnsureFilter();
            overlapResults.Clear();
            shape.Overlap(solidOnly, overlapResults);
            return overlapResults.Contains(target);
        }

        void EnsureFilter()
        {
            if (filterReady) return;
            // Hurtboxes are solid colliders; leave out other triggers (the opponent's blade, projectiles).
            solidOnly = new ContactFilter2D();
            solidOnly.NoFilter();
            solidOnly.useTriggers = false;
            withTriggers = new ContactFilter2D();
            withTriggers.NoFilter();
            withTriggers.useTriggers = true;
            filterReady = true;
        }

        static void SyncFighter(Transform root, BoxCollider2D hurtCol, Rect worldHurt)
        {
            // The Kinematic Rigidbody2D sits on this same transform, so it follows the transform when
            // Physics2D.SyncTransforms() runs. The 60 Hz simulation owns the movement.
            if (!root || !hurtCol) return;
            hurtCol.offset = worldHurt.center - (Vector2)root.position;
            hurtCol.size = new Vector2(Mathf.Max(0.1f, worldHurt.width), Mathf.Max(0.1f, worldHurt.height));
        }

        static void PlaceTrigger(BoxCollider2D trig, Rect r)
        {
            trig.transform.position = new Vector3(r.center.x, r.center.y, 0f);
            trig.offset = Vector2.zero;
            trig.size = new Vector2(Mathf.Max(0.1f, r.width), Mathf.Max(0.1f, r.height));
            if (!trig.enabled) trig.enabled = true;
        }

        static void ShowFirstActiveHitbox(BoxCollider2D trig, List<ActiveHitbox> hitboxes, Team team)
        {
            if (!trig) return;
            for (int i = 0; i < hitboxes.Count; i++)
            {
                if (hitboxes[i].team != team) continue;
                PlaceTrigger(trig, hitboxes[i].WorldRect);
                return;
            }
            if (trig.enabled) trig.enabled = false;
        }

        public void NotifyTriggerHit()
        {
            triggerOverlapCount++;
        }
    }
}
