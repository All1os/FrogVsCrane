using UnityEngine;

namespace DuelPrep
{
    /// <summary>Music layers per phase, rain loop and sound effects.</summary>
    public class ArenaAudio : MonoBehaviour
    {
        BossFightDatabase db;
        AudioSource[] musicLayers; // 0: Phase1, 1: Phase2, 2: Phase3, 3: Tension
        AudioSource endingMusic;
        AudioSource endingBrook;
        double endingStartDsp;
        readonly float[] endingWindow = new float[256];
        float endingEnvelope;
        AudioSource rainLoop;
        AudioSource[] sfxPool;
        int sfxCursor;
        bool musicActive;
        public bool IsBossMusicActive => musicActive;
        bool endingActive;
        double musicStartDsp;
        float musicSeconds;
        float endingSeconds;

        // When the output device or sample rate changes (headphones, AirPods, a monitor taking over audio),
        // Unity rebuilds its audio system and every playing AudioSource stops. One-shot SFX still work, but the
        // looping music never came back, so builds sounded silent except for hits. Restart the loops where they were.
        void OnEnable() => AudioSettings.OnAudioConfigurationChanged += OnAudioConfigurationChanged;
        void OnDisable() => AudioSettings.OnAudioConfigurationChanged -= OnAudioConfigurationChanged;

        // Follow the audio clock, not wall time: the game pauses in the background while the player picks another device.
        void Update()
        {
            if (musicActive) musicSeconds = (float)(AudioSettings.dspTime - musicStartDsp);
            if (endingActive) endingSeconds = (float)(AudioSettings.dspTime - endingStartDsp);
        }

        void OnAudioConfigurationChanged(bool deviceWasChanged)
        {
            if (!Application.isPlaying || musicLayers == null) return;
            double start = AudioSettings.dspTime + 0.05;
            if (musicActive)
            {
                foreach (var src in musicLayers)
                    ResumeLoopAt(src, musicSeconds, start);
                musicStartDsp = start - musicSeconds;
            }
            if (endingActive)
            {
                ResumeLoopAt(endingMusic, endingSeconds, start);
                ResumeLoopAt(endingBrook, endingSeconds, start);
                endingStartDsp = start - endingSeconds; // keeps EndingSeconds continuous for the camera
            }
            if (rainLoop && rainLoop.clip && !rainLoop.isPlaying)
                rainLoop.Play();
        }

        static void ResumeLoopAt(AudioSource src, float elapsed, double dspStart)
        {
            if (!src || !src.clip) return;
            src.Stop();
            src.clip.LoadAudioData(); // the reset unloads clips; time can only be set on loaded data
            src.time = Mathf.Repeat(Mathf.Max(0f, elapsed), src.clip.length);
            src.PlayScheduled(dspStart);
        }

        public void Init(BossFightDatabase database)
        {
            db = database;
            musicLayers = new AudioSource[4];
            AudioClip[] clips = { db.musicPhase1, db.musicPhase2, db.musicPhase3, db.musicTension };
            for (int i = 0; i < 4; i++)
            {
                var src = gameObject.AddComponent<AudioSource>();
                src.clip = clips[i];
                src.loop = true;
                src.playOnAwake = false;
                src.volume = 0f;
                src.spatialBlend = 0f;
                musicLayers[i] = src;
            }

            endingMusic = gameObject.AddComponent<AudioSource>();
            endingMusic.clip = db.musicEnding;
            endingMusic.loop = true;
            endingMusic.playOnAwake = false;
            endingMusic.volume = 0f;

            endingBrook = gameObject.AddComponent<AudioSource>();
            endingBrook.clip = db.ambEpilogueBrook;
            endingBrook.playOnAwake = false;
            endingBrook.loop = true;
            endingBrook.volume = 0f;

            // Rain loop
            rainLoop = gameObject.AddComponent<AudioSource>();
            rainLoop.clip = db.ambRain;
            rainLoop.loop = true;
            rainLoop.playOnAwake = false;
            rainLoop.volume = 0f;
            rainLoop.spatialBlend = 0f;
            if (rainLoop.clip != null && Application.isPlaying)
                rainLoop.Play();

            sfxPool = new AudioSource[16];
            for (int i = 0; i < sfxPool.Length; i++)
            {
                var src = gameObject.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.spatialBlend = 0f;
                sfxPool[i] = src;
            }
        }

        public void StartBossMusic()
        {
            if (musicLayers == null) return;
            endingMusic.Stop();
            endingBrook.Stop();
            double startTime = AudioSettings.dspTime + 0.05;
            for (int i = 0; i < 4; i++)
            {
                if (musicLayers[i].clip == null) continue;
                musicLayers[i].Stop();
                musicLayers[i].volume = i == 0 ? 0.65f : 0f;
                musicLayers[i].PlayScheduled(startTime);
            }
            musicActive = true;
            musicStartDsp = startTime;
            musicSeconds = 0f;
        }

        public void StopAllMusic()
        {
            musicActive = false;
            endingActive = false;
            if (musicLayers != null)
            {
                for (int i = 0; i < 4; i++)
                    if (musicLayers[i]) musicLayers[i].Stop();
            }
            if (endingMusic) endingMusic.Stop();
            if (endingBrook) endingBrook.Stop();
        }

        public void PlayEndingMusic()
        {
            StopAllMusic();
            if (endingMusic && endingMusic.clip)
            {
                endingMusic.volume = 0.68f;
                endingEnvelope = 0f;
                endingStartDsp = AudioSettings.dspTime + 0.1;
                endingSeconds = 0f;
                endingActive = true;
                endingBrook.volume = 0f;
                if (Application.isPlaying)
                {
                    endingMusic.PlayScheduled(endingStartDsp);
                    if (endingBrook.clip) endingBrook.PlayScheduled(endingStartDsp);
                }
            }
        }

        // A continuous clock keeps the camera at its final zoom when the ending track loops.
        public float EndingSeconds(float simulationSeconds)
        {
            if (!Application.isPlaying || !endingMusic || !endingMusic.clip) return simulationSeconds;
            return Mathf.Max(0f, (float)(AudioSettings.dspTime - endingStartDsp));
        }

        public void FadeInEndingBrook(float seconds)
        {
            // Fade on the flute clock so the first breath and the blade impact have room.
            // Kept low (0.07) so the brook stays under the flute.
            endingBrook.volume = 0.07f * Mathf.Clamp01(seconds / 2.3f);
        }

        public float SampleEndingBreath(float seconds)
        {
            if (!endingMusic || !endingMusic.clip) return 0f;
            if (Application.isPlaying)
            {
                if (!endingMusic.isPlaying) return 0f;
                endingMusic.GetOutputData(endingWindow, 0);
            }
            else
            {
                // Advance music without an audio device
                var clip = endingMusic.clip;
                int offset = Mathf.FloorToInt(Mathf.Repeat(seconds, clip.length) * clip.frequency);
                if (!clip.GetData(endingWindow, offset)) return 0f;
            }
            float power = 0f;
            foreach (float sample in endingWindow) power += sample * sample;
            float level = Mathf.Clamp01(5f * Mathf.Sqrt(power / endingWindow.Length));
            endingEnvelope = Mathf.Lerp(endingEnvelope, level, 0.035f);
            return endingEnvelope;
        }

        public void UpdateMusicMix(int bossPhase, float bossHpRatio, bool teleportTension, float dt)
        {
            if (!musicActive || musicLayers == null) return;

            float t0 = 0.72f;
            float t1 = bossPhase >= 2 ? 0.70f : 0f;
            float t2 = bossPhase >= 3 ? 0.78f : 0f;
            float tS = teleportTension ? 0.80f : 0f;

            // Emphasize tension layer during boss teleport charge
            if (teleportTension)
            {
                t0 *= 0.28f;
                t1 *= 0.22f;
                t2 *= 0.35f;
            }
            // Below 25% in phase 3: louder choir and strings
            if (bossPhase >= 3 && bossHpRatio <= 0.25f)
            {
                t2 = 0.88f;
            }

            float[] targets = { t0, t1, t2, tS };
            float rate = dt * 3.0f;
            for (int i = 0; i < 4; i++)
            {
                if (musicLayers[i])
                    musicLayers[i].volume = Mathf.MoveTowards(musicLayers[i].volume, targets[i], rate);
            }
        }

        public void UpdateRainAmbience(bool rainActive, int bossPhase, float dt)
        {
            if (!rainLoop || !rainLoop.clip) return;
            if (Application.isPlaying && !rainLoop.isPlaying && rainActive)
                rainLoop.Play();
            float target = !rainActive ? 0f : (bossPhase >= 3 ? 0.30f : (bossPhase == 2 ? 0.26f : 0.22f));
            rainLoop.volume = Mathf.MoveTowards(rainLoop.volume, target, dt * 0.45f);
        }

        public void PlaySfx(AudioClip clip, float volume = 0.85f, float pitchJitter = 0.04f)
        {
            if (!clip || sfxPool == null) return;
            var src = sfxPool[sfxCursor];
            sfxCursor = (sfxCursor + 1) % sfxPool.Length;
            src.pitch = 1f + Random.Range(-pitchJitter, pitchJitter);
            src.PlayOneShot(clip, volume);
        }

        public void PlayRandomLightning(float volume = 0.8f)
        {
            if (db == null || db.sfxLightningStrikes == null || db.sfxLightningStrikes.Length == 0) return;
            var clip = db.sfxLightningStrikes[Random.Range(0, db.sfxLightningStrikes.Length)];
            PlaySfx(clip, volume, 0.06f);
        }

        public void PlayRandomDistantThunder(float volume = 0.30f)
        {
            if (db == null || db.sfxLightningDistant == null || db.sfxLightningDistant.Length == 0) return;
            var clip = db.sfxLightningDistant[Random.Range(0, db.sfxLightningDistant.Length)];
            PlaySfx(clip, volume, 0.08f);
        }
    }
}
