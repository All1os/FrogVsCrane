using UnityEngine;

namespace DuelPrep
{
    /// <summary>All clips, sounds, sprites and attack values in one asset.</summary>
    [CreateAssetMenu(menuName = "Duel/Arena Boss Database")]
    public class BossFightDatabase : ScriptableObject
    {
        public const float PPU = 32f;
        public const float FPS = 60f;

        [Header("Arena")]
        public Sprite arenaSkyDark;
        public Sprite arenaSkyBase;
        public Sprite parallaxFar;
        public Sprite parallaxMid;
        public Sprite parallaxNear;
        public Sprite parallaxSkyP2;
        public Sprite parallaxFarP2;
        public Sprite parallaxMidP2;
        public Sprite parallaxNearP2;
        public Sprite parallaxSkyP3;
        public Sprite parallaxFarP3;
        public Sprite parallaxMidP3;
        public Sprite parallaxNearP3;
        public Sprite parallaxSkyP4;
        public Sprite parallaxFarP4;
        public Sprite parallaxMidP4;
        public Sprite parallaxNearP4;
        public Sprite uiHpPipFull;
        public Sprite uiHpPipEmpty;
        public Sprite uiMagicRune;
        public Sprite uiBossCrest;
        public Sprite uiTitleBossIntro;
        public Sprite uiTitleBossDefeat;
        public Sprite uiPlayerHudPlate;
        public Sprite uiMagicBarFrame;
        public Sprite uiBossBarFrame;
        public Sprite uiBossCrestMedallion;
        public Sprite uiEndYouWin;
        public Sprite uiEndYouLose;
        public Sprite uiBtnRestart;
        public Sprite uiTutorialScroll;
        public Sprite uiBtnSkip;
        public Sprite uiDotDone;
        public Sprite uiDotActive;
        public Sprite uiDotIdle;
        public Sprite uiWarnUnparry;
        public Sprite uiPhaseOrbFull;
        public Sprite uiPhaseOrbEmpty;
        public Texture2D bossPalette;
        public Texture2D playerPalette;
        public Material bossMaterial;
        public Material playerMaterial;
        public Material waterMaterial;
        public Material additiveMaterial;
        public Sprite vfxFatalDrawSeal;

        [Header("Boss clips")]
        public SpriteClip bossStand;
        public SpriteClip bossRun;
        public SpriteClip bossFall;
        public SpriteClip bossHurt;
        public SpriteClip bossLaunch;
        public SpriteClip bossEscape;
        public SpriteClip bossStringHigh;
        public SpriteClip bossStringLow;
        public SpriteClip bossHigh;
        public SpriteClip bossLow;
        public SpriteClip bossDash;
        public SpriteClip bossDashFollow;
        public SpriteClip bossSlam;
        public SpriteClip bossUppercut;
        public SpriteClip bossTeleport;
        public SpriteClip bossTeleportFlash;
        public SpriteClip bossTeleportDash;
        public SpriteClip bossCounter;
        // Boss death clip, built in the editor (BossArenaSetup.ComposeBossDead)
        public SpriteClip bossDead;

        [Header("Player clips")]
        public SpriteClip playerStand;
        public SpriteClip playerRun;
        public SpriteClip playerJump;
        public SpriteClip playerJumpDouble;
        public SpriteClip playerFall;
        public SpriteClip playerDuck;
        public SpriteClip playerDodge;
        public SpriteClip playerParry;
        public SpriteClip playerStandParry;
        public SpriteClip playerBackDeflect;
        public SpriteClip playerHurt;
        public SpriteClip playerDead;
        public SpriteClip playerAttackR1;
        public SpriteClip playerAttackR2;
        public SpriteClip playerAttackR2Double;
        public SpriteClip playerAttackUp;
        public SpriteClip playerAttackAirDown;
        public SpriteClip playerAttackDash;
        public SpriteClip playerAttackFinisher;
        public SpriteClip playerAttackFinisherSwing1;
        public SpriteClip playerAttackFinisherSwing2;
        public SpriteClip playerSkillThrowOrb;
        public SpriteClip playerIntro;
        public SpriteClip playerFlute;

        [Header("Effect clips")]
        public SpriteClip vfxHit;
        public SpriteClip vfxEscape;
        public SpriteClip vfxLightningBolt;
        public SpriteClip vfxLightningFlash;
        public SpriteClip vfxPetal;

        [Header("Music: phase layers and the ending")]
        public AudioClip musicPhase1;
        public AudioClip musicPhase2;
        public AudioClip musicPhase3;
        public AudioClip musicTension;
        public AudioClip musicEnding;
        public AudioClip ambRain;
        public AudioClip ambEpilogueBrook;

        [Header("Sound effects")]
        public AudioClip sfxSwordSwing0;
        public AudioClip sfxSwordSwing1;
        public AudioClip sfxSwordSwing2;
        public AudioClip sfxSwordClash;
        public AudioClip sfxSwordClashBreak;
        public AudioClip sfxParryConfirm;
        public AudioClip sfxParrySuccess;
        public AudioClip sfxParryGlint;
        public AudioClip sfxCounterReady;
        public AudioClip sfxTeleport;
        public AudioClip sfxBossDash;
        public AudioClip sfxBossCharge;
        public AudioClip sfxBossSlamImpact;
        public AudioClip sfxBossFinisher;
        public AudioClip sfxFatalDrawHit;
        public AudioClip sfxBossIntroAwaken;
        public AudioClip sfxBossIntroBurst;
        public AudioClip sfxBossBladeSummon;
        public AudioClip sfxBossScream;
        public AudioClip sfxBossDefeatRelease;
        public AudioClip sfxBossFadeOut;
        public AudioClip sfxDashTeleStart;
        public AudioClip sfxDashReady;
        public AudioClip sfxDashStrike;
        public AudioClip sfxDashStrikeLaunch;
        public AudioClip sfxDashTarget;
        public AudioClip sfxDodge;
        public AudioClip sfxDodgeEX;
        public AudioClip sfxJump;
        public AudioClip sfxJumpDouble;
        public AudioClip sfxHurtNormal;
        public AudioClip sfxHurtDevastating;
        public AudioClip sfxHitDevastating;
        public AudioClip sfxLightningSummon;
        public AudioClip sfxLightningWarmup;
        public AudioClip[] sfxLightningStrikes;
        public AudioClip[] sfxLightningDistant;
        public AudioClip sfxEpilogueSleeveLift;
        public AudioClip sfxEpilogueBladePlant;
        public AudioClip sfxEpilogueBladeTremble;
        public AudioClip sfxEpiloguePondDrops;
        public AudioClip sfxEpilogueRobeSettle;
        public AudioClip sfxEpilogueFluteInhale;

        [Header("Boss attacks")]
        public AttackSpec atkBossStringHigh1;
        public AttackSpec atkBossStringHigh2;
        public AttackSpec atkBossStringLow1;
        public AttackSpec atkBossStringLow2;
        public AttackSpec atkBossHigh;
        public AttackSpec atkBossLow1;
        public AttackSpec atkBossLow2;
        public AttackSpec atkBossUppercut;
        public AttackSpec atkBossDash;
        public AttackSpec atkBossSlam;
        public AttackSpec atkBossTeleportDash;
        public AttackSpec atkBossCounter;

        [Header("Player attacks")]
        public AttackSpec atkPlayerSlash1;
        public AttackSpec atkPlayerSlash2;
        public AttackSpec atkPlayerSlash2Double1;
        public AttackSpec atkPlayerSlash2Double2;
        public AttackSpec atkPlayerUpSlash;
        public AttackSpec atkPlayerAirDown;
        public AttackSpec atkPlayerDashStrike;
        public AttackSpec atkPlayerFinisher;
        public AttackSpec atkPlayerFatalDraw;
        public AttackSpec atkPlayerSkillThrow;

        public SpriteClip GetBossClip(BossMove m)
        {
            switch (m)
            {
                case BossMove.StringHigh: return bossStringHigh;
                case BossMove.StringLow: return bossStringLow;
                case BossMove.High: return bossHigh;
                case BossMove.Low: return bossLow;
                case BossMove.Dash: return bossDash;
                case BossMove.Slam: return bossSlam;
                case BossMove.Uppercut: return bossUppercut;
                case BossMove.Teleport: return bossTeleport;
                case BossMove.Counter: return bossCounter;
                default: return bossStand;
            }
        }
    }
}
