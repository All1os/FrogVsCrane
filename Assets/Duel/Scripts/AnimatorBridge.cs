using System.Collections.Generic;
using UnityEngine;

namespace DuelPrep
{
    /// <summary>
    /// Links FrameAnimator (game timing) to the Animator (drawing).
    /// On each clip change it sets Animator parameters; the controller's transitions pick the state.
    /// Each 60 Hz tick it writes ClipTime and steps the Animator once.
    /// If the Animator ever ends up elsewhere it is corrected and counted (guardPlays).
    /// </summary>
    [RequireComponent(typeof(Animator))]
    public class AnimatorBridge : MonoBehaviour
    {
        public enum Loco { None, Idle, Run, Jump, Fall, Crouch, Dead }

        [System.Serializable]
        public class Entry
        {
            public string clip;
            public string trigger; // empty for locomotion clips
            public int id;         // value written to "<trigger>Id" before the trigger fires
            public Loco loco;
        }

        public List<Entry> entries = new List<Entry>();
        public string[] triggers = new string[0];

        [Header("Runtime stats (read by the self test)")]
        public int frames;
        public int guardPlays;
        public int mismatches;
        public readonly Dictionary<string, int> guardReasons = new Dictionary<string, int>();

        Animator animator;
        FrameAnimator src;
        SpriteRenderer sr;
        Dictionary<string, Entry> map;

        public void Bind(FrameAnimator frameAnimator, SpriteRenderer renderer)
        {
            if (src != null) src.onClipChanged -= OnClip; // Init can run more than once (restart)
            src = frameAnimator;
            sr = renderer;
            animator = GetComponent<Animator>();
            // Disabled = Unity does not advance it on its own; Tick() steps it in the 60 Hz loop.
            animator.enabled = false;
            map = new Dictionary<string, Entry>();
            foreach (var e in entries) map[e.clip] = e;
            src.onClipChanged += OnClip;
            if (src.clip != null) OnClip(src.clip);
        }

        void OnClip(SpriteClip clip)
        {
            if (!Application.isPlaying || clip == null || animator == null) return;
            if (!map.TryGetValue(clip.name, out var e)) return;
            foreach (var t in triggers) animator.ResetTrigger(t);
            // A one-shot (attack, hurt, block...) holds the Animator until the game returns to locomotion.
            animator.SetBool("InAction", !string.IsNullOrEmpty(e.trigger));
            animator.SetBool("Dead", e.loco == Loco.Dead);

            switch (e.loco)
            {
                case Loco.Idle: SetLoco(0f, true, 0f, false); break;
                case Loco.Run: SetLoco(1f, true, 0f, false); break;
                case Loco.Jump: SetLoco(animator.GetFloat("Speed"), false, 1f, false); break;
                case Loco.Fall: SetLoco(animator.GetFloat("Speed"), false, -1f, false); break;
                case Loco.Crouch: SetLoco(0f, true, 0f, true); break;
            }
            if (!string.IsNullOrEmpty(e.trigger))
            {
                animator.SetInteger(e.trigger + "Id", e.id);
                animator.SetTrigger(e.trigger);
            }
        }

        void SetLoco(float speed, bool grounded, float velY, bool crouch)
        {
            animator.SetFloat("Speed", speed);
            animator.SetBool("Grounded", grounded);
            animator.SetFloat("VelocityY", velY);
            if (HasParam("Crouch")) animator.SetBool("Crouch", crouch);
        }

        bool HasParam(string name)
        {
            foreach (var p in animator.parameters) if (p.name == name) return true;
            return false;
        }

        /// <summary>Called once per 60 Hz tick, after the FrameAnimator stepped.</summary>
        public void Tick()
        {
            if (src == null || src.clip == null || sr == null) return;
            if (!Application.isPlaying || animator == null || animator.runtimeAnimatorController == null)
            {
                sr.sprite = src.CurrentSprite; // edit-mode verification has no Animator graph
                return;
            }

            int want = Animator.StringToHash(src.clip.name);
            int n = Mathf.Max(1, src.FrameCount);
            int wantFrame = Mathf.Clamp(Mathf.FloorToInt(src.index), 0, n - 1);
            // Middle of the frame, so float rounding can never show the neighbour frame.
            float wantNorm = (wantFrame + 0.5f) / n;
            animator.SetFloat("ClipTime", wantNorm);
            animator.Update(1f / 60f);
            var st = animator.IsInTransition(0)
                ? animator.GetNextAnimatorStateInfo(0)
                : animator.GetCurrentAnimatorStateInfo(0);
            var expected = src.CurrentSprite;
            bool wrongState = st.shortNameHash != want;
            // Check what the Animator actually drew (normalizedTime runs one step ahead)
            bool wrongFrame = !wrongState && sr.sprite != expected;
            int haveFrame = wrongFrame ? System.Array.IndexOf(src.clip.frames, sr.sprite) : wantFrame;
            if ((wrongState || wrongFrame) && animator.HasState(0, want))
            {
                string have = "?";
                foreach (var e in entries) if (Animator.StringToHash(e.clip) == st.shortNameHash) have = e.clip;
                string key = wrongState ? $"state {have} -> {src.clip.name}" : $"frame {src.clip.name} {haveFrame}/{wantFrame}";
                guardReasons.TryGetValue(key, out int count);
                guardReasons[key] = count + 1;
                animator.Play(want, 0, wantNorm);
                animator.Update(0f);
                guardPlays++;
            }

            frames++;
            if (sr.sprite != expected)
            {
                mismatches++;
                sr.sprite = expected;
            }
        }
    }
}
