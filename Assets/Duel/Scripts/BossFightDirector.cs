using System.Collections.Generic;
using UnityEngine;

namespace DuelPrep
{
    /// <summary>Runs the fight: 60 Hz loop, hits, parry and clash, phases, intro and ending, restart.</summary>
    public class BossFightDirector : MonoBehaviour
    {
        public BossFightDatabase db;
        public PlayerFighter player;
        public BossFighter boss;
        public ArenaAudio audioSys;
        public ArenaVfx vfx;
        public ArenaCamera arenaCam;
        public SpriteRenderer skyRenderer;
        public MeshRenderer waterMesh;
        public ArenaParallax parallax;
        public ArenaPhysics2D physicsSync;
        public ArenaCanvasHud canvasHud;
        public ArenaTutorial tutorial;
        public ArenaParticles particles;

        public enum CutsceneMode
        {
            None,
            IntroApproach,
            IntroSequence,
            DefeatSequence
        }

        public readonly List<ActiveHitbox> hitboxes = new List<ActiveHitbox>();
        public readonly List<EnergyOrb> orbs = new List<EnergyOrb>();

        [Header("Assist")]
        [Tooltip("Off: 11-frame parry window. On: 18 frames (0.3 s). P switches it during play.")]
        public bool easyParryMode = false;
        bool lastAppliedEasyParry;

        public CutsceneMode cutscene = CutsceneMode.None;
        public Sprite cutsceneTitleSprite;
        public float cutsceneTitleAlpha;
        public bool IsFightOver => fightOver;
        public bool IsVictory => fightOver && victory;
        public void RestartFromUi() => StartFight(playIntro: false);

        SpriteRenderer cutsceneBossSr;
        SpriteRenderer cutscenePlayerSr;
        readonly FrameAnimator csBossAnim = new FrameAnimator();
        readonly FrameAnimator csPlayerAnim = new FrameAnimator();
        Vector2 csBossPos;
        Vector2 csPlayerPos;
        const int FluteMusicTick = 252;
        const int BreathTicks = 180; // 3 s standing pause before the frog sits
        // The ending track and its ney-only loop line up from 8.525 s, after the opening flute phrase.
        const float OpeningPhraseSeconds = 8.525f;
        static readonly int[] FluteFingering = { 5, 6, 7, 6, 8, 9, 8, 6 };
        float csDefeatSide = -1f;
        // Defeat cutscene moves the real boss, so its Animator plays Dead
        bool csBossFlip;
        bool csBossVisible;
        float csBossAlpha = 1f;
        float csBossStartX;
        float csPlayerStartX;

        float accum;
        int hitstopFrames;
        int distantThunderTimer = 420;
        const int BossOrbIntervalTicks = 180; // Three seconds of live combat, excluding cutscenes and hitstop.
        int bossOrbTimer;
        int lastAtmospherePhase = 1;
        bool fightOver;
        bool victory;
        bool showHitboxes;
        int csTick;

        Texture2D whiteTex;

        // Key presses wait here until the next 60 Hz tick
        bool qJump, qDodge, qAttack, qParry, qDash, qFatal;
        public readonly ArenaGamepad gamepad = new ArenaGamepad();
        public bool UsingGamepad => gamepad.UsingGamepad;
        // Only set by AnimSelfTest in a headless -animtest build: replaces keyboard/gamepad input.
        public System.Func<PlayerFighter.InputSnapshot> testInputSource;

        void Start()
        {
            if (!db)
            {
                Debug.LogError("BossFightDatabase not assigned on BossFightDirector");
                return;
            }
            whiteTex = new Texture2D(1, 1);
            whiteTex.SetPixel(0, 0, Color.white);
            whiteTex.Apply();

            audioSys.Init(db);
            arenaCam.Init(Camera.main);
            vfx.Init(db, Camera.main, waterMesh);
            player.Init(db, audioSys, vfx, arenaCam);
            player.gamepad = gamepad;
            boss.Init(db, audioSys, vfx, arenaCam);
            boss.gamepad = gamepad;
            if (Application.isPlaying)
                easyParryMode = PlayerPrefs.GetInt("EasyParryMode", easyParryMode ? 1 : 0) == 1;
            boss.ApplyParryMode(easyParryMode);
            lastAppliedEasyParry = easyParryMode;
            EnsureCutsceneActors();

            if (!tutorial) tutorial = GetComponent<ArenaTutorial>();
            if (!tutorial) tutorial = gameObject.AddComponent<ArenaTutorial>();
            bool headlessTest = false;
            foreach (var arg in System.Environment.GetCommandLineArgs())
                if (arg == "-animtest") headlessTest = true;
            if (headlessTest) StartFight(playIntro: true);
            else tutorial.BeginTutorial(this);
        }

        public void EnsureCutsceneActors()
        {
            if (!cutsceneBossSr)
            {
                var go = new GameObject("CutsceneBossActor");
                go.transform.SetParent(transform, false);
                cutsceneBossSr = go.AddComponent<SpriteRenderer>();
                cutsceneBossSr.sortingOrder = 15;
                cutsceneBossSr.enabled = false;
            }
            if (!cutscenePlayerSr)
            {
                var go = new GameObject("CutscenePlayerActor");
                go.transform.SetParent(transform, false);
                cutscenePlayerSr = go.AddComponent<SpriteRenderer>();
                cutscenePlayerSr.sortingOrder = 14;
                cutscenePlayerSr.enabled = false;
            }
        }

        public void StartFight(bool playIntro)
        {
            if (tutorial && tutorial.IsActive) tutorial.CancelSilent();
            ResetFightState();

            if (playIntro)
            {
                BeginIntroCutscene();
            }
            else
            {
                cutscene = CutsceneMode.None;
                if (player.sr) player.sr.enabled = true;
                if (boss.sr) boss.sr.enabled = true;
                player.ResetPlayer(new Vector2(-6.5f, PlayerFighter.OriginOffsetY));
                boss.ResetBoss(new Vector2(6.5f, BossFighter.OriginOffsetY), playIntro: false);
                lastAtmospherePhase = 1;
                vfx?.SetWeatherPhase(1);
                parallax?.SetAtmospherePhase(1, instant: true);
                arenaCam.ResetCamera(Vector2.zero);
                audioSys.StartBossMusic();
            }
        }

        // Shared by StartFight and the tutorial, so T or R leaves no end screen or cutscene actor behind.
        public void ResetFightState()
        {
            cutscene = CutsceneMode.None;
            EnsureCutsceneActors();
            ClearProjectilesAndHitboxes();
            vfx?.ClearAll();
            if (particles) particles.ClearAll();
            hitstopFrames = 0;
            bossOrbTimer = BossOrbIntervalTicks;
            fightOver = false;
            victory = false;
            csTick = 0;
            cutsceneTitleSprite = null;
            cutsceneTitleAlpha = 0f;
            cutsceneBossSr.enabled = false;
            cutsceneBossSr.color = Color.white;
            cutscenePlayerSr.enabled = false;
            cutscenePlayerSr.color = Color.white;
            lastAtmospherePhase = 1;
            parallax?.SetAtmospherePhase(1, instant: true);
        }

        void BeginIntroCutscene()
        {
            cutscene = CutsceneMode.IntroApproach;
            csTick = 0;
            cutsceneTitleSprite = null;
            cutsceneTitleAlpha = 0f;
            audioSys.StopAllMusic();
            lastAtmospherePhase = 1;
            vfx?.SetRainEnabled(true);
            vfx?.SetWeatherPhase(1);
            vfx?.SetBackdropFade(0f, 0.1f);
            parallax?.SetAtmospherePhase(1, instant: true);

            player.ResetPlayer(new Vector2(-12.0f, PlayerFighter.OriginOffsetY));
            player.state = PlayerFighter.State.CutsceneWalk;
            boss.ResetBoss(new Vector2(5.2f, BossFighter.OriginOffsetY), playIntro: false);
            boss.state = BossFighter.State.Hidden;
            if (player.sr) player.sr.enabled = true;
            if (boss.sr) boss.sr.enabled = false;

            // Right side starts empty; feathers fall until the lightning
            csBossPos = new Vector2(5.2f, BossFighter.OriginOffsetY);
            cutsceneBossSr.enabled = false;
            cutsceneBossSr.color = Color.white;
            cutsceneBossSr.flipX = true;
            cutscenePlayerSr.enabled = false;
            cutscenePlayerSr.color = Color.white;

            arenaCam.ResetCamera(new Vector2(-5.5f, 2.8f));
        }

        public void SkipIntroCutscene()
        {
            if (cutscene != CutsceneMode.IntroApproach && cutscene != CutsceneMode.IntroSequence) return;
            FinishIntroIntoFight();
        }

        void FinishIntroIntoFight()
        {
            cutscene = CutsceneMode.None;
            cutsceneTitleSprite = null;
            cutsceneTitleAlpha = 0f;
            cutsceneBossSr.enabled = false;
            cutsceneBossSr.color = Color.white;
            cutscenePlayerSr.enabled = false;
            cutscenePlayerSr.color = Color.white;
            vfx?.SetBackdropFade(0f, 0.1f);
            vfx?.SetRainEnabled(true);
            if (player.sr) player.sr.enabled = true;
            if (boss.sr) boss.sr.enabled = true;

            float px = Mathf.Clamp(player.pos.x, -9.5f, -3.5f);
            player.ResetPlayer(new Vector2(px, PlayerFighter.OriginOffsetY));
            boss.ResetBoss(new Vector2(5.2f, BossFighter.OriginOffsetY), playIntro: false);
            audioSys.StartBossMusic();
        }

        public void TriggerDefeatCutscene()
        {
            if (cutscene == CutsceneMode.DefeatSequence) return;
            EnsureCutsceneActors();
            ClearProjectilesAndHitboxes();
            if (vfx != null)
            {
                for (int i = 0; i < vfx.lightnings.Count; i++)
                    if (vfx.lightnings[i].boltSr) SafeDestroy(vfx.lightnings[i].boltSr.gameObject);
                vfx.lightnings.Clear();
            }

            cutscene = CutsceneMode.DefeatSequence;
            csTick = 0;
            fightOver = true;
            victory = false; // becomes true once the final moonlight beat settles
            cutsceneTitleSprite = null;
            cutsceneTitleAlpha = 0f;

            audioSys?.StopAllMusic();
            vfx?.SetUpwardRain(false);
            vfx?.SetBackdropFade(0.64f, 0.12f);

            if (player.sr) player.sr.enabled = false;
            boss.state = BossFighter.State.Defeat;
            player.state = PlayerFighter.State.CutsceneWalk;

            float cx = Mathf.Clamp(boss.pos.x, -7.5f, 7.5f);
            csDefeatSide = player.pos.x <= cx ? -1f : 1f;
            csBossStartX = cx;
            csPlayerStartX = cx + csDefeatSide * 2.6f;

            csBossPos = new Vector2(csBossStartX, BossFighter.OriginOffsetY);
            csPlayerPos = new Vector2(csPlayerStartX, PlayerFighter.OriginOffsetY);

            // The crane stays the real Boss object, so its own Animator plays Hurt, then Dead.
            // Only the intro still uses the cutscene actor.
            cutsceneBossSr.enabled = false;
            csBossFlip = csDefeatSide < 0f;
            csBossVisible = true;
            csBossAlpha = 1f;
            boss.anim.ForceClip(db.bossHurt, 0f, 0.12f, true);
            boss.StepCutscenePose(csBossPos, csBossFlip, csBossAlpha);

            csPlayerAnim.ForceClip(db.playerAttackFinisher, 0f, 0f, false);
            cutscenePlayerSr.sprite = csPlayerAnim.CurrentSprite;
            cutscenePlayerSr.flipX = csDefeatSide > 0f;
            cutscenePlayerSr.color = Color.white;
            cutscenePlayerSr.transform.position = csPlayerPos;
            cutscenePlayerSr.enabled = true;

            arenaCam?.TriggerZoom(0.72f, 95, 0.14f, 0.04f);
        }

        static void SafeDestroy(GameObject go)
        {
            if (!go) return;
            if (Application.isPlaying) Destroy(go);
            else DestroyImmediate(go);
        }

        internal void ClearProjectilesAndHitboxes()
        {
            hitboxes.Clear();
            for (int i = 0; i < orbs.Count; i++)
                if (orbs[i].sr) SafeDestroy(orbs[i].sr.gameObject);
            orbs.Clear();
        }

        public void ToggleEasyParry()
        {
            SetEasyParry(!easyParryMode);
            audioSys?.PlaySfx(db.sfxParryConfirm, 0.55f, 0.02f);
        }

        public void SetEasyParry(bool enabled)
        {
            easyParryMode = enabled;
            lastAppliedEasyParry = enabled;
            if (boss) boss.ApplyParryMode(enabled);
            if (Application.isPlaying)
                PlayerPrefs.SetInt("EasyParryMode", enabled ? 1 : 0);
        }

        public void SwitchToPhase(int targetPhase)
        {
            targetPhase = Mathf.Clamp(targetPhase, 1, BossFighter.MaxPhases);
            // The tutorial stops the music, so leaving it needs a real fight start; otherwise phases 2 and 3 play silent.
            bool fromTutorial = tutorial && tutorial.IsActive;
            if (fromTutorial || cutscene != CutsceneMode.None || fightOver)
                StartFight(playIntro: false);

            ClearProjectilesAndHitboxes();
            hitstopFrames = 0;

            if (targetPhase == 1)
            {
                boss.ResetBoss(new Vector2(Mathf.Clamp(boss.pos.x, CombatMath.ArenaLeft + 2f, CombatMath.ArenaRight - 2f), BossFighter.OriginOffsetY), playIntro: false);
                lastAtmospherePhase = 1;
                vfx?.ClearAll();
                vfx?.SetWeatherPhase(1);
                parallax?.SetAtmospherePhase(1, instant: true);
                parallax?.ApplyWaterAndCamera(Camera.main, vfx);
                vfx?.TriggerScreenFlash(Color.white, 0.45f, 0.06f);
                audioSys?.StartBossMusic();
            }
            else
            {
                // Phase change: roar, flash, refill, new background
                boss.currentPhase = targetPhase - 1;
                boss.BeginPhaseTransition(targetPhase);
            }
        }

        void OnDisable() => gamepad.StopRumble();
        void OnApplicationQuit() => gamepad.StopRumble();

        void Update()
        {
            var gp = gamepad.PollButtons();
            if (Input.GetKeyDown(KeyCode.A) || Input.GetKeyDown(KeyCode.D) || Input.GetKeyDown(KeyCode.W) || Input.GetKeyDown(KeyCode.S) || Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.J) || Input.GetMouseButtonDown(0)) gamepad.NotifyKeyboardUsed();

            if (tutorial && tutorial.IsActive && (Input.GetKeyDown(KeyCode.Tab) || Input.GetKeyDown(KeyCode.Escape) || gp.restartDown))
            {
                tutorial.EndTutorial(startBossFightWithIntro: true);
                return;
            }
            if (Input.GetKeyDown(KeyCode.R) || gp.restartDown) { StartFight(playIntro: false); return; }
            if (Input.GetKeyDown(KeyCode.I) || gp.introDown) { StartFight(playIntro: true); return; }
            if (Input.GetKeyDown(KeyCode.Alpha1) || Input.GetKeyDown(KeyCode.Keypad1)) { SwitchToPhase(1); return; }
            if (Input.GetKeyDown(KeyCode.Alpha2) || Input.GetKeyDown(KeyCode.Keypad2)) { SwitchToPhase(2); return; }
            if (Input.GetKeyDown(KeyCode.Alpha3) || Input.GetKeyDown(KeyCode.Keypad3)) { SwitchToPhase(3); return; }
            if (Input.GetKeyDown(KeyCode.H)) showHitboxes = !showHitboxes;
            if (Input.GetKeyDown(KeyCode.P)) ToggleEasyParry();
            if (Input.GetKeyDown(KeyCode.T) && tutorial) { tutorial.BeginTutorial(this); return; }
            if (Input.GetKeyDown(KeyCode.F9)) { if (tutorial && tutorial.IsActive) tutorial.CancelSilent(); TriggerDefeatCutscene(); return; }
            if (boss && easyParryMode != lastAppliedEasyParry) SetEasyParry(easyParryMode);

            if ((cutscene == CutsceneMode.IntroApproach || cutscene == CutsceneMode.IntroSequence)
                && (Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.Escape) || gp.skipDown))
            {
                SkipIntroCutscene();
                return;
            }

            // Buffer taps between 60 Hz ticks
            if (Input.GetKeyDown(KeyCode.Space) || gp.jumpDown) qJump = true;
            if (Input.GetKeyDown(KeyCode.LeftShift) || Input.GetKeyDown(KeyCode.K) || gp.dodgeDown) qDodge = true;
            if (Input.GetKeyDown(KeyCode.J) || Input.GetMouseButtonDown(0) || gp.attackDown) qAttack = true;
            if (Input.GetKeyDown(KeyCode.L) || Input.GetMouseButtonDown(1) || gp.parryDown) qParry = true;
            if (Input.GetKeyDown(KeyCode.E) || gp.dashDown) qDash = true;
            if (Input.GetKeyDown(KeyCode.F) || gp.fatalDrawDown) qFatal = true;

            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            accum += dt;
            const float step = 1f / BossFightDatabase.FPS;
            while (accum >= step)
            {
                accum -= step;
                StepSimulation60Hz(ConsumeInput());
            }

            if (!fightOver && cutscene == CutsceneMode.None)
                audioSys.UpdateMusicMix(boss.currentPhase, boss.HpRatio, boss.inTeleportCharge, dt);
            audioSys.UpdateRainAmbience(vfx != null && vfx.IsRainEnabled, boss ? boss.currentPhase : 1, dt);

            gamepad.TickRumble(dt);
            parallax?.StepAtmosphere(dt, Camera.main, vfx);
            parallax?.SyncToCamera(Camera.main);
            vfx.SyncWaterMirror(Camera.main);
        }

        PlayerFighter.InputSnapshot ConsumeInput()
        {
            float mx = (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow) ? 1f : 0f)
                     - (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow) ? 1f : 0f);
            gamepad.ReadAxes(out float gmx, out bool gUp, out bool gDown);
            if (mx == 0f) mx = gmx;
            var snap = new PlayerFighter.InputSnapshot
            {
                moveX = mx,
                holdUp = Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow) || gUp,
                holdDown = Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow) || gDown,
                holdWalk = Input.GetKey(KeyCode.LeftControl),
                jumpPressed = qJump,
                dodgePressed = qDodge,
                attackPressed = qAttack,
                parryPressed = qParry,
                dashStrikePressed = qDash,
                fatalDrawPressed = qFatal
            };
            qJump = qDodge = qAttack = qParry = qDash = qFatal = false;
            if (testInputSource != null) return testInputSource();
            return snap;
        }

        /// <summary>One 60 Hz step. Tests call it directly.</summary>
        public void StepSimulation60Hz(PlayerFighter.InputSnapshot inp)
        {
            // One place decides the dark veil, so a cutscene or restart mid-move never leaves it on
            vfx?.SetTimeFreezeVeil(player && player.InFatalDraw && cutscene == CutsceneMode.None);

            if (tutorial && tutorial.IsActive)
            {
                tutorial.Step60Hz(inp);
                return;
            }

            if (cutscene != CutsceneMode.None)
            {
                StepCutscene60Hz();
                return;
            }

            if (hitstopFrames > 0)
            {
                hitstopFrames--;
                arenaCam.Step60Hz(player.pos, boss.pos, boss.state != BossFighter.State.Hidden);
                return;
            }

            // Fatal Draw stops time for the crane, its attacks and its orbs
            bool frozen = player.InFatalDraw;
            player.Step60Hz(inp, boss, hitboxes, orbs);
            if (!fightOver && !frozen) boss.Step60Hz(player, hitboxes);

            EmitNewAttackParticles();
            ResolveClashes();
            ResolveGlintParry();
            ResolveHitboxes(frozen);
            ResolveOrbs(frozen);
            if (!frozen) ResolveLightnings();
            if (!fightOver && cutscene == CutsceneMode.None)
            {
                if (boss.currentPhase != lastAtmospherePhase)
                {
                    lastAtmospherePhase = boss.currentPhase;
                    vfx?.SetWeatherPhase(boss.currentPhase);
                    parallax?.SetAtmospherePhase(boss.currentPhase, instant: false);
                }
                if (!frozen) StepBossOrbAttack();
                distantThunderTimer--;
                if (distantThunderTimer <= 0)
                {
                    bool p3 = boss.currentPhase >= 3;
                    bool p2 = boss.currentPhase == 2;
                    distantThunderTimer = p3 ? Random.Range(280, 480) : (p2 ? Random.Range(380, 680) : Random.Range(540, 960));
                    audioSys?.PlayRandomDistantThunder(p3 ? 0.38f : (p2 ? 0.30f : 0.22f));
                }
            }
            physicsSync?.SyncAll();

            // Win / lose (the boss dies only at 0 HP in phase 3)
            if (fightOver == false)
            {
                if (boss.IsDefeated || (!boss.IsPhaseTransitioning && boss.currentPhase >= BossFighter.MaxPhases && boss.hp <= 0f))
                {
                    TriggerDefeatCutscene();
                }
                else if (player.hp <= 0f)
                {
                    fightOver = true;
                    victory = false;
                    ClearProjectilesAndHitboxes();
                    audioSys.StopAllMusic();
                }
            }

            arenaCam.Step60Hz(player.pos, boss.pos, boss.state != BossFighter.State.Hidden);
            vfx.Step60Hz(Camera.main, audioSys, arenaCam, player.InFatalDraw);
        }

        void StepCutscene60Hz()
        {
            csTick++;
            if (cutscene == CutsceneMode.IntroApproach)
            {
                // Frog walks in from the left, feathers fall on the right
                player.Step60Hz(default, boss, hitboxes, orbs);
                if (csTick % 14 == 0) vfx?.SpawnWaterRipple(new Vector2(player.pos.x, 0f));
                if (csTick % 18 == 1) vfx?.SpawnFeatherBurst(new Vector2(5.2f + Random.Range(-1.6f, 1.6f), 4.4f), 1);

                if (player.pos.x >= -4.5f)
                {
                    cutscene = CutsceneMode.IntroSequence;
                    csTick = 0;
                    player.pos.x = -4.5f;
                    player.vel = Vector2.zero;

                    if (player.sr) player.sr.enabled = false;
                    csPlayerPos = new Vector2(player.pos.x, 18f / BossFightDatabase.PPU);
                    if (db.playerIntro != null && db.playerIntro.frames != null && db.playerIntro.frames.Length > 0)
                        csPlayerAnim.ForceClip(db.playerIntro, 0f, 1f, false);
                    else
                        csPlayerAnim.ForceClip(db.playerStand, 0f, 0.25f, true);
                    cutscenePlayerSr.sprite = csPlayerAnim.CurrentSprite;
                    cutscenePlayerSr.flipX = false;
                    cutscenePlayerSr.transform.position = csPlayerPos;
                    cutscenePlayerSr.enabled = true;

                    audioSys?.PlaySfx(db.sfxDashTeleStart, 0.72f);
                    audioSys?.PlaySfx(db.sfxDashStrike, 0.65f);
                }

                arenaCam.Step60Hz(player.pos, new Vector2(player.pos.x + 3.0f, 2.6f), true);
                vfx.Step60Hz(Camera.main, audioSys, arenaCam);
                return;
            }

            if (cutscene == CutsceneMode.IntroSequence)
            {
                // Frog draws the sword
                if (cutscenePlayerSr.enabled)
                {
                    csPlayerAnim.Step60Hz();
                    cutscenePlayerSr.sprite = csPlayerAnim.CurrentSprite;
                    if (csPlayerAnim.clip == db.playerIntro && csPlayerAnim.Ended)
                    {
                        csPlayerPos = new Vector2(player.pos.x, PlayerFighter.OriginOffsetY);
                        cutscenePlayerSr.transform.position = csPlayerPos;
                        csPlayerAnim.ForceClip(db.playerStand, 0f, 0.25f, true);
                    }
                }

                // Feathers on the empty right side
                if (csTick < 88 && csTick % 16 == 0)
                    vfx?.SpawnFeatherBurst(new Vector2(5.2f + Random.Range(-1.8f, 1.8f), 4.6f), 1);

                // Distant thunder builds tension
                if (csTick == 52)
                {
                    audioSys?.PlaySfx(db.sfxLightningWarmup, 0.85f, 0.02f);
                    vfx?.SetBackdropFade(0.34f, 0.025f);
                }

                // Lightning on the right
                if (csTick == 86)
                {
                    if (db.vfxLightningBolt != null && db.vfxLightningBolt.frames != null && db.vfxLightningBolt.frames.Length > 0)
                        vfx?.SpawnAnimFx(db.vfxLightningBolt, new Vector2(5.2f, 3.8f), 0.55f, false, Color.white, 1.25f);
                    if (db.vfxLightningFlash != null && db.vfxLightningFlash.frames != null && db.vfxLightningFlash.frames.Length > 0)
                        vfx?.SpawnAnimFx(db.vfxLightningFlash, new Vector2(5.2f, 0.4f), 0.7f, false, Color.white, 1.15f);
                    if (db.sfxLightningStrikes != null && db.sfxLightningStrikes.Length > 0)
                        audioSys?.PlaySfx(db.sfxLightningStrikes[0], 1.0f, 0.02f);
                    vfx?.TriggerScreenFlash(Color.white, 0.88f, 0.06f);
                    arenaCam?.AddShake(18f, 18f, 0.45f, 0.45f);
                    gamepad.VibrateLevel(6);
                }

                // Crane comes down in the flash
                if (csTick == 90)
                {
                    csBossPos = new Vector2(5.2f, 5.8f);
                    csBossAnim.ForceClip(db.bossFall, 0f, 0.45f, true);
                    cutsceneBossSr.sprite = csBossAnim.CurrentSprite;
                    cutsceneBossSr.flipX = true;
                    cutsceneBossSr.color = Color.white;
                    cutsceneBossSr.transform.position = csBossPos;
                    cutsceneBossSr.enabled = true;
                    vfx?.SpawnTeleportBurst(csBossPos);
                    vfx?.SpawnFeatherBurst(csBossPos, 14);
                }
                if (csTick > 90 && csTick < 108)
                {
                    float t = (csTick - 90f) / 18f;
                    csBossPos.y = Mathf.Lerp(5.8f, BossFighter.OriginOffsetY, t * t);
                    cutsceneBossSr.transform.position = csBossPos;
                }

                // Crane lands
                if (csTick == 108)
                {
                    csBossPos = new Vector2(5.2f, BossFighter.OriginOffsetY);
                    cutsceneBossSr.transform.position = csBossPos;
                    csBossAnim.ForceClip(db.bossStand, 0f, 0.35f, true);
                    audioSys?.PlaySfx(db.sfxBossIntroAwaken, 0.95f, 0.02f);
                    vfx?.SpawnWaterRipple(new Vector2(csBossPos.x, 0f));
                    vfx?.SpawnShockwave(new Vector2(csBossPos.x, 0.3f), new Color(1f, 0.28f, 0.32f), 6.2f, 20);
                    vfx?.SpawnFeatherBurst(csBossPos + new Vector2(0f, 0.5f), 12);
                    arenaCam?.AddShake(12f, 12f, 0.45f, 0.45f);
                    gamepad.VibrateLevel(4);
                }

                // Blade glints, boss title appears
                if (csTick == 120)
                {
                    audioSys?.PlaySfx(db.sfxBossBladeSummon, 0.95f, 0.02f);
                    vfx?.SpawnHitSparks(csBossPos + new Vector2(-0.5f, 0.8f), new Color(1f, 0.25f, 0.32f), 20);
                    arenaCam?.TriggerZoom(0.84f, 45, 0.08f, 0.06f);
                    cutsceneTitleSprite = db.uiTitleBossIntro;
                }
                if (csTick >= 120 && csTick < 138)
                    cutsceneTitleAlpha = Mathf.MoveTowards(cutsceneTitleAlpha, 1f, 1f / 16f);
                else if (csTick >= 168)
                    cutsceneTitleAlpha = Mathf.MoveTowards(cutsceneTitleAlpha, 0f, 1f / 16f);

                if (csTick == 145)
                    vfx?.SpawnFeatherBurst(csBossPos + new Vector2(0f, 0.6f), 8);

                // Burst, fight starts
                if (csTick == 176)
                {
                    audioSys?.PlaySfx(db.sfxBossIntroBurst, 0.95f, 0.02f);
                    vfx?.SetBackdropFade(0f, 0.08f);
                    vfx?.SpawnShockwave(csBossPos + new Vector2(0f, 0.4f), new Color(1f, 0.24f, 0.30f), 9.5f, 24);
                    vfx?.TriggerScreenFlash(Color.white, 0.58f, 0.055f);
                    vfx?.SpawnFeatherBurst(csBossPos, 10);
                    arenaCam?.AddShake(16f, 16f, 0.5f, 0.5f);
                    gamepad.VibrateLevel(5);
                }

                if (cutsceneBossSr.enabled)
                {
                    csBossAnim.Step60Hz();
                    cutsceneBossSr.sprite = csBossAnim.CurrentSprite;
                }

                if (csTick >= 215)
                {
                    FinishIntroIntoFight();
                    return;
                }

                // Camera: frog, pan right, then both
                Vector2 camFocusA = csTick < 55 ? csPlayerPos : (csTick < 168 ? new Vector2(5.2f, 2.2f) : csPlayerPos);
                Vector2 camFocusB = csTick < 55 ? new Vector2(-1.5f, 2.2f) : (csTick < 168 ? new Vector2(5.2f, 2.2f) : csBossPos);
                arenaCam.Step60Hz(camFocusA, camFocusB, true);
                vfx.Step60Hz(Camera.main, audioSys, arenaCam);
                return;
            }

            if (cutscene == CutsceneMode.DefeatSequence)
            {
                // Beat 1: frog's finishing slashes
                if (csTick == 18)
                {
                    csPlayerAnim.ForceClip(db.playerAttackFinisher, 0f, 1f, false);
                    audioSys?.PlaySfx(db.sfxBossFinisher, 1.0f, 0.01f);
                    audioSys?.PlaySfx(db.sfxDashStrike, 0.92f, 0.02f);
                    vfx?.SpawnAnimFx(db.playerAttackFinisherSwing1, csBossPos + new Vector2(0f, 0.45f), 0.9f, csDefeatSide > 0f, Color.white, 1.25f);
                    vfx?.SpawnShockwave(csBossPos + new Vector2(0f, 0.5f), new Color(0.42f, 1f, 0.62f), 7.5f, 22);
                    vfx?.TriggerScreenFlash(Color.white, 0.78f, 0.06f);
                    vfx?.SpawnHitSparks(csBossPos + new Vector2(0f, 0.6f), new Color(0.55f, 1f, 0.72f), 24);
                    arenaCam?.AddShake(22f, 22f, 0.45f, 0.45f);
                    gamepad.VibrateLevel(7);
                }
                if (csTick >= 18 && csTick <= 28)
                {
                    float t = (csTick - 18f) / 10f;
                    float targetX = Mathf.Clamp(csBossStartX - csDefeatSide * 2.4f, CombatMath.ArenaLeft + 1.5f, CombatMath.ArenaRight - 1.5f);
                    csPlayerPos.x = Mathf.Lerp(csPlayerStartX, targetX, t);
                    cutscenePlayerSr.transform.position = csPlayerPos;
                    if (csTick % 2 == 0)
                        vfx?.SpawnAfterImage(cutscenePlayerSr.sprite, csPlayerPos, cutscenePlayerSr.flipX, new Color(0.45f, 1f, 0.65f), 0.45f, 0.05f);
                }

                if (csTick == 34)
                {
                    audioSys?.PlaySfx(db.sfxHitDevastating, 0.95f, 0.02f);
                    vfx?.SpawnAnimFx(db.playerAttackFinisherSwing2, csBossPos + new Vector2(0f, 0.5f), 0.9f, csDefeatSide > 0f, Color.white, 1.25f);
                    vfx?.SpawnHitSparks(csBossPos + new Vector2(0f, 0.7f), new Color(1f, 0.30f, 0.35f), 26);
                    vfx?.TriggerScreenFlash(Color.white, 0.55f, 0.055f);
                    arenaCam?.AddShake(18f, 18f, 0.45f, 0.45f);
                    gamepad.VibrateLevel(6);
                }

                // Beat 2: crane staggers back
                if (csTick == 54)
                {
                    // Boss_Dead = launch pose, then the stagger loop; AnimatorBridge sets Dead = true here.
                    var deadClip = db.bossDead != null && db.bossDead.frames != null && db.bossDead.frames.Length > 0 ? db.bossDead : db.bossLaunch;
                    boss.anim.ForceClip(deadClip, 0f, deadClip.speed, false);
                    audioSys?.PlaySfx(db.sfxBossDefeatRelease, 0.95f, 0.02f);
                }
                if (csTick >= 54 && csTick <= 82)
                {
                    float t = (csTick - 54f) / 28f;
                    float easeOut = 1f - (1f - t) * (1f - t);
                    csBossPos.x = Mathf.Clamp(csBossStartX + csDefeatSide * 2.8f * easeOut, CombatMath.ArenaLeft + 1.5f, CombatMath.ArenaRight - 1.5f);
                    if (csTick % 7 == 0) vfx?.SpawnWaterRipple(new Vector2(csBossPos.x, 0f));
                }
                if (csTick >= 54 && csTick <= 145 && csTick % 6 == 0)
                    vfx?.SpawnFeatherBurst(csBossPos + new Vector2(0f, 0.6f), 5);

                // Frog turns to watch
                if (csTick == 72)
                {
                    csPlayerAnim.ForceClip(db.playerStand, 0f, 0.25f, true);
                    cutscenePlayerSr.flipX = csDefeatSide < 0f;
                    csBossFlip = csDefeatSide > 0f;
                }

                // Crane staggers and fades
                if (csTick == 82)
                {
                    audioSys?.PlaySfx(db.sfxBossScream, 0.85f, 0.02f);
                }
                if (csTick == 110)
                    audioSys?.PlaySfx(db.sfxBossFadeOut, 0.95f, 0.02f);
                if (csTick >= 110 && csTick <= 150 && csBossVisible)
                {
                    csBossAlpha = Mathf.Clamp01(1f - (csTick - 110f) / 40f);
                    if (csTick % 5 == 0) vfx?.SpawnTeleportBurst(csBossPos + new Vector2(0f, 0.5f));
                }

                // Crane vanishes, rain stops
                if (csTick == 150)
                {
                    csBossVisible = false;
                    if (boss.sr) boss.sr.enabled = false;
                    vfx?.SpawnShockwave(csBossPos + new Vector2(0f, 0.5f), new Color(0.84f, 0.95f, 1f), 9.0f, 26);
                    vfx?.SpawnFeatherBurst(csBossPos + new Vector2(0f, 0.6f), 16);
                    vfx?.TriggerScreenFlash(new Color(0.88f, 0.96f, 1f), 0.52f, 0.03f);
                    gamepad.VibrateLevel(4);
                }
                if (csTick == 156)
                {
                    vfx?.SetBackdropFade(0f, 0.025f);
                    vfx?.SetRainEnabled(false);
                    vfx?.SetWeatherPhase(1);
                }

                // After the crane vanishes the frog stands still in the silence, then sits.
                // et = ending time: it pauses at 160 for BreathTicks, so every later beat moves back by that much.
                int et = csTick <= 160 ? csTick : Mathf.Max(160, csTick - BreathTicks);

                // Hold the lift, then let the blade land quickly and the body settle behind it.
                if (et == 172)
                {
                    cutscenePlayerSr.flipX = false;
                    csPlayerAnim.ForceClip(db.playerFlute, 0f, 0f, false);
                    cutsceneTitleSprite = db.uiTitleBossDefeat;
                    audioSys?.PlaySfx(db.sfxEpilogueSleeveLift, 0.33f, 0f);
                }
                if (et == 186) csPlayerAnim.index = 1f;
                if (et == 194) audioSys?.PlaySfx(db.sfxSwordSwing0, 0.22f, 0f);
                if (et == 199)
                {
                    csPlayerAnim.index = 2f;
                    // Contact and water share the landing frame; the steel rings only after it stops.
                    audioSys?.PlaySfx(db.sfxEpilogueBladePlant, 0.78f, 0f);
                    audioSys?.PlaySfx(db.sfxEpiloguePondDrops, 0.31f, 0f);
                    vfx?.SpawnWaterRipple(new Vector2(csPlayerPos.x - 0.42f, 0f));
                }
                if (et == 201) audioSys?.PlaySfx(db.sfxEpilogueBladeTremble, 0.24f, 0f);
                if (et == 204) csPlayerAnim.index = 3f;
                if (et == 220)
                {
                    csPlayerAnim.index = 4f;
                    audioSys?.PlaySfx(db.sfxEpilogueRobeSettle, 0.34f, 0f);
                }
                if (et == 229) audioSys?.PlaySfx(db.sfxEpilogueFluteInhale, 0.24f, 0f);
                if (et >= 172 && et < 195)
                    cutsceneTitleAlpha = Mathf.MoveTowards(cutsceneTitleAlpha, 1f, 1f / 18f);
                if (et >= 207)
                    cutsceneTitleAlpha = Mathf.MoveTowards(cutsceneTitleAlpha, 0f, 1f / 24f);

                if (et == FluteMusicTick)
                {
                    audioSys.PlayEndingMusic();
                    arenaCam.BeginFluteShot();
                    parallax?.BeginSanctuaryWave();
                }

                float songTime = 0f;
                float afterSolo = 0f;
                float breath = 0f;
                if (et >= FluteMusicTick)
                {
                    songTime = audioSys.EndingSeconds((et - FluteMusicTick) / 60f);
                    audioSys.FadeInEndingBrook(songTime);
                    afterSolo = Mathf.Max(0f, songTime - OpeningPhraseSeconds);
                    if (afterSolo > 0f) breath = audioSys.SampleEndingBreath(songTime);
                    int beat = Mathf.FloorToInt(songTime * 3.8f) % FluteFingering.Length;
                    csPlayerAnim.index = FluteFingering[beat];
                    if (songTime > 0f && et % 44 == 0)
                        vfx?.SpawnFluteNoteMote(csPlayerPos + new Vector2(0.70f, -0.12f));
                }

                if (cutscenePlayerSr.enabled)
                {
                    csPlayerAnim.Step60Hz();
                    cutscenePlayerSr.sprite = csPlayerAnim.CurrentSprite;
                }
                if (csBossVisible)
                    boss.StepCutscenePose(csBossPos, csBossFlip, csBossAlpha);

                if (et < FluteMusicTick)
                {
                    Vector2 target = et < 155 ? (csPlayerPos + csBossPos) * 0.5f : csPlayerPos + new Vector2(1.2f, 0.45f);
                    arenaCam.Step60Hz(target, target, false);
                }
                else
                {
                    float progress = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(songTime / OpeningPhraseSeconds));
                    arenaCam.FrameFlute(csPlayerPos, progress, afterSolo, breath);
                    parallax?.SetSanctuaryWave(progress, csPlayerPos, arenaCam.mainCam);
                    if (!victory && songTime >= OpeningPhraseSeconds)
                    {
                        lastAtmospherePhase = 4;
                        vfx?.SetWeatherPhase(4);
                        victory = true;
                    }
                }
                vfx.Step60Hz(Camera.main, audioSys, arenaCam);
            }
        }

        public void ResolveCombatForTutorial()
        {
            EmitNewAttackParticles();
            ResolveClashes();
            ResolveGlintParry();
            ResolveHitboxes();
            ResolveOrbs();
        }

        /// <summary>One particle burst per new attack hitbox.</summary>
        void EmitNewAttackParticles()
        {
            if (!particles) return;
            for (int i = 0; i < hitboxes.Count; i++)
            {
                var hb = hitboxes[i];
                if (hb.fxEmitted) continue;
                hb.fxEmitted = true;
                particles.EmitAttack(hb);
            }
        }

        void ResolveGlintParry()
        {
            if (!player || !boss || !boss.IsAlive || player.state == PlayerFighter.State.Dead) return;
            if (!player.IsParrying || !boss.IsInParryGlintWindow) return;

            // Require melee threat range so parrying across the full arena doesn't trigger
            if (Mathf.Abs(boss.pos.x - player.pos.x) > 8.2f || Mathf.Abs(boss.pos.y - player.pos.y) > 4.5f) return;

            Vector2 contact = (player.pos + boss.pos) * 0.5f + new Vector2(0f, 0.4f);
            bool fromBehind = (boss.pos.x - player.pos.x) * player.facing < -0.25f;
            player.OnParrySuccess(contact, fromBehind);
            boss.OnParried();
            tutorial?.NotifyClashOrParry();
            gamepad.VibrateLevel(6);
            vfx?.SpawnShockwave(player.pos + new Vector2(player.facing * 0.5f, 0.6f), new Color(0.45f, 0.95f, 1f), 5.6f, 18);
            hitstopFrames = Mathf.Max(hitstopFrames, 14);
        }

        void ResolveClashes()
        {
            for (int i = 0; i < hitboxes.Count; i++)
            {
                var a = hitboxes[i];
                if (a.clashed || a.spec.clashLevel <= 0) continue;
                if (a.followOwner) a.origin = a.team == Team.Player ? player.pos : boss.pos;

                for (int j = i + 1; j < hitboxes.Count; j++)
                {
                    var b = hitboxes[j];
                    if (b.clashed || b.team == a.team || b.spec.clashLevel <= 0) continue;
                    if (b.followOwner) b.origin = b.team == Team.Player ? player.pos : boss.pos;

                    // Blade against blade is a plain rectangle test; hits on bodies go through Physics2D.
                    if (!a.WorldRect.Overlaps(b.WorldRect)) continue;

                    Vector2 mid = (a.WorldRect.center + b.WorldRect.center) * 0.5f;
                    bool heavyBreak = a.spec.clashLevel != b.spec.clashLevel;

                    if (a.spec.clashLevel > b.spec.clashLevel)
                    {
                        b.clashed = true; b.remainingFrames = 0;
                        if (b.team == Team.Player) player.OnClash(b.spec.clashKnockbackCreatorX, b.spec.clashKnockbackCreatorY, broken: true);
                        else boss.OnClash(b.spec.clashKnockbackCreatorX);
                    }
                    else if (b.spec.clashLevel > a.spec.clashLevel)
                    {
                        a.clashed = true; a.remainingFrames = 0;
                        if (a.team == Team.Player) player.OnClash(a.spec.clashKnockbackCreatorX, a.spec.clashKnockbackCreatorY, broken: true);
                        else boss.OnClash(a.spec.clashKnockbackCreatorX);
                    }
                    else
                    {
                        a.clashed = b.clashed = true;
                        a.remainingFrames = b.remainingFrames = 0;
                        var pHb = a.team == Team.Player ? a : b;
                        var bHb = a.team == Team.Boss ? a : b;
                        player.OnClash(pHb.spec.clashKnockbackCreatorX, pHb.spec.clashKnockbackCreatorY, broken: false);
                        boss.OnClash(bHb.spec.clashKnockbackCreatorX);
                    }

                    audioSys?.PlaySfx(heavyBreak ? db.sfxSwordClashBreak : db.sfxSwordClash, 0.95f);
                    vfx?.SpawnClashSparks(mid, heavyBreak);
                    arenaCam?.AddShake(heavyBreak ? 16f : 11f, heavyBreak ? 16f : 11f);
                    tutorial?.NotifyClashOrParry();
                    gamepad.VibrateLevel(heavyBreak ? 5 : 2);
                    vfx?.SpawnShockwave(mid, new Color(1f, 0.92f, 0.65f), heavyBreak ? 5.0f : 3.4f, 14);
                    hitstopFrames = Mathf.Max(hitstopFrames, heavyBreak ? 10 : 7);
                    break;
                }
            }
        }

        void ResolveHitboxes(bool timeFrozen = false)
        {
            // Contact is decided by Physics2D (trigger hitbox vs hurtbox collider), see ArenaPhysics2D.
            physicsSync.SyncHurtboxes();
            Rect pHurt = player.Hurtbox;

            for (int i = hitboxes.Count - 1; i >= 0; i--)
            {
                var hb = hitboxes[i];
                if (timeFrozen && hb.team == Team.Boss) continue;
                if (hb.followOwner) hb.origin = hb.team == Team.Player ? player.pos : boss.pos;

                if (!hb.hasHitTarget && !hb.clashed && hb.remainingFrames > 0)
                {
                    Rect zone = hb.WorldRect;
                    if (hb.team == Team.Player && boss.IsAlive && physicsSync.HitboxTouches(hb, physicsSync.bossHurtCollider))
                    {
                        hb.hasHitTarget = true;
                        float dir = boss.pos.x >= player.pos.x ? 1f : -1f;
                        boss.TakeDamage(hb.spec.damage, hb.spec.knockbackTargetX, hb.spec.knockbackTargetY, dir, player);
                        player.OnAttackLanded(hb.spec, hb.isAirDown);
                        if (hb.spec == db.atkPlayerFatalDraw)
                        {
                            vfx?.SpawnFatalDrawSeal(boss.pos);
                            audioSys?.PlaySfx(db.sfxFatalDrawHit, 1f);
                        }
                        ApplyImpactFeel(hb.spec);
                    }
                    else if (hb.team == Team.Boss && player.state != PlayerFighter.State.Dead && physicsSync.HitboxTouches(hb, physicsSync.playerHurtCollider))
                    {
                        if (player.IsParrying && hb.spec.canParry)
                        {
                            hb.hasHitTarget = true;
                            hb.remainingFrames = 0;
                            bool fromBehind = (boss.pos.x - player.pos.x) * player.facing < -0.25f;
                            player.OnParrySuccess((zone.center + pHurt.center) * 0.5f, fromBehind);
                            boss.OnParried();
                            tutorial?.NotifyClashOrParry();
                            gamepad.VibrateLevel(6);
                            vfx?.SpawnShockwave(player.pos + new Vector2(player.facing * 0.5f, 0.6f), new Color(0.45f, 0.95f, 1f), 5.6f, 18);
                            hitstopFrames = Mathf.Max(hitstopFrames, 14);
                        }
                        else if (!player.IsInvulnerable || !hb.spec.dodgeable)
                        {
                            hb.hasHitTarget = true;
                            float dir = player.pos.x >= boss.pos.x ? 1f : -1f;
                            player.TakeDamage(hb.spec.damage, hb.spec.knockbackTargetX, hb.spec.knockbackTargetY, dir);
                            ApplyImpactFeel(hb.spec);
                        }
                    }
                }

                hb.remainingFrames--;
                if (hb.remainingFrames <= 0) hitboxes.RemoveAt(i);
            }
        }

        void StepBossOrbAttack()
        {
            // Fires in every phase until the player or the boss dies; cutscenes and the end screen skip this call.
            if (player.hp <= 0f) return;
            if (bossOrbTimer > 0) bossOrbTimer--;
            // Wait until the crane can act so a stun, teleport or sword swing cannot also fire a shot.
            if (bossOrbTimer > 0 || boss.state != BossFighter.State.Chase) return;

            float gap = player.pos.x - boss.pos.x;
            float facing = gap == 0f ? boss.facing : Mathf.Sign(gap);
            float reach = Mathf.Min(0.8f, Mathf.Abs(gap));
            float launchHeight = boss.pos.y - BossFighter.OriginOffsetY + PlayerFighter.OriginOffsetY + 0.1f;
            var origin = new Vector2(boss.pos.x + facing * reach, launchHeight);
            orbs.Add(EnergyOrb.Launch(db, Team.Boss, origin, facing));
            if (particles) particles.EmitBurst(origin, Team.Boss, 10);
            vfx?.SpawnHitSparks(origin, new Color(1f, 0.16f, 0.22f), 8);
            audioSys?.PlaySfx(db.sfxDashStrike, 0.8f, 0.1f);
            bossOrbTimer = BossOrbIntervalTicks;
        }

        void ResolveOrbs(bool timeFrozen = false)
        {
            // Orb: kinematic body + trigger; Physics2D decides hits
            physicsSync.SyncHurtboxes();

            for (int i = orbs.Count - 1; i >= 0; i--)
            {
                var orb = orbs[i];
                if (timeFrozen && orb.team == Team.Boss) continue;
                orb.pos += orb.vel;
                orb.lifeFrames--;
                if (orb.sr) orb.sr.transform.position = orb.pos;
                if (particles && orb.lifeFrames % 2 == 0) particles.EmitOrbTrail(orb.pos, orb.vel, orb.team);

                bool destroy = orb.lifeFrames <= 0 || orb.pos.x < CombatMath.ArenaLeft - 2f || orb.pos.x > CombatMath.ArenaRight + 2f;

                if (!destroy && orb.team == Team.Player && boss.IsAlive && physicsSync.ColliderTouches(orb.hitCollider, physicsSync.bossHurtCollider))
                {
                    float dir = orb.vel.x >= 0f ? 1f : -1f;
                    boss.TakeDamage(orb.spec.damage, 3f, 0f, dir, player);
                    gamepad.VibrateLevel(1);
                    vfx?.SpawnHitSparks(orb.pos, new Color(0.55f, 0.95f, 1f), 10);
                    destroy = true;
                }
                else if (!destroy && orb.team == Team.Boss && SwordCutsOrb(orb))
                {
                    // A sword swing cuts the orb out of the air
                    audioSys?.PlaySfx(db.sfxSwordClash, 0.7f, 0.05f);
                    vfx?.SpawnHitSparks(orb.pos, new Color(1f, 0.55f, 0.35f), 12);
                    gamepad.VibrateLevel(2);
                    hitstopFrames = Mathf.Max(hitstopFrames, 4);
                    destroy = true;
                }
                else if (!destroy && orb.team == Team.Boss && physicsSync.ColliderTouches(orb.hitCollider, physicsSync.playerHurtCollider))
                {
                    if (player.IsParrying)
                    {
                        // Parried orbs fly back at the crane twice as fast
                        orb.team = Team.Player;
                        orb.vel.x = -orb.vel.x * 2f;
                        if (orb.sr) orb.sr.flipX = orb.vel.x < 0f;
                        player.OnParrySuccess(orb.pos);
                    }
                    else if (!player.IsInvulnerable)
                    {
                        player.TakeDamage(orb.spec.damage, 4f, 2f, Mathf.Sign(orb.vel.x));
                        destroy = true;
                    }
                }

                if (destroy)
                {
                    if (particles) particles.EmitBurst(orb.pos, orb.team, 12);
                    if (orb.sr) SafeDestroy(orb.sr.gameObject);
                    orbs.RemoveAt(i);
                }
            }
        }

        bool SwordCutsOrb(EnergyOrb orb)
        {
            for (int h = 0; h < hitboxes.Count; h++)
                if (hitboxes[h].team == Team.Player && hitboxes[h].remainingFrames > 0 && physicsSync.HitboxTouchesTrigger(hitboxes[h], orb.hitCollider))
                    return true;
            return false;
        }

        void ResolveLightnings()
        {
            physicsSync.SyncHurtboxes();
            for (int i = 0; i < vfx.lightnings.Count; i++)
            {
                var ls = vfx.lightnings[i];
                if (!ls.struck || ls.hitPlayer || ls.activeFrames < 6) continue;
                Rect boltRect = new Rect(ls.x - 0.55f, 0f, 1.1f, 10f);
                if (!player.IsInvulnerable && physicsSync.BoxTouches(boltRect, physicsSync.playerHurtCollider))
                {
                    ls.hitPlayer = true;
                    player.TakeDamage(2.5f, 5f, 4f, player.pos.x >= ls.x ? 1f : -1f);
                    gamepad.VibrateLevel(4);
                    hitstopFrames = Mathf.Max(hitstopFrames, 8);
                }
            }
        }

        void ApplyImpactFeel(AttackSpec spec)
        {
            int hs = Mathf.Clamp(spec.hitstopFrames / 3, 2, 18);
            int rumbleLvl = (spec.damage >= 10f || spec.hitstopFrames >= 24) ? 7
                : (spec.damage >= 4.5f || spec.hitstopFrames >= 18) ? 5
                : (spec.damage >= 2.0f || spec.hitstopFrames >= 12) ? 3
                : 1;
            gamepad.VibrateLevel(rumbleLvl);
            hitstopFrames = Mathf.Max(hitstopFrames, hs);
            arenaCam?.AddShake(spec.shakeX, spec.shakeY);
            if (spec.zoomTarget < 0.99f)
                arenaCam?.TriggerZoom(spec.zoomTarget, spec.zoomStallFrames);
        }

        // H key: hurtboxes and live hitboxes drawn over the game
        void OnGUI()
        {
            if (!showHitboxes || !Camera.main || !player || !boss) return;
            if (!whiteTex) { whiteTex = new Texture2D(1, 1); whiteTex.SetPixel(0, 0, Color.white); whiteTex.Apply(); }
            DrawWorldRectGui(player.Hurtbox, new Color(0.2f, 1f, 0.4f, 0.25f));
            DrawWorldRectGui(boss.Hurtbox, new Color(1f, 0.8f, 0.2f, 0.25f));
            foreach (var hb in hitboxes)
                DrawWorldRectGui(hb.WorldRect, hb.team == Team.Boss ? new Color(1f, 0.15f, 0.15f, 0.45f) : new Color(0.2f, 0.8f, 1f, 0.45f));
        }

        void DrawWorldRectGui(Rect wr, Color col)
        {
            var cam = Camera.main;
            Vector3 bl = cam.WorldToScreenPoint(new Vector3(wr.xMin, wr.yMin, 0));
            Vector3 tr = cam.WorldToScreenPoint(new Vector3(wr.xMax, wr.yMax, 0));
            Rect gr = new Rect(bl.x, Screen.height - tr.y, tr.x - bl.x, tr.y - bl.y);
            GUI.color = col;
            GUI.DrawTexture(gr, whiteTex);
            GUI.color = Color.white;
        }
    }
}
