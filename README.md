# Soul-like — action RPG prototype (Unity 6)

**Status: work in progress — playable prototype v0.1**

[日本語版 README はこちら](README.ja.md)

A third-person, Souls-like action game made in Unity 6 (URP).
A short dungeon with a bonfire, an interconnected shortcut, a skeleton garrison, a two-phase boss,
and a combat system built around stamina, poise, backstabs and hit feel.

<!-- Replace these with your own media -->
> **Gameplay video:** _link to YouTube / Bilibili_
>
> **Download (Windows):** see [Releases](../../releases)

<!-- ![combat](Docs/combat.gif) -->
<!-- ![boss](Docs/boss.gif) -->

---

## Features

### Combat
- Light attack combo (3 hits), heavy attack, sprinting jump attack, kick (breaks shields)
- Throwing knives: limited stock refilled at bonfires, auto-aim at the enemy in front (interrupts archers)
- Stamina for attacks, rolls, blocking and sprinting; roll invincibility frames
- Shield block with stamina damage and guard break
- **Backstab**: walk up behind an enemy and attack — the player snaps into position,
  the enemy is held, stabbed and knocked down, then gets up
- **Lock-on** camera with target switching

### Enemies
- State-machine AI: idle → chase / strafe → attack → stagger → return home
- Data-driven attack patterns (windup / active / recovery, lunges, ranged leaps, delayed attacks)
- **Poise** (stagger when broken) plus per-enemy hit reactions:
  light skeletons flinch on every hit, heavy enemies have super armor while attacking
- **Knockdown meter**: enough damage in a short window launches the enemy backwards;
  the fall animation is started at the frame where the body starts to fall
- Hit material system (bone / flesh / metal) chooses sound and particles
- Enemy variety: swordsmen (combos that may stop early, random feint delays, backstep dodge + counter),
  shield skeletons (block frontal hits, shield-bash counter, guard meter, kicks break the guard),
  berserkers (fragile until they roar, then glow red and chain unstoppable 4-5 hit combos and leaps, then pant — back off and punish),
  archers (arrows with gravity, keep distance), brutes; enemies punish the player for drinking a flask nearby

### Boss — "Bone Warden, the Ossuary King"
- Lies dormant as a pile of bones and rises when the player enters the arena; fog gates lock
- Phase 2 at 50% HP: collapses and reassembles, faster and stronger, new moves
  (delayed smash, 4-hit fury combo, double leap), ground-smash shockwaves
- Boss health bar with damage counter, two-layer adaptive music (phase 2 layer fades in)

### World
- Bonfires: rest (heal, refill flasks, respawn enemies), level up with souls
- Souls and bloodstains: die and drop your souls, recover them on your next attempt
- Ladders (climb, slide down, climb over the top), shortcut door, fog gates, fall damage
- Estus-style healing flask: legs keep walking while the upper body drinks

### Game feel
- Hit-stop on both player and enemy, trauma-based camera shake
- Particles built in code: sparks, dust, blood, bone chips with world collision
- Footsteps by distance travelled, material-specific hit sounds

---

## Technical highlights

- **Animation analysis editor tools** — one-click menus import Mixamo clips and *measure* them:
  swing timing from hand-bone motion, the drinking frame from hand-to-mouth distance,
  fall start from the root height curve, and the climb-over motion curve that the ladder follows.
  Gameplay timing is derived from the animation data instead of hand-tuned numbers.
- **Procedural audio** — every sound effect and the boss music are synthesized in Python
  (modal synthesis, filtered noise, convolution reverb). See [`Tools/Audio`](Tools/Audio).
- **Level generation from code** — the greybox level, enemies, bonfires, ladders and boss arena are
  built by an editor script, so layout changes are versioned and reproducible.
- New Input System only; keyboard + mouse and gamepad.

### Code map (`Assets/Scripts`)
| Area | Files |
|---|---|
| Player | `PlayerController`, `PlayerCombat`, `PlayerBlock`, `PlayerLockOn`, `PlayerHealing`, `PlayerStats`, `PlayerSouls`, `PlayerAnimator`, `ThrowingKnife` |
| Enemies | `EnemyAI`, `EnemyHealth`, `EnemyAnimator`, `BossFight`, `BonePile`, `EnemyArcher`, `ArcherIK`, `Arrow`, `EnemyShield`, `EnemyBerserker` |
| World | `Bonfire`, `Ladder`, `ShortcutDoor`, `FogGate`, `Bloodstain`, `WorldReset`, `DamageZone`, `KillZone`, `ItemPickup` |
| Feel / camera | `GameFeel`, `FootstepAudio`, `ThirdPersonCamera` |
| UI | `UI/PlayerHUD`, `UI/BossHealthBar`, `UI/LevelUpMenu` |
| Editor tools | `Editor/GreyboxLevelBuilder`, `Editor/PlayerAnimationSetup`, `Editor/EnemyAnimationSetup`, `Editor/EnemyMovesets`, `Editor/ArcherSetup`, `Editor/ShieldmanSetup`, `Editor/ZFightingFixer`, `Editor/GameFeelSetup` |

---

## Controls

| Action | Keyboard / mouse | Gamepad |
|---|---|---|
| Move | WASD | Left stick |
| Camera | Mouse | Right stick |
| Light attack | Left click | RB / R1 |
| Heavy attack | Shift + left click | RT / R2 |
| Jump attack | Heavy attack while sprinting | Heavy attack while sprinting |
| Kick | Press W and attack together | Push stick forward and attack together |
| Throwing knife | F | Y / Triangle |
| Block | Hold right click | Hold LB / L1 |
| Roll / sprint | Tap / hold Space | Tap / hold B / ○ (sprint: L3) |
| Lock on | Q or middle click | R3 |
| Drink flask | R | X / □ |
| Interact (bonfire, ladder, door, bloodstain) | E | A / × |
| Leave bonfire | F | B / ○ |
| Ladder | W / S climb, Space slide down, E let go | Left stick, B / ○, A / × |
| Release mouse cursor | Esc | — |

---

## Roadmap

- [ ] Bigger level: bone pit with narrow bridges, chapel with a second bonfire, upper walkway loop
- [ ] Item pickups, illusory wall, lift down to an optional crypt with a mini-boss
- [x] New enemy types (shield skeleton, archer, berserker)
- [ ] Title screen, pause menu, settings
- [ ] Save system
- [ ] Art pass on the greybox level

---

## Opening the project

- Unity **6000.6.10f1**, Universal Render Pipeline
- Third-party art is **not included** in this repository (their licenses do not allow
  redistributing the raw files). To open the project with characters:
  1. Mixamo: the *Paladin J Nordstrom* character and the sword-and-shield animation pack
     (plus Drinking, Climbing Ladder, Climbing To Top, Falling To Roll) → `Assets/Animations/Mixamo/`
  2. Unity Asset Store: *Dungeon Skeletons* (demo) → `Assets/DungeonCharacters/`
  3. In Unity run, in order: `Tools → Soul-like → Build Greybox Level`,
     `Setup Player Animation`, `Setup Enemy Animation`, `Setup Hit Feel and Sound`
- The Windows build on the Releases page includes everything and needs no setup.

## Credits

- Character and animations: [Mixamo](https://www.mixamo.com) (Adobe)
- Skeleton enemy model: Dungeon Skeletons (demo), Unity Asset Store
- Sword and shield models: made in Blender for this project
- Code, level, sound effects and music: made for this project
<!-- Optional, your call: "Developed with AI-assisted coding (Claude); game design, direction and testing by me." -->
