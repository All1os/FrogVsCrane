using System.Collections.Generic;
using UnityEngine;

namespace DuelPrep
{
    /// <summary>The frog: run, jump, attacks, parry, dodge, Fatal Draw, hurt and death.</summary>
    public class PlayerFighter : MonoBehaviour
    {
        public enum State
        {
            Move,
            Dodge,
            Parry,
            ParrySuccess,
            AttackR1,
            AttackR2,
            AttackUp,
            AttackAirDown,
            AttackDash,
            AttackFinisher,
            FatalDraw,
            Hurt,
            Dead,
            CutsceneWalk
        }

        public const float OriginOffsetY = 17f / BossFightDatabase.PPU; // Feet sit at y=0
        static readonly PixelBox HurtboxStandPx = new PixelBox(-12f, 12f, -20f, 17f);
        static readonly PixelBox HurtboxDuckPx = new PixelBox(-12f, 12f, -10f, 17f);

        public SpriteRenderer sr;
        public BossFightDatabase db;
        public ArenaAudio audioSys;
        public ArenaVfx vfx;
        public ArenaCamera cam;
        [System.NonSerialized] public ArenaGamepad gamepad;

        public State state = State.Move;
        public Vector2 pos;
        public Vector2 vel;
        public float facing = 1f;
        public bool onGround = true;

        public float maxHp = 15f;
        public float hp = 15f;
        public float maxMagic = 100f;
        public float magic = 50f;

        [Header("Parry Tuning")]
        public int parryWindowFrames = 8;
        public int parryCooldownDuration = 34;  // parry cooldown after a miss; reset by a good parry
        public float attackParryCancelFrame = 1f;

        public int airJumpsLeft = 1;
        public int airDodgesLeft = 2;
        public int invulnFrames;
        public int hurtFrames;
        public int parryActiveFrames;
        public int parryCooldownFrames;
        public int dashCooldownFrames;
        public int flashFrames;
        public int comboBuffer; // 0=none, 1=R2, 2=Up, 3=AirDown
        // Fatal Draw costs the whole magic bar: a reason to save magic instead of spending it bit by bit
        public const float FatalDrawCost = 100f;
        public bool CanFatalDraw => magic >= FatalDrawCost;
        public bool InFatalDraw => state == State.FatalDraw;
        int footstepTick;

        public readonly FrameAnimator anim = new FrameAnimator();
        AnimatorBridge animBridge;
        MaterialPropertyBlock mpb;

        public bool isDucking;
        public Rect Hurtbox => (isDucking ? HurtboxDuckPx : HurtboxStandPx).ToWorldRect(pos, facing, BossFightDatabase.PPU);
        public bool IsInvulnerable => invulnFrames > 0 || state == State.Dead || state == State.CutsceneWalk;
        public bool IsParrying => parryActiveFrames > 0;

        public void Init(BossFightDatabase database, ArenaAudio a, ArenaVfx v, ArenaCamera c)
        {
            db = database; audioSys = a; vfx = v; cam = c;
            mpb = new MaterialPropertyBlock();
            if (sr && db.playerMaterial) sr.sharedMaterial = db.playerMaterial;
            // Animator draws the sprite; FrameAnimator keeps hit timing
            animBridge = GetComponent<AnimatorBridge>();
            if (animBridge) animBridge.Bind(anim, sr);
            ResetPlayer(new Vector2(-10.5f, OriginOffsetY));
        }

        public void ResetPlayer(Vector2 startPos)
        {
            pos = new Vector2(startPos.x, Mathf.Max(OriginOffsetY, startPos.y));
            vel = Vector2.zero;
            facing = 1f;
            onGround = pos.y <= OriginOffsetY + 0.01f;
            hp = maxHp;
            magic = 50f;
            airJumpsLeft = 1;
            airDodgesLeft = 2;
            invulnFrames = hurtFrames = parryActiveFrames = parryCooldownFrames = dashCooldownFrames = flashFrames = comboBuffer = 0;
            vfx?.SetTimeFreezeVeil(false);
            isDucking = false;
            state = State.Move;
            anim.ForceClip(db.playerStand, 0f, 0.25f, true);
            SyncTransform();
        }

        /// <summary>Input for one 60 Hz tick.</summary>
        public struct InputSnapshot
        {
            public float moveX;
            public bool holdUp, holdDown, holdWalk;
            public bool jumpPressed;
            public bool dodgePressed;
            public bool attackPressed;
            public bool parryPressed;
            public bool dashStrikePressed;
            public bool fatalDrawPressed;
        }

        public void Step60Hz(InputSnapshot inp, BossFighter boss, List<ActiveHitbox> hitboxes, List<EnergyOrb> orbs)
        {
            if (invulnFrames > 0) invulnFrames--;
            if (parryActiveFrames > 0) parryActiveFrames--;
            if (parryCooldownFrames > 0) parryCooldownFrames--;
            if (dashCooldownFrames > 0)
            {
                dashCooldownFrames--;
                if (dashCooldownFrames == 0 && state != State.Dead && state != State.CutsceneWalk)
                    audioSys?.PlaySfx(db.sfxDashReady, 0.38f, 0.02f);
            }
            if (flashFrames > 0) flashFrames--;
            isDucking = false;

            switch (state)
            {
                case State.CutsceneWalk:
                    vel.x = 3.2f * CombatMath.PxToWorld;
                    vel.y = 0f;
                    facing = 1f;
                    anim.SetClip(db.playerRun, 0f, 0.45f, true);
                    break;

                case State.Move:
                    StepMove(inp, boss, hitboxes, orbs);
                    break;

                case State.Dodge:
                    StepDodge(inp);
                    break;

                case State.Parry:
                    StepParry(inp);
                    break;

                case State.ParrySuccess:
                    vel.x = CombatMath.Approach(vel.x, 0f, CombatMath.RunFric);
                    vel.y = CombatMath.Approach(vel.y, -CombatMath.MaxFallSpeed, CombatMath.Gravity);
                    if (inp.attackPressed && boss != null && boss.IsParryStunned && Mathf.Abs(boss.pos.x - pos.x) < 4.5f)
                        StartFinisher(boss);
                    else if (anim.Ended)
                        EnterMove();
                    break;

                case State.AttackR1:
                    StepAttackR1(inp, hitboxes);
                    break;

                case State.AttackR2:
                    StepAttackR2(inp, hitboxes);
                    break;

                case State.AttackUp:
                    StepAttackUp(inp, hitboxes);
                    break;

                case State.AttackAirDown:
                    StepAttackAirDown(inp, hitboxes);
                    break;

                case State.AttackDash:
                    StepAttackDash(inp, boss, hitboxes);
                    break;

                case State.AttackFinisher:
                    StepAttackFinisher(hitboxes);
                    break;

                case State.FatalDraw:
                    StepFatalDraw(hitboxes);
                    break;

                case State.Hurt:
                    vel.x = CombatMath.Approach(vel.x, 0f, CombatMath.RunFric * 0.45f);
                    vel.y = CombatMath.Approach(vel.y, -CombatMath.MaxFallSpeed, CombatMath.Gravity);
                    hurtFrames--;
                    if (hurtFrames <= 0) EnterMove();
                    break;

                case State.Dead:
                    vel.x = CombatMath.Approach(vel.x, 0f, CombatMath.RunFric * 0.5f);
                    vel.y = CombatMath.Approach(vel.y, -CombatMath.MaxFallSpeed, CombatMath.Gravity);
                    break;
            }

            // Integrate physics
            pos += vel;
            pos.x = Mathf.Clamp(pos.x, CombatMath.ArenaLeft, CombatMath.ArenaRight);
            if (pos.y <= OriginOffsetY)
            {
                if (!onGround && vel.y < -0.05f)
                    vfx?.SpawnWaterRipple(new Vector2(pos.x, 0f));
                pos.y = OriginOffsetY;
                vel.y = 0f;
                onGround = true;
                airJumpsLeft = 1;
                airDodgesLeft = 2;
            }
            else
            {
                onGround = false;
            }

            anim.Step60Hz();
            SyncTransform();
        }

        void EnterMove()
        {
            isDucking = false;
            state = State.Move;
            comboBuffer = 0;
        }

        void StepMove(InputSnapshot inp, BossFighter boss, List<ActiveHitbox> hitboxes, List<EnergyOrb> orbs)
        {
            if (inp.moveX != 0f) facing = Mathf.Sign(inp.moveX);

            // Run at 7 px per frame; hold Left Ctrl to walk at 4
            float maxSpeed = (inp.holdWalk ? 4.0f : 7.0f) * CombatMath.PxToWorld;
            float accel = onGround ? CombatMath.RunAccel : CombatMath.AirAccel;
            float fric = onGround ? CombatMath.RunFric : CombatMath.AirFric;

            if (inp.moveX != 0f && !(onGround && inp.holdDown))
            {
                vel.x = CombatMath.Approach(vel.x, inp.moveX * maxSpeed, accel);
                if (onGround)
                {
                    footstepTick++;
                    if (footstepTick % 14 == 0) vfx?.SpawnWaterRipple(new Vector2(pos.x, 0f));
                }
            }
            else
            {
                vel.x = CombatMath.Approach(vel.x, 0f, fric);
            }

            // Jump and double jump
            if (inp.jumpPressed)
            {
                if (onGround)
                {
                    vel.y = CombatMath.JumpSpeed;
                    onGround = false;
                    audioSys?.PlaySfx(db.sfxJump, 0.75f);
                    vfx?.SpawnWaterRipple(new Vector2(pos.x, 0f));
                }
                else if (airJumpsLeft > 0)
                {
                    airJumpsLeft--;
                    vel.y = CombatMath.DoubleJumpSpeed;
                    anim.ForceClip(db.playerJumpDouble, 0f, 0.75f, false);
                    audioSys?.PlaySfx(db.sfxJumpDouble, 0.8f);
                    vfx?.SpawnHitSparks(new Vector2(pos.x, pos.y - 0.3f), new Color(0.75f, 0.95f, 1f), 8);
                }
            }

            vel.y = CombatMath.Approach(vel.y, -CombatMath.MaxFallSpeed, CombatMath.Gravity);

            // Action transitions
            if (inp.parryPressed && parryCooldownFrames <= 0) { StartParry(); return; }
            if (inp.dodgePressed && (onGround || airDodgesLeft > 0)) { StartDodge(hitboxes); return; }
            if (inp.dashStrikePressed && dashCooldownFrames <= 0) { StartDashStrike(boss); return; }

            // Fatal Draw: full magic bar
            if (inp.fatalDrawPressed && CanFatalDraw) { StartFatalDraw(boss); return; }

            // Sword attacks; the finisher on a parry-stunned crane
            if (inp.attackPressed)
            {
                if (boss != null && boss.IsParryStunned && Mathf.Abs(boss.pos.x - pos.x) < 4.5f)
                {
                    StartFinisher(boss);
                    return;
                }
                if (!onGround && inp.holdDown) { StartAttackAirDown(); return; }
                if (inp.holdUp) { StartAttackUp(); return; }
                StartAttackR1();
                return;
            }

            // Locomotion animation
            if (!onGround)
            {
                if (vel.y > 0f)
                {
                    if (anim.clip != db.playerJumpDouble || anim.Ended)
                        anim.SetClip(db.playerJump, 0f, 0.5f, false);
                }
                else
                {
                    anim.SetClip(db.playerFall, 0f, 0.5f, true);
                }
            }
            else if (inp.holdDown)
            {
                isDucking = true;
                anim.SetClip(db.playerDuck, 0f, 0.3f, true);
            }
            else if (Mathf.Abs(vel.x) > 0.02f)
            {
                anim.SetClip(db.playerRun, 0f, 0.65f, true);
            }
            else
            {
                anim.SetClip(db.playerStand, 0f, 0.25f, true);
            }
        }

        void StartDodge(List<ActiveHitbox> hitboxes = null)
        {
            if (!onGround) airDodgesLeft--;
            state = State.Dodge;
            invulnFrames = 15;
            vel.x = facing * 14f * CombatMath.PxToWorld;
            vel.y = 1.5f * CombatMath.PxToWorld; // small upward hop
            anim.ForceClip(db.playerDodge, 0f, 1f, false);
            // Perfect dodge: dodging next to an active boss hitbox
            bool exDodge = false;
            if (hitboxes != null)
            {
                Rect threat = Hurtbox;
                threat.xMin -= 1.6f; threat.xMax += 1.6f; threat.yMin -= 0.8f; threat.yMax += 0.8f;
                for (int i = 0; i < hitboxes.Count; i++)
                {
                    if (hitboxes[i].team == Team.Boss && !hitboxes[i].clashed && hitboxes[i].WorldRect.Overlaps(threat))
                    {
                        exDodge = true;
                        break;
                    }
                }
            }
            if (exDodge && db.sfxDodgeEX)
            {
                audioSys?.PlaySfx(db.sfxDodgeEX, 0.90f, 0.02f);
                vfx?.SpawnHitSparks(pos + new Vector2(0f, 0.4f), new Color(0.50f, 0.95f, 1f), 10);
            }
            else
            {
                audioSys?.PlaySfx(db.sfxDodge, 0.85f);
            }
            vfx?.SpawnWaterRipple(new Vector2(pos.x, 0f));
        }

        void StepDodge(InputSnapshot inp)
        {
            float fric = onGround ? CombatMath.RunFric * 0.65f : CombatMath.AirFric * 0.5f;
            vel.x = CombatMath.Approach(vel.x, 0f, fric);
            vel.y = CombatMath.Approach(vel.y, -CombatMath.MaxFallSpeed, CombatMath.Gravity);

            if (anim.index < 14f && ((int)anim.index % 3 == 0))
                vfx?.SpawnAfterImage(anim.CurrentSprite, transform.position, facing < 0, new Color(0.55f, 0.95f, 1f), 0.35f, 0.04f);

            // Can cancel dodge after frame 6 into parry, or after frame 14 into jump/attack
            if (anim.AfterFrame(6f) && inp.parryPressed && parryCooldownFrames <= 0) { StartParry(); return; }
            if (anim.AfterFrame(14f))
            {
                if (inp.attackPressed) { StartAttackR1(); return; }
                if (inp.jumpPressed && onGround)
                {
                    vel.y = CombatMath.JumpSpeed;
                    onGround = false;
                    audioSys?.PlaySfx(db.sfxJump, 0.75f);
                    EnterMove();
                    return;
                }
            }
            if (anim.Ended) EnterMove();
        }

        void StartParry()
        {
            state = State.Parry;
            parryActiveFrames = Mathf.Max(1, parryWindowFrames);  // matches the glint lead
            parryCooldownFrames = Mathf.Max(1, parryCooldownDuration);
            vel.x *= 0.3f;
            anim.ForceClip(db.playerParry, 0f, 1f, false);
            audioSys?.PlaySfx(db.sfxCounterReady, 0.65f, 0.05f);
        }

        void StepParry(InputSnapshot inp)
        {
            vel.x = CombatMath.Approach(vel.x, 0f, CombatMath.RunFric);
            vel.y = CombatMath.Approach(vel.y, -CombatMath.MaxFallSpeed, CombatMath.Gravity);
            if (anim.AfterFrame(12f) && inp.dodgePressed && (onGround || airDodgesLeft > 0)) { StartDodge(); return; }
            if (anim.Ended) EnterMove();
        }

        public void OnParrySuccess(Vector2 contactPos, bool fromBehind = false)
        {
            state = State.ParrySuccess;
            parryActiveFrames = 0;
            parryCooldownFrames = 0;  // Good parry resets the cooldown
            invulnFrames = 18;
            dashCooldownFrames = Mathf.Min(dashCooldownFrames, 60);
            magic = Mathf.Min(maxMagic, magic + 25f);
            vel.x = (fromBehind ? facing : -facing) * 2.5f * CombatMath.PxToWorld;
            var clip = (fromBehind && db.playerBackDeflect != null && db.playerBackDeflect.frames != null && db.playerBackDeflect.frames.Length > 0)
                ? db.playerBackDeflect
                : db.playerStandParry;
            anim.ForceClip(clip, 0f, 0.4f, false);
            audioSys?.PlaySfx(db.sfxParrySuccess, 0.95f, 0.02f);
            audioSys?.PlaySfx(db.sfxParryConfirm, 0.75f, 0.02f);
            vfx?.SpawnParryBurst(contactPos);
            cam?.AddShake(10f, 10f);
            cam?.TriggerZoom(0.85f, 8, 0.25f, 0.14f);
        }

        void StartAttackR1()
        {
            state = State.AttackR1;
            comboBuffer = 0;
            vel.x = facing * 3.5f * CombatMath.PxToWorld;
            anim.ForceClip(db.playerAttackR1, 0f, 1f, false);
        }

        void StepAttackR1(InputSnapshot inp, List<ActiveHitbox> hitboxes)
        {
            if (anim.HitFrame(1f))
            {
                audioSys?.PlaySfx(db.sfxSwordSwing0, 0.85f);
                SpawnHitbox(hitboxes, db.atkPlayerSlash1);
            }
            ApplyAttackMovement(inp);
            if (anim.InFrameRange(2f, 17f) && inp.attackPressed) comboBuffer = 1;
            if (anim.AfterFrame(10f) && comboBuffer == 1) { StartAttackR2(hitboxes); return; }
            if (TryDodgeCancel(inp, 8f)) return;
            if (anim.Ended) EnterMove();
        }

        void StartAttackR2(List<ActiveHitbox> hitboxes)
        {
            state = State.AttackR2;
            comboBuffer = 0;
            vel.x = facing * 4.5f * CombatMath.PxToWorld;
            anim.ForceClip(db.playerAttackR2Double, 0f, 1f, false);
            if (hitboxes != null)
            {
                audioSys?.PlaySfx(db.sfxSwordSwing1, 0.85f);
                SpawnHitbox(hitboxes, db.atkPlayerSlash2Double1);
            }
        }

        void StepAttackR2(InputSnapshot inp, List<ActiveHitbox> hitboxes)
        {
            if (anim.HitFrame(5f))
            {
                audioSys?.PlaySfx(db.sfxSwordSwing1, 0.9f, 0.08f);
                vel.x = facing * 3.5f * CombatMath.PxToWorld;
                SpawnHitbox(hitboxes, db.atkPlayerSlash2Double2);
            }
            ApplyAttackMovement(inp);
            if (TryDodgeCancel(inp, 10f)) return;
            if (anim.Ended) EnterMove();
        }

        void StartAttackUp()
        {
            state = State.AttackUp;
            vel.x *= 0.4f;
            anim.ForceClip(db.playerAttackUp, 0f, 1f, false);
        }

        void StepAttackUp(InputSnapshot inp, List<ActiveHitbox> hitboxes)
        {
            if (anim.HitFrame(1f))
            {
                audioSys?.PlaySfx(db.sfxSwordSwing2, 0.85f);
                SpawnHitbox(hitboxes, db.atkPlayerUpSlash);
            }
            ApplyAttackMovement(inp);
            if (TryDodgeCancel(inp, 8f)) return;
            if (anim.Ended) EnterMove();
        }

        void StartAttackAirDown()
        {
            state = State.AttackAirDown;
            anim.ForceClip(db.playerAttackAirDown, 0f, 1f, false);
        }

        void StepAttackAirDown(InputSnapshot inp, List<ActiveHitbox> hitboxes)
        {
            if (anim.HitFrame(1f))
            {
                audioSys?.PlaySfx(db.sfxSwordSwing2, 0.85f);
                var hb = SpawnHitbox(hitboxes, db.atkPlayerAirDown);
                hb.isAirDown = true;
            }
            ApplyAttackMovement(inp);
            if (onGround) { EnterMove(); return; }
            if (TryDodgeCancel(inp, 8f)) return;
            if (anim.Ended) EnterMove();
        }

        void StartDashStrike(BossFighter boss)
        {
            state = State.AttackDash;
            dashCooldownFrames = 80;
            invulnFrames = 14;
            if (boss != null && Mathf.Abs(boss.pos.x - pos.x) <= 8f)
            {
                facing = boss.pos.x >= pos.x ? 1f : -1f;
                audioSys?.PlaySfx(db.sfxDashTarget, 0.72f, 0.03f);
            }
            vel.x = facing * 13f * CombatMath.PxToWorld;
            vel.y = 0f;
            anim.ForceClip(db.playerAttackDash, 0f, 1f, false);
            audioSys?.PlaySfx(db.sfxDashTeleStart, 0.75f);
            audioSys?.PlaySfx(db.sfxDashStrike, 0.9f);
        }

        void StepAttackDash(InputSnapshot inp, BossFighter boss, List<ActiveHitbox> hitboxes)
        {
            if (anim.HitFrame(1f))
                SpawnHitbox(hitboxes, db.atkPlayerDashStrike, follow: true);
            if (anim.index < 12f)
            {
                vel.x = facing * 11f * CombatMath.PxToWorld;
                vel.y = 0f;
                if ((int)anim.index % 2 == 0)
                    vfx?.SpawnAfterImage(anim.CurrentSprite, transform.position, facing < 0, Color.white, 0.4f, 0.05f);
            }
            else
            {
                vel.x = CombatMath.Approach(vel.x, 0f, CombatMath.RunFric * 0.9f);
                vel.y = CombatMath.Approach(vel.y, -CombatMath.MaxFallSpeed, CombatMath.Gravity);
            }
            if (TryDodgeCancel(inp, 14f)) return;
            if (anim.AfterFrame(20f) || anim.Ended) EnterMove();
        }

        void StartFinisher(BossFighter boss)
        {
            // With a full magic bar the finisher on a stunned crane becomes Fatal Draw
            if (CanFatalDraw) { StartFatalDraw(boss); return; }
            state = State.AttackFinisher;
            invulnFrames = 26;
            if (boss != null) facing = boss.pos.x >= pos.x ? 1f : -1f;
            vel.x = facing * 9f * CombatMath.PxToWorld;
            vel.y = 0f;
            anim.ForceClip(db.playerAttackFinisher, 0f, 1f, false);
            audioSys?.PlaySfx(db.sfxDashStrikeLaunch, 0.95f);
            cam?.TriggerZoom(0.62f, 14, 0.25f, 0.1f);
        }

        void StepAttackFinisher(List<ActiveHitbox> hitboxes)
        {
            if (anim.HitFrame(5f))
            {
                audioSys?.PlaySfx(db.sfxBossFinisher, 0.9f);
                gamepad?.VibrateLevel(6);
                SpawnHitbox(hitboxes, db.atkPlayerFinisher, follow: true);
                vfx?.SpawnAnimFx(db.playerAttackFinisherSwing1, pos + new Vector2(facing * 0.8f, 0.4f), 0.9f, facing < 0f, Color.white, 1.0f);
                vfx?.SpawnShockwave(pos + new Vector2(facing * 0.8f, 0.5f), new Color(0.45f, 1f, 0.62f), 5.2f, 20);
            }
            if (anim.HitFrame(17f))
            {
                vfx?.SpawnAnimFx(db.playerAttackFinisherSwing2, pos + new Vector2(facing * 1.1f, 0.5f), 0.9f, facing < 0f, Color.white, 1.0f);
            }
            vel.x = CombatMath.Approach(vel.x, 0f, CombatMath.RunFric * 0.7f);
            vel.y = CombatMath.Approach(vel.y, -CombatMath.MaxFallSpeed, CombatMath.Gravity);
            if (anim.AfterFrame(40f) || anim.Ended) EnterMove();
        }

        void StartFatalDraw(BossFighter boss)
        {
            magic = 0f;
            state = State.FatalDraw;
            invulnFrames = 50; // the whole move, so nothing can interrupt it
            if (boss != null) facing = boss.pos.x >= pos.x ? 1f : -1f;
            vel.x = facing * 14f * CombatMath.PxToWorld;
            vel.y = 0f;
            anim.ForceClip(db.playerAttackFinisher, 0f, 1f, false);
            audioSys?.PlaySfx(db.sfxDashTeleStart, 0.85f);
            audioSys?.PlaySfx(db.sfxDashStrikeLaunch, 0.95f);
            cam?.TriggerZoom(0.58f, 18, 0.25f, 0.1f);
        }

        // Time is frozen for the crane while this runs (BossFightDirector checks InFatalDraw)
        void StepFatalDraw(List<ActiveHitbox> hitboxes)
        {
            if (anim.index < 10f)
            {
                // Fast cut through the crane, leaving after-images
                vel.x = facing * 14f * CombatMath.PxToWorld;
                vel.y = 0f;
                if ((int)anim.index % 2 == 0)
                    vfx?.SpawnAfterImage(anim.CurrentSprite, transform.position, facing < 0, new Color(0.75f, 1f, 0.9f), 0.5f, 0.05f);
            }
            else
            {
                vel.x = CombatMath.Approach(vel.x, 0f, CombatMath.RunFric * 0.8f);
                vel.y = CombatMath.Approach(vel.y, -CombatMath.MaxFallSpeed, CombatMath.Gravity);
            }
            if (anim.HitFrame(5f))
            {
                audioSys?.PlaySfx(db.sfxBossFinisher, 0.9f);
                gamepad?.VibrateLevel(7);
                SpawnHitbox(hitboxes, db.atkPlayerFatalDraw, follow: true);
                vfx?.SpawnAnimFx(db.playerAttackFinisherSwing1, pos + new Vector2(facing * 0.8f, 0.4f), 1.1f, facing < 0f, Color.white, 1.0f);
            }
            if (anim.AfterFrame(40f) || anim.Ended) EnterMove();
        }

        void ApplyAttackMovement(InputSnapshot inp)
        {
            float fric = onGround ? CombatMath.RunFric * 0.85f : CombatMath.AirFric * 0.35f;
            vel.x = CombatMath.Approach(vel.x, 0f, fric);
            vel.y = CombatMath.Approach(vel.y, -CombatMath.MaxFallSpeed, CombatMath.Gravity);
        }

        bool TryDodgeCancel(InputSnapshot inp, float afterFrame)
        {
            if (anim.AfterFrame(attackParryCancelFrame) && inp.parryPressed && parryCooldownFrames <= 0)
            {
                StartParry();
                return true;
            }
            if (anim.AfterFrame(afterFrame) && inp.dodgePressed && (onGround || airDodgesLeft > 0))
            {
                StartDodge();
                return true;
            }
            return false;
        }

        ActiveHitbox SpawnHitbox(List<ActiveHitbox> list, AttackSpec spec, bool follow = false)
        {
            var hb = new ActiveHitbox
            {
                team = Team.Player,
                spec = spec,
                origin = pos,
                facing = facing,
                remainingFrames = Mathf.Max(1, spec.durationFrames),
                followOwner = follow
            };
            list.Add(hb);
            return hb;
        }

        public void OnAttackLanded(AttackSpec spec, bool wasAirDown)
        {
            magic = Mathf.Min(maxMagic, magic + 10f);
            if (wasAirDown)
            {
                vel.y = 5.0f * CombatMath.PxToWorld;  // Pogo bounce
                airJumpsLeft = 1;
                airDodgesLeft = Mathf.Max(airDodgesLeft, 1);
            }
            else if (spec.knockbackCreatorX != 0f)
            {
                vel.x = facing * spec.knockbackCreatorX * CombatMath.PxToWorld;
            }
        }

        public void OnClash(float kbX, float kbY, bool broken)
        {
            vel.x = facing * kbX * CombatMath.PxToWorld;
            if (kbY != 0f) vel.y = -kbY * CombatMath.PxToWorld; // invert pixel Y to Unity +Y
            if (broken)
            {
                state = State.Hurt;
                hurtFrames = 14;
                anim.ForceClip(db.playerHurt, 0f, 0.5f, false);
            }
        }

        public void TakeDamage(float dmg, float kbX, float kbY, float attackerDir)
        {
            if (IsInvulnerable) return;
            hp = Mathf.Max(0f, hp - dmg);
            invulnFrames = 32;
            flashFrames = 10;
            vel.x = attackerDir * Mathf.Max(4f, Mathf.Abs(kbX)) * CombatMath.PxToWorld;
            vel.y = Mathf.Max(2.5f, Mathf.Abs(kbY)) * CombatMath.PxToWorld;

            audioSys?.PlaySfx(dmg >= 4f ? db.sfxHurtDevastating : db.sfxHurtNormal, 0.95f);
            vfx?.SpawnHitSparks(pos, new Color(1f, 0.28f, 0.22f), dmg >= 4f ? 22 : 12);

            if (hp <= 0f)
            {
                state = State.Dead;
                anim.ForceClip(db.playerDead, 0f, 0.25f, false);
            }
            else
            {
                state = State.Hurt;
                hurtFrames = dmg >= 4f ? 20 : 12;
                anim.ForceClip(db.playerHurt, 0f, 0.35f, false);
            }
        }

        void SyncTransform()
        {
            transform.position = new Vector3(pos.x, pos.y, 0f);
            if (!sr) return;
            sr.flipX = facing < 0f;
            if (animBridge) animBridge.Tick(); else sr.sprite = anim.CurrentSprite;

            sr.GetPropertyBlock(mpb);
            float flash = flashFrames > 0 ? 0.85f : (parryActiveFrames > 0 ? 0.45f : 0f);
            Color fc = parryActiveFrames > 0 ? new Color(0.5f, 0.95f, 1f, 1f) : Color.white;
            mpb.SetFloat("_FlashAmount", flash);
            mpb.SetColor("_FlashColor", fc);
            sr.SetPropertyBlock(mpb);

            sr.color = invulnFrames > 0 && state == State.Dodge
                ? new Color(0.75f, 0.96f, 1f, 0.62f)
                : (invulnFrames > 0 && (invulnFrames & 2) != 0 ? new Color(1f, 1f, 1f, 0.55f) : Color.white);
        }
    }
}
