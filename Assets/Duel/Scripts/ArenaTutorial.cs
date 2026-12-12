using UnityEngine;
using UnityEngine.UI;

namespace DuelPrep
{
    /// <summary>Playable tutorial, 11 steps. Tab, Esc, Start or SKIP goes to the fight.</summary>
    public class ArenaTutorial : MonoBehaviour
    {
        public BossFightDirector director;
        public bool IsActive { get; private set; }

        const int TotalSteps = 9;

        enum Step
        {
            MoveAndDoubleJump = 0,
            Dodge = 1,
            SwordCombo = 2,
            UpSlash = 3,
            AirDownPogo = 4,
            DashStrike = 5,
            FatalDraw = 6,
            ParrySpar = 7,
            ParryFinisher = 8,
            Complete = 9
        }

        Step step = Step.MoveAndDoubleJump;
        int stepDelayFrames;
        int movedFrames;
        bool didDoubleJump;
        bool didR1;
        bool didR2;
        int sparCooldown;
        bool sparParriedOrClashed;

        GameObject panelRoot;
        Image cardBorder;
        Text stepBadgeText;
        Text titleText;
        Text keysText;
        Text progressText;
        Image[] stepDots;
        Button skipButton;

        public void BeginTutorial(BossFightDirector dir)
        {
            director = dir;
            EnsureUi();

            IsActive = true;
            step = Step.MoveAndDoubleJump;
            stepDelayFrames = 0;
            movedFrames = 0;
            didDoubleJump = false;
            didR1 = false;
            didR2 = false;
            sparCooldown = 50;
            sparParriedOrClashed = false;

            director.audioSys?.StopAllMusic();
            director.vfx?.ClearAll();
            director.vfx?.SetRainEnabled(true);
            director.vfx?.SetUpwardRain(false);
            director.ClearProjectilesAndHitboxes();

            director.cutscene = BossFightDirector.CutsceneMode.None;
            if (director.player.sr) director.player.sr.enabled = true;
            if (director.boss.sr) director.boss.sr.enabled = true;

            director.player.ResetPlayer(new Vector2(-5.5f, PlayerFighter.OriginOffsetY));
            director.boss.ResetBoss(new Vector2(6.5f, BossFighter.OriginOffsetY), playIntro: false);
            director.arenaCam?.ResetCamera(new Vector2(0f, 3.0f));

            if (panelRoot) panelRoot.SetActive(true);
            RefreshUi();
        }

        public void CancelSilent()
        {
            IsActive = false;
            if (panelRoot) panelRoot.SetActive(false);
        }

        public void EndTutorial(bool startBossFightWithIntro)
        {
            if (!IsActive) return;
            IsActive = false;
            if (panelRoot) panelRoot.SetActive(false);
            if (director)
                director.StartFight(playIntro: startBossFightWithIntro);
        }

        public void NotifyClashOrParry()
        {
            if (IsActive && step == Step.ParrySpar)
                sparParriedOrClashed = true;
        }

        bool IsMagicStep(Step s) => s == Step.FatalDraw;

        public void Step60Hz(PlayerFighter.InputSnapshot inp)
        {
            if (!IsActive || !director) return;
            var p = director.player;
            var b = director.boss;

            if (p.hp < 5f) p.hp = p.maxHp;
            if (IsMagicStep(step) && p.magic < 80f) p.magic = 100f;
            if (b.hp < b.maxHp * 0.85f) b.hp = b.maxHp;

            p.Step60Hz(inp, b, director.hitboxes, director.orbs);

            if (step == Step.ParrySpar && stepDelayFrames == 0)
            {
                if (b.state == BossFighter.State.Attack || b.state == BossFighter.State.ParryStun || b.state == BossFighter.State.Hurt)
                {
                    b.Step60Hz(p, director.hitboxes);
                }
                else
                {
                    b.StepIdleTutorial(p);
                    sparCooldown--;
                    if (sparCooldown <= 0)
                    {
                        b.StartMove(BossMove.High, p);
                        sparCooldown = 135;
                    }
                }
            }
            else if (step == Step.ParryFinisher)
            {
                if (stepDelayFrames == 0)
                {
                    if (b.state != BossFighter.State.ParryStun)
                        b.OnParried();
                    if (b.stunFrames < 90)
                        b.stunFrames = 90;
                    if (Mathf.Abs(b.pos.x - p.pos.x) > 6.5f)
                        b.pos.x = Mathf.Clamp(p.pos.x + p.facing * 2.6f, CombatMath.ArenaLeft + 1.5f, CombatMath.ArenaRight - 1.5f);
                }
                b.Step60Hz(p, director.hitboxes);
            }
            else
            {
                b.StepIdleTutorial(p);
            }

            director.ResolveCombatForTutorial();
            director.physicsSync?.SyncAll();
            director.arenaCam?.Step60Hz(p.pos, b.pos, true);
            director.vfx?.Step60Hz(Camera.main, director.audioSys, director.arenaCam);

            if (stepDelayFrames > 0)
            {
                stepDelayFrames--;
                if (stepDelayFrames == 0)
                {
                    if (step == Step.Complete)
                    {
                        EndTutorial(startBossFightWithIntro: true);
                        return;
                    }
                    step = (Step)((int)step + 1);
                    if (IsMagicStep(step)) p.magic = 100f;
                    if (step == Step.ParrySpar)
                    {
                        sparCooldown = 45;
                        sparParriedOrClashed = false;
                    }
                    if (step == Step.ParryFinisher)
                    {
                        if (b.state != BossFighter.State.ParryStun) b.OnParried();
                        b.stunFrames = 180;
                    }
                    if (step == Step.Complete)
                    {
                        stepDelayFrames = 75;
                        director.audioSys?.PlaySfx(director.db.sfxParrySuccess, 0.85f, 0f);
                    }
                }
                RefreshUi();
                return;
            }

            bool completed = false;
            int delayOnComplete = 34;

            switch (step)
            {
                case Step.MoveAndDoubleJump:
                    if (Mathf.Abs(inp.moveX) > 0.1f) movedFrames++;
                    if (!p.onGround && p.airJumpsLeft == 0) didDoubleJump = true;
                    if (movedFrames >= 12 && didDoubleJump) completed = true;
                    break;

                case Step.Dodge:
                    if (p.state == PlayerFighter.State.Dodge) completed = true;
                    break;

                case Step.SwordCombo:
                    if (p.state == PlayerFighter.State.AttackR1) didR1 = true;
                    if (p.state == PlayerFighter.State.AttackR2) { didR1 = true; didR2 = true; }
                    if (didR1 && didR2) completed = true;
                    break;

                case Step.UpSlash:
                    if (p.state == PlayerFighter.State.AttackUp) completed = true;
                    break;

                case Step.AirDownPogo:
                    if (p.state == PlayerFighter.State.AttackAirDown) completed = true;
                    break;

                case Step.DashStrike:
                    if (p.state == PlayerFighter.State.AttackDash) completed = true;
                    break;

                case Step.FatalDraw:
                    if (p.state == PlayerFighter.State.FatalDraw) completed = true;
                    break;

                case Step.ParrySpar:
                    if (b.state == BossFighter.State.ParryStun || p.state == PlayerFighter.State.ParrySuccess || sparParriedOrClashed)
                    {
                        completed = true;
                        delayOnComplete = 16;
                    }
                    break;

                case Step.ParryFinisher:
                    if (p.state == PlayerFighter.State.AttackFinisher)
                    {
                        completed = true;
                        delayOnComplete = 48;
                    }
                    break;
            }

            if (completed)
            {
                stepDelayFrames = delayOnComplete;
                director.audioSys?.PlaySfx(director.db.sfxParryConfirm, 0.8f, 0f);
                director.vfx?.SpawnShockwave(p.pos + new Vector2(0f, 0.6f), new Color(0.42f, 1f, 0.62f), 3.4f, 16);
                director.gamepad.VibrateLevel(2);
            }

            RefreshUi();
        }

        void RefreshUi()
        {
            if (!panelRoot) return;
            bool gp = director && director.UsingGamepad;
            var lbl = director != null ? director.gamepad.GetLabels() : default;
            bool celebrating = stepDelayFrames > 0 || step == Step.Complete;

            if (cardBorder)
            {
                cardBorder.color = celebrating
                    ? new Color(0.86f, 1f, 0.90f, 1f)
                    : Color.white;
            }

            if (stepDots != null)
            {
                var db = director ? director.db : null;
                for (int i = 0; i < stepDots.Length; i++)
                {
                    if (!stepDots[i]) continue;
                    bool done = i < (int)step || (i == (int)step && celebrating);
                    bool active = i == (int)step && !celebrating;
                    if (db && db.uiDotDone && db.uiDotActive && db.uiDotIdle)
                    {
                        stepDots[i].sprite = done ? db.uiDotDone : (active ? db.uiDotActive : db.uiDotIdle);
                        stepDots[i].color = Color.white;
                    }
                    else
                    {
                        stepDots[i].color = done
                            ? new Color(0.35f, 0.96f, 0.56f, 1f)
                            : (active ? new Color(0.95f, 0.92f, 0.55f, 1f) : new Color(0.22f, 0.30f, 0.34f, 0.8f));
                    }
                }
            }

            int idx = Mathf.Min((int)step + 1, TotalSteps);
            if (stepBadgeText)
                stepBadgeText.text = step == Step.Complete ? "COMPLETE" : $"TUTORIAL  {idx} / {TotalSteps}";

            switch (step)
            {
                case Step.MoveAndDoubleJump:
                    titleText.text = "MOVE & DOUBLE JUMP";
                    keysText.text = gp
                        ? $"Left Stick / D-Pad   ·   {lbl.jump} ×2"
                        : "A / D   ·   Space ×2";
                    progressText.text = $"Move: {(movedFrames >= 12 ? "OK" : "…")}   ·   Double Jump: {(didDoubleJump ? "OK" : "…")}";
                    break;

                case Step.Dodge:
                    titleText.text = "DODGE ROLL";
                    keysText.text = gp ? lbl.dodge : "Shift  /  K";
                    progressText.text = celebrating ? "DONE!" : "Dodge once";
                    break;

                case Step.SwordCombo:
                    titleText.text = "SWORD COMBO (DOUBLE SLASH)";
                    keysText.text = gp ? $"{lbl.attack} → {lbl.attack}" : "J → J  /  Left Click ×2";
                    progressText.text = $"Hit 1: {(didR1 ? "OK" : "…")}   ·   Combo Hit 2: {(didR2 ? "OK" : "…")}";
                    break;

                case Step.UpSlash:
                    titleText.text = "UP SLASH";
                    keysText.text = gp ? $"Up + {lbl.attack}" : "W + J  /  W + Left Click";
                    progressText.text = celebrating ? "DONE!" : "Perform an Up Slash";
                    break;

                case Step.AirDownPogo:
                    titleText.text = "AIR DOWN SLASH (POGO)";
                    keysText.text = gp ? $"{lbl.jump} → Air Down + {lbl.attack}" : "Space → Air S + J";
                    progressText.text = celebrating ? "DONE!" : "Slash downward mid-air";
                    break;

                case Step.DashStrike:
                    titleText.text = "DASH STRIKE";
                    keysText.text = gp ? lbl.dash : "E";
                    progressText.text = celebrating ? "DONE!" : "Perform a Dash Strike";
                    break;

                case Step.FatalDraw:
                    titleText.text = "FATAL DRAW (FULL MAGIC)";
                    keysText.text = gp ? lbl.skill : "F";
                    progressText.text = celebrating ? "DONE!" : "Unleash Fatal Draw";
                    break;

                case Step.ParrySpar:
                    titleText.text = "PARRY";
                    keysText.text = gp ? lbl.parry : "L  /  Right Click";
                    progressText.text = celebrating ? "PARRIED!" : "Parry the Crimson Crane's slash";
                    break;

                case Step.ParryFinisher:
                    titleText.text = "FINISHER";
                    keysText.text = gp ? $"Close + {lbl.attack}" : "Close + J  /  Left Click";
                    progressText.text = celebrating ? "EXECUTED!" : "Strike the stunned Crimson Crane";
                    break;

                case Step.Complete:
                    titleText.text = "READY FOR DUEL";
                    keysText.text = "Entering Arena…";
                    progressText.text = "";
                    break;
            }
        }

        void EnsureUi()
        {
            if (panelRoot) return;
            var canvas = FindFirstObjectByType<Canvas>();
            if (!canvas) return;
            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            // Tutorial banner
            var db = director ? director.db : null;
            var rootGo = new GameObject("TutorialPanel");
            rootGo.transform.SetParent(canvas.transform, false);
            var rootRt = rootGo.AddComponent<RectTransform>();
            rootRt.anchorMin = new Vector2(0.5f, 1f);
            rootRt.anchorMax = new Vector2(0.5f, 1f);
            rootRt.pivot = new Vector2(0.5f, 1f);
            rootRt.anchoredPosition = new Vector2(0f, -94f);
            rootRt.sizeDelta = new Vector2(640f, 132f);
            panelRoot = rootGo;

            cardBorder = rootGo.AddComponent<Image>();
            if (db && db.uiTutorialScroll)
            {
                cardBorder.sprite = db.uiTutorialScroll;
                cardBorder.color = Color.white;
            }
            else
            {
                cardBorder.color = new Color(0.04f, 0.08f, 0.12f, 0.90f);
            }
            cardBorder.raycastTarget = false;

            stepBadgeText = MakeText("StepBadge", rootGo.transform, font, $"TUTORIAL 1 / {TotalSteps}", 12, FontStyle.Bold, TextAnchor.MiddleLeft,
                new Color(0.58f, 0.96f, 0.80f, 1f), new Vector2(0f, 1f), new Vector2(0.30f, 1f), new Vector2(26f, -34f), new Vector2(0f, -12f));

            stepDots = new Image[TotalSteps];
            float half = (TotalSteps - 1) * 0.5f;
            for (int i = 0; i < TotalSteps; i++)
            {
                var dGo = new GameObject($"Dot_{i}");
                dGo.transform.SetParent(rootGo.transform, false);
                var dRt = dGo.AddComponent<RectTransform>();
                dRt.anchorMin = new Vector2(0.5f, 1f); dRt.anchorMax = new Vector2(0.5f, 1f);
                dRt.pivot = new Vector2(0.5f, 1f);
                dRt.anchoredPosition = new Vector2((i - half) * 18f, -17f);
                dRt.sizeDelta = new Vector2(14f, 14f);
                stepDots[i] = dGo.AddComponent<Image>();
                stepDots[i].preserveAspect = true;
                stepDots[i].raycastTarget = false;
            }

            var skipGo = new GameObject("SkipTutorialButton");
            skipGo.transform.SetParent(rootGo.transform, false);
            var skipRt = skipGo.AddComponent<RectTransform>();
            skipRt.anchorMin = new Vector2(1f, 1f); skipRt.anchorMax = new Vector2(1f, 1f);
            skipRt.pivot = new Vector2(1f, 1f);
            skipRt.anchoredPosition = new Vector2(-22f, -10f);
            skipRt.sizeDelta = new Vector2(104f, 28f);
            var skipImg = skipGo.AddComponent<Image>();
            if (db && db.uiBtnSkip)
            {
                skipImg.sprite = db.uiBtnSkip;
                skipImg.preserveAspect = true;
                skipImg.color = Color.white;
            }
            else
            {
                skipImg.color = new Color(0.24f, 0.32f, 0.38f, 0.95f);
                MakeText("SkipLabel", skipGo.transform, font, "SKIP", 12, FontStyle.Bold, TextAnchor.MiddleCenter,
                    Color.white, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            }
            skipButton = skipGo.AddComponent<Button>();
            skipButton.targetGraphic = skipImg;
            skipButton.onClick.AddListener(() => EndTutorial(startBossFightWithIntro: true));

            titleText = MakeText("TutTitle", rootGo.transform, font, "", 19, FontStyle.Bold, TextAnchor.MiddleCenter,
                new Color(0.98f, 0.96f, 0.90f, 1f), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(24f, -64f), new Vector2(-24f, -36f));

            keysText = MakeText("TutKeys", rootGo.transform, font, "", 15, FontStyle.Bold, TextAnchor.MiddleCenter,
                new Color(1f, 0.88f, 0.48f, 1f), new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(24f, 34f), new Vector2(-24f, 62f));

            progressText = MakeText("TutProgress", rootGo.transform, font, "", 12, FontStyle.Bold, TextAnchor.MiddleCenter,
                new Color(0.45f, 1f, 0.62f, 1f), new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(24f, 12f), new Vector2(-24f, 34f));
        }

        static Text MakeText(string name, Transform parent, Font font, string text, int size, FontStyle style,
            TextAnchor align, Color col, Vector2 aMin, Vector2 aMax, Vector2 oMin, Vector2 oMax)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchorMin = aMin; rt.anchorMax = aMax;
            rt.offsetMin = oMin; rt.offsetMax = oMax;
            var t = go.AddComponent<Text>();
            t.font = font; t.text = text; t.fontSize = size; t.fontStyle = style;
            t.alignment = align; t.color = col; t.raycastTarget = false;
            return t;
        }
    }
}
