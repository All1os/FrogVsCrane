using System.Collections.Generic;
using UnityEngine;

namespace DuelPrep
{
    /// <summary>The crane boss: AI, 9 attacks, orbs, 3 phases, warnings, hurt and death.</summary>
    public class BossFighter : MonoBehaviour
    {
        public enum State
        {
            Hidden,
            Intro,
            Chase,
            Attack,
            Hurt,
            ParryStun,
            ComboEscape,
            GetupTeleport,
            PhaseTransition,
            Defeat
        }

        public const float OriginOffsetY = 47f / BossFightDatabase.PPU; // Feet sit at y=0
        static readonly PixelBox HurtboxPx = new PixelBox(-17f, 19f, -37f, 47f);

        public SpriteRenderer sr;
        public BossFightDatabase db;
        public ArenaAudio audioSys;
        public ArenaVfx vfx;
        public ArenaCamera cam;
        [System.NonSerialized] public ArenaGamepad gamepad;

        public State state = State.Chase;
        public BossMove currentMove;
        public Vector2 pos;
        public Vector2 vel;
        public float facing = -1f;
        public bool onGround = true;

        // Each phase has its own HP bar; at 0 it refills and the next phase starts
        public const int MaxPhases = 3;
        public int currentPhase = 1; // 1, 2, 3
        public float maxHp = 35f;
        public float hp = 35f;
        public float threshold1 = 80f, threshold2 = 45f, threshold3 = 10f;
        public int phaseTransitionTick;
        int pendingNextPhase;
        const int PhaseTransitionDuration = 68;  // phase change length (~1.1 s)

        public static float GetPhaseBaseHp(int phase)
        {
            switch (phase)
            {
                case 1: return 35f;
                case 2: return 40f;
                default: return 45f;
            }
        }

        public float GetPhaseMaxHp(int phase)
        {
            return GetPhaseBaseHp(phase);
        }

        // AI timers and counters
        public float attackCDMax = 300f;
        public float attackCD = 90f;
        public float attackCDRangeRate = 5f;
        public int attackChoice;
        public int attackChoiceAlarm = 100;
        public int sequence;
        public int sequenceMax = 2;
        public int sequenceMaxDash = 2;
        public int dashAttackPrepareChoiceAlarm = 1800;
        public int dashAttackChargeAlarm;
        public int forceDashAttackPH;
        public int comboHitsTaken;
        public int comboEscapeMax = 4;
        public int counterCooldown;
        public int lightningTimer = 360;
        public int subPhase;
        public int stunFrames;
        public int flashFrames;     // white body flash: taking a hit
        public int warnFlashFrames; // extra warning blink on sword and crest
        // Warnings use their own colour so they never look like the white hit flash.
        public static readonly Color WarnColor = new Color(1f, 0.54f, 0f); // #FF8A00 amber: reads against the red crane
        public bool inTeleportCharge;
        int afterImageTick;
        int footstepTick;
        int auraTick;
        int introTick;
        int defeatTick;

        [Header("Attack warnings")]
        [Tooltip("Seconds the blade blinks before a parryable attack lands.")]
        public float warnLeadSec = 0.30f;
        [Tooltip("Seconds the red X shows before an unparryable attack lands.")]
        public float unparryWarnLeadSec = 0.60f;
        [Tooltip("Frames the blade glows before the hit: the parry window (11 normal, 18 easy parry).")]
        public int glintLeadFrames = 11;
        [Tooltip("Frames the blade keeps glowing (12 normal, 19 easy parry).")]
        public int glintDurationFrames = 12;
        [Tooltip("Height of the red X above the crane.")]
        public float warnHeightOffset = 2.05f;
        [Tooltip("Wind-up frames before Boss_StringLow swings (18 normal, 28 easy parry).")]
        public int stringLowWindupFrames = 18;

        public void ApplyParryMode(bool easyParry)
        {
            if (easyParry)
            {
                warnLeadSec = 0.55f;
                glintLeadFrames = 18;
                glintDurationFrames = 19;
                stringLowWindupFrames = 28;
            }
            else
            {
                warnLeadSec = 0.30f;
                glintLeadFrames = 11;
                glintDurationFrames = 12;
                stringLowWindupFrames = 18;
            }
        }

        struct PendingTelegraph
        {
            public float hitFrame;
            public bool canParry;
            public bool warnTriggered;
            public bool glintTriggered;
            public bool resolved;
        }

        readonly List<PendingTelegraph> telegraphs = new List<PendingTelegraph>(2);
        SpriteRenderer warnSr;
        int warnPopTick;
        bool bladeWarnActive;
        int bladeWarnTick;
        int glintFramesLeft;
        int stringLowWindup;
        bool holdAnimThisTick;

        public readonly FrameAnimator anim = new FrameAnimator();
        AnimatorBridge animBridge;
        MaterialPropertyBlock mpb;

        public float HpRatio => maxHp > 0f ? hp / maxHp : 0f;
        public Rect Hurtbox => HurtboxPx.ToWorldRect(pos, facing, BossFightDatabase.PPU);
        public bool IsParryStunned => state == State.ParryStun;
        public bool IsInParryGlintWindow => state == State.Attack && glintFramesLeft > 0;
        public bool IsPhaseTransitioning => state == State.PhaseTransition;
        public bool IsDefeated => state == State.Defeat;
        public bool IsAlive => state != State.Defeat && state != State.Hidden && (hp > 0f || state == State.PhaseTransition);

        public void Init(BossFightDatabase database, ArenaAudio a, ArenaVfx v, ArenaCamera c)
        {
            db = database; audioSys = a; vfx = v; cam = c;
            mpb = new MaterialPropertyBlock();
            if (sr && db.bossMaterial) sr.sharedMaterial = db.bossMaterial;
            // Animator draws the sprite; FrameAnimator keeps hit timing
            animBridge = GetComponent<AnimatorBridge>();
            if (animBridge) animBridge.Bind(anim, sr);
            EnsureTelegraphRenderers();
            ResetBoss(new Vector2(6.5f, OriginOffsetY), playIntro: false);
        }

        void EnsureTelegraphRenderers()
        {
            if (!warnSr)
            {
                var wGo = new GameObject("ParryWarningIcon");
                wGo.transform.SetParent(transform, false);
                warnSr = wGo.AddComponent<SpriteRenderer>();
                warnSr.sortingOrder = 30;
                warnSr.enabled = false;
            }
        }

        int WarnLeadFrames => Mathf.Max(glintLeadFrames + 1, Mathf.RoundToInt(warnLeadSec * BossFightDatabase.FPS));
        int UnparryWarnLeadFrames => Mathf.Max(WarnLeadFrames + 6, Mathf.RoundToInt(unparryWarnLeadSec * BossFightDatabase.FPS));

        void ShowWarning(bool canParry)
        {
            EnsureTelegraphRenderers();
            if (canParry)
            {
                // Parryable: the blade blinks, no icon
                bladeWarnActive = true;
                bladeWarnTick = 0;
                HideWarning();
                return;
            }
            // Unparryable (Slam, Counter): red X above the head
            bladeWarnActive = false;
            if (!warnSr || db == null) return;
            warnSr.sprite = db.uiWarnUnparry;
            warnSr.color = Color.white;
            warnSr.enabled = warnSr.sprite != null;
            warnPopTick = 0;
        }

        void HideWarning()
        {
            if (warnSr) warnSr.enabled = false;
        }

        void TriggerBladeGlint()
        {
            bladeWarnActive = false;
            glintFramesLeft = Mathf.Max(1, glintDurationFrames);
            // Teleport dash hides the blade, so the body flashes too
            if (currentMove == BossMove.Teleport) warnFlashFrames = 12;
            if (db != null)
            {
                var clip = db.sfxParryGlint ? db.sfxParryGlint : db.sfxCounterReady;
                audioSys?.PlaySfx(clip, 0.96f, 0.01f);
            }
        }

        public void CancelTelegraphs()
        {
            telegraphs.Clear();
            stringLowWindup = 0;
            bladeWarnActive = false;
            bladeWarnTick = 0;
            glintFramesLeft = 0;
            HideWarning();
        }

        void ScheduleMoveTelegraphs(BossMove move)
        {
            CancelTelegraphs();
            if (db == null) return;
            switch (move)
            {
                case BossMove.StringHigh:
                    telegraphs.Add(new PendingTelegraph { hitFrame = 44f, canParry = db.atkBossStringHigh1.canParry });
                    telegraphs.Add(new PendingTelegraph { hitFrame = 55f, canParry = db.atkBossStringHigh2.canParry });
                    break;
                case BossMove.StringLow:
                    stringLowWindup = Mathf.Max(0, stringLowWindupFrames);
                    telegraphs.Add(new PendingTelegraph { hitFrame = 10f, canParry = db.atkBossStringLow2.canParry });
                    break;
                case BossMove.High:
                    telegraphs.Add(new PendingTelegraph { hitFrame = 59f, canParry = db.atkBossHigh.canParry });
                    break;
                case BossMove.Low:
                    telegraphs.Add(new PendingTelegraph { hitFrame = 59f, canParry = db.atkBossLow1.canParry });
                    telegraphs.Add(new PendingTelegraph { hitFrame = 66f, canParry = db.atkBossLow2.canParry });
                    break;
                case BossMove.Dash:
                    telegraphs.Add(new PendingTelegraph { hitFrame = 59f, canParry = db.atkBossDash.canParry });
                    break;
                case BossMove.Slam:
                    telegraphs.Add(new PendingTelegraph { hitFrame = 99f, canParry = db.atkBossSlam.canParry });
                    break;
                case BossMove.Uppercut:
                    telegraphs.Add(new PendingTelegraph { hitFrame = 29f, canParry = db.atkBossUppercut.canParry });
                    break;
                case BossMove.Counter:
                    telegraphs.Add(new PendingTelegraph { hitFrame = 80f, canParry = db.atkBossCounter.canParry });
                    break;
            }
        }

        void UpdateTelegraphs()
        {
            if (state != State.Attack)
            {
                CancelTelegraphs();
                return;
            }
            if (stringLowWindup > 0) return;

            for (int i = 0; i < telegraphs.Count; i++)
            {
                var t = telegraphs[i];
                if (t.resolved) continue;

                int warnLead = t.canParry ? WarnLeadFrames : UnparryWarnLeadFrames;
                float remaining = t.hitFrame - anim.index;
                if (!t.warnTriggered && remaining <= warnLead && remaining > 0f)
                {
                    t.warnTriggered = true;
                    ShowWarning(t.canParry);
                }
                if (t.canParry && !t.glintTriggered && remaining <= glintLeadFrames && remaining > 0f)
                {
                    t.glintTriggered = true;
                    TriggerBladeGlint();
                }
                if (anim.index >= t.hitFrame)
                {
                    t.resolved = true;
                    bool anotherActive = false;
                    for (int j = i + 1; j < telegraphs.Count; j++)
                        if (!telegraphs[j].resolved && telegraphs[j].warnTriggered) { anotherActive = true; break; }
                    if (!anotherActive)
                    {
                        bladeWarnActive = false;
                        HideWarning();
                    }
                }
                telegraphs[i] = t;
            }
        }

        /// <summary>Defeat cutscene: the director moves the crane, its own Animator still draws it, so Dead plays.</summary>
        public void StepCutscenePose(Vector2 position, bool faceLeft, float alpha)
        {
            pos = position;
            vel = Vector2.zero;
            facing = faceLeft ? -1f : 1f;
            flashFrames = 0;
            warnFlashFrames = 0;           // no hit flash or blade glint frozen onto the dying crane
            glintFramesLeft = 0;
            bladeWarnActive = false;
            anim.Step60Hz();
            SyncTransform();
            if (sr) sr.color = new Color(1f, 1f, 1f, alpha);
        }

        public void ResetBoss(Vector2 startPos, bool playIntro)
        {
            if (sr) sr.color = Color.white; // the defeat cutscene fades the crane out

            currentPhase = 1;
            pendingNextPhase = 1;
            phaseTransitionTick = 0;
            maxHp = GetPhaseMaxHp(1);
            hp = maxHp;
            threshold1 = maxHp * 0.80f;
            threshold2 = maxHp * 0.45f;
            threshold3 = maxHp * 0.10f;

            pos = new Vector2(startPos.x, OriginOffsetY);
            vel = Vector2.zero;
            facing = -1f;
            onGround = true;

            attackCDMax = 300f;
            attackCD = 55f;
            attackChoice = Random.Range(0, 2);
            attackChoiceAlarm = 100;
            sequence = 0;
            sequenceMax = 2;
            sequenceMaxDash = 2;
            dashAttackPrepareChoiceAlarm = 1800;
            forceDashAttackPH = 0;
            comboHitsTaken = 0;
            comboEscapeMax = 4;
            counterCooldown = 120;
            lightningTimer = 360;
            subPhase = 0;
            stunFrames = 0;
            flashFrames = 0;
            warnFlashFrames = 0;
            inTeleportCharge = false;
            introTick = 0;
            defeatTick = 0;
            CancelTelegraphs();

            if (playIntro)
            {
                state = State.Intro;
                anim.ForceClip(db.bossStand, 0f, 0.35f, true);
                audioSys?.PlaySfx(db.sfxBossIntroAwaken, 0.9f);
                vfx?.SpawnTeleportBurst(pos);
            }
            else
            {
                state = State.Chase;
                anim.ForceClip(db.bossStand, 0f, 0.35f, true);
            }
            SyncTransform();
        }

        public void StepIdleTutorial(PlayerFighter player)
        {
            if (flashFrames > 0) flashFrames--;
            if (warnFlashFrames > 0) warnFlashFrames--;
            CancelTelegraphs();
            state = State.Chase;
            vel = Vector2.zero;
            pos.y = OriginOffsetY;
            onGround = true;
            if (player != null) facing = player.pos.x >= pos.x ? 1f : -1f;
            anim.SetClip(db.bossStand, 0f, 0.35f, true);
            if (!holdAnimThisTick) anim.Step60Hz();
            SyncTransform();
        }

        public void Step60Hz(PlayerFighter player, List<ActiveHitbox> hitboxes)
        {
            if (flashFrames > 0) flashFrames--;
            if (warnFlashFrames > 0) warnFlashFrames--;
            if (counterCooldown > 0) counterCooldown--;
            if (dashAttackPrepareChoiceAlarm > 0) dashAttackPrepareChoiceAlarm--;

            // Cooldowns and combo lengths per phase
            if (currentPhase <= 1)
            {
                sequenceMax = 2;
                sequenceMaxDash = 2;
                comboEscapeMax = 4;
                attackCDMax = 300f;
            }
            else if (currentPhase == 2)
            {
                sequenceMax = 4;
                sequenceMaxDash = 1;
                comboEscapeMax = 3;
                attackCDMax = 200f;
                if (forceDashAttackPH < 1)
                {
                    dashAttackPrepareChoiceAlarm = 0;
                    forceDashAttackPH = 1;
                }
            }
            else
            {
                sequenceMax = 6;
                sequenceMaxDash = 2;
                comboEscapeMax = 6;
                attackCDMax = 150f;
                if (forceDashAttackPH < 2)
                {
                    dashAttackPrepareChoiceAlarm = 0;
                    forceDashAttackPH = 2;
                }
                vfx?.SetUpwardRain(true);

                // Phase 3: a lightning strike every 300 to 480 ticks
                if (IsAlive && state != State.Intro && state != State.PhaseTransition)
                {
                    lightningTimer--;
                    if (lightningTimer <= 0)
                    {
                        lightningTimer = 300 + Random.Range(0, 180);
                        float lx = Mathf.Clamp(player.pos.x + Random.Range(-4.5f, 4.5f), CombatMath.ArenaLeft + 1.5f, CombatMath.ArenaRight - 1.5f);
                        vfx?.SpawnLightning(lx, 85, audioSys);
                    }
                }
            }

            inTeleportCharge = false;
            holdAnimThisTick = false;
            if (state != State.Attack && (telegraphs.Count > 0 || (warnSr && warnSr.enabled) || bladeWarnActive || glintFramesLeft > 0))
                CancelTelegraphs();

            switch (state)
            {
                case State.Hidden:
                    return;

                case State.Intro:
                    StepIntro();
                    break;

                case State.Chase:
                    StepChase(player);
                    break;

                case State.Attack:
                    StepAttack(player, hitboxes);
                    break;

                case State.Hurt:
                    vel.x = CombatMath.Approach(vel.x, 0f, CombatMath.RunFric * 0.6f);
                    vel.y = CombatMath.Approach(vel.y, -CombatMath.MaxFallSpeed, CombatMath.Gravity);
                    stunFrames--;
                    if (stunFrames <= 0)
                    {
                        if (comboHitsTaken >= comboEscapeMax) StartComboEscape(player);
                        else state = State.Chase;
                    }
                    break;

                case State.ParryStun:
                    vel.x = CombatMath.Approach(vel.x, 0f, CombatMath.RunFric * 0.5f);
                    vel.y = CombatMath.Approach(vel.y, -CombatMath.MaxFallSpeed, CombatMath.Gravity);
                    stunFrames--;
                    if (stunFrames <= 0) state = State.Chase;
                    break;

                case State.ComboEscape:
                    vel.y = CombatMath.Approach(vel.y, -CombatMath.MaxFallSpeed, CombatMath.Gravity);
                    if (anim.Ended || (onGround && anim.index > 3f))
                    {
                        comboHitsTaken = 0;
                        state = State.Chase;
                        attackCD = Mathf.Min(attackCD, 30f);
                    }
                    break;

                case State.GetupTeleport:
                    vel = Vector2.zero;
                    stunFrames--;
                    if (stunFrames <= 0)
                    {
                        vfx?.SpawnTeleportBurst(pos);
                        pos.x = Mathf.Clamp(player.pos.x + (Random.value < 0.5f ? -4.5f : 4.5f), CombatMath.ArenaLeft + 1f, CombatMath.ArenaRight - 1f);
                        vfx?.SpawnTeleportBurst(pos);
                        audioSys?.PlaySfx(db.sfxTeleport, 0.85f);
                        state = State.Chase;
                        attackCD = 30f;
                    }
                    break;

                case State.PhaseTransition:
                    StepPhaseTransition(player);
                    break;

                case State.Defeat:
                    StepDefeat();
                    break;
            }

            // Integrate physics
            pos += vel;
            pos.x = Mathf.Clamp(pos.x, CombatMath.ArenaLeft, CombatMath.ArenaRight);
            if (pos.y <= OriginOffsetY)
            {
                pos.y = OriginOffsetY;
                vel.y = 0f;
                onGround = true;
            }
            else
            {
                onGround = false;
            }

            // White after-images behind the crane
            afterImageTick++;
            if (IsAlive && (state == State.Attack || Mathf.Abs(vel.x) > 0.22f) && (afterImageTick % 2 == 0))
            {
                vfx?.SpawnAfterImage(anim.CurrentSprite, new Vector3(pos.x, pos.y, 0f), facing < 0f, Color.white, 0.16f, 0.02f);
            }
            // Red aura in phases 2-3
            auraTick++;
            if (IsAlive && currentPhase >= 2 && state != State.Intro)
            {
                int auraInterval = currentPhase >= 3 ? 3 : 6;
                if (auraTick % auraInterval == 0)
                    vfx?.SpawnRebirthAura(pos, currentPhase);
            }

            if (!holdAnimThisTick) anim.Step60Hz();
            SyncTransform();
        }

        void StepIntro()
        {
            introTick++;
            if (introTick == 28)
            {
                audioSys?.PlaySfx(db.sfxBossBladeSummon, 0.9f);
                vfx?.SpawnSlamChargeParticle(pos);
                cam?.AddShake(8f, 8f);
            }
            if (introTick >= 65)
            {
                state = State.Chase;
                attackCD = 40f;
            }
        }

        public void BeginPhaseTransition(int nextPhase)
        {
            CancelTelegraphs();
            state = State.PhaseTransition;
            pendingNextPhase = Mathf.Clamp(nextPhase, 2, MaxPhases);
            phaseTransitionTick = 0;
            hp = 0f;
            vel = Vector2.zero;
            comboHitsTaken = 0;
            sequence = 0;
            anim.ForceClip(db.bossHurt, 0f, 0.14f, true);
            audioSys?.PlaySfx(db.sfxBossIntroBurst, 0.95f, 0.02f);
            vfx?.SpawnShockwave(pos + new Vector2(0f, 0.5f), new Color(1f, 0.25f, 0.28f), 8.2f, 24);
            vfx?.SpawnFeatherBurst(pos + new Vector2(0f, 0.5f), 14);
            vfx?.TriggerScreenFlash(Color.white, 0.65f, 0.055f);
            cam?.TriggerZoom(0.78f, 36, 0.14f, 0.06f);
            cam?.AddShake(18f, 18f, 0.45f, 0.45f);
            gamepad?.VibrateLevel(6);
        }

        void StepPhaseTransition(PlayerFighter player)
        {
            phaseTransitionTick++;
            vel.x = CombatMath.Approach(vel.x, 0f, CombatMath.RunFric);
            vel.y = CombatMath.Approach(vel.y, -CombatMath.MaxFallSpeed, CombatMath.Gravity);
            if (player != null) facing = player.pos.x >= pos.x ? 1f : -1f;

            // Charge particles
            if (phaseTransitionTick < 22 && phaseTransitionTick % 2 == 0)
            {
                vfx?.SpawnSlamChargeParticle(pos + new Vector2(0f, 0.5f));
                flashFrames = 2;
            }

            // Frame 22: refill HP, switch background, weather, music
            if (phaseTransitionTick == 22)
            {
                currentPhase = pendingNextPhase;
                maxHp = GetPhaseMaxHp(currentPhase);
                threshold1 = maxHp * 0.80f;
                threshold2 = maxHp * 0.45f;
                threshold3 = maxHp * 0.10f;

                anim.ForceClip(db.bossStand, 0f, currentPhase >= 3 ? 0.55f : 0.42f, true);
                audioSys?.PlaySfx(db.sfxBossScream, 1.0f, 0.02f);
                audioSys?.PlaySfx(db.sfxBossBladeSummon, 0.9f, 0.02f);
                vfx?.SpawnShockwave(pos + new Vector2(0f, 0.5f),
                    currentPhase >= 3 ? new Color(1f, 0.12f, 0.16f) : new Color(0.45f, 1f, 0.72f), 10.5f, 26);
                vfx?.SpawnFeatherBurst(pos + new Vector2(0f, 0.6f), currentPhase >= 3 ? 22 : 14);
                vfx?.TriggerScreenFlash(currentPhase >= 3 ? new Color(1f, 0.32f, 0.30f) : Color.white, 0.72f, 0.045f);
                cam?.AddShake(22f, 22f, 0.40f, 0.40f);
                gamepad?.VibrateLevel(7);

                if (currentPhase >= 3)
                {
                    vfx?.SetUpwardRain(true);
                    // Lightning around the crane
                    float[] offsets = { -5.5f, 5.5f };
                    for (int k = 0; k < offsets.Length; k++)
                    {
                        float lx = Mathf.Clamp(pos.x + offsets[k], CombatMath.ArenaLeft + 1.5f, CombatMath.ArenaRight - 1.5f);
                        vfx?.SpawnLightning(lx, 56 + k * 14, audioSys);
                    }
                }
            }

            // Boss bar refills from empty to full over frames 22 to 58
            if (phaseTransitionTick >= 22 && phaseTransitionTick <= 58)
            {
                float t = (phaseTransitionTick - 22f) / 36f;
                hp = Mathf.Max(0.1f, Mathf.Lerp(0f, maxHp, t * t * (3f - 2f * t)));
            }

            if (phaseTransitionTick >= PhaseTransitionDuration)
            {
                hp = maxHp;
                state = State.Chase;
                attackCD = 22f;
                attackChoiceAlarm = 0;
                dashAttackPrepareChoiceAlarm = 0;  // New phase opens with a teleport
            }
        }

        void StepDefeat()
        {
            vel.x = CombatMath.Approach(vel.x, 0f, CombatMath.RunFric * 0.5f);
            vel.y = CombatMath.Approach(vel.y, -CombatMath.MaxFallSpeed, CombatMath.Gravity);
            defeatTick++;
            if (defeatTick == 15)
            {
                audioSys?.PlaySfx(db.sfxBossDefeatRelease, 0.95f);
                vfx?.SpawnSlamExplosion(new Vector2(pos.x, 0.2f));
                cam?.AddShake(18f, 18f, 0.35f, 0.35f);
            }
            else if (defeatTick == 50)
            {
                audioSys?.PlaySfx(db.sfxBossScream, 0.9f);
                vfx?.SpawnTeleportBurst(pos);
                cam?.AddShake(14f, 14f, 0.3f, 0.3f);
            }
        }

        void StepChase(PlayerFighter player)
        {
            facing = player.pos.x >= pos.x ? 1f : -1f;
            float distPx = Mathf.Abs(player.pos.x - pos.x) * BossFightDatabase.PPU;
            float heightDiffPx = (player.pos.y - pos.y) * BossFightDatabase.PPU;

            // Attack pool for this phase
            attackChoiceAlarm--;
            if (attackChoiceAlarm <= 0)
            {
                attackChoiceAlarm = currentPhase >= 3 ? 65 : (currentPhase == 2 ? 80 : 90);
                if (currentPhase <= 1) attackChoice = Random.Range(0, 2); // 0=StringHigh, 1=StringLow
                else if (currentPhase == 2) attackChoice = Random.Range(0, 6); // 0..5 full melee
                else attackChoice = Random.value < 0.28f ? 5 : Random.Range(0, 6);  // Phase 3 slam
            }

            // Teleport charge at a phase change or when its timer runs out
            if (dashAttackPrepareChoiceAlarm <= 0) attackChoice = 7;

            // Player in the air above the crane: uppercut
            if (heightDiffPx > 42f && distPx < 220f) attackChoice = 6;

            // Cooldown runs faster when close
            if (attackCD > 0f)
            {
                attackCD -= 1f;
                if (distPx <= 180f) attackCD -= attackCDRangeRate;
            }

            float chaseSpeedPx = currentPhase <= 1 ? 9f : (currentPhase == 2 ? 14.5f : 16.5f);
            float chaseDistPx = 164f;

            if (attackCD <= 0f)
            {
                float reqAggro = GetAggroPxForChoice(attackChoice);
                if (distPx <= reqAggro)
                {
                    BeginAttackChoice(attackChoice, player);
                    return;
                }
            }

            // Move toward player if outside chaseDist or trying to close in for attack
            if (distPx > chaseDistPx || attackCD <= 0f)
            {
                vel.x = CombatMath.Approach(vel.x, facing * chaseSpeedPx * CombatMath.PxToWorld, CombatMath.RunAccel);
                anim.SetClip(db.bossRun, 0f, currentPhase <= 1 ? 0.5f : (currentPhase == 2 ? 0.95f : 1.15f), true);
                if (onGround && Mathf.Abs(vel.x) > 0.08f)
                {
                    footstepTick++;
                    if (footstepTick % 10 == 0) vfx?.SpawnWaterRipple(new Vector2(pos.x, 0f));
                }
            }
            else
            {
                vel.x = CombatMath.Approach(vel.x, 0f, CombatMath.RunFric);
                float standSpd = currentPhase <= 1 ? 0.35f : (currentPhase == 2 ? 0.42f : 0.54f);
                anim.SetClip(db.bossStand, 0f, standSpd, true);
            }
            vel.y = CombatMath.Approach(vel.y, -CombatMath.MaxFallSpeed, CombatMath.Gravity);
        }

        float GetAggroPxForChoice(int choice)
        {
            switch (choice)
            {
                case 0: return db.atkBossStringHigh1.aggroDistancePx;
                case 1: return db.atkBossStringLow1.aggroDistancePx;
                case 2: return db.atkBossHigh.aggroDistancePx;
                case 3: return db.atkBossLow1.aggroDistancePx;
                case 4: return 360f;
                case 5: return 220f;
                case 6: return db.atkBossUppercut.aggroDistancePx;
                default: return 99999f;
            }
        }

        void BeginAttackChoice(int choice, PlayerFighter player)
        {
            sequence = 0;
            switch (choice)
            {
                case 0: StartMove(BossMove.StringHigh, player); break;
                case 1: StartMove(BossMove.StringLow, player); break;
                case 2: StartMove(BossMove.High, player); break;
                case 3: StartMove(BossMove.Low, player); break;
                case 4: StartMove(BossMove.Dash, player); break;
                case 5: StartMove(BossMove.Slam, player); break;
                case 6: StartMove(BossMove.Uppercut, player); break;
                case 7:
                    dashAttackPrepareChoiceAlarm = 2200;
                    StartMove(BossMove.Teleport, player);
                    break;
                default: StartMove(BossMove.StringHigh, player); break;
            }
        }

        public void StartMove(BossMove move, PlayerFighter player)
        {
            state = State.Attack;
            currentMove = move;
            subPhase = 0;
            vel.x = 0f;
            if (player != null) facing = player.pos.x >= pos.x ? 1f : -1f;

            switch (move)
            {
                case BossMove.StringHigh:
                    anim.ForceClip(db.bossStringHigh, 0f, 1f, false);
                    break;
                case BossMove.StringLow:
                    anim.ForceClip(db.bossStringLow, 0f, 1f, false);
                    vel.x = facing * 4.5f * CombatMath.PxToWorld;
                    break;
                case BossMove.High:
                    TeleportNearPlayer(player, 54f);
                    anim.ForceClip(db.bossHigh, currentPhase >= 3 ? 20f : (currentPhase == 2 ? 15f : 10f), 1f, false);
                    break;
                case BossMove.Low:
                    TeleportNearPlayer(player, 54f);
                    anim.ForceClip(db.bossLow, currentPhase >= 3 ? 20f : (currentPhase == 2 ? 15f : 10f), 1f, false);
                    break;
                case BossMove.Dash:
                    anim.ForceClip(db.bossDash, currentPhase >= 3 ? 10f : 5f, 1f, false);
                    break;
                case BossMove.Slam:
                    anim.ForceClip(db.bossSlam, 0f, 1f, false);
                    break;
                case BossMove.Uppercut:
                    anim.ForceClip(db.bossUppercut, 0f, 1f, false);
                    break;
                case BossMove.Teleport:
                    dashAttackChargeAlarm = 120 + Random.Range(0, 110);
                    anim.ForceClip(db.bossTeleport, 0f, 1f, false);
                    audioSys?.PlaySfx(db.sfxCounterReady, 0.9f);
                    vfx?.SpawnTeleportBurst(pos);
                    break;
                case BossMove.Counter:
                    TeleportNearPlayer(player, 80f);
                    anim.ForceClip(db.bossCounter, 0f, 1f, false);
                    vfx?.SpawnParryBurst(pos);
                    break;
            }
            ScheduleMoveTelegraphs(move);
        }

        void TeleportNearPlayer(PlayerFighter player, float distPx)
        {
            if (player == null) return;
            vfx?.SpawnTeleportBurst(pos);
            float side = Random.value < 0.5f ? -1f : 1f;
            float targetX = player.pos.x + side * (distPx * CombatMath.PxToWorld);
            if (targetX < CombatMath.ArenaLeft + 1f || targetX > CombatMath.ArenaRight - 1f)
                targetX = player.pos.x - side * (distPx * CombatMath.PxToWorld);
            pos.x = Mathf.Clamp(targetX, CombatMath.ArenaLeft + 0.8f, CombatMath.ArenaRight - 0.8f);
            facing = player.pos.x >= pos.x ? 1f : -1f;
            vfx?.SpawnTeleportBurst(pos);
            audioSys?.PlaySfx(db.sfxTeleport, 0.85f);
        }

        void StepAttack(PlayerFighter player, List<ActiveHitbox> hitboxes)
        {
            UpdateTelegraphs();
            switch (currentMove)
            {
                case BossMove.StringHigh:
                    if (anim.BeforeFrame(38f)) facing = player.pos.x >= pos.x ? 1f : -1f;
                    if (anim.HitFrame(44f))
                    {
                        vel.x = facing * (currentPhase >= 2 ? 10f : 6f) * CombatMath.PxToWorld;
                        audioSys?.PlaySfx(db.sfxSwordSwing0, 0.85f);
                        SpawnHitbox(hitboxes, db.atkBossStringHigh1);
                    }
                    if (anim.HitFrame(55f))
                    {
                        vel.x = facing * (currentPhase >= 2 ? 12f : 7f) * CombatMath.PxToWorld;
                        audioSys?.PlaySfx(db.sfxSwordSwing1, 0.9f);
                        SpawnHitbox(hitboxes, db.atkBossStringHigh2);
                    }
                    ApplyAttackFriction();
                    if (anim.Ended) EndOrChain(player, BossMove.StringHigh);
                    break;

                case BossMove.StringLow:
                    if (stringLowWindup > 0)
                    {
                        bool canP = db.atkBossStringLow1.canParry;
                        if (stringLowWindup == WarnLeadFrames) ShowWarning(canP);
                        if (canP && stringLowWindup == glintLeadFrames) TriggerBladeGlint();
                        stringLowWindup--;
                        holdAnimThisTick = true;
                        vel.x = CombatMath.Approach(vel.x, 0f, CombatMath.RunFric);
                        vel.y = CombatMath.Approach(vel.y, -CombatMath.MaxFallSpeed, CombatMath.Gravity);
                        break;
                    }
                    if (anim.HitFrame(1f))
                    {
                        HideWarning();
                        vel.x = facing * 9f * CombatMath.PxToWorld;
                        audioSys?.PlaySfx(db.sfxSwordSwing0, 0.85f);
                        SpawnHitbox(hitboxes, db.atkBossStringLow1);
                    }
                    if (anim.HitFrame(10f))
                    {
                        vel.x = facing * 10f * CombatMath.PxToWorld;
                        audioSys?.PlaySfx(db.sfxSwordSwing1, 0.9f);
                        SpawnHitbox(hitboxes, db.atkBossStringLow2);
                    }
                    ApplyAttackFriction();
                    if (anim.Ended) EndOrChain(player, BossMove.StringLow);
                    break;

                case BossMove.High:
                    if (anim.HitFrame(59f))
                    {
                        vel.x = facing * 11f * CombatMath.PxToWorld;
                        audioSys?.PlaySfx(db.sfxSwordSwing0, 0.9f);
                        SpawnHitbox(hitboxes, db.atkBossHigh);
                    }
                    ApplyAttackFriction();
                    if (anim.Ended) EndOrChain(player, BossMove.High);
                    break;

                case BossMove.Low:
                    if (anim.HitFrame(59f))
                    {
                        vel.x = facing * 11f * CombatMath.PxToWorld;
                        audioSys?.PlaySfx(db.sfxSwordSwing0, 0.9f);
                        SpawnHitbox(hitboxes, db.atkBossLow1);
                    }
                    if (anim.HitFrame(66f))
                    {
                        vel.x = facing * 9f * CombatMath.PxToWorld;
                        audioSys?.PlaySfx(db.sfxSwordSwing1, 0.9f);
                        SpawnHitbox(hitboxes, db.atkBossLow2);
                    }
                    ApplyAttackFriction();
                    if (anim.Ended) EndOrChain(player, BossMove.Low);
                    break;

                case BossMove.Dash:
                    if (subPhase == 0)
                    {
                        if (anim.BeforeFrame(54f)) facing = player.pos.x >= pos.x ? 1f : -1f;
                        if (anim.HitFrame(59f))
                        {
                            vel.x = facing * 20f * CombatMath.PxToWorld;
                            audioSys?.PlaySfx(db.sfxBossDash, 0.95f);
                            SpawnHitbox(hitboxes, db.atkBossDash, follow: true);
                            vfx?.SpawnWaterRipple(new Vector2(pos.x, 0f));
                        }
                        if (anim.InFrameRange(59f, 94f))
                            vel.x = facing * 15f * CombatMath.PxToWorld;
                        else
                            vel.x = CombatMath.Approach(vel.x, 0f, CombatMath.RunFric * 0.9f);
                        vel.y = CombatMath.Approach(vel.y, -CombatMath.MaxFallSpeed, CombatMath.Gravity);
                        if (anim.Ended)
                        {
                            sequence++;
                            if (sequence < sequenceMaxDash) StartMove(BossMove.Dash, player);
                            else if (db.bossDashFollow != null && db.bossDashFollow.frames != null && db.bossDashFollow.frames.Length > 0)
                            {
                                // Brake after the last dash
                                subPhase = 1;
                                anim.ForceClip(db.bossDashFollow, 0f, 0.45f, false);
                                vfx?.SpawnWaterRipple(new Vector2(pos.x, 0f));
                            }
                            else ReturnToChase();
                        }
                    }
                    else
                    {
                        vel.x = CombatMath.Approach(vel.x, 0f, CombatMath.RunFric);
                        vel.y = CombatMath.Approach(vel.y, -CombatMath.MaxFallSpeed, CombatMath.Gravity);
                        if (anim.Ended) ReturnToChase();
                    }
                    break;

                case BossMove.Slam:
                    if (anim.HitFrame(1f))
                    {
                        audioSys?.PlaySfx(db.sfxBossCharge, 0.95f);
                        // Phase 3: 6 lightnings during Slam
                        if (currentPhase >= 3)
                        {
                            audioSys?.PlaySfx(db.sfxLightningSummon, 0.90f, 0.03f);
                            for (int k = 0; k < 6; k++)
                            {
                                float lx = Mathf.Lerp(CombatMath.ArenaLeft + 3f, CombatMath.ArenaRight - 3f, (k + 0.5f) / 6f)
                                           + Random.Range(-1.4f, 1.4f);
                                vfx?.SpawnLightning(lx, 75 + k * 14, audioSys);
                            }
                        }
                    }
                    if (anim.InFrameRange(8f, 94f) && ((int)anim.index % 3 == 0))
                        vfx?.SpawnSlamChargeParticle(pos);
                    if (anim.HitFrame(99f))
                    {
                        audioSys?.PlaySfx(db.sfxBossSlamImpact, 1f);
                        SpawnHitbox(hitboxes, db.atkBossSlam);
                        vfx?.SpawnShockwave(pos + new Vector2(0f, 0.4f), new Color(1f, 0.28f, 0.22f), 8.5f, 24);
                        vfx?.SpawnFeatherBurst(pos, 7);
                        vfx?.SpawnSlamExplosion(new Vector2(pos.x, 0.1f));
                        cam?.AddShake(22f, 22f, 0.45f, 0.45f);
                        gamepad?.VibrateLevel(7);
                    }
                    ApplyAttackFriction();
                    if (anim.Ended) ReturnToChase();
                    break;

                case BossMove.Uppercut:
                    if (anim.BeforeFrame(24f)) facing = player.pos.x >= pos.x ? 1f : -1f;
                    if (anim.HitFrame(29f))
                    {
                        vel.x = facing * 6f * CombatMath.PxToWorld;
                        audioSys?.PlaySfx(db.sfxSwordSwing0, 0.9f);
                        SpawnHitbox(hitboxes, db.atkBossUppercut);
                    }
                    ApplyAttackFriction();
                    if (anim.Ended) ReturnToChase();
                    break;

                case BossMove.Teleport:
                    StepTeleportAttack(player, hitboxes);
                    break;

                case BossMove.Counter:
                    if (anim.HitFrame(80f))
                    {
                        vel.x = facing * 13f * CombatMath.PxToWorld;
                        audioSys?.PlaySfx(db.sfxSwordSwing0, 0.95f);
                        SpawnHitbox(hitboxes, db.atkBossCounter);
                    }
                    ApplyAttackFriction();
                    if (anim.Ended) ReturnToChase();
                    break;
            }
        }

        void StepTeleportAttack(PlayerFighter player, List<ActiveHitbox> hitboxes)
        {
            if (subPhase == 0) // Windup + charge hold
            {
                inTeleportCharge = true;
                facing = player.pos.x >= pos.x ? 1f : -1f;
                vel = Vector2.zero;
                if (anim.Ended)
                {
                    subPhase = 1;
                    // Teleport to the far side, then charge across the arena
                    vfx?.SpawnTeleportBurst(pos);
                    pos.x = player.pos.x >= 0f ? CombatMath.ArenaLeft + 3.5f : CombatMath.ArenaRight - 3.5f;
                    facing = player.pos.x >= pos.x ? 1f : -1f;
                    vfx?.SpawnTeleportBurst(pos);
                    audioSys?.PlaySfx(db.sfxTeleport, 0.9f);
                }
            }
            else if (subPhase == 1) // Charging, with a 45-frame warning blink
            {
                inTeleportCharge = true;
                facing = player.pos.x >= pos.x ? 1f : -1f;
                dashAttackChargeAlarm--;
                bool canParryTele = db.atkBossTeleportDash != null && db.atkBossTeleportDash.canParry;
                if (dashAttackChargeAlarm == 45)
                {
                    anim.ForceClip(db.bossTeleportFlash, 0f, 1f, true);
                    warnFlashFrames = 14;
                }
                if (dashAttackChargeAlarm == WarnLeadFrames)
                    ShowWarning(canParryTele);
                if (canParryTele && dashAttackChargeAlarm == glintLeadFrames)
                    TriggerBladeGlint();
                if (dashAttackChargeAlarm <= 0)
                {
                    HideWarning();
                    subPhase = 2;
                    anim.ForceClip(db.bossTeleportDash, 0f, 1f, false);
                    vel.x = facing * 22f * CombatMath.PxToWorld;
                    audioSys?.PlaySfx(db.sfxBossDash, 1f);
                    audioSys?.PlaySfx(db.sfxDashStrike, 0.9f);
                    gamepad?.VibrateLevel(4);
                    SpawnHitbox(hitboxes, db.atkBossTeleportDash, follow: true);
                }
            }
            else // Dash across the whole arena
            {
                vel.x = anim.index < 20f ? facing * 21f * CombatMath.PxToWorld : CombatMath.Approach(vel.x, 0f, CombatMath.RunFric);
                vel.y = 0f;
                if (anim.Ended) ReturnToChase();
            }
        }

        void EndOrChain(PlayerFighter player, BossMove finished)
        {
            sequence++;
            float distPx = Mathf.Abs(player.pos.x - pos.x) * BossFightDatabase.PPU;
            if (sequence < sequenceMax && distPx < 420f)
            {
                // Combo follow-ups
                if (finished == BossMove.StringHigh)
                {
                    float r = Random.value;
                    if (r < 0.40f) { StartMove(BossMove.StringLow, player); return; }
                    if (r < 0.65f && currentPhase >= 2) { StartMove(BossMove.Dash, player); return; }
                    if (r < 0.85f && currentPhase >= 2) { StartMove(Random.value < 0.5f ? BossMove.High : BossMove.Low, player); return; }
                    StartMove(BossMove.Uppercut, player); return;
                }
                if (finished == BossMove.StringLow)
                {
                    float r = Random.value;
                    if (r < 0.35f) { StartMove(BossMove.StringHigh, player); return; }
                    if (r < 0.60f && currentPhase >= 3) { StartMove(BossMove.Slam, player); return; }
                    if (r < 0.80f && currentPhase >= 2) { StartMove(Random.value < 0.5f ? BossMove.High : BossMove.Low, player); return; }
                    StartMove(BossMove.Uppercut, player); return;
                }
                if (finished == BossMove.High || finished == BossMove.Low)
                {
                    float r = Random.value;
                    if (r < 0.35f && currentPhase >= 3) { StartMove(BossMove.Slam, player); return; }
                    if (r < 0.60f) { StartMove(BossMove.Dash, player); return; }
                    StartMove(finished == BossMove.High ? BossMove.Low : BossMove.High, player); return;
                }
            }
            ReturnToChase();
        }

        void ReturnToChase()
        {
            CancelTelegraphs();
            state = State.Chase;
            sequence = 0;
            attackCD = attackCDMax;
            attackChoiceAlarm = 0;
        }

        void ApplyAttackFriction()
        {
            vel.x = CombatMath.Approach(vel.x, 0f, CombatMath.RunFric * 0.75f);
            vel.y = CombatMath.Approach(vel.y, -CombatMath.MaxFallSpeed, CombatMath.Gravity);
        }

        void SpawnHitbox(List<ActiveHitbox> list, AttackSpec spec, bool follow = false)
        {
            list.Add(new ActiveHitbox
            {
                team = Team.Boss,
                spec = spec,
                origin = pos,
                facing = facing,
                remainingFrames = Mathf.Max(1, spec.durationFrames),
                followOwner = follow
            });
        }

        void StartComboEscape(PlayerFighter player)
        {
            state = State.ComboEscape;
            comboHitsTaken = 0;
            float away = pos.x >= player.pos.x ? 1f : -1f;
            vel.x = away * 4.5f * CombatMath.PxToWorld;
            vel.y = 4.0f * CombatMath.PxToWorld;
            anim.ForceClip(db.bossEscape, 0f, 0.9f, false);
            vfx?.SpawnAnimFx(db.vfxEscape, pos, 0.9f);
            audioSys?.PlaySfx(db.sfxDodge, 0.8f);
        }

        public void OnParried()
        {
            CancelTelegraphs();
            state = State.ParryStun;
            stunFrames = 70;  // ~1.15 s window to counter
            vel.x = -facing * 5f * CombatMath.PxToWorld;
            anim.ForceClip(db.bossHurt, 0f, 0.1f, true);
        }

        public void OnClash(float kbX)
        {
            vel.x = facing * kbX * CombatMath.PxToWorld;
        }

        public void TakeDamage(float dmg, float kbX, float kbY, float attackerDir, PlayerFighter player)
        {
            if (!IsAlive || state == State.PhaseTransition) return;
            hp = Mathf.Max(0f, hp - dmg);
            flashFrames = 7;
            comboHitsTaken++;

            // Apply knockback resistance (0.75)
            float kbMult = 1f - 0.75f;
            vel.x = attackerDir * kbX * kbMult * CombatMath.PxToWorld;
            if (kbY != 0f) vel.y = Mathf.Abs(kbY) * kbMult * CombatMath.PxToWorld;

            audioSys?.PlaySfx(dmg >= 4f ? db.sfxHitDevastating : db.sfxHurtNormal, 0.85f);
            vfx?.SpawnHitSparks(pos + new Vector2(0f, 0.2f), new Color(1f, 0.85f, 0.55f), dmg >= 4f ? 22 : 12);

            if (hp <= 0f)
            {
                if (currentPhase < MaxPhases)
                {
                    // HP 0: next phase
                    BeginPhaseTransition(currentPhase + 1);
                    return;
                }
                CancelTelegraphs();
                state = State.Defeat;
                defeatTick = 0;
                anim.ForceClip(db.bossLaunch, 0f, 0.25f, false);
                audioSys?.StopAllMusic();
                audioSys?.PlaySfx(db.sfxBossFinisher, 1f);
                cam?.TriggerZoom(0.68f, 35, 0.18f, 0.06f);
                return;
            }

            // Counter when hit while chasing (phase 2+)
            if (state == State.Chase && counterCooldown <= 0 && currentPhase >= 2)
            {
                counterCooldown = currentPhase >= 3 ? 210 : 260;
                StartMove(BossMove.Counter, player);
                return;
            }

            // Poise: attacks have armor, Chase/Hurt/ParryStun flinch
            if (state == State.Chase || state == State.Hurt)
            {
                CancelTelegraphs();
                state = State.Hurt;
                stunFrames = 14;
                anim.ForceClip(db.bossHurt, 0f, 0.25f, false);
                vfx?.SpawnFeatherBurst(pos, 4);
            }
            else if (state == State.ParryStun && dmg >= 4f)
            {
                // Finisher knocks the boss into a teleport
                CancelTelegraphs();
                state = State.GetupTeleport;
                stunFrames = 26;
                anim.ForceClip(db.bossLaunch, 0f, 0.25f, false);
            }
        }

        void SyncTransform()
        {
            transform.position = new Vector3(pos.x, pos.y, 0f);
            if (!sr) return;
            sr.enabled = state != State.Hidden;
            sr.flipX = facing < 0f;
            if (animBridge) animBridge.Tick(); else sr.sprite = anim.CurrentSprite;

            sr.GetPropertyBlock(mpb);
            float flash = flashFrames > 0 ? 0.85f : (state == State.ParryStun ? 0.35f : 0f);
            Color fc = state == State.ParryStun ? new Color(0.55f, 0.92f, 1f, 1f) : Color.white;
            bool enraged = currentPhase >= 3;
            mpb.SetFloat("_UsePalette", enraged ? 1f : 0f);
            mpb.SetFloat("_PaletteId", enraged ? 1f : 0f);
            // Sword and crest blink during the warning, glow in the parry window
            float bladeGlintAmt = 0f;
            if (glintFramesLeft > 0)
            {
                bladeGlintAmt = 1.0f;
                glintFramesLeft--;
            }
            else if (bladeWarnActive || warnFlashFrames > 0)
            {
                bladeGlintAmt = ((bladeWarnTick / 2) % 2 == 0) ? 0.50f : 0f;
                bladeWarnTick++;
            }
            mpb.SetFloat("_FlashAmount", flash);
            mpb.SetColor("_FlashColor", fc);
            mpb.SetFloat("_BladeGlint", bladeGlintAmt);
            mpb.SetColor("_GlintColor", WarnColor);
            sr.SetPropertyBlock(mpb);

            // Red X icon position and pulse
            if (warnSr && warnSr.enabled)
            {
                warnPopTick++;
                float baseScale = 1.42f;
                float pulse = 1f + 0.08f * Mathf.Sin(warnPopTick * 0.45f);
                float pop = warnPopTick <= 3 ? Mathf.Lerp(baseScale * 1.35f, baseScale, warnPopTick / 3f) : baseScale * pulse;
                warnSr.transform.localPosition = new Vector3(0f, warnHeightOffset, -0.05f);
                warnSr.transform.localScale = new Vector3(pop, pop, 1f);
            }
        }
    }
}
