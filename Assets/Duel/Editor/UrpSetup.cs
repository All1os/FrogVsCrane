#if UNITY_EDITOR
using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace DuelPrep.Editor
{
    /// <summary>
    /// URP 2D setup: pipeline asset with a 2D renderer, all quality levels, global light.
    /// Menu: Duel/Setup URP 2D.
    /// </summary>
    public static class UrpSetup
    {
        const string Dir = "Assets/Duel/Rendering";
        const string AssetPath = Dir + "/URP_2D.asset";
        const string RendererPath = Dir + "/URP_2D_Renderer.asset";

        [MenuItem("Duel/Setup URP 2D")]
        public static void SetupUrp()
        {
            Directory.CreateDirectory(Dir);
            var asset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(AssetPath);
            if (!asset)
            {
                var data = ScriptableObject.CreateInstance<Renderer2DData>();
                // postProcessData is internal in URP 17; URP's own "2D Renderer" menu sets it the same way.
                // Without it post-processing (bloom on sword trails) is unavailable, so set it by reflection.
                var getPP = typeof(PostProcessData).GetMethod("GetDefaultPostProcessData", BindingFlags.Static | BindingFlags.NonPublic);
                var ppProp = typeof(Renderer2DData).GetProperty("postProcessData", BindingFlags.Instance | BindingFlags.NonPublic);
                if (getPP != null && ppProp != null) ppProp.SetValue(data, getPP.Invoke(null, null));
                else Debug.LogWarning("[UrpSetup] PostProcessData not set (API changed); post-processing off.");
                AssetDatabase.CreateAsset(data, RendererPath);
                asset = UniversalRenderPipelineAsset.Create(data);
                AssetDatabase.CreateAsset(asset, AssetPath);
            }

            GraphicsSettings.defaultRenderPipeline = asset;
            int current = QualitySettings.GetQualityLevel();
            for (int i = 0; i < QualitySettings.names.Length; i++)
            {
                QualitySettings.SetQualityLevel(i, false);
                QualitySettings.renderPipeline = asset;
            }
            QualitySettings.SetQualityLevel(current, false);
            AssetDatabase.SaveAssets();
            Debug.Log("[UrpSetup] URP 2D asset assigned: " + AssetPath);
        }

        /// <summary>Global light so lit sprites show at full brightness.</summary>
        public static void AddGlobalLight()
        {
            var scene = EditorSceneManager.OpenScene("Assets/Duel/Scenes/Arena.unity", OpenSceneMode.Single);
            if (UnityEngine.Object.FindFirstObjectByType<Light2D>() == null)
            {
                var go = new GameObject("Global Light 2D");
                var light = go.AddComponent<Light2D>();
                light.lightType = Light2D.LightType.Global;
                light.color = Color.white;
                light.intensity = 1f;
            }
            // Global volume with bloom
            if (UnityEngine.Object.FindFirstObjectByType<Volume>() == null)
            {
                string volPath = Dir + "/ArenaVolumeProfile.asset";
                var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(volPath);
                if (!profile)
                {
                    profile = ScriptableObject.CreateInstance<VolumeProfile>();
                    AssetDatabase.CreateAsset(profile, volPath);
                }
                if (!profile.TryGet<Bloom>(out var bloom))
                    bloom = profile.Add<Bloom>(true);
                bloom.active = true;
                bloom.threshold.Override(0.85f);
                bloom.intensity.Override(0.32f);
                bloom.scatter.Override(0.55f);
                EditorUtility.SetDirty(profile);
                AssetDatabase.SaveAssets();
                var vGo = new GameObject("Global Volume (Bloom)");
                var vol = vGo.AddComponent<Volume>();
                vol.isGlobal = true;
                vol.sharedProfile = profile;
            }
            if (Camera.main)
            {
                var camData = Camera.main.GetUniversalAdditionalCameraData();
                if (camData) camData.renderPostProcessing = true;
            }
            EditorSceneManager.SaveScene(scene);
        }

        public static void BatchAll()
        {
            SetupUrp();
            BossArenaSetup.BuildAll();
            AnimatorSetup.BuildAll();
            AddGlobalLight();
            BossArenaSetup.VerifyAll();
            Debug.Log("[UrpSetup] BATCH DONE");
        }
    }
}
#endif
