# Frog vs Crane

https://github.com/user-attachments/assets/13b35104-2898-4518-b306-2b8102acd8a3

The ending, after the crane falls. The player starts muted: turn the sound on.

A 2D boss fight made in Unity 6. A frog swordsman duels the Crimson Crane on a rainy pond at night.
The crane has three phases; after it falls, the frog sits in the water and plays the flute.

Phase 1, moonlit night:

![Phase 1](Docs/phase1.png)

Phase 2, green storm:

![Phase 2](Docs/phase2.png)

Phase 3, red eclipse:

![Phase 3](Docs/phase3.png)

Made with Unity 6000.0.66f2 and 2D URP. The whole game is one scene, `Assets/Duel/Scenes/Arena.unity`.
Credits are in [CREDITS.md](CREDITS.md).

## Play

1. Open the folder in Unity Hub with editor 6000.0.66f2.
2. Open `Assets/Duel/Scenes/Arena.unity` and press **Play**.
3. A short tutorial runs first. **Tab**, **Esc** or **SKIP** goes straight to the fight.

Or play the Mac / Windows build from [Releases](https://github.com/All1os/FrogVsCrane/releases).

## Shortcuts for reviewing

These work in the editor and in the builds, so any part of the fight can be checked without playing it through.

| Key | Effect |
| --- | --- |
| Tab / Esc | Skip the tutorial |
| Space / Enter / Esc | Skip the intro cutscene |
| 1 / 2 / 3 | Jump to boss phase 1, 2 or 3 |
| F9 | Kill the crane: death animation and ending |
| R | Restart the fight (gamepad: Start) |
| I | Restart with the intro (gamepad: Select) |
| T | Restart the tutorial |
| H | Show hitboxes and hurtboxes |
| P | Easy parry on/off (wider window) |

## Controls

| Action | Keys |
| --- | --- |
| Move | A / D, arrow keys |
| Walk | hold Left Ctrl |
| Jump, double jump | Space |
| Sword combo | J, left mouse |
| Up slash / down slash in the air | hold W / S while attacking |
| Parry | L, right mouse |
| Dodge | Left Shift, K |
| Dash strike | E |
| Fatal Draw (full magic bar) | F, gamepad △ / Y |
| Restart | R, or the button on the end screen |

Gamepads work too.

### Reading the crane

An orange blinking blade means the attack can be parried. A red X above the crane means it can't:
dodge it. The red orb comes every 3 seconds in every phase. Cut it with the
sword, or parry it to send it back twice as fast.

### Fatal Draw

Hits and parries fill the magic bar. When it is full, F stops time for the crane and
the frog cuts through it for heavy damage. Attacking a parry-stunned crane with a full bar does the same
instead of the normal finisher.

## Assignment checklist

| Requirement | How |
| --- | --- |
| 2D URP | URP 2D renderer set in Graphics and Quality |
| 2D physics | Each fighter: kinematic `Rigidbody2D`, `BoxCollider2D` hurtbox, trigger hitbox. Orbs have their own Rigidbody2D + trigger. All hits are Physics2D queries (`ArenaPhysics2D.cs`) |
| Music | WAV layers in `Audio/Music`, changing per phase |
| Background + parallax | 4 layers, new art each phase (`ArenaParallax.cs`) |
| Boss: idle, attack, hurt, dead | `Boss.controller` |
| Boss projectiles | Orb every 3 s until someone dies |
| Boss health, phase 2 | Three health bars, three phases |
| Player: idle, run, jump, attack, hurt, dead, block | `Player.controller` |
| Movement, health, melee | `PlayerFighter.cs` |
| UI and end screen | Health and magic bars, THE CRANE FALLS / THE FROG FALLS, Restart button |
| Particles on every attack | Particle Systems under `ArenaParticles` |

## Animators

Parameters: `Speed`, `VelocityY`, `Grounded`, `InAction`, `Dead`, `ClipTime`, and trigger + id pairs
(`Attack`/`AttackId`, `Hurt`/`HurtId`, `Block`/`BlockId` ...).

- Idle, Run, Jump, Fall (and Duck) switch on Speed, Grounded and VelocityY.
- Attacks (Fatal Draw too), hurt, block and dodge start from Any State on their trigger + id.
- They end when `InAction` turns false; `Dead` goes to the Dead state.
- Each state shows the frame given by `ClipTime` (Motion Time).

The fight runs at a fixed 60 Hz because parry windows are counted in frames. `AnimatorBridge.cs` sets the
parameters and steps the Animator once per frame, so the picture never drifts from the hit timing.

## Code

| File | What it does |
| --- | --- |
| `BossFightDirector.cs` | Game loop, hits, orbs, cutscenes |
| `PlayerFighter.cs`, `BossFighter.cs` | The two fighters |
| `ArenaPhysics2D.cs` | Hit detection with 2D physics |
| `ArenaParticles.cs` | Attack particles |
| `AnimatorBridge.cs` | Drives the Animators |
| `ArenaCanvasHud.cs` | HUD and end screen |
| `Editor/BossArenaSetup.cs` | Builds the scene; `VerifyAll` tests the fight |
| `Editor/AnimatorSetup.cs` | Builds the Animator Controllers |
