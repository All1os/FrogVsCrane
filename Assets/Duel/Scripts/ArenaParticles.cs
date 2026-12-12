using UnityEngine;

namespace DuelPrep
{
    /// <summary>
    /// Particle System effects for every attack.
    /// Emit() is called on the frame an attack becomes active, so the sparks match the hit.
    /// </summary>
    public class ArenaParticles : MonoBehaviour
    {
        public ParticleSystem playerSlash;
        public ParticleSystem bossSlash;
        public ParticleSystem orbTrail;

        [Header("Read by the self test")]
        public int emittedTotal;

        static readonly Color PlayerColor = new Color(0.45f, 1f, 0.62f);
        static readonly Color BossColor = new Color(1f, 0.22f, 0.30f);

        // Own random, so the boss AI's Random sequence stays the same
        readonly System.Random rng = new System.Random(1234);

        float Range(float a, float b) => a + (float)rng.NextDouble() * (b - a);

        /// <summary>Sparks along the swing of a freshly spawned attack hitbox.</summary>
        public void EmitAttack(ActiveHitbox hb)
        {
            bool player = hb.team == Team.Player;
            var ps = player ? playerSlash : bossSlash;
            if (!ps) return;
            Rect r = hb.WorldRect;
            Color tint = player ? PlayerColor : BossColor;
            // Heavier attacks throw more sparks: 8, plus 4 per point of damage, at most 30.
            int count = Mathf.Clamp(8 + Mathf.RoundToInt(hb.spec.damage * 4f), 8, 30);
            for (int i = 0; i < count; i++)
            {
                // Fan the sparks from high to low in the facing direction, like the arc of a sword cut.
                float t = count > 1 ? i / (count - 1f) : 0.5f;
                float angle = Mathf.Lerp(70f, -35f, t) * Mathf.Deg2Rad;
                var dir = new Vector2(Mathf.Cos(angle) * hb.facing, Mathf.Sin(angle));
                var p = new ParticleSystem.EmitParams
                {
                    position = new Vector3(r.center.x + Range(-0.4f, 0.4f) * r.width, r.center.y + Range(-0.4f, 0.4f) * r.height, 0f),
                    velocity = dir * Range(2.5f, 6.5f),
                    startColor = (i % 4 == 0) ? Color.white : tint,
                    startSize = Range(0.06f, 0.13f),
                    startLifetime = Range(0.18f, 0.38f)
                };
                ps.Emit(p, 1);
            }
            emittedTotal += count;
        }

        /// <summary>One trail pixel behind a flying orb.</summary>
        public void EmitOrbTrail(Vector2 pos, Vector2 vel, Team team)
        {
            if (!orbTrail) return;
            var p = new ParticleSystem.EmitParams
            {
                position = new Vector3(pos.x + Range(-0.12f, 0.12f), pos.y + Range(-0.12f, 0.12f), 0f),
                velocity = new Vector3(-Mathf.Sign(vel.x) * Range(0.3f, 1.2f), Range(-0.3f, 0.6f), 0f),
                startColor = team == Team.Player ? PlayerColor : BossColor,
                startSize = Range(0.05f, 0.10f),
                startLifetime = Range(0.20f, 0.35f)
            };
            orbTrail.Emit(p, 1);
            emittedTotal++;
        }

        /// <summary>Radial pop when an orb is fired, hits or expires.</summary>
        public void EmitBurst(Vector2 pos, Team team, int count)
        {
            if (!orbTrail) return;
            Color tint = team == Team.Player ? PlayerColor : BossColor;
            for (int i = 0; i < count; i++)
            {
                float a = Range(0f, Mathf.PI * 2f);
                var p = new ParticleSystem.EmitParams
                {
                    position = new Vector3(pos.x, pos.y, 0f),
                    velocity = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f) * Range(1.5f, 4.5f),
                    startColor = (i % 3 == 0) ? Color.white : tint,
                    startSize = Range(0.06f, 0.12f),
                    startLifetime = Range(0.20f, 0.40f)
                };
                orbTrail.Emit(p, 1);
            }
            emittedTotal += count;
        }

        public void ClearAll()
        {
            if (playerSlash) playerSlash.Clear();
            if (bossSlash) bossSlash.Clear();
            if (orbTrail) orbTrail.Clear();
        }

        /// <summary>Shared settings for the three systems.</summary>
        public static void Configure(ParticleSystem ps, Material material, float gravity)
        {
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = true;          // runs idle; Emit() adds the particles
            main.startLifetime = 0.3f;
            main.startSpeed = 0f;
            main.startSize = 0.09f;
            main.gravityModifier = gravity;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 800;

            var emission = ps.emission;
            emission.rateOverTime = 0f;       // no automatic emission

            var shape = ps.shape;
            shape.enabled = false;

            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.2f));

            var col = ps.colorOverLifetime;
            col.enabled = true;
            var fade = new Gradient();
            fade.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.55f), new GradientAlphaKey(0f, 1f) });
            col.color = new ParticleSystem.MinMaxGradient(fade);

            var drag = ps.limitVelocityOverLifetime;
            drag.enabled = true;
            drag.drag = 2.5f;                 // sparks slow down instead of flying off screen

            var renderer = ps.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.sharedMaterial = material;
            renderer.sortingOrder = 16;       // above both fighters (boss orbs draw at 14)
        }
    }
}
