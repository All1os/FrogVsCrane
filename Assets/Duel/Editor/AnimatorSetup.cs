#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DuelPrep.Editor
{
    /// <summary>
    /// Builds the Player and Boss Animator Controllers from the clips in BossDatabase.
    /// One-shots (attack, hurt, block) start from Any State with a trigger + id and end when
    /// InAction turns false, so held poses don't fall back to Idle early.
    /// Every state reads its frame from ClipTime, so hitstop never makes it drift.
    /// </summary>
    public static class AnimatorSetup
    {
        const string Root = "Assets/Duel/Animations";

        // One-shot clips: trigger + id. Unlisted clips use "Action" with an auto id.
        static readonly Dictionary<string, (string trig, int id)> PlayerOneShots = new Dictionary<string, (string, int)>
        {
            {"Player_Attack_R1", ("Attack", 1)}, {"Player_Attack_R2", ("Attack", 2)}, {"Player_Attack_R2Double", ("Attack", 3)},
            {"Player_Attack_Up", ("Attack", 4)}, {"Player_Attack_AirDown", ("Attack", 5)}, {"Player_Attack_Dash", ("Attack", 6)},
            {"Player_Attack_Finisher", ("Attack", 7)},
            {"Player_Parry", ("Block", 1)}, {"Player_StandParry", ("Block", 2)}, {"Player_BackDeflect", ("Block", 3)},
            {"Player_Dodge", ("Dodge", 1)}, {"Player_JumpDouble", ("DoubleJump", 1)},
            {"Player_Hurt", ("Hurt", 1)},
        };
        static readonly Dictionary<string, AnimatorBridge.Loco> PlayerLoco = new Dictionary<string, AnimatorBridge.Loco>
        {
            {"Player_Stand", AnimatorBridge.Loco.Idle}, {"Player_Run", AnimatorBridge.Loco.Run},
            {"Player_Jump", AnimatorBridge.Loco.Jump}, {"Player_Fall", AnimatorBridge.Loco.Fall},
            {"Player_Duck", AnimatorBridge.Loco.Crouch}, {"Player_Dead", AnimatorBridge.Loco.Dead},
        };
        static readonly Dictionary<string, (string trig, int id)> BossOneShots = new Dictionary<string, (string, int)>
        {
            {"Boss_StringHigh", ("Attack", 1)}, {"Boss_StringLow", ("Attack", 2)}, {"Boss_High", ("Attack", 3)},
            {"Boss_Low", ("Attack", 4)}, {"Boss_Dash", ("Attack", 5)}, {"Boss_Slam", ("Attack", 6)},
            {"Boss_Uppercut", ("Attack", 7)}, {"Boss_Teleport", ("Attack", 8)}, {"Boss_Counter", ("Attack", 9)},
            {"Boss_Dash_Follow", ("Attack", 10)}, {"Boss_TeleportDash", ("Attack", 11)},
            {"Boss_Hurt", ("Hurt", 1)}, {"Boss_Launch", ("Hurt", 2)}, {"Boss_Fall", ("Hurt", 3)},
        };
        static readonly Dictionary<string, AnimatorBridge.Loco> BossLoco = new Dictionary<string, AnimatorBridge.Loco>
        {
            {"Boss_Stand", AnimatorBridge.Loco.Idle}, {"Boss_Run", AnimatorBridge.Loco.Run}, {"Boss_Dead", AnimatorBridge.Loco.Dead},
        };

        [MenuItem("Duel/Build Animator Controllers")]
        public static void BuildAll()
        {
            var db = AssetDatabase.LoadAssetAtPath<BossFightDatabase>("Assets/Duel/Data/BossDatabase.asset");
            if (!db) throw new Exception("BossDatabase missing; run Duel/Rebuild Full Boss Arena first.");
            var clips = typeof(BossFightDatabase).GetFields(BindingFlags.Public | BindingFlags.Instance)
                .Where(f => f.FieldType == typeof(SpriteClip))
                .Select(f => (SpriteClip)f.GetValue(db))
                .Where(c => c != null && c.frames != null && c.frames.Length > 0)
                .ToList();

            var player = BuildController("Player", clips.Where(c => c.name.StartsWith("Player_")).ToList(), PlayerOneShots, PlayerLoco, true);
            var boss = BuildController("Boss", clips.Where(c => c.name.StartsWith("Boss_")).ToList(), BossOneShots, BossLoco, false);

            var scene = EditorSceneManager.OpenScene("Assets/Duel/Scenes/Arena.unity", OpenSceneMode.Single);
            Attach(UnityEngine.Object.FindFirstObjectByType<PlayerFighter>()?.gameObject, player);
            Attach(UnityEngine.Object.FindFirstObjectByType<BossFighter>()?.gameObject, boss);
            if (!UnityEngine.Object.FindFirstObjectByType<AnimSelfTest>())
                new GameObject("AnimSelfTest").AddComponent<AnimSelfTest>();
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            Debug.Log("[AnimatorSetup] Player + Boss Animator Controllers built and attached.");
        }

        class Built
        {
            public AnimatorController controller;
            public List<AnimatorBridge.Entry> entries = new List<AnimatorBridge.Entry>();
            public string[] triggers;
        }

        static Built BuildController(string who, List<SpriteClip> clips,
            Dictionary<string, (string trig, int id)> oneShots, Dictionary<string, AnimatorBridge.Loco> locoMap, bool isPlayer)
        {
            string dir = $"{Root}/{who}";
            Directory.CreateDirectory(dir);
            string ctrlPath = $"{Root}/{who}.controller";
            // Generated assets: rebuild from scratch so the graph always matches the database.
            AssetDatabase.DeleteAsset(ctrlPath);
            var ctrl = AnimatorController.CreateAnimatorControllerAtPath(ctrlPath);
            var built = new Built { controller = ctrl };

            ctrl.AddParameter("Speed", AnimatorControllerParameterType.Float);
            ctrl.AddParameter("VelocityY", AnimatorControllerParameterType.Float);
            ctrl.AddParameter("ClipTime", AnimatorControllerParameterType.Float);
            ctrl.AddParameter("InAction", AnimatorControllerParameterType.Bool); // not "Action": that name is the trigger of the auto-id one-shots
            ctrl.AddParameter("Grounded", AnimatorControllerParameterType.Bool);
            if (isPlayer) ctrl.AddParameter("Crouch", AnimatorControllerParameterType.Bool);
            ctrl.AddParameter("Dead", AnimatorControllerParameterType.Bool);

            // Auto ids for the remaining clips (intro, cutscene, effect-only sheets) under "Action".
            var shots = new Dictionary<string, (string trig, int id)>(oneShots);
            int actionId = 1;
            foreach (var c in clips.OrderBy(c => c.name, StringComparer.Ordinal))
                if (!shots.ContainsKey(c.name) && !locoMap.ContainsKey(c.name)) shots[c.name] = ("Action", actionId++);
            var trigs = shots.Values.Select(v => v.trig).Distinct().OrderBy(t => t).ToArray();
            foreach (var t in trigs)
            {
                ctrl.AddParameter(t, AnimatorControllerParameterType.Trigger);
                ctrl.AddParameter(t + "Id", AnimatorControllerParameterType.Int);
            }
            built.triggers = trigs;
            var ps = ctrl.parameters;
            foreach (var p in ps)
            {
                if (p.name == "Grounded") p.defaultBool = true;
            }
            ctrl.parameters = ps;

            var sm = ctrl.layers[0].stateMachine;
            sm.anyStatePosition = new Vector3(0f, 0f);
            sm.entryPosition = isPlayer ? new Vector3(-420f, -580f) : new Vector3(-260f, -500f);
            sm.exitPosition = isPlayer ? new Vector3(-980f, -340f) : new Vector3(-840f, -280f);
            var states = new Dictionary<string, AnimatorState>();

            // Keep locomotion above Any State so one-shot transitions fan out below it.
            var locoPos = new Dictionary<AnimatorBridge.Loco, Vector3>
            {
                {AnimatorBridge.Loco.Idle, isPlayer ? new Vector3(-340f, -450f) : new Vector3(-260f, -350f)},
                {AnimatorBridge.Loco.Run, isPlayer ? new Vector3(100f, -470f) : new Vector3(220f, -350f)},
                {AnimatorBridge.Loco.Jump, new Vector3(520f, -420f)},
                {AnimatorBridge.Loco.Fall, new Vector3(720f, -180f)},
                {AnimatorBridge.Loco.Crouch, new Vector3(-620f, -340f)},
                {AnimatorBridge.Loco.Dead, isPlayer ? new Vector3(-840f, -160f) : new Vector3(-740f, -140f)},
            };

            // Sort only the layout so parameter, bridge entry and transition order stay unchanged.
            var groups = clips.Where(c => !locoMap.ContainsKey(c.name))
                .GroupBy(c => shots[c.name].trig)
                .OrderBy(g => g.Key switch
                {
                    "Attack" => 0, "Block" => 1, "Hurt" => 2, "Dodge" => 3, "DoubleJump" => 4,
                    "Action" => 6, _ => 5
                })
                .ThenBy(g => g.Key, StringComparer.Ordinal);
            const float startDeg = 170f, endDeg = 10f, gapWeight = 0.55f;
            var flat = new List<(string name, float unit)>();
            int groupCount = 0;
            foreach (var group in groups)
            {
                // Each preceding trigger group adds one gap, without breaking the alternating radii.
                foreach (var clip in group.OrderBy(c => c.name, StringComparer.Ordinal))
                    flat.Add((clip.name, flat.Count + groupCount * gapWeight));
                groupCount++;
            }

            float totalUnits = (flat.Count - 1) + (groupCount - 1) * gapWeight;
            float rx = isPlayer ? 1060f : 880f;
            float ry = isPlayer ? 580f : 500f;
            var shotPos = new Dictionary<string, Vector3>();
            for (int idx = 0; idx < flat.Count; idx++)
            {
                var (name, curUnit) = flat[idx];
                float t = totalUnits > 0f ? curUnit / totalUnits : 0.5f;
                float deg = Mathf.Lerp(startDeg, endDeg, t);
                float rad = deg * Mathf.Deg2Rad;
                // Stagger adjacent boxes and center them on their rays from Any State.
                float scale = idx % 2 == 1 ? 1.24f : 1.0f;
                float x = Mathf.Round(rx * scale * Mathf.Cos(rad) - 100f);
                float y = Mathf.Round(ry * scale * Mathf.Sin(rad));
                shotPos[name] = new Vector3(x, y);
            }

            foreach (var sc in clips.OrderBy(c => c.name, StringComparer.Ordinal))
            {
                var anim = BuildClip(dir, sc);
                Vector3 pos;
                var entry = new AnimatorBridge.Entry { clip = sc.name };
                if (locoMap.TryGetValue(sc.name, out var loco))
                {
                    entry.loco = loco;
                    pos = locoPos[loco];
                }
                else
                {
                    var (trig, id) = shots[sc.name];
                    entry.trigger = trig; entry.id = id;
                    pos = shotPos[sc.name];
                }
                var st = sm.AddState(sc.name, pos);
                st.motion = anim;
                st.timeParameterActive = true;  // frame comes from ClipTime
                st.timeParameter = "ClipTime";
                st.writeDefaultValues = false;
                states[sc.name] = st;
                built.entries.Add(entry);
            }

            AnimatorState S(AnimatorBridge.Loco l) =>
                states.FirstOrDefault(kv => locoMap.TryGetValue(kv.Key, out var v) && v == l).Value;
            var idle = S(AnimatorBridge.Loco.Idle);
            var run = S(AnimatorBridge.Loco.Run);
            var jump = S(AnimatorBridge.Loco.Jump);
            var fall = S(AnimatorBridge.Loco.Fall);
            var duck = S(AnimatorBridge.Loco.Crouch);
            var dead = S(AnimatorBridge.Loco.Dead);
            sm.defaultState = idle;

            if (idle && run)
            {
                Cond(idle.AddTransition(run), ("Speed", AnimatorConditionMode.Greater, 0.1f), ("Grounded", AnimatorConditionMode.If, 0));
                Cond(run.AddTransition(idle), ("Speed", AnimatorConditionMode.Less, 0.1f));
            }
            foreach (var g in new[] { idle, run })
            {
                if (!g) continue;
                if (jump) Cond(g.AddTransition(jump), ("Grounded", AnimatorConditionMode.IfNot, 0), ("VelocityY", AnimatorConditionMode.Greater, 0f));
                if (fall) Cond(g.AddTransition(fall), ("Grounded", AnimatorConditionMode.IfNot, 0), ("VelocityY", AnimatorConditionMode.Less, 0f));
                if (duck) Cond(g.AddTransition(duck), ("Crouch", AnimatorConditionMode.If, 0));
            }
            if (jump && fall) Cond(jump.AddTransition(fall), ("VelocityY", AnimatorConditionMode.Less, 0f));
            if (fall && idle) Cond(fall.AddTransition(idle), ("Grounded", AnimatorConditionMode.If, 0));
            if (duck && idle) Cond(duck.AddTransition(idle), ("Crouch", AnimatorConditionMode.IfNot, 0));
            if (dead)
            {
                var t = sm.AddAnyStateTransition(dead);
                t.canTransitionToSelf = false;
                Cond(t, ("Dead", AnimatorConditionMode.If, 0));
            }

            // Leaving a one-shot: Any State -> the locomotion state the game returned to, in one hop.
            var notAction = ("InAction", AnimatorConditionMode.IfNot, 0f);
            var alive = ("Dead", AnimatorConditionMode.IfNot, 0f);
            var standing = ("Crouch", AnimatorConditionMode.IfNot, 0f);
            void Back(AnimatorState to, params (string, AnimatorConditionMode, float)[] conds)
            {
                if (!to) return;
                var t = sm.AddAnyStateTransition(to);
                t.canTransitionToSelf = false;
                var all = new List<(string, AnimatorConditionMode, float)> { notAction, alive };
                all.AddRange(conds);
                if (isPlayer && (to == idle || to == run)) all.Add(standing);
                Cond(t, all.ToArray());
            }
            Back(idle, ("Grounded", AnimatorConditionMode.If, 0), ("Speed", AnimatorConditionMode.Less, 0.1f));
            Back(run, ("Grounded", AnimatorConditionMode.If, 0), ("Speed", AnimatorConditionMode.Greater, 0.1f));
            Back(jump, ("Grounded", AnimatorConditionMode.IfNot, 0), ("VelocityY", AnimatorConditionMode.Greater, 0f));
            Back(fall, ("Grounded", AnimatorConditionMode.IfNot, 0), ("VelocityY", AnimatorConditionMode.Less, 0f));
            if (isPlayer) Back(duck, ("Crouch", AnimatorConditionMode.If, 0));

            foreach (var e in built.entries.Where(e => !string.IsNullOrEmpty(e.trigger)))
            {
                var st = states[e.clip];
                var t = sm.AddAnyStateTransition(st);
                t.canTransitionToSelf = true; // attacking again restarts the attack
                Cond(t, (e.trigger, AnimatorConditionMode.If, 0), (e.trigger + "Id", AnimatorConditionMode.Equals, e.id));
            }
            EditorUtility.SetDirty(ctrl);
            return built;
        }

        static void Cond(AnimatorStateTransition t, params (string p, AnimatorConditionMode m, float v)[] conds)
        {
            // Pixel-art sprite swaps: no blending, no exit time for parameter-driven transitions.
            t.hasExitTime = false;
            t.duration = 0f;
            foreach (var c in conds) t.AddCondition(c.m, c.v, c.p);
        }

        static AnimationClip BuildClip(string dir, SpriteClip sc)
        {
            string path = $"{dir}/{sc.name}.anim";
            AssetDatabase.DeleteAsset(path);
            var clip = new AnimationClip { frameRate = 60f, name = sc.name };
            var binding = EditorCurveBinding.PPtrCurve("", typeof(SpriteRenderer), "m_Sprite");
            int n = sc.frames.Length;
            // Unity's PPtr sprite curves automatically add 1/frameRate after the last key,
            // so n keys at 0..(n-1)/60 produce m_StopTime = n/60 s and normalizedTime * n == frame index.
            var keys = new ObjectReferenceKeyframe[n];
            for (int i = 0; i < n; i++) keys[i] = new ObjectReferenceKeyframe { time = i / 60f, value = sc.frames[i] };
            AnimationUtility.SetObjectReferenceCurve(clip, binding, keys);
            var s = AnimationUtility.GetAnimationClipSettings(clip);
            s.loopTime = sc.loop;
            AnimationUtility.SetAnimationClipSettings(clip, s);
            AssetDatabase.CreateAsset(clip, path);
            return clip;
        }

        static void Attach(GameObject go, Built b)
        {
            if (!go) throw new Exception("Fighter missing in Arena scene");
            var animator = go.GetComponent<Animator>();
            if (!animator) animator = go.AddComponent<Animator>();
            animator.runtimeAnimatorController = b.controller;
            var bridge = go.GetComponent<AnimatorBridge>();
            if (!bridge) bridge = go.AddComponent<AnimatorBridge>();
            bridge.entries = b.entries;
            bridge.triggers = b.triggers;
            EditorUtility.SetDirty(go);
        }
    }
}
#endif
