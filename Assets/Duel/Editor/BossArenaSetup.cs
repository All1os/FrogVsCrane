#if UNITY_EDITOR
#pragma warning disable 0618
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.EventSystems;

namespace DuelPrep.Editor
{
    /// <summary>Builds the arena from the art: sprite import, BossDatabase, Arena scene. Also holds the edit-mode tests (VerifyAll).</summary>
    public static class BossArenaSetup
    {
        [Serializable]
        class SheetManifest
        {
            public SheetEntry[] sheets;
        }

        [Serializable]
        class SheetEntry
        {
            public string category;
            public string name;
            public string assetPath;
            public bool isPalette;
            public int frameCount;
            public int cols;
            public int rows;
            public int cellW;
            public int cellH;
            public int sheetW;
            public int sheetH;
            public float pivotX;
            public float pivotY;
        }

        [MenuItem("Duel/Rebuild Full Boss Arena")]
        public static void BuildAll()
        {
            Debug.Log("[BossArenaSetup] Building the arena");
            ConfigureSprites();
            var db = BuildDatabase();
            BuildArenaScene(db);
            ConfigureBuildSettings();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[BossArenaSetup] BuildAll done");
        }

        static void ConfigureSprites()
        {
            string manifestPath = "Assets/Duel/Data/sprite_sheets_manifest.json";
            if (!File.Exists(manifestPath))
                throw new FileNotFoundException("Missing manifest: " + manifestPath);

            var manifest = JsonUtility.FromJson<SheetManifest>(File.ReadAllText(manifestPath));
            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (var e in manifest.sheets)
                {
                    var importer = AssetImporter.GetAtPath(e.assetPath) as TextureImporter;
                    if (importer == null)
                    {
                        Debug.LogWarning("[BossArenaSetup] Missing texture importer for " + e.assetPath);
                        continue;
                    }

                    importer.filterMode = FilterMode.Point;
                    importer.textureCompression = TextureImporterCompression.Uncompressed;
                    importer.mipmapEnabled = false;
                    importer.npotScale = TextureImporterNPOTScale.None;
                    importer.maxTextureSize = 4096;
                    importer.wrapMode = TextureWrapMode.Clamp;

                    if (e.isPalette)
                    {
                        importer.textureType = TextureImporterType.Default;
                        importer.isReadable = true;
                        importer.SaveAndReimport();
                        continue;
                    }

                    importer.textureType = TextureImporterType.Sprite;
                    importer.spritePixelsPerUnit = BossFightDatabase.PPU;

                    if (e.frameCount <= 1)
                    {
                        importer.spriteImportMode = SpriteImportMode.Single;
                        var settings = new TextureImporterSettings();
                        importer.ReadTextureSettings(settings);
                        settings.spriteAlignment = (int)SpriteAlignment.Custom;
                        settings.spritePivot = new Vector2(e.pivotX, e.pivotY);
                        settings.spriteMeshType = SpriteMeshType.FullRect;
                        importer.SetTextureSettings(settings);
                    }
                    else
                    {
                        importer.spriteImportMode = SpriteImportMode.Multiple;
                        var settings = new TextureImporterSettings();
                        importer.ReadTextureSettings(settings);
                        settings.spriteMeshType = SpriteMeshType.FullRect;
                        importer.SetTextureSettings(settings);

                        var metas = new SpriteMetaData[e.frameCount];
                        for (int i = 0; i < e.frameCount; i++)
                        {
                            int c = i % e.cols;
                            int r = i / e.cols;
                            int rx = c * e.cellW;
                            int ry = e.sheetH - (r + 1) * e.cellH;
                            metas[i] = new SpriteMetaData
                            {
                                name = $"{e.name}_{i:D3}",
                                rect = new Rect(rx, ry, e.cellW, e.cellH),
                                alignment = (int)SpriteAlignment.Custom,
                                pivot = new Vector2(e.pivotX, e.pivotY)
                            };
                        }
                        importer.spritesheet = metas;
                    }

                    importer.SaveAndReimport();
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }
            AssetDatabase.Refresh();
            string[] uiFiles = {
                "Ui_HpPipFull.png", "Ui_HpPipEmpty.png", "Ui_MagicRune.png", "Ui_BossCrest.png",
                "Ui_Title_BossIntro.png", "Ui_Title_BossDefeat.png",
                "Ui_PlayerHud_Plate.png", "Ui_MagicBar_Frame.png", "Ui_BossBar_Frame.png",
                "Ui_BossCrest_Medallion.png", "Ui_End_YouWin.png", "Ui_End_YouLose.png",
                "Ui_Btn_Restart.png", "Ui_Tutorial_Scroll.png", "Ui_Btn_Skip.png",
                "Ui_Dot_Done.png", "Ui_Dot_Active.png", "Ui_Dot_Idle.png",
                "Ui_Warn_Unparry.png",
                "Ui_PhaseOrb_Full.png", "Ui_PhaseOrb_Empty.png"
            };
            foreach (var uiFile in uiFiles)
            {
                var uiImp = AssetImporter.GetAtPath("Assets/Duel/Art/Ui/" + uiFile) as TextureImporter;
                if (uiImp != null)
                {
                    uiImp.textureType = TextureImporterType.Sprite;
                    uiImp.spriteImportMode = SpriteImportMode.Single;
                    uiImp.filterMode = FilterMode.Point;
                    uiImp.spritePixelsPerUnit = BossFightDatabase.PPU;
                    uiImp.textureCompression = TextureImporterCompression.Uncompressed;
                    uiImp.mipmapEnabled = false;
                    uiImp.npotScale = TextureImporterNPOTScale.None;
                    uiImp.maxTextureSize = 2048;
                    uiImp.SaveAndReimport();
                }
            }
            string[] vfxSingleFiles = { "Vfx_FatalDrawSeal.png" };
            foreach (var vf in vfxSingleFiles)
            {
                var vfxImp = AssetImporter.GetAtPath("Assets/Duel/Art/Vfx/" + vf) as TextureImporter;
                if (vfxImp != null)
                {
                    vfxImp.textureType = TextureImporterType.Sprite;
                    vfxImp.spriteImportMode = SpriteImportMode.Single;
                    vfxImp.filterMode = FilterMode.Point;
                    vfxImp.spritePixelsPerUnit = BossFightDatabase.PPU;
                    vfxImp.textureCompression = TextureImporterCompression.Uncompressed;
                    vfxImp.mipmapEnabled = false;
                    vfxImp.npotScale = TextureImporterNPOTScale.None;
                    vfxImp.SaveAndReimport();
                }
            }
            string[] phaseArenaFiles = {
                "Parallax_Sky_P2.png", "Parallax_Far_P2.png", "Parallax_Mid_P2.png", "Parallax_Near_P2.png",
                "Parallax_Sky_P3.png", "Parallax_Far_P3.png", "Parallax_Mid_P3.png", "Parallax_Near_P3.png",
                "Parallax_Sky_P4.png", "Parallax_Far_P4.png", "Parallax_Mid_P4.png", "Parallax_Near_P4.png"
            };
            foreach (var pf in phaseArenaFiles)
            {
                var pImp = AssetImporter.GetAtPath("Assets/Duel/Art/Arena/" + pf) as TextureImporter;
                if (pImp != null)
                {
                    pImp.textureType = TextureImporterType.Sprite;
                    pImp.spriteImportMode = SpriteImportMode.Single;
                    pImp.filterMode = FilterMode.Point;
                    pImp.spritePixelsPerUnit = BossFightDatabase.PPU;
                    pImp.textureCompression = TextureImporterCompression.Uncompressed;
                    pImp.mipmapEnabled = false;
                    pImp.npotScale = TextureImporterNPOTScale.None;
                    pImp.maxTextureSize = 2048;
                    pImp.SaveAndReimport();
                }
            }
            Debug.Log($"[BossArenaSetup] Configured {manifest.sheets.Length} sprite sheets + {uiFiles.Length} UI assets + {phaseArenaFiles.Length} phase arena layers.");
        }

        static SpriteClip LoadClip(string path, string name, float speed = 1f, bool loop = false)
        {
            var sprites = AssetDatabase.LoadAllAssetsAtPath(path)
                .OfType<Sprite>()
                .OrderBy(s => s.name, StringComparer.Ordinal)
                .ToArray();
            if (sprites.Length == 0)
                Debug.LogWarning($"[BossArenaSetup] No sprites loaded at {path}");
            return new SpriteClip { name = name, frames = sprites, speed = speed, loop = loop };
        }

        /// <summary>
        /// Boss death clip from the crane's own frames: launched back, then staggering.
        /// Timed to the defeat cutscene (7 ticks per frame).
        /// </summary>
        static SpriteClip ComposeBossDead(BossFightDatabase db)
        {
            var launch = db.bossLaunch.frames[0];
            var hurt = db.bossHurt.frames;
            var frames = new List<Sprite> { launch, launch, launch, launch };
            for (int i = 0; i < 10; i++) frames.Add(hurt[i % hurt.Length]);
            return new SpriteClip { name = "Boss_Dead", frames = frames.ToArray(), speed = 1f / 7f, loop = false };
        }

        static AudioClip LoadAudio(string path)
        {
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
            if (!clip) Debug.LogWarning($"[BossArenaSetup] Missing AudioClip: {path}");
            return clip;
        }

        static Material CreateOrUpdateMat(string matPath, string shaderName)
        {
            var shader = Shader.Find(shaderName);
            if (!shader) throw new Exception("Shader not found: " + shaderName);
            var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (!mat)
            {
                mat = new Material(shader);
                Directory.CreateDirectory(Path.GetDirectoryName(matPath));
                AssetDatabase.CreateAsset(mat, matPath);
            }
            else
            {
                mat.shader = shader;
            }
            return mat;
        }

        static BossFightDatabase BuildDatabase()
        {
            string dbPath = "Assets/Duel/Data/BossDatabase.asset";
            var db = AssetDatabase.LoadAssetAtPath<BossFightDatabase>(dbPath);
            if (!db)
            {
                if (File.Exists(dbPath)) AssetDatabase.DeleteAsset(dbPath);
                db = ScriptableObject.CreateInstance<BossFightDatabase>();
                AssetDatabase.CreateAsset(db, dbPath);
            }

            // Materials and shaders
            db.arenaSkyDark = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Duel/Art/Arena/Arena_Sky_Dark.png");
            db.arenaSkyBase = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Duel/Art/Arena/Arena_Sky_Base.png");
            db.parallaxFar = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Duel/Art/Arena/Parallax_Far.png");
            db.parallaxMid = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Duel/Art/Arena/Parallax_Mid.png");
            db.parallaxNear = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Duel/Art/Arena/Parallax_Near.png");
            db.parallaxSkyP2 = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Duel/Art/Arena/Parallax_Sky_P2.png");
            db.parallaxFarP2 = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Duel/Art/Arena/Parallax_Far_P2.png");
            db.parallaxMidP2 = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Duel/Art/Arena/Parallax_Mid_P2.png");
            db.parallaxNearP2 = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Duel/Art/Arena/Parallax_Near_P2.png");
            db.parallaxSkyP3 = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Duel/Art/Arena/Parallax_Sky_P3.png");
            db.parallaxFarP3 = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Duel/Art/Arena/Parallax_Far_P3.png");
            db.parallaxMidP3 = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Duel/Art/Arena/Parallax_Mid_P3.png");
            db.parallaxNearP3 = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Duel/Art/Arena/Parallax_Near_P3.png");
            db.parallaxSkyP4 = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Duel/Art/Arena/Parallax_Sky_P4.png");
            db.parallaxFarP4 = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Duel/Art/Arena/Parallax_Far_P4.png");
            db.parallaxMidP4 = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Duel/Art/Arena/Parallax_Mid_P4.png");
            db.parallaxNearP4 = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Duel/Art/Arena/Parallax_Near_P4.png");
            db.uiHpPipFull = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Duel/Art/Ui/Ui_HpPipFull.png");
            db.uiHpPipEmpty = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Duel/Art/Ui/Ui_HpPipEmpty.png");
            db.uiMagicRune = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Duel/Art/Ui/Ui_MagicRune.png");
            db.uiBossCrest = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Duel/Art/Ui/Ui_BossCrest.png");
            db.uiTitleBossIntro = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Duel/Art/Ui/Ui_Title_BossIntro.png");
            db.uiTitleBossDefeat = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Duel/Art/Ui/Ui_Title_BossDefeat.png");
            db.uiPlayerHudPlate = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Duel/Art/Ui/Ui_PlayerHud_Plate.png");
            db.uiMagicBarFrame = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Duel/Art/Ui/Ui_MagicBar_Frame.png");
            db.uiBossBarFrame = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Duel/Art/Ui/Ui_BossBar_Frame.png");
            db.uiBossCrestMedallion = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Duel/Art/Ui/Ui_BossCrest_Medallion.png");
            db.uiEndYouWin = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Duel/Art/Ui/Ui_End_YouWin.png");
            db.uiEndYouLose = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Duel/Art/Ui/Ui_End_YouLose.png");
            db.uiBtnRestart = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Duel/Art/Ui/Ui_Btn_Restart.png");
            db.uiTutorialScroll = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Duel/Art/Ui/Ui_Tutorial_Scroll.png");
            db.uiBtnSkip = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Duel/Art/Ui/Ui_Btn_Skip.png");
            db.uiDotDone = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Duel/Art/Ui/Ui_Dot_Done.png");
            db.uiDotActive = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Duel/Art/Ui/Ui_Dot_Active.png");
            db.uiDotIdle = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Duel/Art/Ui/Ui_Dot_Idle.png");
            db.uiWarnUnparry = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Duel/Art/Ui/Ui_Warn_Unparry.png");
            db.uiPhaseOrbFull = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Duel/Art/Ui/Ui_PhaseOrb_Full.png");
            db.uiPhaseOrbEmpty = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Duel/Art/Ui/Ui_PhaseOrb_Empty.png");
            db.bossPalette = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Duel/Art/Boss/Boss_Phase2_Palette.png");
            db.playerPalette = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Duel/Art/Player/Player_Palette.png");

            db.bossMaterial = CreateOrUpdateMat("Assets/Duel/Materials/BossMat.mat", "Duel/SpritePaletteSwap");
            db.bossMaterial.SetTexture("_PalTex", db.bossPalette);
            db.bossMaterial.SetFloat("_PaletteId", 0f);
            db.bossMaterial.SetFloat("_UsePalette", 0f);
            EditorUtility.SetDirty(db.bossMaterial);

            db.playerMaterial = CreateOrUpdateMat("Assets/Duel/Materials/PlayerMat.mat", "Duel/SpritePaletteSwap");
            db.playerMaterial.SetTexture("_PalTex", db.playerPalette);
            db.playerMaterial.SetFloat("_PaletteId", 0f);
            db.playerMaterial.SetFloat("_UsePalette", 0f);
            EditorUtility.SetDirty(db.playerMaterial);

            db.waterMaterial = CreateOrUpdateMat("Assets/Duel/Materials/WaterMat.mat", "Duel/WaterReflection2D");
            EditorUtility.SetDirty(db.waterMaterial);

            db.additiveMaterial = CreateOrUpdateMat("Assets/Duel/Materials/AdditiveMat.mat", "Sprites/Default");
            EditorUtility.SetDirty(db.additiveMaterial);

            // Boss clips
            string b = "Assets/Duel/Art/Boss/";
            db.bossStand = LoadClip(b + "Boss_Stand.png", "Boss_Stand", 0.35f, true);
            db.bossRun = LoadClip(b + "Boss_Run.png", "Boss_Run", 0.5f, true);
            db.bossFall = LoadClip(b + "Boss_Fall.png", "Boss_Fall", 0.5f, true);
            db.bossHurt = LoadClip(b + "Boss_Hurt.png", "Boss_Hurt", 0.25f, false);
            db.bossLaunch = LoadClip(b + "Boss_Launch.png", "Boss_Launch", 0.25f, false);
            db.bossEscape = LoadClip(b + "Boss_Escape.png", "Boss_Escape", 0.9f, false);
            db.bossStringHigh = LoadClip(b + "Boss_StringHigh.png", "Boss_StringHigh", 1f, false);
            db.bossStringLow = LoadClip(b + "Boss_StringLow.png", "Boss_StringLow", 1f, false);
            db.bossHigh = LoadClip(b + "Boss_High.png", "Boss_High", 1f, false);
            db.bossLow = LoadClip(b + "Boss_Low.png", "Boss_Low", 1f, false);
            db.bossDash = LoadClip(b + "Boss_Dash.png", "Boss_Dash", 1f, false);
            db.bossDashFollow = LoadClip(b + "Boss_Dash_Follow.png", "Boss_Dash_Follow", 1f, false);
            db.bossSlam = LoadClip(b + "Boss_Slam.png", "Boss_Slam", 1f, false);
            db.bossUppercut = LoadClip(b + "Boss_Uppercut.png", "Boss_Uppercut", 1f, false);
            db.bossTeleport = LoadClip(b + "Boss_Teleport.png", "Boss_Teleport", 1f, false);
            db.bossTeleportFlash = LoadClip(b + "Boss_TeleportFlash.png", "Boss_TeleportFlash", 1f, true);
            db.bossTeleportDash = LoadClip(b + "Boss_TeleportDash.png", "Boss_TeleportDash", 1f, false);
            db.bossCounter = LoadClip(b + "Boss_Counter.png", "Boss_Counter", 1f, false);
            db.bossDead = ComposeBossDead(db);

            // Player clips
            string p = "Assets/Duel/Art/Player/";
            db.playerStand = LoadClip(p + "Player_Stand.png", "Player_Stand", 0.25f, true);
            db.playerRun = LoadClip(p + "Player_Run.png", "Player_Run", 0.65f, true);
            db.playerJump = LoadClip(p + "Player_Jump.png", "Player_Jump", 0.5f, false);
            db.playerJumpDouble = LoadClip(p + "Player_JumpDouble.png", "Player_JumpDouble", 0.75f, false);
            db.playerFall = LoadClip(p + "Player_Fall.png", "Player_Fall", 0.5f, true);
            db.playerDuck = LoadClip(p + "Player_Duck.png", "Player_Duck", 0.3f, true);
            db.playerDodge = LoadClip(p + "Player_Dodge.png", "Player_Dodge", 1f, false);
            db.playerParry = LoadClip(p + "Player_Parry.png", "Player_Parry", 1f, false);
            db.playerStandParry = LoadClip(p + "Player_StandParry.png", "Player_StandParry", 0.4f, false);
            db.playerBackDeflect = LoadClip(p + "Player_BackDeflect.png", "Player_BackDeflect", 0.6f, false);
            db.playerHurt = LoadClip(p + "Player_Hurt.png", "Player_Hurt", 0.35f, false);
            db.playerDead = LoadClip(p + "Player_Dead.png", "Player_Dead", 0.25f, false);
            db.playerAttackR1 = LoadClip(p + "Player_Attack_R1.png", "Player_Attack_R1", 1f, false);
            db.playerAttackR2 = LoadClip(p + "Player_Attack_R2.png", "Player_Attack_R2", 1f, false);
            db.playerAttackR2Double = LoadClip(p + "Player_Attack_R2Double.png", "Player_Attack_R2Double", 1f, false);
            db.playerAttackUp = LoadClip(p + "Player_Attack_Up.png", "Player_Attack_Up", 1f, false);
            db.playerAttackAirDown = LoadClip(p + "Player_Attack_AirDown.png", "Player_Attack_AirDown", 1f, false);
            db.playerAttackDash = LoadClip(p + "Player_Attack_Dash.png", "Player_Attack_Dash", 1f, false);
            db.playerAttackFinisher = LoadClip(p + "Player_Attack_Finisher.png", "Player_Attack_Finisher", 1f, false);
            db.playerAttackFinisherSwing1 = LoadClip(p + "Player_Attack_FinisherSwing1.png", "Player_Attack_FinisherSwing1", 1f, false);
            db.playerAttackFinisherSwing2 = LoadClip(p + "Player_Attack_FinisherSwing2.png", "Player_Attack_FinisherSwing2", 1f, false);
            db.playerSkillThrowOrb = LoadClip(p + "Player_Skill_ThrowOrb.png", "Player_Skill_ThrowOrb", 1f, true);
            db.playerIntro = LoadClip(p + "Player_Intro.png", "Player_Intro", 1f, false);
            db.playerFlute = LoadClip(p + "Player_Flute.png", "Player_Flute", 0.14f, true);

            // Effect clips
            string v = "Assets/Duel/Art/Vfx/";
            db.vfxHit = LoadClip(v + "Vfx_Hit.png", "Vfx_Hit", 0.9f, false);
            db.vfxEscape = LoadClip(v + "Vfx_Escape.png", "Vfx_Escape", 0.9f, false);
            db.vfxLightningBolt = LoadClip(v + "Vfx_LightningBolt.png", "Vfx_LightningBolt", 0.5f, false);
            db.vfxLightningFlash = LoadClip(v + "Vfx_LightningFlash.png", "Vfx_LightningFlash", 0.6f, false);
            db.vfxFatalDrawSeal = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Duel/Art/Vfx/Vfx_FatalDrawSeal.png");
            db.vfxPetal = LoadClip(v + "Vfx_Petal.png", "Vfx_Petal", 0.3f, true);

            // Music
            string m = "Assets/Duel/Audio/Music/";
            db.musicPhase1 = LoadAudio(m + "Music_Boss_Phase1.wav");
            db.musicPhase2 = LoadAudio(m + "Music_Boss_Phase2.wav");
            db.musicPhase3 = LoadAudio(m + "Music_Boss_Phase3.wav");
            db.musicTension = LoadAudio(m + "Music_Boss_Tension.wav");
            db.musicEnding = LoadAudio(m + "Music_Ending.wav");

            // SFX
            string s = "Assets/Duel/Audio/Sfx/";
            db.ambRain = LoadAudio(s + "Amb_Rain.wav");
            db.ambEpilogueBrook = LoadAudio(s + "Amb_EpilogueBrook.wav");
            db.sfxSwordSwing0 = LoadAudio(s + "Sfx_SwordSwing0.wav");
            db.sfxSwordSwing1 = LoadAudio(s + "Sfx_SwordSwing1.wav");
            db.sfxSwordSwing2 = LoadAudio(s + "Sfx_SwordSwing2.wav");
            db.sfxSwordClash = LoadAudio(s + "Sfx_SwordClash.wav");
            db.sfxSwordClashBreak = LoadAudio(s + "Sfx_SwordClashBreak.wav");
            db.sfxParryConfirm = LoadAudio(s + "Sfx_ParryConfirm.wav");
            db.sfxParrySuccess = LoadAudio(s + "Sfx_ParrySuccess.wav");
            db.sfxCounterReady = LoadAudio(s + "Sfx_CounterReady.wav");
            db.sfxParryGlint = db.sfxCounterReady;
            db.sfxTeleport = LoadAudio(s + "Sfx_Teleport.wav");
            db.sfxBossDash = LoadAudio(s + "Sfx_Boss_Dash.wav");
            db.sfxBossCharge = LoadAudio(s + "Sfx_Boss_Charge.wav");
            db.sfxBossSlamImpact = LoadAudio(s + "Sfx_Boss_SlamImpact.wav");
            db.sfxBossFinisher = LoadAudio(s + "Sfx_Boss_Finisher.wav");
            db.sfxFatalDrawHit = LoadAudio(s + "Sfx_FatalDrawHit.wav");
            db.sfxBossIntroAwaken = LoadAudio(s + "Sfx_Boss_IntroAwaken.wav");
            db.sfxBossIntroBurst = LoadAudio(s + "Sfx_Boss_IntroBurst.wav");
            db.sfxBossBladeSummon = LoadAudio(s + "Sfx_Boss_BladeSummon.wav");
            db.sfxBossScream = LoadAudio(s + "Sfx_Boss_Scream.wav");
            db.sfxBossDefeatRelease = LoadAudio(s + "Sfx_Boss_DefeatRelease.wav");
            db.sfxBossFadeOut = LoadAudio(s + "Sfx_Boss_FadeOut.wav");
            db.sfxDashTeleStart = LoadAudio(s + "Sfx_DashAttackTeleStart.wav");
            db.sfxDashReady = LoadAudio(s + "Sfx_DashReady.wav");
            db.sfxDashStrike = LoadAudio(s + "Sfx_DashStrike.wav");
            db.sfxDashStrikeLaunch = LoadAudio(s + "Sfx_DashStrikeLaunch.wav");
            db.sfxDashTarget = LoadAudio(s + "Sfx_DashTarget.wav");
            db.sfxDodge = LoadAudio(s + "Sfx_Dodge.wav");
            db.sfxDodgeEX = LoadAudio(s + "Sfx_DodgeEX.wav");
            db.sfxJump = LoadAudio(s + "Sfx_Jump.wav");
            db.sfxJumpDouble = LoadAudio(s + "Sfx_JumpDouble.wav");
            db.sfxHurtNormal = LoadAudio(s + "Sfx_HurtNormal.wav");
            db.sfxHurtDevastating = LoadAudio(s + "Sfx_HurtDevastating.wav");
            db.sfxHitDevastating = LoadAudio(s + "Sfx_HitDevastating.wav");
            db.sfxLightningSummon = LoadAudio(s + "Sfx_LightningSummon.wav");
            db.sfxLightningWarmup = LoadAudio(s + "Sfx_LightningWarmup.wav");
            db.sfxLightningStrikes = new[]
            {
                LoadAudio(s + "Sfx_Lightning0.wav"),
                LoadAudio(s + "Sfx_Lightning1.wav"),
                LoadAudio(s + "Sfx_Lightning2.wav"),
                LoadAudio(s + "Sfx_Lightning3.wav")
            };
            db.sfxLightningDistant = new[]
            {
                LoadAudio(s + "Sfx_Lightning3Quiet.wav"),
                LoadAudio(s + "Sfx_LightningDistant0.wav"),
                LoadAudio(s + "Sfx_LightningDistant1.wav"),
                LoadAudio(s + "Sfx_LightningDistant2.wav"),
                LoadAudio(s + "Sfx_LightningDistant3.wav")
            };
            db.sfxEpilogueSleeveLift = LoadAudio(s + "Sfx_Epilogue_SleeveLift.wav");
            db.sfxEpilogueBladePlant = LoadAudio(s + "Sfx_Epilogue_BladePlant.wav");
            db.sfxEpilogueBladeTremble = LoadAudio(s + "Sfx_Epilogue_BladeTremble.wav");
            db.sfxEpiloguePondDrops = LoadAudio(s + "Sfx_Epilogue_PondDrops.wav");
            db.sfxEpilogueRobeSettle = LoadAudio(s + "Sfx_Epilogue_RobeSettle.wav");
            db.sfxEpilogueFluteInhale = LoadAudio(s + "Sfx_Epilogue_FluteInhale.wav");

            // Boss attacks: hitbox in pixels, damage, durations
            db.atkBossStringHigh1 = new AttackSpec { name = "StringHigh_1", damage = 1.5f, durationFrames = 4, clashLevel = 1, aggroDistancePx = 128f, hitboxPx = new PixelBox(-100, 247, -65, 18) };
            db.atkBossStringHigh2 = new AttackSpec { name = "StringHigh_2", damage = 1.5f, durationFrames = 4, clashLevel = 1, aggroDistancePx = 128f, hitboxPx = new PixelBox(-115, 248, -118, 18) };
            db.atkBossStringLow1 = new AttackSpec { name = "StringLow_1", damage = 1.5f, durationFrames = 4, clashLevel = 1, aggroDistancePx = 128f, hitboxPx = new PixelBox(-24, 263, 22, 61) };
            db.atkBossStringLow2 = new AttackSpec { name = "StringLow_2", damage = 1.5f, durationFrames = 4, clashLevel = 1, aggroDistancePx = 128f, hitboxPx = new PixelBox(-24, 263, 22, 61) };
            db.atkBossHigh = new AttackSpec { name = "High", damage = 1.5f, durationFrames = 4, clashLevel = 1, aggroDistancePx = 340f, hitboxPx = new PixelBox(-115, 248, -118, 18) };
            db.atkBossLow1 = new AttackSpec { name = "Low_1", damage = 1.5f, durationFrames = 4, clashLevel = 1, aggroDistancePx = 340f, hitboxPx = new PixelBox(-24, 263, 22, 61) };
            db.atkBossLow2 = new AttackSpec { name = "Low_2", damage = 1.5f, durationFrames = 4, clashLevel = 1, aggroDistancePx = 200f, hitboxPx = new PixelBox(-24, 263, 22, 61) };
            db.atkBossUppercut = new AttackSpec { name = "Uppercut", damage = 4.0f, durationFrames = 4, clashLevel = 1, aggroDistancePx = 500f, knockbackTargetX = 4f, knockbackTargetY = 6f, hitboxPx = new PixelBox(-141, 128, -241, -6) };
            db.atkBossDash = new AttackSpec { name = "Dash", damage = 2.5f, durationFrames = 36, clashLevel = 2, aggroDistancePx = 128f, knockbackTargetX = 7f, knockbackTargetY = 3f, hitboxPx = new PixelBox(6, 126, -19, 54) };
            db.atkBossSlam = new AttackSpec { name = "Slam", damage = 12.0f, durationFrames = 6, clashLevel = 0, canParry = false, aggroDistancePx = 64f, knockbackTargetX = 15f, knockbackTargetY = 7f, hitstopFrames = 24, shakeX = 24f, shakeY = 24f, hitboxPx = new PixelBox(-198, 201, -166, 81) };
            db.atkBossTeleportDash = new AttackSpec { name = "TeleportDash", damage = 4.5f, durationFrames = 22, clashLevel = 0, aggroDistancePx = 99999f, knockbackTargetX = 5f, knockbackTargetY = 10f, hitstopFrames = 45, shakeX = 20f, shakeY = 20f, hitboxPx = new PixelBox(-70, 45, -42, 47) };
            db.atkBossCounter = new AttackSpec { name = "Counter", damage = 6.0f, durationFrames = 4, clashLevel = 0, canParry = false, aggroDistancePx = 240f, knockbackTargetX = 9f, knockbackTargetY = 4f, zoomTarget = 0.75f, zoomStallFrames = 40, hitboxPx = new PixelBox(-16, 242, -27, 52) };

            // Player attacks: hitbox in pixels, damage, durations
            db.atkPlayerSlash1 = new AttackSpec { name = "Slash_1", damage = 1.0f, durationFrames = 5, clashLevel = 1, knockbackCreatorX = -2f, knockbackTargetX = 4f, hitboxPx = new PixelBox(-3, 81, -44, 44) };
            db.atkPlayerSlash2 = new AttackSpec { name = "Slash_2", damage = 1.0f, durationFrames = 5, clashLevel = 1, knockbackCreatorX = -7.5f, knockbackTargetX = 4f, hitboxPx = new PixelBox(-3, 81, -44, 44) };
            db.atkPlayerSlash2Double1 = new AttackSpec { name = "Slash_2_D1", damage = 0.75f, durationFrames = 5, clashLevel = 1, knockbackCreatorX = -0.5f, knockbackTargetX = 0.1f, hitboxPx = new PixelBox(-3, 81, -44, 44) };
            db.atkPlayerSlash2Double2 = new AttackSpec { name = "Slash_2_D2", damage = 1.0f, durationFrames = 5, clashLevel = 1, knockbackCreatorX = -7f, knockbackTargetX = 4f, hitboxPx = new PixelBox(-3, 81, -44, 44) };
            db.atkPlayerUpSlash = new AttackSpec { name = "UpSlash", damage = 1.0f, durationFrames = 5, clashLevel = 1, knockbackCreatorX = -4f, knockbackTargetX = 4f, hitboxPx = new PixelBox(-43, 45, -82, 2) };
            db.atkPlayerAirDown = new AttackSpec { name = "AirDownSlash", damage = 1.0f, durationFrames = 5, clashLevel = 1, knockbackCreatorY = -5f, clashKnockbackCreatorY = -5f, hitboxPx = new PixelBox(-43, 45, -2, 82) };
            db.atkPlayerDashStrike = new AttackSpec { name = "DashStrike", damage = 2.0f, durationFrames = 11, clashLevel = 0, knockbackTargetY = 9f, zoomTarget = 0.95f, zoomStallFrames = 6, hitstopFrames = 15, hitboxPx = new PixelBox(-40, 39, -40, 39) };
            db.atkPlayerFinisher = new AttackSpec { name = "Finisher", damage = 6.5f, durationFrames = 6, clashLevel = 2, knockbackCreatorX = -1.5f, knockbackTargetX = 2f, knockbackTargetY = 7f, hitstopFrames = 14, zoomTarget = 0.62f, zoomStallFrames = 16, hitboxPx = new PixelBox(-20, 120, -52, 48) };
            // Fatal Draw: the full magic bar for one heavy cut while time stands still
            db.atkPlayerFatalDraw = new AttackSpec { name = "FatalDraw", damage = 8f, durationFrames = 8, clashLevel = 2, knockbackCreatorX = -1.5f, knockbackTargetX = 4f, knockbackTargetY = 8f, hitstopFrames = 18, zoomTarget = 0.60f, zoomStallFrames = 16, hitboxPx = new PixelBox(-40, 140, -56, 52) };
            db.atkPlayerSkillThrow = new AttackSpec { name = "SkillThrow", damage = 1.0f, durationFrames = 180, clashLevel = 0, hitstopFrames = 4, hitboxPx = new PixelBox(-18, 2, -3, 3) };

            EditorUtility.SetDirty(db);
            return db;
        }

        static void BuildArenaScene(BossFightDatabase db)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // Main Camera (640x360 -> orthoSize = 5.625)
            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = 5.625f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.08f, 0.24f, 0.22f, 1f);
            camGo.transform.position = new Vector3(0f, 3.1f, -10f);
            camGo.AddComponent<AudioListener>();

            // Parallax layers for phases 1-3 and the ending
            var parallaxRoot = new GameObject("ArenaParallax");
            var parallax = parallaxRoot.AddComponent<ArenaParallax>();
            parallax.targetCam = cam;
            SpriteRenderer skySr = AddParallaxLayer(parallax, "Parallax_Sky", db.arenaSkyDark, db.parallaxSkyP2, db.parallaxSkyP3, db.parallaxSkyP4, -25, 0.12f, 0.08f, 4.75f, 4.0f, 0.78f);
            AddParallaxLayer(parallax, "Parallax_Far", db.parallaxFar, db.parallaxFarP2, db.parallaxFarP3, db.parallaxFarP4, -22, 0.30f, 0.15f, 4.75f, 3.5f, 0.78f);
            AddParallaxLayer(parallax, "Parallax_Mid", db.parallaxMid, db.parallaxMidP2, db.parallaxMidP3, db.parallaxMidP4, -18, 0.55f, 0.25f, 4.75f, 3.0f, 0.78f);
            AddParallaxLayer(parallax, "Parallax_Near", db.parallaxNear, db.parallaxNearP2, db.parallaxNearP3, db.parallaxNearP4, -12, 0.80f, 0.35f, 4.75f, 2.5f, 0.78f);
            parallax.SyncToCamera(cam);

            // Water surface, on Unity's built-in Water layer (4)
            var waterGo = GameObject.CreatePrimitive(PrimitiveType.Quad);
            waterGo.name = "WaterMirror";
            waterGo.layer = 4;
            UnityEngine.Object.DestroyImmediate(waterGo.GetComponent<Collider>());
            waterGo.transform.position = new Vector3(0f, -2.1f, 0f);
            waterGo.transform.localScale = new Vector3(45f, 4.2f, 1f);
            var waterMr = waterGo.GetComponent<MeshRenderer>();
            waterMr.sharedMaterial = db.waterMaterial;

            // Player
            var playerGo = new GameObject("Player");
            var playerSr = playerGo.AddComponent<SpriteRenderer>();
            playerSr.sprite = db.playerStand.frames.Length > 0 ? db.playerStand.frames[0] : null;
            playerSr.sharedMaterial = db.playerMaterial;
            playerSr.sortingOrder = 10;
            var player = playerGo.AddComponent<PlayerFighter>();
            player.sr = playerSr;
            playerGo.transform.position = new Vector3(-6.5f, PlayerFighter.OriginOffsetY, 0f);

            // Boss
            var bossGo = new GameObject("Boss");
            var bossSr = bossGo.AddComponent<SpriteRenderer>();
            bossSr.sprite = db.bossStand.frames.Length > 0 ? db.bossStand.frames[0] : null;
            bossSr.sharedMaterial = db.bossMaterial;
            bossSr.sortingOrder = 9;
            var boss = bossGo.AddComponent<BossFighter>();
            boss.sr = bossSr;
            bossGo.transform.position = new Vector3(6.5f, BossFighter.OriginOffsetY, 0f);

            // Director and the systems it drives
            var dirGo = new GameObject("BossFightDirector");
            var audioSys = dirGo.AddComponent<ArenaAudio>();
            var vfx = dirGo.AddComponent<ArenaVfx>();
            var arenaCam = dirGo.AddComponent<ArenaCamera>();
            var dir = dirGo.AddComponent<BossFightDirector>();
            dir.db = db;
            dir.player = player;
            dir.boss = boss;
            dir.audioSys = audioSys;
            dir.vfx = vfx;
            dir.arenaCam = arenaCam;
            dir.skyRenderer = skySr;
            dir.waterMesh = waterMr;
            dir.parallax = parallax;

            // 2D physics: kinematic bodies, hurtbox colliders, hitbox triggers, arena bounds
            var physSync = BuildPhysics2D(dir, playerGo, bossGo);
            dir.physicsSync = physSync;

            // Canvas HUD: health, magic, boss bar, end screen with Restart
            var canvasHud = BuildCanvasHud(dir, db);
            dir.canvasHud = canvasHud;

            // Particle systems for attacks (see ArenaParticles)
            BuildParticles(dir, db);

            string scenePath = "Assets/Duel/Scenes/Arena.unity";
            EditorSceneManager.SaveScene(scene, scenePath);
            Debug.Log("[BossArenaSetup] Saved scene " + scenePath);
        }

        static ArenaParticles BuildParticles(BossFightDirector dir, BossFightDatabase db)
        {
            var old = GameObject.Find("ArenaParticles");
            if (old) UnityEngine.Object.DestroyImmediate(old);
            var root = new GameObject("ArenaParticles");
            var fx = root.AddComponent<ArenaParticles>();
            // No texture: each particle is a square pixel
            fx.playerSlash = MakeParticleSystem(root.transform, "PlayerSlashSparks", db.additiveMaterial, 0.35f);
            fx.bossSlash = MakeParticleSystem(root.transform, "BossSlashSparks", db.additiveMaterial, 0.35f);
            fx.orbTrail = MakeParticleSystem(root.transform, "OrbTrail", db.additiveMaterial, 0f);
            dir.particles = fx;
            EditorUtility.SetDirty(dir);
            return fx;
        }

        static ParticleSystem MakeParticleSystem(Transform parent, string name, Material material, float gravity)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            ArenaParticles.Configure(ps, material, gravity);
            return ps;
        }

        static SpriteRenderer AddParallaxLayer(ArenaParallax parallax, string name, Sprite sprite, Sprite spriteP2, Sprite spriteP3, Sprite spriteP4,
            int sortingOrder, float factorX, float factorY, float baseY, float baseZ, float scale)
        {
            var layerGo = new GameObject(name);
            layerGo.transform.SetParent(parallax.transform, false);
            layerGo.transform.position = new Vector3(0f, baseY, baseZ);

            float tileW = sprite ? (sprite.rect.width / BossFightDatabase.PPU) * scale : 30f;
            SpriteRenderer centerSr = null;
            for (int t = -1; t <= 1; t++)
            {
                var tileGo = new GameObject($"{name}_{t + 1}");
                tileGo.transform.SetParent(layerGo.transform, false);
                tileGo.transform.localPosition = new Vector3(t * tileW, 0f, 0f);
                tileGo.transform.localScale = new Vector3(scale, scale, 1f);
                var sr = tileGo.AddComponent<SpriteRenderer>();
                sr.sprite = sprite;
                sr.sortingOrder = sortingOrder;
                string matPath = $"Assets/Duel/Materials/{name}Mat.mat";
                var pMat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                if (!pMat) pMat = CreateOrUpdateMat(matPath, "Sprites/Default");
                sr.sharedMaterial = pMat;
                if (t == 0) centerSr = sr;
            }

            parallax.layers.Add(new ArenaParallax.Layer
            {
                name = name,
                root = layerGo.transform,
                factorX = factorX,
                factorY = factorY,
                baseY = baseY,
                baseZ = baseZ,
                tileWidth = tileW,
                phase1Sprite = sprite,
                phase2Sprite = spriteP2,
                phase3Sprite = spriteP3,
                phase4Sprite = spriteP4
            });
            return centerSr;
        }

        static ArenaPhysics2D BuildPhysics2D(BossFightDirector dir, GameObject playerGo, GameObject bossGo)
        {
            var sync = dir.gameObject.AddComponent<ArenaPhysics2D>();
            sync.director = dir;

            // Player physics: kinematic Rigidbody2D, hurtbox collider, trigger hitbox
            var pRb = playerGo.AddComponent<Rigidbody2D>();
            pRb.bodyType = RigidbodyType2D.Kinematic;
            pRb.gravityScale = 0f;
            pRb.simulated = true;
            var pCol = playerGo.AddComponent<BoxCollider2D>();
            pCol.isTrigger = false;
            pCol.size = new Vector2(0.75f, 1.15f);

            var pTrigGo = new GameObject("PlayerHitboxTrigger");
            pTrigGo.transform.SetParent(playerGo.transform, false);
            var pTrig = pTrigGo.AddComponent<BoxCollider2D>();
            pTrig.isTrigger = true;
            pTrig.enabled = false;
            var pRelay = pTrigGo.AddComponent<HitboxTriggerRelay>();
            pRelay.physicsSync = sync;
            pRelay.team = Team.Player;

            sync.playerRb = pRb;
            sync.playerHurtCollider = pCol;
            sync.playerHitTrigger = pTrig;

            // Boss physics: same setup as the player
            var bRb = bossGo.AddComponent<Rigidbody2D>();
            bRb.bodyType = RigidbodyType2D.Kinematic;
            bRb.gravityScale = 0f;
            bRb.simulated = true;
            var bCol = bossGo.AddComponent<BoxCollider2D>();
            bCol.isTrigger = false;
            bCol.size = new Vector2(1.12f, 2.62f);

            var bTrigGo = new GameObject("BossHitboxTrigger");
            bTrigGo.transform.SetParent(bossGo.transform, false);
            var bTrig = bTrigGo.AddComponent<BoxCollider2D>();
            bTrig.isTrigger = true;
            bTrig.enabled = false;
            var bRelay = bTrigGo.AddComponent<HitboxTriggerRelay>();
            bRelay.physicsSync = sync;
            bRelay.team = Team.Boss;

            sync.bossRb = bRb;
            sync.bossHurtCollider = bCol;
            sync.bossHitTrigger = bTrig;

            // Ground and side walls
            var boundsGo = new GameObject("ArenaPhysicsBounds");
            CreateStaticCollider(boundsGo.transform, "ArenaGround", new Vector2(0f, -0.5f), new Vector2(50f, 1f));
            CreateStaticCollider(boundsGo.transform, "ArenaLeftWall", new Vector2(-21.5f, 6f), new Vector2(1f, 16f));
            CreateStaticCollider(boundsGo.transform, "ArenaRightWall", new Vector2(21.5f, 6f), new Vector2(1f, 16f));

            return sync;
        }

        static void CreateStaticCollider(Transform parent, string name, Vector2 pos, Vector2 size)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = new Vector3(pos.x, pos.y, 0f);
            var col = go.AddComponent<BoxCollider2D>();
            col.size = size;
            col.isTrigger = false;
        }

        static ArenaCanvasHud BuildCanvasHud(BossFightDirector dir, BossFightDatabase db)
        {
            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            // EventSystem for Restart button clicks
            var esGo = new GameObject("EventSystem");
            esGo.AddComponent<EventSystem>();
            esGo.AddComponent<StandaloneInputModule>();

            var canvasGo = new GameObject("ArenaCanvas");
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 50;
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280f, 720f);
            scaler.matchWidthOrHeight = 0.5f;
            canvasGo.AddComponent<GraphicRaycaster>();

            var hud = canvasGo.AddComponent<ArenaCanvasHud>();
            hud.director = dir;
            hud.hpPipFullSprite = db.uiHpPipFull;
            hud.hpPipEmptySprite = db.uiHpPipEmpty;
            hud.youWinSprite = db.uiEndYouWin;
            hud.youLoseSprite = db.uiEndYouLose;

            // Top left: health and magic
            var pRoot = CreateUiRect("PlayerHud", canvasGo.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(18f, -14f), new Vector2(364f, 68f));
            hud.playerHudRoot = pRoot.gameObject;
            var pPlate = CreateUiImage("PlayerHudPlate", pRoot, Color.white, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            pPlate.sprite = db.uiPlayerHudPlate;
            pPlate.raycastTarget = false;

            const int pipCount = 15;
            hud.playerHpPips = new Image[pipCount];
            for (int i = 0; i < pipCount; i++)
            {
                var pipRt = CreateUiRect($"HpPip_{i:D2}", pRoot, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                    new Vector2(16f + i * 22f, -12f), new Vector2(20f, 20f));
                var pipImg = pipRt.gameObject.AddComponent<Image>();
                pipImg.sprite = db.uiHpPipFull;
                pipImg.preserveAspect = true;
                pipImg.raycastTarget = false;
                hud.playerHpPips[i] = pipImg;
            }

            var runeRt = CreateUiRect("MagicRuneIcon", pRoot, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(16f, 10f), new Vector2(24f, 24f));
            var runeImg = runeRt.gameObject.AddComponent<Image>();
            runeImg.sprite = db.uiMagicRune;
            runeImg.preserveAspect = true;
            runeImg.raycastTarget = false;
            hud.playerMagicRuneIcon = runeImg;

            // 3x pixel scale of 96x10 Ui_MagicBar_Frame (288x30, cutout inset 12px X / 9px Y)
            var pMagSlot = CreateUiRect("PlayerMagicSlot", pRoot, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(44f, 7f), new Vector2(288f, 30f));
            var pMagBg = CreateUiImage("PlayerMagicBg", pMagSlot, new Color(0.03f, 0.06f, 0.08f, 0.94f), Vector2.zero, Vector2.one, new Vector2(12f, 9f), new Vector2(-12f, -9f));
            pMagBg.raycastTarget = false;
            hud.playerMagicFill = CreateUiImage("PlayerMagicFill", pMagBg.transform, new Color(0.28f, 0.92f, 0.84f, 1f), Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            hud.playerMagicFill.raycastTarget = false;
            var pMagFrame = CreateUiImage("PlayerMagicFrame", pMagSlot, Color.white, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            pMagFrame.sprite = db.uiMagicBarFrame;
            pMagFrame.raycastTarget = false;

            // Bottom: boss bar
            var bRoot = CreateUiRect("BossHud", canvasGo.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 38f), new Vector2(716f, 84f));
            hud.bossBarRoot = bRoot.gameObject;

            // Boss name above the bar
            var nameArtRt = CreateUiRect("BossNameArt", bRoot, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(64f, 2f), new Vector2(300f, 46f));
            var nameArtImg = nameArtRt.gameObject.AddComponent<Image>();
            nameArtImg.sprite = db.uiTitleBossIntro;
            nameArtImg.preserveAspect = true;
            nameArtImg.raycastTarget = false;

            // Phase diamonds next to the name
            hud.phaseOrbFullSprite = db.uiPhaseOrbFull;
            hud.phaseOrbEmptySprite = db.uiPhaseOrbEmpty;
            hud.bossPhaseOrbs = new Image[BossFighter.MaxPhases];
            for (int i = 0; i < BossFighter.MaxPhases; i++)
            {
                var orbRt = CreateUiRect($"BossPhaseOrb_{i}", bRoot, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                    new Vector2(368f + i * 26f, -14f), new Vector2(22f, 22f));
                var orbImg = orbRt.gameObject.AddComponent<Image>();
                orbImg.sprite = db.uiPhaseOrbFull ? db.uiPhaseOrbFull : db.uiHpPipFull;
                orbImg.color = Color.white;
                orbImg.preserveAspect = true;
                orbImg.raycastTarget = false;
                hud.bossPhaseOrbs[i] = orbImg;
            }

            hud.bossPhaseText = CreateUiText("BossPhaseText", bRoot, font, "PHASE 1/3", 12, FontStyle.Bold, TextAnchor.MiddleRight, new Color(0.95f, 0.78f, 0.62f, 0.90f), Vector2.zero, Vector2.zero);
            var ptRt = hud.bossPhaseText.rectTransform;
            ptRt.anchorMin = new Vector2(0.62f, 1f); ptRt.anchorMax = new Vector2(1f, 1f);
            ptRt.offsetMin = new Vector2(0f, -38f); ptRt.offsetMax = new Vector2(-18f, -14f);

            // 3x pixel scale of 220x14 Ui_BossBar_Frame (660x42, cutout inset 21px X / 12px Y)
            var bBarSlot = CreateUiRect("BossHpSlot", bRoot, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(52f, 2f), new Vector2(660f, 42f));
            var bBg = CreateUiImage("BossHpBg", bBarSlot, new Color(0.05f, 0.03f, 0.05f, 0.96f), Vector2.zero, Vector2.one, new Vector2(21f, 12f), new Vector2(-21f, -12f));
            bBg.raycastTarget = false;
            hud.bossDamageTrailFill = CreateUiImage("BossDamageTrail", bBg.transform, new Color(1f, 0.88f, 0.62f, 0.92f), Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            hud.bossDamageTrailFill.raycastTarget = false;
            hud.bossHpFill = CreateUiImage("BossHpFill", bBg.transform, new Color(0.84f, 0.14f, 0.22f, 1f), Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            hud.bossHpFill.raycastTarget = false;
            var bFrameImg = CreateUiImage("BossHpFrame", bBarSlot, Color.white, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            bFrameImg.sprite = db.uiBossBarFrame;
            bFrameImg.raycastTarget = false;

            // Crest icon
            var crestRt = CreateUiRect("BossCrestMedallion", bRoot, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, -12f), new Vector2(72f, 72f));
            var crestImg = crestRt.gameObject.AddComponent<Image>();
            crestImg.sprite = db.uiBossCrestMedallion ? db.uiBossCrestMedallion : db.uiBossCrest;
            crestImg.preserveAspect = true;
            crestImg.raycastTarget = false;

            // Top right: easy parry toggle (P)
            var epRt = CreateUiRect("EasyParryToggle", canvasGo.transform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-18f, -16f), new Vector2(174f, 30f));
            var epBorder = CreateUiImage("EasyParryBorder", epRt, new Color(0.28f, 0.56f, 0.52f, 0.90f), Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var epBg = CreateUiImage("EasyParryBg", epBorder.transform, new Color(0.06f, 0.10f, 0.14f, 0.86f), Vector2.zero, Vector2.one, new Vector2(2f, 2f), new Vector2(-2f, -2f));
            var epBtn = epRt.gameObject.AddComponent<Button>();
            epBtn.targetGraphic = epBg;
            hud.easyParryButton = epBtn;
            hud.easyParryBg = epBg;
            hud.easyParryText = CreateUiText("EasyParryLabel", epBg.transform, font, "EASY PARRY: OFF  [P]", 11, FontStyle.Bold, TextAnchor.MiddleCenter, new Color(0.76f, 0.84f, 0.88f, 0.9f), Vector2.zero, Vector2.zero);

            // Control hints (hidden in cutscenes)
            var ctrlBg = CreateUiImage("ControlsBar", canvasGo.transform, new Color(0.02f, 0.04f, 0.06f, 0.68f), new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(12f, 6f), new Vector2(-12f, 30f));
            ctrlBg.raycastTarget = false;
            hud.controlsText = CreateUiText("ControlsText", ctrlBg.transform, font,
                "A/D Move · Space Jump(×2) · Shift/K Dodge · L/RMB Parry · J/LMB Sword (W:Up / Air+S:Pogo) · E Dash · F Fatal Draw (full magic) · P Easy Parry · 1/2/3 Phase · T Tutorial · R Restart",
                12, FontStyle.Normal, TextAnchor.MiddleCenter, new Color(0.90f, 0.94f, 0.95f, 0.92f), Vector2.zero, Vector2.zero);

            // End screen: result title and Restart
            var endOverlay = CreateUiImage("EndGamePanel", canvasGo.transform, new Color(0.01f, 0.02f, 0.04f, 0.74f), Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            hud.endGamePanel = endOverlay.gameObject;

            var endArtRt = CreateUiRect("EndGameTitleArt", endOverlay.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 52f), new Vector2(520f, 115f));
            var endArtImg = endArtRt.gameObject.AddComponent<Image>();
            endArtImg.sprite = db.uiEndYouWin;
            endArtImg.preserveAspect = true;
            endArtImg.raycastTarget = false;
            hud.endGameTitleImage = endArtImg;

            var btnRt = CreateUiRect("RestartButton", endOverlay.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -58f), new Vector2(258f, 60f));
            var btnImg = btnRt.gameObject.AddComponent<Image>();
            btnImg.sprite = db.uiBtnRestart;
            btnImg.preserveAspect = true;
            btnImg.color = Color.white;
            var btn = btnImg.gameObject.AddComponent<Button>();
            btn.targetGraphic = btnImg;
            var colors = btn.colors;
            colors.normalColor = new Color(0.92f, 0.96f, 0.94f, 1f);
            colors.highlightedColor = new Color(1.0f, 1.0f, 1.0f, 1f);
            colors.pressedColor = new Color(0.70f, 0.85f, 0.78f, 1f);
            btn.colors = colors;
            hud.restartButton = btn;

            endOverlay.gameObject.SetActive(false);
            return hud;
        }

        static RectTransform CreateUiRect(string name, Transform parent, Vector2 aMin, Vector2 aMax, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchorMin = aMin;
            rt.anchorMax = aMax;
            rt.pivot = pivot;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            return rt;
        }

        static Image CreateUiImage(string name, Transform parent, Color col, Vector2 aMin, Vector2 aMax, Vector2 oMin, Vector2 oMax)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchorMin = aMin;
            rt.anchorMax = aMax;
            rt.offsetMin = oMin;
            rt.offsetMax = oMax;
            var img = go.AddComponent<Image>();
            img.color = col;
            return img;
        }

        static Text CreateUiText(string name, Transform parent, Font font, string label, int size, FontStyle style, TextAnchor align, Color col, Vector2 oMin, Vector2 oMax)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = oMin;
            rt.offsetMax = oMax;
            var txt = go.AddComponent<Text>();
            txt.font = font;
            txt.text = label;
            txt.fontSize = size;
            txt.fontStyle = style;
            txt.alignment = align;
            txt.color = col;
            txt.raycastTarget = false;
            return txt;
        }

        static void ConfigureBuildSettings()
        {
            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene("Assets/Duel/Scenes/Arena.unity", true)
            };
        }

        /// <summary>Edit-mode check of the whole fight: boss moves, player attacks, parry, Fatal Draw, phases, cutscenes, reset.</summary>
        public static void VerifyAll()
        {
            var scene = EditorSceneManager.OpenScene("Assets/Duel/Scenes/Arena.unity", OpenSceneMode.Single);
            var dir = UnityEngine.Object.FindObjectOfType<BossFightDirector>();
            if (!dir || !dir.db) throw new Exception("VERIFY FAIL: BossFightDirector or BossDatabase missing");

            // 1. Sprites and sounds are loaded
            int bossClips = 0;
            foreach (BossMove m in Enum.GetValues(typeof(BossMove)))
            {
                var c = dir.db.GetBossClip(m);
                if (c == null || c.frames == null || c.frames.Length == 0)
                    throw new Exception($"VERIFY FAIL: BossClip missing for {m}");
                bossClips++;
            }
            if (!dir.db.musicPhase1 || !dir.db.musicPhase2 || !dir.db.musicPhase3 || !dir.db.musicTension)
                throw new Exception("VERIFY FAIL: Dynamic music clips missing");

            // 2. Set up the systems and step the fight at 60 Hz
            dir.audioSys.Init(dir.db);
            dir.arenaCam.Init(Camera.main);
            dir.vfx.Init(dir.db, Camera.main, dir.waterMesh);
            dir.player.Init(dir.db, dir.audioSys, dir.vfx, dir.arenaCam);
            dir.boss.Init(dir.db, dir.audioSys, dir.vfx, dir.arenaCam);
            dir.StartFight(playIntro: false);

            var idle = new PlayerFighter.InputSnapshot();

            // 3. Every boss move hits the player
            foreach (BossMove move in Enum.GetValues(typeof(BossMove)))
            {
                dir.StartFight(playIntro: false);
                dir.player.pos = new Vector2(0f, PlayerFighter.OriginOffsetY);
                dir.boss.pos = new Vector2(move == BossMove.Uppercut ? 0.5f : 1.5f, BossFighter.OriginOffsetY);
                if (move == BossMove.Uppercut) dir.player.pos = new Vector2(0.5f, 3.0f);
                dir.boss.StartMove(move, dir.player);
                if (move == BossMove.Teleport) dir.boss.dashAttackChargeAlarm = 50;

                float startHp = dir.player.hp;
                int particlesBefore = dir.particles ? dir.particles.emittedTotal : 0;
                bool damaged = false;
                for (int f = 0; f < 260; f++)
                {
                    if (move == BossMove.Uppercut) dir.player.pos = new Vector2(dir.boss.pos.x + 0.3f, 3.0f);
                    if (move == BossMove.Slam) dir.player.pos = new Vector2(dir.boss.pos.x + 1.5f, PlayerFighter.OriginOffsetY);
                    if (move == BossMove.Teleport && dir.boss.subPhase == 2) dir.player.pos = new Vector2(dir.boss.pos.x + dir.boss.facing * 0.5f, PlayerFighter.OriginOffsetY);
                    dir.StepSimulation60Hz(idle);
                    if (dir.player.hp < startHp) { damaged = true; break; }
                }
                if (!damaged)
                    throw new Exception($"VERIFY FAIL: BossMove {move} did not land damage on player");
                if (!dir.particles || dir.particles.emittedTotal <= particlesBefore)
                    throw new Exception($"VERIFY FAIL: BossMove {move} emitted no attack particles");
                Debug.Log($"[VERIFY OK] BossMove {move} dealt {startHp - dir.player.hp:0.#} damage.");
            }

            // 4. Player sword combo and parry
            dir.StartFight(playIntro: false);
            dir.player.pos = new Vector2(0f, PlayerFighter.OriginOffsetY);
            dir.boss.pos = new Vector2(1.4f, BossFighter.OriginOffsetY);
            float bHp0 = dir.boss.hp;
            var atkInp = new PlayerFighter.InputSnapshot { attackPressed = true };
            dir.StepSimulation60Hz(atkInp);
            for (int f = 0; f < 8; f++) dir.StepSimulation60Hz(idle);
            if (dir.boss.hp >= bHp0) throw new Exception("VERIFY FAIL: Player Slash1 did not damage boss");

            // With the boss hurtbox collider off, the same hit must miss: Physics2D decides.
            if (!dir.particles || !dir.particles.playerSlash || !dir.particles.bossSlash || !dir.particles.orbTrail)
                throw new Exception("VERIFY FAIL: ArenaParticles / Particle Systems missing in scene");
            if (dir.particles.emittedTotal <= 0)
                throw new Exception("VERIFY FAIL: Slash1 emitted no particles");
            dir.StartFight(playIntro: false);
            dir.player.pos = new Vector2(0f, PlayerFighter.OriginOffsetY);
            dir.boss.pos = new Vector2(1.4f, BossFighter.OriginOffsetY);
            dir.physicsSync.bossHurtCollider.enabled = false;
            float bHpNoCollider = dir.boss.hp;
            dir.StepSimulation60Hz(atkInp);
            for (int f = 0; f < 8; f++) dir.StepSimulation60Hz(idle);
            dir.physicsSync.bossHurtCollider.enabled = true;
            if (dir.boss.hp < bHpNoCollider)
                throw new Exception("VERIFY FAIL: Slash1 hit the boss without its Physics2D hurtbox collider");
            if (!dir.physicsSync.playerHitTrigger.GetComponent<HitboxTriggerRelay>() || !dir.physicsSync.bossHitTrigger.GetComponent<HitboxTriggerRelay>())
                throw new Exception("VERIFY FAIL: HitboxTriggerRelay missing on the hitbox triggers");
            Debug.Log($"[VERIFY OK] Hits are decided by Physics2D colliders; attack Particle Systems emitted {dir.particles.emittedTotal} particles.");

            // Parry on the first frame of the glint
            if (dir.db.uiWarnUnparry == null || dir.db.sfxParryGlint == null)
                throw new Exception("VERIFY FAIL: parry warning assets missing");
            if (dir.db.atkBossSlam.canParry || dir.db.atkBossCounter.canParry)
                throw new Exception("VERIFY FAIL: Slam and Counter must have canParry = false");

            // Parry window: 11 frames normal, 18 with easy parry
            dir.SetEasyParry(false);
            dir.StartFight(playIntro: false);
            dir.player.pos = new Vector2(0f, PlayerFighter.OriginOffsetY);
            dir.boss.pos = new Vector2(2.0f, BossFighter.OriginOffsetY);
            dir.boss.StartMove(BossMove.StringHigh, dir.player);
            bool parriedStd = false;
            for (int f = 0; f < 60; f++)
            {
                var pInp = f == 33 ? new PlayerFighter.InputSnapshot { parryPressed = true } : idle;
                dir.StepSimulation60Hz(pInp);
                if (dir.boss.IsParryStunned) { parriedStd = true; break; }
            }
            if (!parriedStd) throw new Exception("VERIFY FAIL: Standard 11f Parry (f33) did not stun boss");

            dir.SetEasyParry(true);
            dir.StartFight(playIntro: false);
            dir.player.pos = new Vector2(0f, PlayerFighter.OriginOffsetY);
            dir.boss.pos = new Vector2(2.0f, BossFighter.OriginOffsetY);
            dir.boss.StartMove(BossMove.StringHigh, dir.player);
            bool parriedEasy = false;
            for (int f = 0; f < 60; f++)
            {
                var pInp = f == 26 ? new PlayerFighter.InputSnapshot { parryPressed = true } : idle;
                dir.StepSimulation60Hz(pInp);
                if (dir.boss.IsParryStunned) { parriedEasy = true; break; }
            }
            if (!parriedEasy) throw new Exception("VERIFY FAIL: Easy Parry 18f (f26) did not stun boss");
            dir.SetEasyParry(false);
            Debug.Log("[VERIFY OK] Parry window: 11 frames normal, 18 with easy parry");

            // Counter can't be parried
            dir.StartFight(playIntro: false);
            dir.player.pos = new Vector2(0f, PlayerFighter.OriginOffsetY);
            dir.boss.pos = new Vector2(1.5f, BossFighter.OriginOffsetY);
            dir.boss.StartMove(BossMove.Counter, dir.player);
            float pHpBeforeCounter = dir.player.hp;
            for (int f = 0; f < 95; f++)
            {
                var pInp = f == 75 ? new PlayerFighter.InputSnapshot { parryPressed = true } : idle;
                dir.StepSimulation60Hz(pInp);
                if (dir.boss.IsParryStunned) throw new Exception("VERIFY FAIL: Unparryable Boss_Counter was parried");
            }
            if (dir.player.hp >= pHpBeforeCounter)
                throw new Exception("VERIFY FAIL: Unparryable Boss_Counter did not hit parrying player");
            Debug.Log("[VERIFY OK] Boss_Counter (red X) cannot be parried");

            // Phases: each bar empties, refills, next phase
            dir.StartFight(playIntro: false);
            dir.player.invulnFrames = 300;
            if (dir.boss.currentPhase != 1 || dir.parallax.TargetAtmospherePhase != 1)
                throw new Exception("VERIFY FAIL: Fight did not start in Phase 1");
            dir.boss.TakeDamage(dir.boss.hp + 5f, 0f, 0f, 1f, dir.player);
            if (!dir.boss.IsPhaseTransitioning || dir.boss.IsDefeated)
                throw new Exception("VERIFY FAIL: Phase 1 HP->0 did not trigger PhaseTransition");
            for (int f = 0; f < 75; f++) dir.StepSimulation60Hz(idle);
            if (dir.boss.currentPhase != 2 || dir.boss.hp < dir.boss.maxHp - 0.1f || dir.parallax.TargetAtmospherePhase != 2)
                throw new Exception($"VERIFY FAIL: Phase 1->2 failed: phase={dir.boss.currentPhase} hp={dir.boss.hp}/{dir.boss.maxHp} bg={dir.parallax.TargetAtmospherePhase}");
            if (dir.cutscene == BossFightDirector.CutsceneMode.DefeatSequence)
                throw new Exception("VERIFY FAIL: Phase 1->2 prematurely triggered DefeatSequence");
            Debug.Log("[VERIFY OK] Phase 1 at 0 HP: phase 2 starts, the bar refills, the background changes");

            dir.player.invulnFrames = 300;
            dir.boss.TakeDamage(dir.boss.hp + 5f, 0f, 0f, 1f, dir.player);
            if (!dir.boss.IsPhaseTransitioning)
                throw new Exception("VERIFY FAIL: Phase 2 HP->0 did not trigger Phase 3 transition");
            for (int f = 0; f < 75; f++) dir.StepSimulation60Hz(idle);
            if (dir.boss.currentPhase != 3 || dir.boss.hp < dir.boss.maxHp - 0.1f || dir.parallax.TargetAtmospherePhase != 3)
                throw new Exception($"VERIFY FAIL: Phase 2->3 failed: phase={dir.boss.currentPhase} hp={dir.boss.hp}/{dir.boss.maxHp} bg={dir.parallax.TargetAtmospherePhase}");
            Debug.Log("[VERIFY OK] Phase 2 at 0 HP: phase 3 starts, the bar refills, the background changes");

            // Phase 3 slam calls six lightning strikes
            dir.vfx.ClearAll();
            dir.boss.currentPhase = 3;
            dir.boss.StartMove(BossMove.Slam, dir.player);
            for (int f = 0; f < 10; f++) dir.StepSimulation60Hz(idle);
            if (dir.vfx.lightnings.Count < 6)
                throw new Exception($"VERIFY FAIL: Phase 3 Slam expected 6 lightnings, got {dir.vfx.lightnings.Count}");
            Debug.Log($"[VERIFY OK] Phase 3 Slam spawned {dir.vfx.lightnings.Count} arena lightnings");

            // Fatal Draw (F, full magic): empties the bar, freezes the crane, hits hard, then time runs again
            dir.StartFight(playIntro: false);
            dir.player.magic = 99f;
            dir.StepSimulation60Hz(new PlayerFighter.InputSnapshot { fatalDrawPressed = true });
            if (dir.player.InFatalDraw) throw new Exception("VERIFY FAIL: Fatal Draw started without a full magic bar");
            for (int f = 0; f < 30; f++) dir.StepSimulation60Hz(idle);
            dir.player.magic = 100f;
            dir.player.pos = new Vector2(-0.5f, PlayerFighter.OriginOffsetY);
            dir.boss.pos = new Vector2(0.8f, BossFighter.OriginOffsetY);
            dir.boss.attackCD = 10000f;
            float bHpBeforeFatal = dir.boss.hp;
            dir.StepSimulation60Hz(new PlayerFighter.InputSnapshot { fatalDrawPressed = true });
            if (!dir.player.InFatalDraw) throw new Exception("VERIFY FAIL: Fatal Draw did not start");
            if (dir.player.magic != 0f) throw new Exception($"VERIFY FAIL: Fatal Draw should empty magic, got {dir.player.magic}");
            Vector2 bossFrozenPos = dir.boss.pos;
            int bossAnimFrozen = (int)dir.boss.anim.index;
            bool sealSeen = false;
            for (int f = 0; f < 80 && dir.player.InFatalDraw; f++)
            {
                dir.StepSimulation60Hz(idle);
                sealSeen |= dir.vfx.IsFatalSealActive;
                if (dir.player.InFatalDraw && (dir.boss.pos != bossFrozenPos || (int)dir.boss.anim.index != bossAnimFrozen))
                    throw new Exception("VERIFY FAIL: crane moved during Fatal Draw");
            }
            if (dir.player.InFatalDraw) throw new Exception("VERIFY FAIL: Fatal Draw never ended");
            float fatalDmg = bHpBeforeFatal - dir.boss.hp;
            if (fatalDmg < dir.db.atkPlayerFatalDraw.damage - 0.01f) throw new Exception($"VERIFY FAIL: Fatal Draw dealt {fatalDmg}");
            if (!sealSeen) throw new Exception("VERIFY FAIL: Fatal Draw seal not shown");
            Debug.Log($"[VERIFY OK] Fatal Draw froze the crane and hit for {fatalDmg:F1}");

            // Finisher on a stunned crane with a full bar turns into Fatal Draw; without it stays a finisher
            foreach (bool full in new[] { true, false })
            {
                dir.StartFight(playIntro: false);
                dir.player.pos = new Vector2(-0.5f, PlayerFighter.OriginOffsetY);
                dir.boss.pos = new Vector2(0.8f, BossFighter.OriginOffsetY);
                dir.boss.OnParried();
                if (!dir.boss.IsParryStunned) throw new Exception("VERIFY FAIL: OnParried did not stun the crane");
                dir.player.magic = full ? 100f : 50f;
                dir.StepSimulation60Hz(new PlayerFighter.InputSnapshot { attackPressed = true });
                var want = full ? PlayerFighter.State.FatalDraw : PlayerFighter.State.AttackFinisher;
                if (dir.player.state != want) throw new Exception($"VERIFY FAIL: finisher with magic {(full ? 100 : 50)} gave {dir.player.state}, expected {want}");
            }
            Debug.Log("[VERIFY OK] Finisher becomes Fatal Draw only with a full magic bar");

            VerifyBossOrb(dir);
            VerifyShortcuts(dir);

            // Restart restores full HP
            dir.StartFight(playIntro: false);
            if (Mathf.Abs(dir.boss.hp - dir.boss.maxHp) > 0.01f || Mathf.Abs(dir.player.hp - dir.player.maxHp) > 0.01f)
                throw new Exception("VERIFY FAIL: Reset did not restore full HP");

            // Intro cutscene ends in live combat
            if (dir.db.playerIntro == null || dir.db.playerIntro.frames.Length != 79)
                throw new Exception($"VERIFY FAIL: Player_Intro expected 79 frames, got {dir.db.playerIntro?.frames?.Length}");

            if (dir.db.bossDead == null || dir.db.bossDead.frames == null || dir.db.bossDead.frames.Length != 14)
                throw new Exception($"VERIFY FAIL: Boss_Dead expected 14 frames, got {dir.db.bossDead?.frames?.Length}");

            dir.StartFight(playIntro: true);
            if (dir.cutscene != BossFightDirector.CutsceneMode.IntroApproach)
                throw new Exception("VERIFY FAIL: StartFight(true) did not enter IntroApproach");
            for (int f = 0; f < 320; f++)
            {
                dir.StepSimulation60Hz(idle);
                if (dir.cutscene == BossFightDirector.CutsceneMode.None) break;
            }
            if (dir.cutscene != BossFightDirector.CutsceneMode.None)
                throw new Exception($"VERIFY FAIL: Intro cutscene did not transition to combat (still {dir.cutscene})");
            Debug.Log("[VERIFY OK] Intro cutscene ends in live combat");

            // Defeat cutscene only after phase 3 reaches 0
            dir.boss.currentPhase = BossFighter.MaxPhases;
            dir.boss.TakeDamage(dir.boss.hp + 5f, 0f, 0f, 1f, dir.player);
            dir.StepSimulation60Hz(idle);
            if (dir.cutscene != BossFightDirector.CutsceneMode.DefeatSequence)
                throw new Exception("VERIFY FAIL: Phase 3 boss hp<=0 did not trigger DefeatSequence");
            float openingSize = 0f;
            var sky = dir.parallax.layers[0];
            const int pause = 180; // the frog's 3 s standing pause (BossFightDirector.BreathTicks)
            for (int tick = 1; tick <= 765 + pause; tick++)
            {
                dir.StepSimulation60Hz(idle);
                float size = dir.arenaCam.mainCam.orthographicSize;
                if (tick == 252 + pause) openingSize = size;
                if (tick == 508 + pause)
                {
                    var material = sky.renderers[0].sharedMaterial;
                    if (Mathf.Abs(size / openingSize - 0.75f) > 0.005f ||
                        material.shader.name != "Duel/SanctuaryWave" ||
                        Mathf.Abs(material.GetVector("_WaveShape").w - 0.5f) > 0.005f)
                        throw new Exception("VERIFY FAIL: Zoom and landscape missed the flute midpoint.");
                }
                if (tick < 764 + pause && dir.IsVictory)
                    throw new Exception("VERIFY FAIL: Victory UI interrupted the solo.");
                // The real Boss object plays the death (Animator Dead state in play mode), then vanishes.
                if (tick == 100 && (dir.boss.anim.clip != dir.db.bossDead || !dir.boss.sr.enabled))
                    throw new Exception("VERIFY FAIL: Boss object is not playing Boss_Dead during the defeat cutscene");
                if (tick == 160 && dir.boss.sr.enabled)
                    throw new Exception("VERIFY FAIL: Boss did not vanish after its death animation");
            }
            var endingCamera = dir.arenaCam.mainCam;
            if (Mathf.Abs(endingCamera.orthographicSize * 2f - openingSize) > 0.001f ||
                sky.renderers[0].sprite != sky.phase4Sprite || sky.renderers[0].sharedMaterial != sky.originalMaterial)
                throw new Exception("VERIFY FAIL: Final note did not resolve the 2x shot and spring landscape.");
            Vector3 restingPosition = endingCamera.transform.position;
            for (int f = 0; f < 150; f++) dir.StepSimulation60Hz(idle);
            if (Vector3.Distance(restingPosition, endingCamera.transform.position) < 0.01f)
                throw new Exception("VERIFY FAIL: No cinematic sway after the solo.");
            if (!dir.IsVictory)
                throw new Exception("VERIFY FAIL: DefeatSequence did not complete to Victory");
            if (dir.db.playerFlute == null || dir.db.playerFlute.frames == null || dir.db.playerFlute.frames.Length != 10)
                throw new Exception($"VERIFY FAIL: Player_Flute expected 10 frames, got {dir.db.playerFlute?.frames?.Length}");
            if (dir.parallax.TargetAtmospherePhase != 4)
                throw new Exception($"VERIFY FAIL: Ending flute epilogue did not switch to the ending background (phase={dir.parallax.TargetAtmospherePhase})");
            Debug.Log("[VERIFY OK] Defeat cutscene and flute ending reach the win screen");

            // Parallax, physics, HUD, hurt and dead clips
            if (!dir.parallax || dir.parallax.layers.Count < 4)
                throw new Exception("VERIFY FAIL: ArenaParallax missing 4 layers");
            if (!dir.physicsSync || !dir.physicsSync.playerRb || !dir.physicsSync.bossRb || !dir.physicsSync.playerHitTrigger || !dir.physicsSync.bossHitTrigger)
                throw new Exception("VERIFY FAIL: ArenaPhysics2D Rigidbody2D/Trigger components missing");
            if (!dir.canvasHud || !dir.canvasHud.endGamePanel || !dir.canvasHud.restartButton)
                throw new Exception("VERIFY FAIL: ArenaCanvasHud UI elements missing");
            if (dir.db.playerHurt == null || dir.db.playerHurt.frames.Length < 3 || dir.db.playerDead == null || dir.db.playerDead.frames.Length < 3)
                throw new Exception($"VERIFY FAIL: Expected 3-frame Player_Hurt/Player_Dead, got hurt={dir.db.playerHurt?.frames.Length} dead={dir.db.playerDead?.frames.Length}");
            dir.physicsSync.SyncAll();
            dir.canvasHud.Refresh();
            if (!dir.canvasHud.endGamePanel.activeSelf)
                throw new Exception("VERIFY FAIL: EndGamePanel did not activate on Victory");
            dir.RestartFromUi();
            dir.canvasHud.Refresh();
            if (Mathf.Abs(endingCamera.orthographicSize - dir.arenaCam.baseOrthoSize) > 0.001f ||
                sky.renderers[0].sprite != sky.phase1Sprite)
                throw new Exception("VERIFY FAIL: Restart did not restore the arena camera and sky.");
            if (dir.canvasHud.endGamePanel.activeSelf)
                throw new Exception("VERIFY FAIL: EndGamePanel did not hide on RestartFromUi");
            Debug.Log("[VERIFY OK] Parallax, physics, HUD, music, hurt and dead clips");

            Debug.Log($"[VERIFY ALL PASSED] {bossClips} boss moves, player combat, parry, Fatal Draw, phases, cutscenes and reset OK");
        }

        // Review keys pressed at awkward moments: phase keys in the tutorial, T in a cutscene
        static void VerifyShortcuts(BossFightDirector dir)
        {
            if (!dir.tutorial) dir.tutorial = dir.GetComponent<ArenaTutorial>();
            if (!dir.tutorial) dir.tutorial = dir.gameObject.AddComponent<ArenaTutorial>();
            var failures = new System.Collections.Generic.List<string>();
            dir.EnsureCutsceneActors();
            var crane = dir.transform.Find("CutsceneBossActor").GetComponent<SpriteRenderer>();
            var frog = dir.transform.Find("CutscenePlayerActor").GetComponent<SpriteRenderer>();

            for (int phase = 1; phase <= BossFighter.MaxPhases; phase++)
            {
                dir.StartFight(playIntro: false);
                dir.tutorial.BeginTutorial(dir);
                dir.SwitchToPhase(phase);
                if (!dir.audioSys.IsBossMusicActive) failures.Add($"no music after key {phase} in the tutorial");
            }

            dir.StartFight(playIntro: false);
            dir.TriggerDefeatCutscene();
            dir.tutorial.BeginTutorial(dir);
            if (dir.IsFightOver) failures.Add("end screen stays up after T in the ending");
            if (frog.enabled) failures.Add("second frog stays after T in the ending");

            dir.StartFight(playIntro: true);
            for (int f = 0; f < 1200 && !crane.enabled; f++) dir.StepSimulation60Hz(default);
            if (!crane.enabled) failures.Add("intro crane never appeared");
            dir.tutorial.BeginTutorial(dir);
            if (crane.enabled) failures.Add("second crane stays after T in the intro");

            dir.StartFight(playIntro: false);
            if (failures.Count > 0) throw new Exception("VERIFY FAIL: " + string.Join("; ", failures));
            Debug.Log("[VERIFY OK] Phase keys start the music from the tutorial; T leaves nothing behind from a cutscene");
        }

        static void VerifyBossOrb(BossFightDirector dir)
        {
            dir.StartFight(false);
            var player = dir.player;
            var boss = dir.boss;
            // Keep the crane in range with no melee, so only the orb can hit
            player.pos = new Vector2(0f, PlayerFighter.OriginOffsetY);
            boss.pos = new Vector2(4f, BossFighter.OriginOffsetY);
            boss.attackCD = 10000f;
            for (int tick = 1; tick <= 360; tick++)
            {
                dir.StepSimulation60Hz(default);
                if (tick < 180 && dir.orbs.Count != 0) throw new Exception("VERIFY FAIL: early boss orb");
                if (tick == 180 || tick == 360)
                {
                    if (dir.orbs.Count != 1) throw new Exception($"VERIFY FAIL: missing boss orb at {tick}");
                    var orb = dir.orbs[0];
                    var props = new MaterialPropertyBlock();
                    orb.sr.GetPropertyBlock(props);
                    if (orb.team != Team.Boss || orb.vel.x >= 0f || orb.sr.sprite != dir.db.playerSkillThrowOrb.frames[0]
                        || !orb.sr.sharedMaterial.HasProperty("_SwapRedGreen") || props.GetFloat("_SwapRedGreen") != 1f)
                        throw new Exception("VERIFY FAIL: incorrect boss orb direction, sprite or red palette");
                }
            }
            if (player.hp != player.maxHp - dir.db.atkPlayerSkillThrow.damage)
                throw new Exception("VERIFY FAIL: first boss orb did not deal the expected damage");

            player.TakeDamage(player.maxHp, 0f, 0f, -1f);
            for (int tick = 0; tick < 361; tick++)
            {
                dir.StepSimulation60Hz(default);
                if (!dir.IsFightOver || dir.orbs.Count != 0) throw new Exception("VERIFY FAIL: boss orb after loss");
            }

            foreach (int laterPhase in new[] { 2, 3 })
            {
                dir.RestartFromUi();
                boss.attackCD = 10000f;
                player.invulnFrames = 10000;
                boss.currentPhase = laterPhase;
                int fired = 0;
                for (int tick = 1; tick <= 200; tick++)
                {
                    int before = dir.orbs.Count;
                    dir.StepSimulation60Hz(default);
                    if (tick < 180 && dir.orbs.Count != 0) throw new Exception("VERIFY FAIL: boss orb before cooldown");
                    if (dir.orbs.Count > before) fired++;
                }
                if (fired == 0) throw new Exception($"VERIFY FAIL: no boss orb in Phase {laterPhase}");
            }
            Debug.Log("[VERIFY OK] Red orbs fire every 3 s in all three phases, damage the player through Physics2D, and clear on loss.");
        }

        public static void BuildMacVerify()
        {
            var opts = new BuildPlayerOptions
            {
                scenes = new[] { "Assets/Duel/Scenes/Arena.unity" },
                locationPathName = Path.Combine(Path.GetTempPath(), "ArenaVerify.app"),
                target = BuildTarget.StandaloneOSX,
                options = BuildOptions.None
            };
            var report = BuildPipeline.BuildPlayer(opts);
            if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
                throw new Exception("MAC BUILD FAILED: " + report.summary.result);
            Debug.Log($"[MAC BUILD SUCCEEDED] Size={report.summary.totalSize} bytes, Errors={report.summary.totalErrors}");
        }

        // Clean only the target subfolder so building one platform preserves the other release.
        public static void BuildReleaseMac()
        {
            const string outputDir = "/tmp/FrogVsCrane-Build/macOS";
            if (Directory.Exists(outputDir))
                Directory.Delete(outputDir, recursive: true);
            Directory.CreateDirectory(outputDir);

            var summary = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { "Assets/Duel/Scenes/Arena.unity" },
                locationPathName = Path.Combine(outputDir, "Frog vs Crane.app"),
                target = BuildTarget.StandaloneOSX,
                options = BuildOptions.None
            }).summary;
            Debug.Log($"[MAC RELEASE {summary.result}] Size={summary.totalSize} bytes, Errors={summary.totalErrors}");
            if (summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
                throw new Exception("MAC RELEASE FAILED: " + summary.result);
        }

        public static void BuildReleaseWindows()
        {
            const string outputDir = "/tmp/FrogVsCrane-Build/Windows";
            if (Directory.Exists(outputDir))
                Directory.Delete(outputDir, recursive: true);
            Directory.CreateDirectory(outputDir);

            var summary = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { "Assets/Duel/Scenes/Arena.unity" },
                locationPathName = Path.Combine(outputDir, "Frog vs Crane.exe"),
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None
            }).summary;
            Debug.Log($"[WINDOWS RELEASE {summary.result}] Size={summary.totalSize} bytes, Errors={summary.totalErrors}");
            if (summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
                throw new Exception("WINDOWS RELEASE FAILED: " + summary.result);
        }
    }
}
#endif
