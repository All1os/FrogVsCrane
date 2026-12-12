using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace DuelPrep
{
    /// <summary>Sprite effects: rain, feathers, sparks, shockwaves, lightning, water reflection, screen fades.</summary>
    public class ArenaVfx : MonoBehaviour
    {
        BossFightDatabase db;
        Sprite pixelSprite;
        Sprite circleSprite;
        Sprite ringSprite;

        struct Particle
        {
            public SpriteRenderer sr;
            public Vector2 pos;
            public Vector2 vel;
            public float gravity;
            public Color colStart, colEnd;
            public float alphaStart, alphaEnd;
            public Vector2 scaleStart, scaleEnd;
            public float rot, rotSpeed;
            public int life, maxLife;
            public bool active;
            public bool isRain;
            public bool isFeather;
        }

        struct AfterImage
        {
            public SpriteRenderer sr;
            public float alpha;
            public float fadeRate;
            public bool active;
        }

        struct AnimFx
        {
            public SpriteRenderer sr;
            public SpriteClip clip;
            public float frame;
            public float speed;
            public bool active;
        }

        /// <summary>Arena lightning: warning first, then the bolt.</summary>
        public class LightningStrike
        {
            public float x;
            public int delayFrames;
            public int activeFrames;
            public bool struck;
            public bool hitPlayer;
            public SpriteRenderer boltSr;
            public float animFrame;
        }

        Particle[] particles;
        AfterImage[] afterImages;
        AnimFx[] animFx;
        public readonly List<LightningStrike> lightnings = new List<LightningStrike>();

        int pCursor, aiCursor, fxCursor;
        bool upwardRainMode;
        bool rainEnabled = true;
        int weatherPhase = 1; // 1 rain, 2 storm, 3 upward + red rain
        int weatherTick;
        int bgLightningTimer = 180;
        MaterialPropertyBlock waterMpb;
        SpriteRenderer atmosTintSr;
        SpriteRenderer bgLightningSr;
        int bgLightningFrames;
        Color curAtmosCol = new Color(0f, 1f, 0.85f, 0.04f);
        Color dstAtmosCol = new Color(0f, 1f, 0.85f, 0.04f);

        // Water reflection and fade layers
        Camera reflCam;
        RenderTexture reflRT;
        MeshRenderer waterMesh;
        SpriteRenderer backdropFadeSr;
        SpriteRenderer screenFlashSr;
        SpriteRenderer timeFreezeVeilSr;
        float backdropAlpha, backdropTarget, backdropRate = 0.05f;
        float flashAlpha, flashFadeRate = 0.06f;
        Color flashColor = Color.white;
        float timeFreezeAlpha, timeFreezeTarget;
        SpriteRenderer fatalSealSr;
        int fatalSealFrames;
        const int FatalSealMaxFrames = 44;
        Vector2 fatalSealOrigin;

        public void Init(BossFightDatabase database, Camera mainCam, MeshRenderer waterSurface)
        {
            db = database;
            waterMesh = waterSurface;
            BuildProceduralSprites();

            particles = new Particle[420];
            for (int i = 0; i < particles.Length; i++)
            {
                var go = new GameObject("P");
                go.transform.SetParent(transform, false);
                var sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = pixelSprite;
                sr.sortingOrder = 20;
                sr.enabled = false;
                particles[i].sr = sr;
            }

            afterImages = new AfterImage[48];
            for (int i = 0; i < afterImages.Length; i++)
            {
                var go = new GameObject("AI");
                go.transform.SetParent(transform, false);
                var sr = go.AddComponent<SpriteRenderer>();
                sr.sortingOrder = 4;
                sr.enabled = false;
                if (db.additiveMaterial) sr.sharedMaterial = db.additiveMaterial;
                afterImages[i].sr = sr;
            }

            animFx = new AnimFx[16];
            for (int i = 0; i < animFx.Length; i++)
            {
                var go = new GameObject("FX");
                go.transform.SetParent(transform, false);
                var sr = go.AddComponent<SpriteRenderer>();
                sr.sortingOrder = 25;
                sr.enabled = false;
                animFx[i].sr = sr;
            }

            SetupWaterReflection(mainCam);
            SetupCinematicOverlays();
        }

        void SetupCinematicOverlays()
        {
            var bgGo = new GameObject("BackdropFade");
            bgGo.transform.SetParent(transform, false);
            backdropFadeSr = bgGo.AddComponent<SpriteRenderer>();
            backdropFadeSr.sprite = pixelSprite;
            backdropFadeSr.sortingOrder = 12; // Above sky, below cutscene actor
            backdropFadeSr.color = new Color(0f, 0f, 0f, 0f);
            backdropFadeSr.enabled = false;

            var flGo = new GameObject("ScreenFlash");
            flGo.transform.SetParent(transform, false);
            screenFlashSr = flGo.AddComponent<SpriteRenderer>();
            screenFlashSr.sprite = pixelSprite;
            screenFlashSr.sortingOrder = 50;
            screenFlashSr.color = new Color(1f, 1f, 1f, 0f);
            screenFlashSr.enabled = false;

            // Phase tint over the whole screen
            var atGo = new GameObject("AtmosColorVeil");
            atGo.transform.SetParent(transform, false);
            atmosTintSr = atGo.AddComponent<SpriteRenderer>();
            atmosTintSr.sprite = pixelSprite;
            atmosTintSr.sortingOrder = 35;
            atmosTintSr.color = curAtmosCol;
            atmosTintSr.enabled = true;

            // Background lightning, phase 3 only
            var bglGo = new GameObject("BgSkyLightning");
            bglGo.transform.SetParent(transform, false);
            bgLightningSr = bglGo.AddComponent<SpriteRenderer>();
            bgLightningSr.sortingOrder = -19; // Between far and mid parallax
            bgLightningSr.enabled = false;

            // Dark veil while time is frozen
            var tfGo = new GameObject("TimeFreezeVeil");
            tfGo.transform.SetParent(transform, false);
            timeFreezeVeilSr = tfGo.AddComponent<SpriteRenderer>();
            timeFreezeVeilSr.sprite = pixelSprite;
            timeFreezeVeilSr.sortingOrder = 7;
            timeFreezeVeilSr.color = new Color(0.01f, 0.04f, 0.06f, 0f);
            timeFreezeVeilSr.enabled = false;

            // Fatal Draw seal: big "一閃" (one flash) behind the fighters
            var sealGo = new GameObject("FatalDrawSeal");
            sealGo.transform.SetParent(transform, false);
            fatalSealSr = sealGo.AddComponent<SpriteRenderer>();
            fatalSealSr.sortingOrder = 8;
            if (db && db.additiveMaterial) fatalSealSr.sharedMaterial = db.additiveMaterial;
            fatalSealSr.enabled = false;
        }

        public void SpawnFatalDrawSeal(Vector2 worldPos)
        {
            if (!fatalSealSr || !db || !db.vfxFatalDrawSeal) return;
            fatalSealSr.sprite = db.vfxFatalDrawSeal;
            fatalSealOrigin = new Vector2(worldPos.x, Mathf.Max(2.35f, worldPos.y + 1.15f));
            fatalSealFrames = FatalSealMaxFrames;
            fatalSealSr.transform.position = new Vector3(fatalSealOrigin.x, fatalSealOrigin.y, 0f);
            fatalSealSr.transform.localScale = Vector3.one * 2.25f;
            fatalSealSr.color = Color.white;
            fatalSealSr.enabled = true;
        }

        public bool IsFatalSealActive => fatalSealFrames > 0;

        public void SetTimeFreezeVeil(bool active)
        {
            timeFreezeTarget = active ? 0.72f : 0f;
        }

        public void SetBackdropFade(float targetAlpha, float rate = 0.06f)
        {
            backdropTarget = Mathf.Clamp01(targetAlpha);
            backdropRate = Mathf.Max(0.005f, rate);
        }

        public void TriggerScreenFlash(Color col, float startAlpha = 0.85f, float fadeRate = 0.045f)
        {
            flashColor = col;
            flashAlpha = Mathf.Clamp01(startAlpha);
            flashFadeRate = Mathf.Max(0.005f, fadeRate);
        }

        public void SetRainEnabled(bool enabled) => rainEnabled = enabled;
        public bool IsRainEnabled => rainEnabled;

        void BuildProceduralSprites()
        {
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            tex.SetPixels(new[] { Color.white, Color.white, Color.white, Color.white });
            tex.Apply();
            pixelSprite = Sprite.Create(tex, new Rect(0, 0, 2, 2), new Vector2(0.5f, 0.5f), 2f);

            var ctex = new Texture2D(16, 16, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            var px = new Color[256];
            for (int y = 0; y < 16; y++)
            for (int x = 0; x < 16; x++)
            {
                float d = Vector2.Distance(new Vector2(x, y), new Vector2(7.5f, 7.5f));
                px[y * 16 + x] = d <= 7.2f ? Color.white : Color.clear;
            }
            ctex.SetPixels(px);
            ctex.Apply();
            circleSprite = Sprite.Create(ctex, new Rect(0, 0, 16, 16), new Vector2(0.5f, 0.5f), 16f);

            var rtex = new Texture2D(32, 32, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            for (int y = 0; y < 32; y++)
                for (int x = 0; x < 32; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(16f, 16f));
                    float a = (d >= 12.2f && d <= 15.2f) ? 1f : 0f;
                    rtex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            rtex.Apply();
            ringSprite = Sprite.Create(rtex, new Rect(0, 0, 32, 32), new Vector2(0.5f, 0.5f), 32f);
        }

        void SetupWaterReflection(Camera mainCam)
        {
            if (!mainCam || !waterMesh) return;
            var go = new GameObject("ReflectionCamera");
            go.transform.SetParent(transform, false);
            reflCam = go.AddComponent<Camera>();
            reflCam.orthographic = true;
            reflCam.clearFlags = CameraClearFlags.SolidColor;
            reflCam.backgroundColor = new Color(0.06f, 0.12f, 0.14f, 1f);
            reflCam.depth = mainCam.depth - 1;
            // Skip the water layer so it doesn't reflect itself
            reflCam.cullingMask = ~(1 << 4);

            reflRT = new RenderTexture(640, 256, 16, RenderTextureFormat.ARGB32)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };
            var urpRefl = reflCam.GetUniversalAdditionalCameraData();
            if (urpRefl) urpRefl.renderPostProcessing = false;
            reflCam.targetTexture = reflRT;
            if (waterMesh.sharedMaterial)
            {
                if (Application.isPlaying)
                    waterMesh.material.SetTexture("_MainTex", reflRT);
                else
                {
                    if (waterMpb == null) waterMpb = new MaterialPropertyBlock();
                    waterMesh.GetPropertyBlock(waterMpb);
                    waterMpb.SetTexture("_MainTex", reflRT);
                    waterMesh.SetPropertyBlock(waterMpb);
                }
            }
        }

        public void RenderReflectionImmediate()
        {
            if (reflCam && reflRT) reflCam.Render();
        }

        void OnDestroy()
        {
            if (reflCam) reflCam.targetTexture = null;
            if (reflRT)
            {
                reflRT.Release();
                if (Application.isPlaying) Destroy(reflRT);
                else DestroyImmediate(reflRT);
            }
        }

        public void SyncWaterMirror(Camera mainCam)
        {
            if (!reflCam || !mainCam || !waterMesh) return;
            // Water spans y -4.2 to 0
            float waterH = 4.2f;
            float aspect = Mathf.Max(mainCam.aspect, 16f / 9f);
            float waterW = mainCam.orthographicSize * aspect * 2.4f;
            Vector3 cPos = mainCam.transform.position;

            waterMesh.transform.position = new Vector3(cPos.x, -waterH * 0.5f, 0f);
            waterMesh.transform.localScale = new Vector3(waterW, waterH, 1f);

            // Mirror the slice just above the waterline
            reflCam.orthographicSize = waterH * 0.5f;
            reflCam.aspect = waterW / waterH;
            reflCam.transform.position = new Vector3(cPos.x, waterH * 0.5f, -10f);
        }

        public void SetUpwardRain(bool upward) => upwardRainMode = upward;
        public void SetWeatherPhase(int phase)
        {
            weatherPhase = Mathf.Clamp(phase, 1, 4);
            upwardRainMode = (weatherPhase == 3);
            if (weatherPhase == 4) rainEnabled = false;
            // Tint per phase (4 = ending)
            if (weatherPhase == 1) dstAtmosCol = new Color(0.05f, 0.85f, 0.90f, 0.035f);
            else if (weatherPhase == 2) dstAtmosCol = new Color(0.12f, 0.92f, 0.48f, 0.065f);
            else if (weatherPhase == 3) dstAtmosCol = new Color(1.00f, 0.08f, 0.10f, 0.085f);
            else dstAtmosCol = new Color(0.96f, 0.72f, 0.86f, 0.045f);
        }

        public void SpawnFirefly(Vector2 pos)
        {
            if (particles == null) return;
            ref var p = ref particles[pCursor];
            pCursor = (pCursor + 1) % particles.Length;
            p.pos = pos;
            p.vel = new Vector2(Random.Range(-0.012f, 0.012f), Random.Range(0.008f, 0.022f));
            p.gravity = 0f;
            p.colStart = new Color(1f, 0.96f, 0.56f);
            p.colEnd = new Color(0.56f, 1f, 0.72f);
            p.alphaStart = 0.92f;
            p.alphaEnd = 0f;
            float sz = Random.Range(0.09f, 0.16f);
            p.scaleStart = new Vector2(sz, sz);
            p.scaleEnd = new Vector2(sz * 0.45f, sz * 0.45f);
            p.rot = 0f; p.rotSpeed = 0f;
            p.life = 0; p.maxLife = Random.Range(110, 190);
            p.active = true; p.isRain = false; p.isFeather = true;
            p.sr.sprite = circleSprite;
            p.sr.sortingOrder = 17;
            p.sr.transform.position = p.pos;
            p.sr.transform.localScale = p.scaleStart;
            p.sr.transform.rotation = Quaternion.identity;
            p.sr.color = new Color(p.colStart.r, p.colStart.g, p.colStart.b, p.alphaStart);
            p.sr.enabled = true;
        }

        public void SpawnSakuraPetal(Vector2 pos)
        {
            if (particles == null) return;
            ref var p = ref particles[pCursor];
            pCursor = (pCursor + 1) % particles.Length;
            p.pos = pos;
            p.vel = new Vector2(Random.Range(-0.042f, -0.018f), Random.Range(-0.028f, -0.014f));
            p.gravity = 0f;
            bool pale = Random.value < 0.45f;
            p.colStart = pale ? new Color(1f, 0.90f, 0.94f) : new Color(0.98f, 0.64f, 0.78f);
            p.colEnd = new Color(0.95f, 0.56f, 0.74f);
            p.alphaStart = 0.92f;
            p.alphaEnd = 0.08f;
            float sx = Random.Range(0.10f, 0.17f);
            float sy = sx * Random.Range(0.55f, 0.80f);
            p.scaleStart = new Vector2(sx, sy);
            p.scaleEnd = new Vector2(sx * 0.8f, sy * 0.8f);
            p.rot = Random.Range(0f, 360f);
            p.rotSpeed = Random.Range(-3.2f, 3.2f);
            p.life = 0; p.maxLife = Random.Range(150, 240);
            p.active = true; p.isRain = false; p.isFeather = true;
            p.sr.sprite = circleSprite;
            p.sr.sortingOrder = 16;
            p.sr.transform.position = p.pos;
            p.sr.transform.localScale = p.scaleStart;
            p.sr.transform.rotation = Quaternion.Euler(0, 0, p.rot);
            p.sr.color = new Color(p.colStart.r, p.colStart.g, p.colStart.b, p.alphaStart);
            p.sr.enabled = true;
        }

        public void SpawnFluteNoteMote(Vector2 fluteTipPos)
        {
            // Small glow rising from the flute
            SpawnParticle(fluteTipPos + new Vector2(Random.Range(-0.08f, 0.14f), Random.Range(-0.05f, 0.08f)),
                new Vector2(Random.Range(0.010f, 0.024f), Random.Range(0.022f, 0.036f)), 0f,
                new Color(1f, 0.98f, 0.78f), new Color(0.62f, 1f, 0.82f),
                0.90f, 0f, new Vector2(0.11f, 0.11f), new Vector2(0.03f, 0.03f),
                Random.Range(55, 85), circle: true);
        }

        public void ApplyWaterAtmosphere(Color reflBg, Color tint, Color shore, float waveSpeed)
        {
            if (reflCam) reflCam.backgroundColor = reflBg;
            if (!waterMesh) return;
            if (Application.isPlaying && waterMesh.sharedMaterial)
            {
                var mat = waterMesh.material;
                mat.SetColor("_Tint", tint);
                mat.SetColor("_ShoreColor", shore);
                mat.SetFloat("_WaveSpeed", waveSpeed);
            }
            else
            {
                if (waterMpb == null) waterMpb = new MaterialPropertyBlock();
                waterMesh.GetPropertyBlock(waterMpb);
                waterMpb.SetColor("_Tint", tint);
                waterMpb.SetColor("_ShoreColor", shore);
                waterMpb.SetFloat("_WaveSpeed", waveSpeed);
                waterMesh.SetPropertyBlock(waterMpb);
            }
        }

        static void SafeDestroy(GameObject go)
        {
            if (!go) return;
            if (Application.isPlaying) Destroy(go);
            else DestroyImmediate(go);
        }

        public void ClearAll()
        {
            upwardRainMode = false;
            weatherPhase = 1;
            bgLightningFrames = 0;
            bgLightningTimer = 140;
            dstAtmosCol = new Color(0.05f, 0.85f, 0.90f, 0.035f);
            curAtmosCol = dstAtmosCol;
            rainEnabled = true;
            backdropAlpha = backdropTarget = 0f;
            flashAlpha = 0f;
            timeFreezeAlpha = timeFreezeTarget = 0f;
            if (backdropFadeSr) backdropFadeSr.enabled = false;
            if (screenFlashSr) screenFlashSr.enabled = false;
            if (bgLightningSr) bgLightningSr.enabled = false;
            if (timeFreezeVeilSr) timeFreezeVeilSr.enabled = false;
            fatalSealFrames = 0;
            if (fatalSealSr) fatalSealSr.enabled = false;
            if (particles != null)
                for (int i = 0; i < particles.Length; i++) { particles[i].active = false; if (particles[i].sr) particles[i].sr.enabled = false; }
            if (afterImages != null)
                for (int i = 0; i < afterImages.Length; i++) { afterImages[i].active = false; if (afterImages[i].sr) afterImages[i].sr.enabled = false; }
            if (animFx != null)
                for (int i = 0; i < animFx.Length; i++) { animFx[i].active = false; if (animFx[i].sr) animFx[i].sr.enabled = false; }
            for (int i = 0; i < lightnings.Count; i++)
                if (lightnings[i].boltSr) SafeDestroy(lightnings[i].boltSr.gameObject);
            lightnings.Clear();
        }

        public void SpawnAfterImage(Sprite sprite, Vector3 pos, bool flipX, Color color, float startAlpha = 0.18f, float fadeRate = 0.02f)
        {
            if (!sprite || afterImages == null) return;
            ref var ai = ref afterImages[aiCursor];
            aiCursor = (aiCursor + 1) % afterImages.Length;
            ai.active = true;
            ai.alpha = startAlpha;
            ai.fadeRate = fadeRate;
            ai.sr.sprite = sprite;
            ai.sr.flipX = flipX;
            ai.sr.transform.position = pos;
            ai.sr.color = new Color(color.r, color.g, color.b, startAlpha);
            ai.sr.enabled = true;
        }

        public void SpawnAnimFx(SpriteClip clip, Vector2 pos, float speed = 0.8f, bool flipX = false, Color? tint = null, float scale = 1f)
        {
            if (clip == null || clip.frames == null || clip.frames.Length == 0) return;
            ref var fx = ref animFx[fxCursor];
            fxCursor = (fxCursor + 1) % animFx.Length;
            fx.active = true;
            fx.clip = clip;
            fx.frame = 0f;
            fx.speed = speed;
            fx.sr.sprite = clip.frames[0];
            fx.sr.flipX = flipX;
            fx.sr.color = tint ?? Color.white;
            fx.sr.transform.position = new Vector3(pos.x, pos.y, 0f);
            fx.sr.transform.localScale = Vector3.one * scale;
            fx.sr.enabled = true;
        }

        public void SpawnParticle(Vector2 pos, Vector2 vel, float gravity, Color c0, Color c1,
            float a0, float a1, Vector2 s0, Vector2 s1, int lifeFrames, bool circle = false, float rot = 0f, float rotSpd = 0f, bool rain = false)
        {
            if (particles == null) return;
            ref var p = ref particles[pCursor];
            pCursor = (pCursor + 1) % particles.Length;
            p.active = true;
            p.pos = pos;
            p.vel = vel;
            p.gravity = gravity;
            p.colStart = c0; p.colEnd = c1;
            p.alphaStart = a0; p.alphaEnd = a1;
            p.scaleStart = s0; p.scaleEnd = s1;
            p.life = 0; p.maxLife = Mathf.Max(1, lifeFrames);
            p.rot = rot; p.rotSpeed = rotSpd;
            p.isRain = rain;
            p.isFeather = false;
            p.sr.sprite = circle ? circleSprite : pixelSprite;
            p.sr.transform.position = pos;
            p.sr.transform.localScale = s0;
            p.sr.transform.rotation = Quaternion.Euler(0, 0, rot);
            p.sr.color = new Color(c0.r, c0.g, c0.b, a0);
            p.sr.enabled = true;
        }

        public void SpawnHitSparks(Vector2 pos, Color primary, int count = 14)
        {
            SpawnAnimFx(db.vfxHit, pos, 0.9f, Random.value < 0.5f, primary, 1.1f);
            for (int i = 0; i < count; i++)
            {
                float ang = Random.Range(0f, 360f) * Mathf.Deg2Rad;
                float spd = Random.Range(0.14f, 0.42f);
                SpawnParticle(pos, new Vector2(Mathf.Cos(ang) * spd, Mathf.Sin(ang) * spd), 0.008f,
                    Color.white, primary, 1f, 0f, new Vector2(0.16f, 0.06f), new Vector2(0.03f, 0.03f),
                    Random.Range(12, 26), false, ang * Mathf.Rad2Deg);
            }
        }

        public void SpawnClashSparks(Vector2 pos, bool heavyBreak)
        {
            int count = heavyBreak ? 26 : 18;
            Color c = heavyBreak ? new Color(1f, 0.35f, 0.25f) : new Color(1f, 0.92f, 0.55f);
            SpawnAnimFx(db.vfxHit, pos, 1f, false, c, heavyBreak ? 1.5f : 1.15f);
            for (int i = 0; i < count; i++)
            {
                float ang = Random.Range(0f, 360f) * Mathf.Deg2Rad;
                float spd = Random.Range(0.20f, 0.58f);
                SpawnParticle(pos, new Vector2(Mathf.Cos(ang) * spd, Mathf.Sin(ang) * spd), 0.006f,
                    Color.white, c, 1f, 0f, new Vector2(0.28f, 0.06f), new Vector2(0.04f, 0.03f),
                    Random.Range(14, 30), false, ang * Mathf.Rad2Deg);
            }
        }

        public void SpawnParryBurst(Vector2 pos)
        {
            SpawnAnimFx(db.vfxHit, pos, 0.85f, false, new Color(0.55f, 0.95f, 1f), 1.6f);
            // Ring plus rays
            for (int i = 0; i < 24; i++)
            {
                float ang = (i / 24f) * Mathf.PI * 2f;
                float spd = Random.Range(0.24f, 0.52f);
                SpawnParticle(pos, new Vector2(Mathf.Cos(ang) * spd, Mathf.Sin(ang) * spd), 0f,
                    Color.white, new Color(0.4f, 0.95f, 1f), 1f, 0f,
                    new Vector2(0.32f, 0.07f), new Vector2(0.05f, 0.02f), Random.Range(14, 24), false, ang * Mathf.Rad2Deg);
            }
        }

        public void SpawnTeleportBurst(Vector2 pos)
        {
            for (int i = 0; i < 16; i++)
            {
                float ang = Random.Range(0f, 360f) * Mathf.Deg2Rad;
                float spd = Random.Range(0.08f, 0.28f);
                SpawnParticle(pos + Random.insideUnitCircle * 0.4f, new Vector2(Mathf.Cos(ang) * spd, Mathf.Sin(ang) * spd + 0.04f), -0.003f,
                    new Color(1f, 0.85f, 0.9f), new Color(0.95f, 0.25f, 0.35f), 0.9f, 0f,
                    new Vector2(0.18f, 0.18f), new Vector2(0.02f, 0.02f), Random.Range(18, 34), true);
            }
        }

        public void SpawnRebirthAura(Vector2 bossPos, int phase)
        {
            // Red aura off the boss in phases 2-3
            bool p3 = phase >= 3;
            Vector2 p = bossPos + new Vector2(Random.Range(-0.55f, 0.55f), Random.Range(-0.85f, 0.95f));
            Vector2 v = new Vector2(Random.Range(-0.015f, 0.015f), Random.Range(0.035f, 0.085f));
            Color c0 = p3 ? new Color(1f, 0.22f, 0.28f) : new Color(1f, 0.45f, 0.52f);
            Color c1 = p3 ? new Color(1f, 0.72f, 0.75f) : new Color(0.85f, 0.16f, 0.25f);
            SpawnParticle(p, v, 0f, c0, c1, p3 ? 0.65f : 0.42f, 0f,
                new Vector2(0.08f, p3 ? 0.24f : 0.16f), new Vector2(0.02f, 0.04f),
                Random.Range(18, 32), false);
        }

        public void SpawnSlamChargeParticle(Vector2 bossPos)
        {
            float ang = Random.Range(0f, 360f) * Mathf.Deg2Rad;
            float rad = Random.Range(2.2f, 4.2f);
            Vector2 start = bossPos + new Vector2(Mathf.Cos(ang) * rad, Mathf.Sin(ang) * rad);
            Vector2 vel = (bossPos - start).normalized * 0.18f;
            SpawnParticle(start, vel, 0f, new Color(1f, 0.45f, 0.55f), Color.white, 0.85f, 0f,
                new Vector2(0.16f, 0.07f), new Vector2(0.04f, 0.04f), 22, false, ang * Mathf.Rad2Deg);
        }

        public void SpawnSlamExplosion(Vector2 groundPos)
        {
            // Slam burst
            for (int i = 0; i < 28; i++)
            {
                float ang = Random.Range(0f, 180f) * Mathf.Deg2Rad;
                float spd = Random.Range(0.25f, 0.68f);
                SpawnParticle(groundPos + new Vector2(Random.Range(-1.2f, 1.2f), 0.15f),
                    new Vector2(Mathf.Cos(ang) * spd, Mathf.Sin(ang) * spd), 0.012f,
                    new Color(1f, 0.78f, 0.85f), new Color(0.95f, 0.12f, 0.22f), 1f, 0f,
                    new Vector2(0.45f, 0.12f), new Vector2(0.05f, 0.04f), Random.Range(20, 44), false, ang * Mathf.Rad2Deg);
            }
            for (int i = 0; i < 16; i++)
            {
                float ang = Random.Range(5f, 175f) * Mathf.Deg2Rad;
                float spd = Random.Range(0.18f, 0.48f);
                SpawnParticle(groundPos + new Vector2(Random.Range(-1.5f, 1.5f), 0.2f),
                    new Vector2(Mathf.Cos(ang) * spd, Mathf.Sin(ang) * spd * 0.7f), 0.004f,
                    new Color(1f, 0.9f, 0.95f), new Color(1f, 0.2f, 0.35f), 0.85f, 0f,
                    new Vector2(0.48f, 0.48f), new Vector2(0.08f, 0.08f), Random.Range(24, 52), true);
            }
        }

        public void SpawnShockwave(Vector2 pos, Color col, float maxScale = 4.6f, int lifeFrames = 18)
        {
            if (!ringSprite || particles == null) return;
            ref var p = ref particles[pCursor];
            pCursor = (pCursor + 1) % particles.Length;
            p.pos = pos; p.vel = Vector2.zero; p.gravity = 0f;
            p.colStart = col; p.colEnd = col;
            p.alphaStart = 0.85f; p.alphaEnd = 0f;
            p.scaleStart = new Vector2(0.45f, 0.45f);
            p.scaleEnd = new Vector2(maxScale, maxScale);
            p.rot = 0f; p.rotSpeed = 0f;
            p.life = 0; p.maxLife = Mathf.Max(6, lifeFrames);
            p.active = true; p.isRain = false; p.isFeather = false;
            p.sr.sprite = ringSprite;
            p.sr.sortingOrder = 22;
            p.sr.transform.position = pos;
            p.sr.transform.localScale = p.scaleStart;
            p.sr.transform.rotation = Quaternion.identity;
            p.sr.color = new Color(col.r, col.g, col.b, p.alphaStart);
            p.sr.enabled = true;
        }

        public void SpawnFeatherBurst(Vector2 pos, int count = 5)
        {
            if (db == null || db.vfxPetal == null || db.vfxPetal.frames == null || db.vfxPetal.frames.Length == 0 || particles == null) return;
            Sprite feather = db.vfxPetal.frames[0];
            for (int i = 0; i < count; i++)
            {
                ref var p = ref particles[pCursor];
                pCursor = (pCursor + 1) % particles.Length;
                p.pos = pos + new Vector2(Random.Range(-0.4f, 0.4f), Random.Range(0.2f, 1.4f));
                p.vel = new Vector2(Random.Range(-0.09f, 0.09f), Random.Range(0.02f, 0.11f));
                p.gravity = 0.0022f;
                p.colStart = Color.white; p.colEnd = new Color(1f, 0.88f, 0.90f);
                p.alphaStart = 0.95f; p.alphaEnd = 0f;
                float sc = Random.Range(0.32f, 0.55f);
                p.scaleStart = new Vector2(sc, sc); p.scaleEnd = new Vector2(sc * 0.85f, sc * 0.85f);
                p.rot = Random.Range(0f, 360f); p.rotSpeed = Random.Range(-4.5f, 4.5f);
                p.life = 0; p.maxLife = Random.Range(55, 95);
                p.active = true; p.isRain = false; p.isFeather = true;
                p.sr.sprite = feather;
                p.sr.sortingOrder = 16;
                p.sr.transform.position = p.pos;
                p.sr.transform.localScale = p.scaleStart;
                p.sr.color = Color.white;
                p.sr.enabled = true;
            }
        }

        public void SpawnPondRainRing(Vector2 waterPos, bool reverse)
        {
            if (!ringSprite || particles == null) return;
            ref var p = ref particles[pCursor];
            pCursor = (pCursor + 1) % particles.Length;
            p.pos = waterPos; p.vel = Vector2.zero; p.gravity = 0f;
            // Rain ring: grows, or shrinks in phase 3
            Color col = reverse ? Color.white : new Color(0.86f, 0.88f, 0.92f);
            p.colStart = col; p.colEnd = col;
            p.alphaStart = reverse ? 0.34f : 0.30f; p.alphaEnd = 0f;
            float sz = Random.Range(0.75f, 1.35f);
            p.scaleStart = reverse ? new Vector2(sz, sz * 0.30f) : new Vector2(0.10f, 0.03f);
            p.scaleEnd = reverse ? new Vector2(0.08f, 0.025f) : new Vector2(sz, sz * 0.30f);
            p.rot = 0f; p.rotSpeed = 0f;
            p.life = 0; p.maxLife = Random.Range(14, 28);
            p.active = true; p.isRain = false; p.isFeather = false;
            p.sr.sprite = ringSprite;
            p.sr.sortingOrder = 21; // Above the water mirror
            p.sr.transform.position = waterPos;
            p.sr.transform.localScale = p.scaleStart;
            p.sr.transform.rotation = Quaternion.identity;
            p.sr.color = new Color(col.r, col.g, col.b, p.alphaStart);
            p.sr.enabled = true;
        }

        public void SpawnWaterRipple(Vector2 footPos)
        {
            SpawnPondRainRing(new Vector2(footPos.x, 0.02f), reverse: false);
        }

        public void SpawnLightning(float worldX, int delayFrames, ArenaAudio audio)
        {
            var ls = new LightningStrike
            {
                x = worldX,
                delayFrames = Mathf.Max(20, delayFrames),
                activeFrames = 0,
                struck = false,
                hitPlayer = false
            };
            var go = new GameObject("LightningBolt");
            go.transform.SetParent(transform, false);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sortingOrder = 18;
            sr.enabled = false;
            ls.boltSr = sr;
            lightnings.Add(ls);
            if (audio) audio.PlaySfx(db.sfxLightningWarmup, 0.45f, 0.08f);
        }

        public void Step60Hz(Camera cam, ArenaAudio audio, ArenaCamera arenaCam, bool timeFrozen = false)
        {
            if (!timeFrozen) weatherTick++;
            // Time-freeze veil and seal
            if (cam && timeFreezeVeilSr)
            {
                float rate = timeFreezeTarget > timeFreezeAlpha ? 0.14f : 0.08f;
                timeFreezeAlpha = Mathf.MoveTowards(timeFreezeAlpha, timeFreezeTarget, rate);
                timeFreezeVeilSr.enabled = timeFreezeAlpha > 0.004f;
                if (timeFreezeVeilSr.enabled)
                {
                    float aspect = Mathf.Max(cam.aspect, 16f / 9f);
                    timeFreezeVeilSr.transform.position = new Vector3(cam.transform.position.x, cam.transform.position.y, 0f);
                    timeFreezeVeilSr.transform.localScale = new Vector3(cam.orthographicSize * aspect * 2.5f, cam.orthographicSize * 2.5f, 1f);
                    timeFreezeVeilSr.color = new Color(0.01f, 0.05f, 0.07f, timeFreezeAlpha);
                }
            }
            if (fatalSealSr && fatalSealFrames > 0)
            {
                fatalSealFrames--;
                float progress = 1f - (float)fatalSealFrames / FatalSealMaxFrames;
                // Snaps in from 2.45x to 1.85x, then grows to 2.2x while it fades
                float sc = progress < 0.16f
                    ? Mathf.Lerp(2.45f, 1.85f, progress / 0.16f)
                    : Mathf.Lerp(1.85f, 2.20f, (progress - 0.16f) / 0.84f);
                float alpha = progress < 0.52f ? 1f : Mathf.Clamp01(1f - (progress - 0.52f) / 0.48f);
                fatalSealSr.transform.position = new Vector3(fatalSealOrigin.x, fatalSealOrigin.y + progress * 0.25f, 0f);
                fatalSealSr.transform.localScale = Vector3.one * sc;
                fatalSealSr.color = new Color(0.92f, 1f, 0.96f, alpha);
                if (fatalSealFrames <= 0) fatalSealSr.enabled = false;
            }
            // Screen fades and flashes
            if (cam && backdropFadeSr)
            {
                backdropAlpha = Mathf.MoveTowards(backdropAlpha, backdropTarget, backdropRate);
                backdropFadeSr.enabled = backdropAlpha > 0.004f;
                if (backdropFadeSr.enabled)
                {
                    backdropFadeSr.transform.position = new Vector3(cam.transform.position.x, cam.transform.position.y, 0f);
                    backdropFadeSr.transform.localScale = new Vector3(cam.orthographicSize * cam.aspect * 2.4f, cam.orthographicSize * 2.4f, 1f);
                    backdropFadeSr.color = new Color(0.02f, 0.02f, 0.04f, backdropAlpha);
                }
            }
            if (cam && screenFlashSr)
            {
                if (flashAlpha > 0.004f)
                {
                    flashAlpha = Mathf.Max(0f, flashAlpha - flashFadeRate);
                    screenFlashSr.enabled = flashAlpha > 0.004f;
                    screenFlashSr.transform.position = new Vector3(cam.transform.position.x, cam.transform.position.y, 0f);
                    screenFlashSr.transform.localScale = new Vector3(cam.orthographicSize * cam.aspect * 2.4f, cam.orthographicSize * 2.4f, 1f);
                    screenFlashSr.color = new Color(flashColor.r, flashColor.g, flashColor.b, flashAlpha);
                }
                else
                {
                    screenFlashSr.enabled = false;
                }
            }
            if (cam && atmosTintSr)
            {
                curAtmosCol = Color.Lerp(curAtmosCol, dstAtmosCol, 0.05f);
                atmosTintSr.transform.position = new Vector3(cam.transform.position.x, cam.transform.position.y, 0f);
                float aspect = Mathf.Max(cam.aspect, 16f / 9f);
                atmosTintSr.transform.localScale = new Vector3(cam.orthographicSize * aspect * 2.5f, cam.orthographicSize * 2.5f, 1f);
                atmosTintSr.color = curAtmosCol;
            }
            // Background lightning, phase 3 only
            if (!timeFrozen && cam && bgLightningSr)
            {
                if (weatherPhase == 3 && rainEnabled)
                {
                    bgLightningTimer--;
                    if (bgLightningTimer <= 0)
                    {
                        bgLightningTimer = Random.Range(150, 320);
                        bgLightningFrames = 14;
                        float lx = cam.transform.position.x + Random.Range(-9.5f, 9.5f);
                        bgLightningSr.transform.position = new Vector3(lx, 4.9f, 3.2f);
                        bgLightningSr.transform.localScale = new Vector3(Random.value < 0.5f ? 1.45f : -1.45f, 2.35f, 1f);
                        if (db != null && db.vfxLightningBolt != null && db.vfxLightningBolt.frames != null && db.vfxLightningBolt.frames.Length > 0)
                            bgLightningSr.sprite = db.vfxLightningBolt.frames[Random.Range(0, db.vfxLightningBolt.frames.Length)];
                        bgLightningSr.color = new Color(1f, 0.85f, 0.88f, 0.85f);
                        bgLightningSr.enabled = bgLightningSr.sprite != null;
                        TriggerScreenFlash(new Color(1f, 0.55f, 0.58f), 0.24f, 0.032f);
                        audio?.PlayRandomDistantThunder(0.32f);
                    }
                }
                if (bgLightningFrames > 0)
                {
                    bgLightningFrames--;
                    float a = (bgLightningFrames % 3 == 0 ? 0.9f : 0.45f) * (bgLightningFrames / 14f);
                    bgLightningSr.color = new Color(1f, 0.82f, 0.86f, a);
                    if (bgLightningFrames <= 0) bgLightningSr.enabled = false;
                }
            }

            // Ending: fireflies, petals, ripples
            if (!timeFrozen && cam && weatherPhase == 4)
            {
                float cx = cam.transform.position.x;
                if (weatherTick % 8 == 0)
                    SpawnFirefly(new Vector2(cx + Random.Range(-11.5f, 11.5f), Random.Range(-0.3f, 4.4f)));
                if (weatherTick % 9 == 0)
                    SpawnSakuraPetal(new Vector2(cx + Random.Range(-9.5f, 13.5f), Random.Range(6.8f, 9.2f)));
                if (weatherTick % 42 == 0)
                    SpawnPondRainRing(new Vector2(cx + Random.Range(-10.5f, 10.5f), Random.Range(-2.8f, -0.15f)), reverse: false);
            }

            // Drifting feathers (none in the ending)
            int featherInterval = weatherPhase == 3 ? 24 : (weatherPhase == 2 ? 34 : 44);
            if (!timeFrozen && cam && rainEnabled && weatherPhase < 4 && (weatherTick % featherInterval == 0) && db != null && db.vfxPetal != null && db.vfxPetal.frames != null && db.vfxPetal.frames.Length > 0)
            {
                float fx = cam.transform.position.x + Random.Range(-11f, 13f);
                ref var fp = ref particles[pCursor];
                pCursor = (pCursor + 1) % particles.Length;
                fp.pos = new Vector2(fx, upwardRainMode ? Random.Range(0.4f, 2.0f) : Random.Range(7.2f, 9.5f));
                fp.vel = new Vector2(weatherPhase == 2 ? Random.Range(-0.08f, -0.04f) : Random.Range(-0.045f, -0.018f),
                    upwardRainMode ? Random.Range(0.030f, 0.065f) : Random.Range(-0.032f, -0.014f));
                fp.gravity = 0f;
                fp.colStart = weatherPhase >= 3 ? new Color(1f, 0.72f, 0.72f) : new Color(1f, 1f, 1f);
                fp.colEnd = weatherPhase >= 3 ? new Color(0.95f, 0.25f, 0.30f) : new Color(0.92f, 0.85f, 0.88f);
                fp.alphaStart = 0.82f; fp.alphaEnd = 0f;
                float fsc = Random.Range(0.28f, 0.44f);
                fp.scaleStart = new Vector2(fsc, fsc); fp.scaleEnd = new Vector2(fsc, fsc);
                fp.rot = Random.Range(0f, 360f); fp.rotSpeed = Random.Range(-2.2f, 2.2f);
                fp.life = 0; fp.maxLife = Random.Range(140, 210);
                fp.active = true; fp.isRain = false; fp.isFeather = true;
                fp.sr.sprite = db.vfxPetal.frames[0];
                fp.sr.sortingOrder = 14;
                fp.sr.transform.position = fp.pos;
                fp.sr.transform.localScale = fp.scaleStart;
                fp.sr.color = new Color(fp.colStart.r, fp.colStart.g, fp.colStart.b, fp.alphaStart);
                fp.sr.enabled = true;
            }

            // Rain per phase:
            //   1-2: slanted rain, rings and splashes on the pond
            //   3: white and red rain going up, shrinking rings
            if (!timeFrozen && cam && rainEnabled)
            {
                float cx = cam.transform.position.x;
                if (!upwardRainMode)
                {
                    // 290 degrees: falls down and slightly right
                    for (int i = 0; i < 3; i++)
                    {
                        float rx = cx + Random.Range(-14f, 12f);
                        float spd = Random.Range(0.28f, 0.46f);
                        SpawnParticle(new Vector2(rx, Random.Range(8.5f, 11.2f)),
                            new Vector2(spd * 0.342f, -spd * 0.940f), 0.002f,
                            Color.white, new Color(0.88f, 0.94f, 1f),
                            0.28f, 0.06f, new Vector2(0.028f, 0.56f), new Vector2(0.025f, 0.48f),
                            32, false, 20f, 0f, true);
                    }
                    // Rings and splashes on the pond
                    if ((weatherTick & 1) == 0)
                    {
                        Vector2 pondPt = new Vector2(cx + Random.Range(-11.5f, 11.5f), Random.Range(-3.2f, -0.05f));
                        SpawnPondRainRing(pondPt, reverse: false);
                        if ((weatherTick & 3) == 0)
                        {
                            // Small splash with gravity
                            for (int s = 0; s < 2; s++)
                            {
                                float ang = Random.Range(35f, 145f) * Mathf.Deg2Rad;
                                float sp = Random.Range(0.04f, 0.09f);
                                SpawnParticle(pondPt, new Vector2(Mathf.Cos(ang) * sp, Mathf.Sin(ang) * sp), 0.007f,
                                    new Color(0.88f, 0.92f, 0.96f), new Color(0.75f, 0.85f, 0.92f),
                                    0.65f, 0f, new Vector2(0.04f, 0.06f), new Vector2(0.02f, 0.02f), Random.Range(8, 16));
                            }
                        }
                    }
                }
                else
                {
                    // White rain going up
                    for (int i = 0; i < 2; i++)
                    {
                        float rx = cx + Random.Range(-13f, 13f);
                        SpawnParticle(new Vector2(rx, Random.Range(-2.6f, 0.4f)),
                            new Vector2(0f, Random.Range(0.16f, 0.34f)), 0f,
                            Color.white, new Color(0.92f, 0.94f, 0.98f),
                            0.24f, 0f, new Vector2(0.026f, 0.50f), new Vector2(0.022f, 0.36f),
                            Random.Range(40, 68), false, 0f, 0f, true);
                    }
                    // Red rain going up
                    for (int i = 0; i < 2; i++)
                    {
                        float rx = cx + Random.Range(-13f, 13f);
                        float hLen = Random.Range(0.35f, 0.72f);
                        SpawnParticle(new Vector2(rx, Random.Range(-2.6f, 0.6f)),
                            new Vector2(0f, Random.Range(0.16f, 0.36f)), 0f,
                            new Color(1f, 0.50f, 0.50f), new Color(1f, 0.25f, 0.28f),
                            0.36f, 0f, new Vector2(0.032f, hLen), new Vector2(0.022f, hLen * 0.7f),
                            Random.Range(44, 76), false, 0f, 0f, true);
                    }
                    // Shrinking rings on the pond
                    if ((weatherTick & 1) == 0)
                    {
                        Vector2 pondPt = new Vector2(cx + Random.Range(-11.5f, 11.5f), Random.Range(-3.2f, -0.05f));
                        SpawnPondRainRing(pondPt, reverse: true);
                    }
                }
            }

            // Particles stop while time is frozen
            for (int i = 0; i < particles.Length; i++)
            {
                ref var p = ref particles[i];
                if (!p.active) continue;
                if (timeFrozen && (p.isRain || p.isFeather)) continue;
                p.life++;
                if (p.life >= p.maxLife)
                {
                    p.active = false;
                    p.sr.enabled = false;
                    continue;
                }
                p.vel.y -= p.gravity;
                if (p.isFeather) p.pos.x += Mathf.Sin(p.life * 0.12f) * 0.018f;
                p.pos += p.vel;
                if (p.isRain && !upwardRainMode && p.pos.y <= 0.02f)
                {
                    p.active = false;
                    p.sr.enabled = false;
                    if ((weatherTick & 3) == 0)
                    {
                        SpawnWaterRipple(p.pos);
                        // Splash where a drop lands
                        SpawnParticle(new Vector2(p.pos.x, 0.05f),
                            new Vector2(Random.Range(-0.04f, 0.04f), Random.Range(0.06f, 0.11f)), 0.008f,
                            new Color(0.86f, 0.95f, 1f), new Color(0.65f, 0.84f, 0.92f),
                            0.55f, 0f, new Vector2(0.04f, 0.06f), new Vector2(0.02f, 0.02f), 11);
                    }
                    continue;
                }
                float t = (float)p.life / p.maxLife;
                Color c = Color.Lerp(p.colStart, p.colEnd, t);
                c.a = Mathf.Lerp(p.alphaStart, p.alphaEnd, t);
                p.sr.color = c;
                p.sr.transform.position = p.pos;
                p.sr.transform.localScale = Vector2.Lerp(p.scaleStart, p.scaleEnd, t);
                if (p.rotSpeed != 0f)
                {
                    p.rot += p.rotSpeed;
                    p.sr.transform.rotation = Quaternion.Euler(0, 0, p.rot);
                }
            }

            // Afterimages
            for (int i = 0; i < afterImages.Length; i++)
            {
                ref var ai = ref afterImages[i];
                if (!ai.active) continue;
                ai.alpha -= ai.fadeRate;
                if (ai.alpha <= 0.005f)
                {
                    ai.active = false;
                    ai.sr.enabled = false;
                    continue;
                }
                var c = ai.sr.color;
                c.a = ai.alpha;
                ai.sr.color = c;
            }

            // Animated effects
            for (int i = 0; i < animFx.Length; i++)
            {
                ref var fx = ref animFx[i];
                if (!fx.active) continue;
                fx.frame += fx.speed;
                int idx = Mathf.FloorToInt(fx.frame);
                if (idx >= fx.clip.frames.Length)
                {
                    fx.active = false;
                    fx.sr.enabled = false;
                }
                else
                {
                    fx.sr.sprite = fx.clip.frames[idx];
                }
            }

            // Arena lightning (paused in time freeze)
            if (timeFrozen) return;
            for (int i = lightnings.Count - 1; i >= 0; i--)
            {
                var ls = lightnings[i];
                if (!ls.struck)
                {
                    ls.delayFrames--;
                    // Warning sparks before a strike
                    if ((ls.delayFrames % 3) == 0)
                    {
                        SpawnParticle(new Vector2(ls.x + Random.Range(-0.45f, 0.45f), Random.Range(0.05f, 0.6f)),
                            new Vector2(0f, Random.Range(0.10f, 0.25f)), 0f,
                            Color.white, new Color(0.95f, 0.35f, 0.45f), 0.9f, 0f,
                            new Vector2(0.07f, 0.32f), new Vector2(0.03f, 0.08f), 14);
                    }
                    if (ls.delayFrames <= 0)
                    {
                        ls.struck = true;
                        ls.activeFrames = 14;
                        ls.animFrame = 0f;
                        if (audio) audio.PlayRandomLightning(0.75f);
                        if (arenaCam) arenaCam.AddShake(12f, 12f, 0.7f, 0.7f);
                        SpawnHitSparks(new Vector2(ls.x, 0.2f), new Color(1f, 0.55f, 0.65f), 14);
                        SpawnWaterRipple(new Vector2(ls.x, 0f));
                        SpawnAnimFx(db.vfxLightningFlash, new Vector2(ls.x, 4.8f), 0.35f, Random.value < 0.5f, new Color(1f, 0.92f, 0.98f, 0.9f), 1.0f);
                        if (ls.boltSr)
                        {
                            ls.boltSr.enabled = true;
                            ls.boltSr.transform.position = new Vector3(ls.x, 5.2f, 0f);
                            ls.boltSr.transform.localScale = new Vector3(1.1f, 2.2f, 1f);
                            ls.boltSr.color = new Color(1f, 0.92f, 0.96f, 0.95f);
                        }
                    }
                }
                else
                {
                    ls.activeFrames--;
                    ls.animFrame += 0.45f;
                    if (ls.boltSr && db.vfxLightningBolt != null && db.vfxLightningBolt.frames.Length > 0)
                    {
                        int fi = Mathf.Clamp(Mathf.FloorToInt(ls.animFrame), 0, db.vfxLightningBolt.frames.Length - 1);
                        ls.boltSr.sprite = db.vfxLightningBolt.frames[fi];
                        var c = ls.boltSr.color;
                        c.a = Mathf.Clamp01(ls.activeFrames / 10f);
                        ls.boltSr.color = c;
                    }
                    if (ls.activeFrames <= 0)
                    {
                        if (ls.boltSr) SafeDestroy(ls.boltSr.gameObject);
                        lightnings.RemoveAt(i);
                    }
                }
            }
        }
    }
}
