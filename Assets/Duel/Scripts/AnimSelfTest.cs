using System.Collections.Generic;
using UnityEngine;

namespace DuelPrep
{
    /// <summary>
    /// Build test, run with -batchmode -nographics -animtest.
    /// Plays a scripted fight, kills the player (lose screen), restarts, defeats the boss (win screen)
    /// and logs every Animator state reached.
    /// </summary>
    public class AnimSelfTest : MonoBehaviour
    {
        float t;
        bool active;
        int step;
        int scriptTick;
        BossFightDirector director;
        readonly Dictionary<AnimatorBridge, HashSet<string>> visited = new Dictionary<AnimatorBridge, HashSet<string>>();
        readonly List<string> results = new List<string>();

        void Start() => active = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-animtest") >= 0;

        void Update()
        {
            if (!active) return;
            t += Time.unscaledDeltaTime;
            if (!director) director = FindFirstObjectByType<BossFightDirector>();
            if (!director) return;
            RecordStates();
            if (director.testInputSource == null && t >= 6f && t < 17f)
            {
                director.player.magic = director.player.maxMagic;
                director.testInputSource = ScriptedInput;
            }
            if (director.testInputSource != null && t >= 17f) director.testInputSource = null;

            if (step == 0 && t >= 18f)
            {
                step = 1;
                director.player.invulnFrames = 0; // a fresh hit leaves short i-frames; the kill must land
                director.player.TakeDamage(director.player.maxHp + 5f, 0f, 0f, 1f);
            }
            if (step == 1 && t >= 21f)
            {
                step = 2;
                results.Add($"playerDeadState={InState(director.player, "Player_Dead")}");
                results.Add($"loseTitle={EndText()}");
                director.RestartFromUi();
                director.canvasHud.Refresh();
                results.Add($"restartFullHp={director.player.hp >= director.player.maxHp && director.boss.hp >= director.boss.maxHp} panelHidden={!director.canvasHud.endGamePanel.activeSelf}");
                step = 3;
            }
            if (step == 3 && t >= 26f)
            {
                step = 4;
                director.TriggerDefeatCutscene();
            }
            if (step == 4 && InState(director.boss, "Boss_Dead")) { step = 5; results.Add("bossReachedDeadState=True"); }
            if (t < 48f) return;

            results.Add($"winTitle={EndText()}");
            foreach (var r in results) Debug.Log("[ANIMTEST] " + r);
            if (director.particles) Debug.Log($"[ANIMTEST] particlesEmitted={director.particles.emittedTotal}");
            foreach (var b in FindObjectsByType<AnimatorBridge>(FindObjectsSortMode.None))
            {
                Debug.Log($"[ANIMTEST] {b.name} frames={b.frames} guardPlays={b.guardPlays} mismatches={b.mismatches}");
                foreach (var kv in b.guardReasons) Debug.Log($"[ANIMTEST]   {b.name} {kv.Value}x {kv.Key}");
                if (visited.TryGetValue(b, out var set))
                    Debug.Log($"[ANIMTEST] {b.name} states: {string.Join(", ", set)}");
            }
            Application.Quit();
        }

        string EndText()
        {
            var hud = director.canvasHud;
            if (!hud || !hud.endGamePanel || !hud.endGamePanel.activeSelf) return "(panel hidden)";
            // Title is a sprite; text is a fallback
            if (hud.endGameTitleImage && hud.endGameTitleImage.enabled && hud.endGameTitleImage.sprite)
                return "image " + hud.endGameTitleImage.sprite.name;
            return hud.endGameTitle ? hud.endGameTitle.text : "(no title)";
        }

        PlayerFighter.InputSnapshot ScriptedInput()
        {
            int k = scriptTick++;
            var p = director.player;
            float dx = director.boss.pos.x - p.pos.x;
            return new PlayerFighter.InputSnapshot
            {
                moveX = Mathf.Abs(dx) > 1.8f ? Mathf.Sign(dx) : 0f,
                // 150-tick cycle: sword combo first, then one move at a time so none is eaten by a combo.
                holdUp = k % 300 >= 40 && k % 300 < 52,
                attackPressed = k % 150 < 60 && k % 20 == 0,
                jumpPressed = k % 150 == 75,
                dodgePressed = k % 300 == 100,
                dashStrikePressed = k % 300 == 250,
                fatalDrawPressed = k % 150 == 115,
                parryPressed = k % 150 == 140
            };
        }

        static bool InState(Component fighter, string state)
        {
            var a = fighter ? fighter.GetComponent<Animator>() : null;
            return a && a.GetCurrentAnimatorStateInfo(0).IsName(state);
        }

        void RecordStates()
        {
            foreach (var b in FindObjectsByType<AnimatorBridge>(FindObjectsSortMode.None))
            {
                var a = b.GetComponent<Animator>();
                if (!a) continue;
                if (!visited.TryGetValue(b, out var set)) visited[b] = set = new HashSet<string>();
                int h = a.GetCurrentAnimatorStateInfo(0).shortNameHash;
                foreach (var e in b.entries)
                    if (Animator.StringToHash(e.clip) == h) { set.Add(e.clip); break; }
            }
        }
    }
}
