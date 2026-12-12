using System;
using System.Collections.Generic;
using UnityEngine;

namespace DuelPrep
{
    /// <summary>Four parallax layers whose art changes per phase: rain night, storm, red eclipse, ending.</summary>
    public class ArenaParallax : MonoBehaviour
    {
        [Serializable]
        public class Layer
        {
            public string name;
            public Transform root;
            public float factorX = 0.3f;
            public float factorY = 0.1f;
            public float baseY = 6.5f;
            public float baseZ = 2f;
            public float tileWidth = 30f;
            public Sprite phase1Sprite;
            public Sprite phase2Sprite;
            public Sprite phase3Sprite;
            public Sprite phase4Sprite;
            [NonSerialized] public SpriteRenderer[] renderers;
            [NonSerialized] public Material bloomMaterial;
            [NonSerialized] public Material originalMaterial;
        }

        public List<Layer> layers = new List<Layer>();
        public Camera targetCam;

        public int TargetAtmospherePhase { get; private set; } = 1;

        Color curCamBg, dstCamBg;
        Color curWaterTint, curShoreCol, dstWaterTint, dstShoreCol;
        float curWaveSpeed = 3.2f, dstWaveSpeed = 3.2f;
        bool initialized;
        bool bloomActive;
        Color bloomSky, bloomWater, bloomShore;
        float bloomSpeed;
        static readonly int WaveShape = Shader.PropertyToID("_WaveShape");

        void Awake()
        {
            EnsureInit();
        }

        void EnsureInit()
        {
            if (initialized) return;
            initialized = true;
            CacheLayerRenderers();
            SetAtmospherePhase(1, instant: true);
        }

        void CacheLayerRenderers()
        {
            if (layers == null) return;
            for (int i = 0; i < layers.Count; i++)
            {
                var l = layers[i];
                if (l.root && (l.renderers == null || l.renderers.Length == 0))
                    l.renderers = l.root.GetComponentsInChildren<SpriteRenderer>(true);
            }
        }

        public void SetAtmospherePhase(int phase, bool instant = false)
        {
            EnsureInit();
            RestoreBloomMaterials();
            TargetAtmospherePhase = Mathf.Clamp(phase, 1, 4);

            // Swap layer sprites for this phase
            CacheLayerRenderers();
            for (int i = 0; i < layers.Count; i++)
            {
                var l = layers[i];
                if (l.renderers == null) continue;
                Sprite target = TargetAtmospherePhase == 1 ? l.phase1Sprite
                              : (TargetAtmospherePhase == 2 ? (l.phase2Sprite ? l.phase2Sprite : l.phase1Sprite)
                              : (TargetAtmospherePhase == 3 ? (l.phase3Sprite ? l.phase3Sprite : l.phase1Sprite)
                              : (l.phase4Sprite ? l.phase4Sprite : l.phase1Sprite)));
                for (int r = 0; r < l.renderers.Length; r++)
                {
                    if (!l.renderers[r]) continue;
                    if (target) l.renderers[r].sprite = target;
                    l.renderers[r].color = Color.white;
                }
            }

            SetPaletteTargets();
            if (instant)
            {
                curCamBg = dstCamBg;
                curWaterTint = dstWaterTint;
                curShoreCol = dstShoreCol;
                curWaveSpeed = dstWaveSpeed;
                ApplyWaterAndCamera(targetCam ? targetCam : Camera.main, null);
            }
        }

        void SetPaletteTargets()
        {
            if (TargetAtmospherePhase == 1)
            {
                // Phase 1: night rain
                dstCamBg = new Color(0.08f, 0.20f, 0.24f, 1f);
                dstWaterTint = new Color(0.76f, 0.84f, 0.88f, 0.95f);
                dstShoreCol = new Color(0.76f, 0.90f, 0.92f, 0.55f);
                dstWaveSpeed = 2.6f;
            }
            else if (TargetAtmospherePhase == 2)
            {
                // Phase 2: storm
                dstCamBg = new Color(0.04f, 0.11f, 0.08f, 1f);
                dstWaterTint = new Color(0.74f, 0.82f, 0.80f, 0.95f);
                dstShoreCol = new Color(0.62f, 0.84f, 0.74f, 0.50f);
                dstWaveSpeed = 2.6f;
            }
            else if (TargetAtmospherePhase == 3)
            {
                // Phase 3: red eclipse
                dstCamBg = new Color(0.05f, 0.01f, 0.015f, 1f);
                dstWaterTint = new Color(0.84f, 0.80f, 0.82f, 0.96f);
                dstShoreCol = new Color(0.95f, 0.34f, 0.32f, 0.58f);
                dstWaveSpeed = 2.8f;
            }
            else
            {
                // Ending
                dstCamBg = new Color(0.08f, 0.10f, 0.22f, 1f);
                dstWaterTint = new Color(0.86f, 0.85f, 0.96f, 0.96f);
                dstShoreCol = new Color(0.98f, 0.82f, 0.90f, 0.56f);
                dstWaveSpeed = 0.85f;
            }

        }

        public void BeginSanctuaryWave()
        {
            EnsureInit();
            CacheLayerRenderers();
            bloomSky = curCamBg;
            bloomWater = curWaterTint;
            bloomShore = curShoreCol;
            bloomSpeed = curWaveSpeed;
            TargetAtmospherePhase = 4;
            SetPaletteTargets();
            var shader = Resources.Load<Shader>("SanctuaryWave");
            foreach (var layer in layers)
            {
                if (layer.renderers == null || layer.renderers.Length == 0 || !layer.phase4Sprite) continue;
                var first = layer.renderers[0];
                layer.originalMaterial = first.sharedMaterial;
                if (!layer.bloomMaterial) layer.bloomMaterial = new Material(shader);
                layer.bloomMaterial.SetTexture("_BeforeTex", first.sprite.texture);
                layer.bloomMaterial.SetTexture("_SpringTex", layer.phase4Sprite.texture);
                foreach (var tile in layer.renderers)
                {
                    // The full rectangle also covers pixels that are transparent in the outgoing season.
                    tile.sprite = layer.phase1Sprite;
                    tile.sharedMaterial = layer.bloomMaterial;
                }
            }
            bloomActive = true;
        }

        public void SetSanctuaryWave(float progress, Vector2 origin, Camera cam)
        {
            if (!bloomActive) return;
            float reach = cam.orthographicSize * cam.aspect + Mathf.Abs(cam.transform.position.x - origin.x);
            Vector4 wave = new Vector4(origin.x, origin.y, Mathf.Max(1f, reach), progress);
            foreach (var layer in layers)
                if (layer.bloomMaterial) layer.bloomMaterial.SetVector(WaveShape, wave);
            curCamBg = Color.Lerp(bloomSky, dstCamBg, progress);
            curWaterTint = Color.Lerp(bloomWater, dstWaterTint, progress);
            curShoreCol = Color.Lerp(bloomShore, dstShoreCol, progress);
            curWaveSpeed = Mathf.Lerp(bloomSpeed, dstWaveSpeed, progress);
            if (progress >= 1f) SetAtmospherePhase(4, true);
        }

        void RestoreBloomMaterials()
        {
            if (!bloomActive) return;
            foreach (var layer in layers)
                if (layer.bloomMaterial && layer.renderers != null)
                    foreach (var tile in layer.renderers)
                        if (tile) tile.sharedMaterial = layer.originalMaterial;
            bloomActive = false;
        }

        void OnDestroy()
        {
            foreach (var layer in layers)
                if (layer.bloomMaterial)
                {
                    if (Application.isPlaying) Destroy(layer.bloomMaterial);
                    else DestroyImmediate(layer.bloomMaterial);
                }
        }

        public void StepAtmosphere(float dt, Camera cam, ArenaVfx vfx)
        {
            EnsureInit();
            float k = bloomActive ? 0f : 1f - Mathf.Exp(-dt * 3.5f);
            curCamBg = Color.Lerp(curCamBg, dstCamBg, k);
            curWaterTint = Color.Lerp(curWaterTint, dstWaterTint, k);
            curShoreCol = Color.Lerp(curShoreCol, dstShoreCol, k);
            curWaveSpeed = Mathf.Lerp(curWaveSpeed, dstWaveSpeed, k);
            ApplyWaterAndCamera(cam ? cam : (targetCam ? targetCam : Camera.main), vfx);
        }

        public void ApplyWaterAndCamera(Camera cam, ArenaVfx vfx)
        {
            if (cam) cam.backgroundColor = curCamBg;
            vfx?.ApplyWaterAtmosphere(curCamBg, curWaterTint, curShoreCol, curWaveSpeed);
        }

        void LateUpdate()
        {
            SyncToCamera(targetCam ? targetCam : Camera.main);
        }

        public void SyncToCamera(Camera cam)
        {
            if (!cam || layers == null) return;
            Vector3 cp = cam.transform.position;
            for (int i = 0; i < layers.Count; i++)
            {
                var l = layers[i];
                if (!l.root) continue;
                float worldShiftX = cp.x * (1f - l.factorX);
                float relX = worldShiftX - cp.x;
                if (l.tileWidth > 0.01f)
                {
                    float wrapped = Mathf.Repeat(relX + l.tileWidth * 0.5f, l.tileWidth) - l.tileWidth * 0.5f;
                    worldShiftX = cp.x + wrapped;
                }
                float worldY = l.baseY + (cp.y - 3.1f) * (1f - l.factorY);
                l.root.position = new Vector3(worldShiftX, worldY, l.baseZ);
            }
        }
    }
}
