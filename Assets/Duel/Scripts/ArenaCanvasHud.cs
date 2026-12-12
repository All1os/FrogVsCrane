using UnityEngine;
using UnityEngine.UI;

namespace DuelPrep
{
    /// <summary>Canvas HUD: player health and magic, boss bar, title cards, letterbox, end screen.</summary>
    public class ArenaCanvasHud : MonoBehaviour
    {
        public BossFightDirector director;

        [Header("Player UI")]
        public GameObject playerHudRoot;
        public Image[] playerHpPips;
        public Sprite hpPipFullSprite;
        public Sprite hpPipEmptySprite;
        public Text playerHpText;
        public Image playerMagicFill;
        public Image playerMagicRuneIcon;

        [Header("Boss UI")]
        public GameObject bossBarRoot;
        public Image bossHpFill;
        public Image bossDamageTrailFill;
        public Image[] bossPhaseOrbs;
        public Sprite phaseOrbFullSprite;
        public Sprite phaseOrbEmptySprite;
        public Text bossHpText;
        public Text bossPhaseText;

        [Header("End screen")]
        public GameObject endGamePanel;
        public Image endGameTitleImage;
        public Sprite youWinSprite;
        public Sprite youLoseSprite;
        public Text endGameTitle;
        public Text endGameSubtitle;
        public Button restartButton;

        [Header("Easy parry toggle")]
        public Button easyParryButton;
        public Image easyParryBg;
        public Text easyParryText;

        [Header("Controls bar")]
        public Text controlsText;

        float displayedBossTrail = 1f;

        const float FatalDrawCost = PlayerFighter.FatalDrawCost;
        const float PipPopDuration = 0.25f;
        const int ShardsPerPip = 5;
        const float MagicShineDuration = 0.36f;
        const float MagicShineWidth = 8f;
        const float BossOrbAnimDuration = 0.30f;
        const float BossOrbFlashTime = 0.14f;
        const float EasyParryBounceDuration = 0.22f;

        // Letterbox bars and title art, made at runtime
        RectTransform topBarRt;
        RectTransform bottomBarRt;
        CanvasGroup titleGroup;
        Image cinemaTitleImage;
        RectTransform cinemaTitleRt;
        float barProgress;

        // Positions and scales saved in Awake; every effect returns to them
        bool baseCaptured;
        HudBaseTransform playerHudBase;
        HudBaseTransform magicRuneBase;
        HudBaseTransform bossBarBase;
        HudBaseTransform[] bossOrbBases;
        HudBaseTransform easyParryBase;

        // Effect objects made at runtime
        RectTransform playerFxLayer;
        HudPipPop[] pipPopPool;
        HudShard[] shardPool;
        Image magicShineImg;
        RectTransform magicShineRt;
        Image[] bossOrbFlashImgs;

        // Animation timers and previous-frame values
        HudShake playerHudShake;
        HudShake bossBarShake;
        float[] bossOrbAnimTimers;
        bool magicShineActive;
        float magicShineProgress;
        float magicRiseHoldTimer;
        float runePulseTime;
        float easyParryBounceTimer;
        bool fxSynced;
        int lastFxFrame = -1;
        int prevPlayerHp = -1;
        float prevPlayerMagic = -1f;
        float prevBossHp = -1f;
        int prevBossPhase = -1;
        int prevBossRemainingLives = -1;
        bool prevEasyParry;
        bool wasFightOver;
        bool wasInCutscene;
        bool wasShowingBoss;

        void Awake()
        {
            if (restartButton)
            {
                restartButton.onClick.RemoveListener(OnRestartClicked);
                restartButton.onClick.AddListener(OnRestartClicked);
            }
            if (easyParryButton)
            {
                easyParryButton.onClick.RemoveListener(OnEasyParryClicked);
                easyParryButton.onClick.AddListener(OnEasyParryClicked);
            }
            if (endGamePanel) endGamePanel.SetActive(false);
            if (!playerHudRoot && playerHpText && playerHpText.transform.parent)
                playerHudRoot = playerHpText.transform.parent.gameObject;
            EnsureCinemaUi();
            CaptureBaseTransforms();
            EnsureHudFx();
        }

        void CaptureBaseTransforms()
        {
            if (baseCaptured) return;
            baseCaptured = true;
            if (playerHudRoot) playerHudBase.Capture(playerHudRoot.GetComponent<RectTransform>());
            if (playerMagicRuneIcon) magicRuneBase.Capture(playerMagicRuneIcon.rectTransform);
            if (bossBarRoot) bossBarBase.Capture(bossBarRoot.GetComponent<RectTransform>());
            if (bossPhaseOrbs != null && bossPhaseOrbs.Length > 0)
            {
                bossOrbBases = new HudBaseTransform[bossPhaseOrbs.Length];
                bossOrbAnimTimers = new float[bossPhaseOrbs.Length];
                for (int i = 0; i < bossPhaseOrbs.Length; i++)
                    if (bossPhaseOrbs[i]) bossOrbBases[i].Capture(bossPhaseOrbs[i].rectTransform);
            }
            RectTransform epRt = easyParryButton
                ? easyParryButton.GetComponent<RectTransform>()
                : (easyParryBg ? easyParryBg.rectTransform : null);
            if (epRt) easyParryBase.Capture(epRt);
        }

        void EnsureHudFx()
        {
            if (playerHudRoot && !playerFxLayer)
            {
                playerFxLayer = HudFxUtil.CreateFxLayer("PlayerHudFxLayer", playerHudRoot.transform);
                playerFxLayer.SetAsLastSibling();
                int pipCount = playerHpPips != null ? playerHpPips.Length : 0;
                pipPopPool = new HudPipPop[pipCount];
                for (int i = 0; i < pipCount; i++)
                {
                    var img = HudFxUtil.CreateCenteredImage($"HpPipPop_{i:D2}", playerFxLayer, hpPipFullSprite, new Vector2(20f, 20f), true);
                    img.gameObject.SetActive(false);
                    pipPopPool[i].img = img;
                    pipPopPool[i].rt = img.rectTransform;
                }
                shardPool = new HudShard[96];
            }

            if (playerMagicFill && !magicShineImg)
            {
                // RectMask2D keeps the shine inside the filled part of the bar.
                if (!playerMagicFill.GetComponent<RectMask2D>())
                    playerMagicFill.gameObject.AddComponent<RectMask2D>();
                var go = new GameObject("MagicShine");
                go.transform.SetParent(playerMagicFill.transform, false);
                magicShineRt = go.AddComponent<RectTransform>();
                magicShineRt.anchorMin = new Vector2(0f, 0f);
                magicShineRt.anchorMax = new Vector2(0f, 1f);
                magicShineRt.pivot = new Vector2(0.5f, 0.5f);
                magicShineRt.anchoredPosition = Vector2.zero;
                magicShineRt.sizeDelta = new Vector2(MagicShineWidth, 0f);
                magicShineImg = go.AddComponent<Image>();
                magicShineImg.color = new Color(0.86f, 1f, 0.98f, 0.80f);
                magicShineImg.raycastTarget = false;
                go.SetActive(false);
            }

            if (bossPhaseOrbs != null && bossPhaseOrbs.Length > 0 && bossOrbFlashImgs == null)
            {
                bossOrbFlashImgs = new Image[bossPhaseOrbs.Length];
                for (int i = 0; i < bossPhaseOrbs.Length; i++)
                {
                    var orb = bossPhaseOrbs[i];
                    if (!orb) continue;
                    // A white square turned 45 degrees has the orb's diamond shape; used for the flash.
                    var flash = HudFxUtil.CreateCenteredImage("OrbFlash", orb.transform, null, new Vector2(13f, 13f), false);
                    flash.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 45f);
                    flash.color = Color.white;
                    flash.gameObject.SetActive(false);
                    bossOrbFlashImgs[i] = flash;
                }
            }
        }

        void ResetBossHudFx()
        {
            bossBarShake.Reset();
            bossBarBase.Restore();
            if (bossOrbAnimTimers != null)
            {
                for (int i = 0; i < bossOrbAnimTimers.Length; i++)
                    bossOrbAnimTimers[i] = 0f;
            }
            if (bossOrbBases != null)
            {
                for (int i = 0; i < bossOrbBases.Length; i++)
                    bossOrbBases[i].Restore();
            }
            if (bossOrbFlashImgs != null)
            {
                for (int i = 0; i < bossOrbFlashImgs.Length; i++)
                    if (bossOrbFlashImgs[i]) bossOrbFlashImgs[i].gameObject.SetActive(false);
            }
        }

        void ResetAllHudFx()
        {
            playerHudShake.Reset();
            playerHudBase.Restore();
            if (pipPopPool != null)
            {
                for (int i = 0; i < pipPopPool.Length; i++)
                    pipPopPool[i].Clear();
            }
            if (shardPool != null)
            {
                for (int i = 0; i < shardPool.Length; i++)
                    shardPool[i].Clear();
            }
            magicShineActive = false;
            magicShineProgress = 0f;
            magicRiseHoldTimer = 0f;
            if (magicShineImg) magicShineImg.gameObject.SetActive(false);
            runePulseTime = 0f;
            magicRuneBase.Restore();
            ResetBossHudFx();
            easyParryBounceTimer = 0f;
            easyParryBase.Restore();
        }

        void SyncFxBaseline(int curHp, float curMagic, float curBossHp, int curBossPhase, int remainingLives, bool easyParry, bool fightOver, bool inCutscene, bool showBoss)
        {
            prevPlayerHp = curHp;
            prevPlayerMagic = curMagic;
            prevBossHp = curBossHp;
            prevBossPhase = curBossPhase;
            prevBossRemainingLives = remainingLives;
            prevEasyParry = easyParry;
            wasFightOver = fightOver;
            wasInCutscene = inCutscene;
            wasShowingBoss = showBoss;
            fxSynced = true;
        }

        void TriggerPipBreakFx(int pipIndex, Image pip)
        {
            if (!playerFxLayer || !pip) return;
            Vector2 center = HudFxUtil.GetLocalCenter(pip.rectTransform, playerFxLayer);
            Sprite sp = hpPipFullSprite ? hpPipFullSprite : pip.sprite;
            Vector2 size = pip.rectTransform.rect.size;
            if (size.x < 1f || size.y < 1f) size = new Vector2(20f, 20f);

            if (pipPopPool != null && pipIndex >= 0 && pipIndex < pipPopPool.Length)
                pipPopPool[pipIndex].Start(center, size, sp, PipPopDuration);

            if (shardPool == null) return;
            for (int k = 0; k < ShardsPerPip; k++)
            {
                int slot = FindFreeShardSlot();
                if (!shardPool[slot].img)
                {
                    var img = HudFxUtil.CreateCenteredImage("HpShard", playerFxLayer, sp, new Vector2(5f, 5f), true);
                    img.gameObject.SetActive(false);
                    shardPool[slot].img = img;
                    shardPool[slot].rt = img.rectTransform;
                }
                float angle = (k + 0.5f) * (Mathf.PI * 2f / ShardsPerPip) + Random.Range(-0.35f, 0.35f);
                float speed = Random.Range(48f, 86f);
                Vector2 vel = new Vector2(Mathf.Cos(angle) * speed, Mathf.Sin(angle) * speed + 18f);
                float life = Random.Range(0.24f, 0.34f);
                shardPool[slot].Start(center, vel, life, sp, Color.white);
            }
        }

        int FindFreeShardSlot()
        {
            int oldest = 0;
            float maxElapsed = -1f;
            for (int i = 0; i < shardPool.Length; i++)
            {
                if (!shardPool[i].active) return i;
                if (shardPool[i].elapsed > maxElapsed)
                {
                    maxElapsed = shardPool[i].elapsed;
                    oldest = i;
                }
            }
            return oldest;
        }

        static float EaseOutQuad(float t)
        {
            t = Mathf.Clamp01(t);
            return 1f - (1f - t) * (1f - t);
        }

        void EnsureCinemaUi()
        {
            if (topBarRt) return;
            var canvas = GetComponentInParent<Canvas>();
            if (!canvas) return;

            topBarRt = MakeCinemaBar("CinemaBarTop", canvas.transform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f));
            bottomBarRt = MakeCinemaBar("CinemaBarBottom", canvas.transform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f));

            // Boss title art
            var tGo = new GameObject("CinemaTitleArt");
            tGo.transform.SetParent(canvas.transform, false);
            cinemaTitleRt = tGo.AddComponent<RectTransform>();
            cinemaTitleRt.anchorMin = new Vector2(0.5f, 0f);
            cinemaTitleRt.anchorMax = new Vector2(0.5f, 0f);
            cinemaTitleRt.pivot = new Vector2(0.5f, 0.5f);
            cinemaTitleRt.anchoredPosition = new Vector2(0f, 136f);
            cinemaTitleRt.sizeDelta = new Vector2(740f, 110f);
            titleGroup = tGo.AddComponent<CanvasGroup>();
            titleGroup.alpha = 0f;
            titleGroup.blocksRaycasts = false;

            cinemaTitleImage = tGo.AddComponent<Image>();
            cinemaTitleImage.color = Color.white;
            cinemaTitleImage.preserveAspect = true;
            cinemaTitleImage.raycastTarget = false;
            cinemaTitleImage.enabled = false;
        }

        static RectTransform MakeCinemaBar(string name, Transform parent, Vector2 aMin, Vector2 aMax, Vector2 pivot)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchorMin = aMin; rt.anchorMax = aMax; rt.pivot = pivot;
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = new Vector2(0f, 0f);
            var img = go.AddComponent<Image>();
            img.color = new Color(0.01f, 0.02f, 0.03f, 0.96f);
            img.raycastTarget = false;
            return rt;
        }

        public void OnRestartClicked()
        {
            displayedBossTrail = 1f;
            if (Application.isPlaying)
            {
                ResetAllHudFx();
                fxSynced = false;
            }
            if (director) director.RestartFromUi();
        }

        public void OnEasyParryClicked()
        {
            if (director) director.ToggleEasyParry();
        }

        void LateUpdate()
        {
            Refresh();
        }

        static void SetBarRatio(Image img, float ratio)
        {
            if (!img) return;
            var rt = img.rectTransform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = new Vector2(Mathf.Clamp01(ratio), 1f);
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }

        public void Refresh()
        {
            if (!director || !director.player || !director.boss) return;

            var p = director.player;
            var b = director.boss;
            bool playing = Application.isPlaying;
            bool inCutscene = director.cutscene != BossFightDirector.CutsceneMode.None;
            bool inTutorial = director.tutorial && director.tutorial.IsActive;
            bool showBoss = !inTutorial && b.state != BossFighter.State.Hidden && !inCutscene;
            int curHp = Mathf.CeilToInt(Mathf.Max(0f, p.hp));
            int maxHp = Mathf.CeilToInt(Mathf.Max(1f, p.maxHp));
            int remainingLives = (bossPhaseOrbs != null && bossPhaseOrbs.Length > 0)
                ? Mathf.Clamp(BossFighter.MaxPhases - b.currentPhase + 1, 1, bossPhaseOrbs.Length)
                : 0;

            float dt = 0f;
            if (playing)
            {
                CaptureBaseTransforms();
                EnsureHudFx();
                // Refresh can run twice in one frame; step the timers only once.
                if (Time.frameCount != lastFxFrame)
                {
                    dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
                    lastFxFrame = Time.frameCount;
                }

                bool restarted = fxSynced && (
                    (wasFightOver && !director.IsFightOver) ||
                    curHp > prevPlayerHp ||
                    b.currentPhase < prevBossPhase ||
                    (!b.IsPhaseTransitioning && showBoss && wasShowingBoss && b.hp > prevBossHp + 0.01f));

                if (!fxSynced || restarted)
                {
                    ResetAllHudFx();
                    if (restarted) displayedBossTrail = Mathf.Clamp01(b.HpRatio);
                    SyncFxBaseline(curHp, p.magic, b.hp, b.currentPhase, remainingLives, director.easyParryMode, director.IsFightOver, inCutscene, showBoss);
                }
                else if (inCutscene && !wasInCutscene)
                {
                    ResetAllHudFx();
                }
                else if (!inCutscene && wasInCutscene)
                {
                    SyncFxBaseline(curHp, p.magic, b.hp, b.currentPhase, remainingLives, director.easyParryMode, director.IsFightOver, inCutscene, showBoss);
                }
                else if (!showBoss && wasShowingBoss)
                {
                    ResetBossHudFx();
                }
                else if (showBoss && !wasShowingBoss)
                {
                    prevBossHp = b.hp;
                    prevBossPhase = b.currentPhase;
                    prevBossRemainingLives = remainingLives;
                }
            }

            // Letterbox bars and title art
            if (topBarRt && bottomBarRt)
            {
                float targetBar = inCutscene ? 1f : 0f;
                barProgress = Application.isPlaying
                    ? Mathf.MoveTowards(barProgress, targetBar, Time.unscaledDeltaTime * 4.2f)
                    : targetBar;
                float barH = 68f * barProgress;
                topBarRt.sizeDelta = new Vector2(0f, barH);
                bottomBarRt.sizeDelta = new Vector2(0f, barH);
            }
            if (titleGroup && cinemaTitleImage)
            {
                float a = inCutscene && director.cutsceneTitleSprite != null ? Mathf.Clamp01(director.cutsceneTitleAlpha) : 0f;
                titleGroup.alpha = a;
                cinemaTitleImage.sprite = director.cutsceneTitleSprite;
                cinemaTitleImage.enabled = a > 0.005f && director.cutsceneTitleSprite != null;
                if (cinemaTitleRt)
                {
                    // In the defeat shot the blade and hands already occupy the lower third.
                    bool defeat = director.cutscene == BossFightDirector.CutsceneMode.DefeatSequence;
                    Vector2 anchor = new Vector2(0.5f, defeat ? 0.73f : 0f);
                    cinemaTitleRt.anchorMin = cinemaTitleRt.anchorMax = anchor;
                    cinemaTitleRt.anchoredPosition = defeat ? Vector2.zero : new Vector2(0f, 136f);
                    float sc = Mathf.Lerp(0.92f, 1.0f, a);
                    cinemaTitleRt.localScale = new Vector3(sc, sc, 1f);
                }
            }
            if (playerHudRoot && playerHudRoot.activeSelf == inCutscene)
                playerHudRoot.SetActive(!inCutscene);
            if (easyParryButton)
            {
                var epGo = easyParryButton.gameObject;
                if (epGo.activeSelf == inCutscene) epGo.SetActive(!inCutscene);
                if (!inCutscene)
                {
                    bool on = director.easyParryMode;
                    if (easyParryBg)
                        easyParryBg.color = on ? new Color(0.10f, 0.34f, 0.24f, 0.92f) : new Color(0.06f, 0.10f, 0.14f, 0.82f);
                    if (easyParryText)
                    {
                        easyParryText.text = on ? "EASY PARRY: ON  [P]" : "EASY PARRY: OFF  [P]";
                        easyParryText.color = on ? new Color(0.45f, 1f, 0.65f, 1f) : new Color(0.76f, 0.84f, 0.88f, 0.9f);
                    }
                    if (playing)
                    {
                        if (on != prevEasyParry)
                            easyParryBounceTimer = EasyParryBounceDuration;
                        if (easyParryBounceTimer > 0f)
                        {
                            easyParryBounceTimer = Mathf.Max(0f, easyParryBounceTimer - dt);
                            if (easyParryBounceTimer > 0f)
                            {
                                float elapsed = EasyParryBounceDuration - easyParryBounceTimer;
                                const float peakTime = 0.08f;
                                float sc = elapsed < peakTime
                                    ? Mathf.Lerp(1f, 1.25f, EaseOutQuad(elapsed / peakTime))
                                    : Mathf.Lerp(1.25f, 1f, EaseOutQuad((elapsed - peakTime) / (EasyParryBounceDuration - peakTime)));
                                easyParryBase.ApplyCenteredScale(sc, keepInsideRightEdge: true);
                            }
                            else
                            {
                                easyParryBase.Restore();
                            }
                        }
                    }
                }
            }
            if (controlsText && controlsText.transform.parent)
            {
                var barGo = controlsText.transform.parent.gameObject;
                if (barGo.activeSelf == inCutscene) barGo.SetActive(!inCutscene);
                if (!inCutscene)
                {
                    if (director.UsingGamepad)
                    {
                        var lbl = director.gamepad.GetLabels();
                        controlsText.text = $"[{lbl.deviceLabel}] Stick/D-Pad Move · {lbl.jump} Jump(×2) · {lbl.attack} Sword (Up/Pogo) · {lbl.dodge} Dodge · {lbl.parry} Parry · {lbl.dash} Dash · {lbl.skill} Fatal Draw · {lbl.start} Restart · P Easy Parry";
                    }
                    else
                    {
                        controlsText.text = "A/D Move · Space Jump(×2) · Shift/K Dodge · L/RMB Parry · J/LMB Sword (W:Up / Air+S:Pogo) · E Dash · F Fatal Draw (full magic) · P Easy Parry · 1/2/3 Phase · T Tutorial · R Restart";
                    }
                }
            }

            // Player health: 15 pips
            if (playing && !inCutscene && prevPlayerHp >= 0 && curHp < prevPlayerHp)
            {
                int lost = prevPlayerHp - curHp;
                float amp = lost >= 3 ? 5f : 4f;
                playerHudShake.Trigger(amp, 0.20f);
                if (playerHpPips != null)
                {
                    int start = Mathf.Max(0, curHp);
                    int end = Mathf.Min(prevPlayerHp, playerHpPips.Length);
                    for (int i = start; i < end; i++)
                        TriggerPipBreakFx(i, playerHpPips[i]);
                }
            }
            if (playerHpPips != null && playerHpPips.Length > 0)
            {
                for (int i = 0; i < playerHpPips.Length; i++)
                {
                    var pip = playerHpPips[i];
                    if (!pip) continue;
                    bool filled = i < curHp;
                    if (hpPipFullSprite && hpPipEmptySprite)
                        pip.sprite = filled ? hpPipFullSprite : hpPipEmptySprite;
                    if (filled && curHp <= 3)
                    {
                        float pulse = 0.72f + 0.28f * Mathf.Sin(Time.unscaledTime * 10f);
                        pip.color = new Color(1f, pulse * 0.55f, pulse * 0.55f, 1f);
                    }
                    else
                    {
                        pip.color = filled ? Color.white : new Color(0.7f, 0.75f, 0.8f, 0.55f);
                    }
                }
            }
            if (playing && !inCutscene)
            {
                if (playerHudShake.IsActive)
                {
                    Vector2 off = playerHudShake.Step(dt);
                    if (playerHudShake.IsActive) playerHudBase.ApplyPixelOffset(off);
                    else playerHudBase.Restore();
                }
                if (pipPopPool != null)
                {
                    for (int i = 0; i < pipPopPool.Length; i++)
                        if (pipPopPool[i].active) pipPopPool[i].Step(dt);
                }
                if (shardPool != null)
                {
                    for (int i = 0; i < shardPool.Length; i++)
                        if (shardPool[i].active) shardPool[i].Step(dt);
                }
            }
            if (playerHpText)
                playerHpText.text = $"FROG  {curHp}/{maxHp}";

            // Magic bar + rune glow when Fatal Draw is ready (full bar)
            float magRatio = p.maxMagic > 0f ? p.magic / p.maxMagic : 0f;
            SetBarRatio(playerMagicFill, magRatio);
            bool fatalReady = p.magic >= FatalDrawCost;
            if (playerMagicFill)
            {
                playerMagicFill.color = fatalReady
                    ? new Color(0.32f, 0.96f, 0.86f, 1f)
                    : new Color(0.18f, 0.45f, 0.48f, 0.9f);
            }
            if (playing && !inCutscene && magicShineImg && magicShineRt && playerMagicFill)
            {
                if (p.magic > prevPlayerMagic + 0.001f)
                {
                    magicRiseHoldTimer = 0.08f;
                    if (!magicShineActive)
                    {
                        magicShineActive = true;
                        magicShineProgress = 0f;
                    }
                }
                else if (p.magic < prevPlayerMagic - 0.001f)
                {
                    magicShineActive = false;
                    magicShineProgress = 0f;
                    magicRiseHoldTimer = 0f;
                }
                magicRiseHoldTimer = Mathf.Max(0f, magicRiseHoldTimer - dt);

                if (magicShineActive)
                {
                    magicShineProgress += dt / MagicShineDuration;
                    if (magicShineProgress >= 1f)
                    {
                        if (magicRiseHoldTimer > 0f)
                            magicShineProgress -= 1f;
                        else
                            magicShineActive = false;
                    }
                }

                float fillW = playerMagicFill.rectTransform.rect.width;
                if (fillW <= 0.5f && playerMagicFill.rectTransform.parent is RectTransform parentRt)
                    fillW = parentRt.rect.width * Mathf.Clamp01(magRatio);

                bool showShine = magicShineActive && fillW > 1f;
                if (magicShineImg.gameObject.activeSelf != showShine)
                    magicShineImg.gameObject.SetActive(showShine);
                if (showShine)
                {
                    float halfW = MagicShineWidth * 0.5f;
                    float x = Mathf.Round(Mathf.Lerp(-halfW, fillW + halfW, magicShineProgress));
                    magicShineRt.anchoredPosition = new Vector2(x, 0f);
                }
            }
            if (playerMagicRuneIcon)
            {
                if (fatalReady)
                {
                    if (playing && !inCutscene)
                    {
                        runePulseTime += dt;
                        float wave = 0.5f - 0.5f * Mathf.Cos(runePulseTime * 5.2f);
                        float sc = Mathf.Lerp(1.0f, 1.12f, wave);
                        magicRuneBase.ApplyCenteredScale(sc);
                        playerMagicRuneIcon.color = Color.Lerp(new Color(0.68f, 0.90f, 0.88f, 0.90f), Color.white, wave);
                    }
                    else
                    {
                        playerMagicRuneIcon.color = Color.white;
                    }
                }
                else
                {
                    if (playing && runePulseTime > 0f)
                    {
                        runePulseTime = 0f;
                        magicRuneBase.Restore();
                    }
                    playerMagicRuneIcon.color = new Color(0.55f, 0.65f, 0.7f, 0.75f);
                }
            }

            // Boss bar, with a trail that shows recent damage
            if (bossBarRoot && bossBarRoot.activeSelf != showBoss)
                bossBarRoot.SetActive(showBoss);

            if (showBoss)
            {
                if (playing)
                {
                    if (prevBossHp >= 0f && b.hp < prevBossHp - 0.001f)
                        bossBarShake.Trigger(4f, 0.15f);
                    if (bossBarShake.IsActive)
                    {
                        Vector2 off = bossBarShake.Step(dt);
                        if (bossBarShake.IsActive) bossBarBase.ApplyPixelOffset(off);
                        else bossBarBase.Restore();
                    }
                    if (prevBossRemainingLives >= 0 && remainingLives < prevBossRemainingLives && bossOrbAnimTimers != null)
                    {
                        int start = Mathf.Max(0, remainingLives);
                        int end = Mathf.Min(prevBossRemainingLives, bossOrbAnimTimers.Length);
                        for (int i = start; i < end; i++)
                            bossOrbAnimTimers[i] = BossOrbAnimDuration;
                    }
                }

                float ratio = Mathf.Clamp01(b.HpRatio);
                if (b.IsPhaseTransitioning || ratio > displayedBossTrail) displayedBossTrail = ratio;
                else displayedBossTrail = Mathf.MoveTowards(displayedBossTrail, ratio, Time.unscaledDeltaTime * 0.42f);

                SetBarRatio(bossDamageTrailFill, displayedBossTrail);
                SetBarRatio(bossHpFill, ratio);
                if (bossHpFill)
                {
                    if (b.currentPhase >= 3)
                    {
                        float p3Pulse = 0.88f + 0.12f * Mathf.Sin(Time.unscaledTime * 8f);
                        bossHpFill.color = new Color(1.0f, 0.14f * p3Pulse, 0.18f * p3Pulse, 1f);
                    }
                    else if (b.currentPhase == 2)
                    {
                        bossHpFill.color = new Color(0.96f, 0.30f, 0.14f, 1f);
                    }
                    else
                    {
                        bossHpFill.color = new Color(0.84f, 0.14f, 0.22f, 1f);
                    }
                }
                // Phase diamonds: 3 lit in phase 1, 2 in phase 2, 1 blinking in phase 3
                if (bossPhaseOrbs != null && bossPhaseOrbs.Length > 0)
                {
                    Sprite fullSp = phaseOrbFullSprite ? phaseOrbFullSprite : hpPipFullSprite;
                    Sprite emptySp = phaseOrbEmptySprite ? phaseOrbEmptySprite : hpPipEmptySprite;
                    for (int i = 0; i < bossPhaseOrbs.Length; i++)
                    {
                        var orb = bossPhaseOrbs[i];
                        if (!orb) continue;
                        bool lit = i < remainingLives;

                        if (playing && bossOrbAnimTimers != null && i < bossOrbAnimTimers.Length && bossOrbAnimTimers[i] > 0f)
                        {
                            bossOrbAnimTimers[i] = Mathf.Max(0f, bossOrbAnimTimers[i] - dt);
                            Image flashImg = (bossOrbFlashImgs != null && i < bossOrbFlashImgs.Length) ? bossOrbFlashImgs[i] : null;
                            if (bossOrbAnimTimers[i] > 0f)
                            {
                                float elapsed = BossOrbAnimDuration - bossOrbAnimTimers[i];
                                bool inFlash = elapsed < BossOrbFlashTime;
                                if (fullSp && emptySp) orb.sprite = inFlash ? fullSp : emptySp;
                                orb.color = Color.white;

                                float sc;
                                if (elapsed < 0.07f)
                                    sc = Mathf.Lerp(1f, 1.55f, EaseOutQuad(elapsed / 0.07f));
                                else if (elapsed < BossOrbFlashTime)
                                    sc = Mathf.Lerp(1.55f, 1.35f, (elapsed - 0.07f) / (BossOrbFlashTime - 0.07f));
                                else
                                    sc = Mathf.Lerp(1.35f, 1f, EaseOutQuad((elapsed - BossOrbFlashTime) / (BossOrbAnimDuration - BossOrbFlashTime)));

                                if (bossOrbBases != null && i < bossOrbBases.Length)
                                    bossOrbBases[i].ApplyCenteredScale(sc);

                                if (flashImg)
                                {
                                    float flashAlpha = elapsed < BossOrbFlashTime
                                        ? Mathf.Lerp(0.6f, 1f, Mathf.Clamp01(elapsed / 0.025f))
                                        : Mathf.Clamp01(1f - (elapsed - BossOrbFlashTime) / 0.08f);
                                    bool showFlash = flashAlpha > 0.01f;
                                    if (flashImg.gameObject.activeSelf != showFlash)
                                        flashImg.gameObject.SetActive(showFlash);
                                    if (showFlash)
                                        flashImg.color = new Color(1f, 1f, 1f, flashAlpha);
                                }
                                continue;
                            }
                            if (bossOrbBases != null && i < bossOrbBases.Length)
                                bossOrbBases[i].Restore();
                            if (flashImg && flashImg.gameObject.activeSelf)
                                flashImg.gameObject.SetActive(false);
                        }

                        if (fullSp && emptySp) orb.sprite = lit ? fullSp : emptySp;
                        if (lit)
                        {
                            float pulse = b.currentPhase >= 3 ? (0.82f + 0.18f * Mathf.Sin(Time.unscaledTime * 9f)) : 1f;
                            orb.color = b.currentPhase >= 3
                                ? new Color(1.0f, 0.92f * pulse, 0.92f * pulse, 1f)
                                : Color.white;
                        }
                        else
                        {
                            orb.color = Color.white;
                        }
                    }
                }
                if (bossHpText)
                    bossHpText.text = $"CRIMSON CRANE  {Mathf.CeilToInt(Mathf.Max(0f, b.hp))} / {Mathf.CeilToInt(b.maxHp)}";
                if (bossPhaseText)
                {
                    if (b.IsPhaseTransitioning)
                        bossPhaseText.text = $"PHASE {b.currentPhase}/3 · AWAKENING!";
                    else if (b.currentPhase >= 3)
                        bossPhaseText.text = "PHASE 3/3 · FURIOUS";
                    else if (b.currentPhase == 2)
                        bossPhaseText.text = "PHASE 2/3 · ENRAGED";
                    else
                        bossPhaseText.text = "PHASE 1/3";
                }
            }

            if (playing)
            {
                prevPlayerHp = curHp;
                prevPlayerMagic = p.magic;
                prevBossHp = b.hp;
                prevBossPhase = b.currentPhase;
                prevBossRemainingLives = remainingLives;
                prevEasyParry = director.easyParryMode;
                wasFightOver = director.IsFightOver;
                wasInCutscene = inCutscene;
                wasShowingBoss = showBoss;
            }

            // End screen, hidden during the defeat cutscene
            bool over = director.IsFightOver && (director.cutscene != BossFightDirector.CutsceneMode.DefeatSequence || director.IsVictory);
            if (endGamePanel && endGamePanel.activeSelf != over)
                endGamePanel.SetActive(over);

            if (over)
            {
                bool win = director.IsVictory;
                // On a win the overlay is light and the title sits high, so the ending stays visible
                var bgImg = endGamePanel ? endGamePanel.GetComponent<Image>() : null;
                if (bgImg)
                    bgImg.color = win ? new Color(0.02f, 0.03f, 0.09f, 0.14f) : new Color(0.03f, 0.01f, 0.02f, 0.68f);

                if (endGameTitleImage)
                {
                    Sprite sp = win ? youWinSprite : youLoseSprite;
                    endGameTitleImage.sprite = sp;
                    endGameTitleImage.enabled = sp != null;
                    // Whole 5x pixel scale keeps the pixel title sharp
                    if (sp) endGameTitleImage.rectTransform.sizeDelta = new Vector2(sp.rect.width * 5f, sp.rect.height * 5f);
                    endGameTitleImage.rectTransform.anchoredPosition = win ? new Vector2(0f, 165f) : new Vector2(0f, 62f);
                }
                if (restartButton)
                {
                    var brt = restartButton.GetComponent<RectTransform>();
                    if (brt) brt.anchoredPosition = win ? new Vector2(0f, 68f) : new Vector2(0f, -58f);
                }
                if (endGameTitle)
                {
                    endGameTitle.text = win ? "THE CRANE FALLS" : "THE FROG FALLS";
                    endGameTitle.color = win
                        ? new Color(0.45f, 1f, 0.58f, 1f)
                        : new Color(1f, 0.32f, 0.32f, 1f);
                }
                if (endGameSubtitle)
                    endGameSubtitle.text = "";
            }
        }
    }
}
