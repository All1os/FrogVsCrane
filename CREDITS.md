# Frog vs Crane — Credits

GAD1003 final project · 2D boss fight by Yavuz Bora Dağtekin

## Original work

Each folder credit covers every file in that folder. The opening flute excerpt in the ending track has a separate credit below.

| Asset or work | Project files | Credit |
| --- | --- | --- |
| Game design, combat, boss phases, tutorial and ending | [Arena scene](Assets/Duel/Scenes/Arena.unity) and [game data](Assets/Duel/Data/) | Yavuz Bora Dağtekin (original / created by author) |
| Frog character drawings, sprite sheets and palette | [Art/Player](Assets/Duel/Art/Player/) | Yavuz Bora Dağtekin (original / created by author) |
| Crimson Crane boss drawings, sprite sheets and palette | [Art/Boss](Assets/Duel/Art/Boss/) | Yavuz Bora Dağtekin (original / created by author) |
| Arena skies and parallax artwork for the sky, far, middle and near layers | [Art/Arena](Assets/Duel/Art/Arena/) | Yavuz Bora Dağtekin (original / created by author) |
| UI artwork, health and magic bars, icons, warnings, buttons, tutorial and end screens | [Art/Ui](Assets/Duel/Art/Ui/) | Yavuz Bora Dağtekin (original / created by author) |
| VFX drawings and particles for hits, escapes, Fatal Draw, lightning and petals | [Art/Vfx](Assets/Duel/Art/Vfx/) and [ArenaParticles.cs](Assets/Duel/Scripts/ArenaParticles.cs) | Yavuz Bora Dağtekin (original / created by author) |
| Player and boss animation clips, states and transitions | [Animations](Assets/Duel/Animations/), including `Player.controller` and `Boss.controller` | Yavuz Bora Dağtekin (original / created by author) |
| Boss music and tension layer | [Music_Boss_Phase1.wav](Assets/Duel/Audio/Music/Music_Boss_Phase1.wav), [Music_Boss_Phase2.wav](Assets/Duel/Audio/Music/Music_Boss_Phase2.wav), [Music_Boss_Phase3.wav](Assets/Duel/Audio/Music/Music_Boss_Phase3.wav) and [Music_Boss_Tension.wav](Assets/Duel/Audio/Music/Music_Boss_Tension.wav) | Yavuz Bora Dağtekin (original / created by author) |
| Ending music, excluding the opening Yasuo flute excerpt | [Music_Ending.wav](Assets/Duel/Audio/Music/Music_Ending.wav) | Yavuz Bora Dağtekin (original / created by author) |
| All sound effects and ambience, including combat, movement, rain, thunder and the epilogue brook | [Audio/Sfx](Assets/Duel/Audio/Sfx/) | Yavuz Bora Dağtekin (original / created by author) |
| Custom shaders for palette swaps, water reflections and waves | [SpritePaletteSwap.shader](Assets/Duel/Shaders/SpritePaletteSwap.shader), [WaterReflection2D.shader](Assets/Duel/Shaders/WaterReflection2D.shader) and [SanctuaryWave.shader](Assets/Duel/Resources/SanctuaryWave.shader) | Yavuz Bora Dağtekin (original / created by author) |
| Materials, lighting, bloom and render settings | [Materials](Assets/Duel/Materials/) and [Rendering](Assets/Duel/Rendering/) | Yavuz Bora Dağtekin (original / created by author) |
| All C# gameplay code, Unity integration and editor scripts | [Scripts](Assets/Duel/Scripts/) and [Editor](Assets/Duel/Editor/) | Yavuz Bora Dağtekin (original / created by author) |

## External sources and references

| Asset or reference | Source | Use in the game |
| --- | --- | --- |
| Boss fight inspiration | *Ato* (Tiny Warrior Games) | The final boss encounter in *Ato* inspired the overall design, pacing and structure of the duel. |
| Yasuo flute excerpt from *League of Legends* | Riot Games | The excerpt opens `Music_Ending.wav`. |
| *Yasuo Documentary \| League Animation* | Riot Games | Pose reference for the drawings of the frog planting his sword and playing the flute. |
| Attack warning inspiration | *Dead Cells* | The blinking blade signals a parryable attack. A red X signals an attack the player must dodge. |
| SDL3 | Sam Lantinga and SDL contributors · zlib license · [Assets/Plugins/SDL3-LICENSE.txt](Assets/Plugins/SDL3-LICENSE.txt) | [macOS](Assets/Plugins/macOS/SDL3.dylib) and [Windows](Assets/Plugins/Windows/x86_64/SDL3.dll) libraries for controller rumble, including Bluetooth PlayStation controllers, Xbox controllers on macOS and Switch Pro controllers. |

## Engine and built-in resources

Unity 6000.0.66f2 (Unity Technologies) provides 2D URP with bloom, 2D physics
(`Rigidbody2D`, `BoxCollider2D` and triggers), Animator Controllers and the Input System
for keyboard and gamepad. The game also uses Unity's built-in `LegacyRuntime.ttf` font and `Sprites/Default` shader.
Unity's [URP global settings](Assets/UniversalRenderPipelineGlobalSettings.asset) reference the
[default volume profile](Assets/DefaultVolumeProfile.asset).
