# Soul-like — action RPG prototype (Unity 6)

**Status: work in progress — playable prototype v0.2** (greybox level, placeholder UI; see [Known limitations & plans](#known-limitations--plans))

[日本語版 README はこちら](README.ja.md)

A third-person, Souls-like action game made in Unity 6 (URP).
A short dungeon with bonfires, an interconnected shortcut, a skeleton garrison, a two-phase boss,
and a combat system built around stamina, poise, critical attacks and hit feel.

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
- **Backstab (critical attack)**: walk up behind an enemy and attack — the sword runs through the body,
  the enemy hangs on the blade, then is kicked off the sword (the hand stays pinned on the hilt by IK
  during the kick); skeletons collapse into scattered bones
- **Knockdown**: heavy hits throw the player to the ground; enemies follow up and execute a downed player,
  with a short window to roll away on wake-up; stamina regenerates slower for a few seconds after a knockdown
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
- After a guard break, enemies chase the knocked-back player and finish them with a downward strike

### Boss — "Bone Warden, the Ossuary King"
- Lies dormant as a pile of bones and rises when the player enters the arena (intro with a music-hit roar); fog gates lock
- Phase 2 at 50% HP: collapses and reassembles, faster and stronger, new moves
  (delayed smash, 4-hit fury combo, double leap), ground-smash shockwaves
- Boss health bar with damage counter, two-layer adaptive music (phase 2 layer fades in)
- On death the body collapses into bones, the fog gate dissipates and a bonfire appears

### World
- Areas: entrance hall, bone pit, chapel (second bonfire), boss arena
- Bonfires: rest (heal, refill flasks, respawn enemies), level up with souls
- Souls and bloodstains: die and drop your souls, recover them on your next attempt
- Ladders (climb, slide down, climb over the top), shortcut door, fog gates, fall damage, item pickups
- Estus-style healing flask: legs keep walking while the upper body drinks

### Menus & saving
- Title screen with **3 save slots**; autosave at bonfires and every 30 seconds
- Pause menu with settings (master / music / SFX / ambient volume, invert Y, …)

### Visual effects & atmosphere (generated in code)
- **Fog gate**: layered flowing fog with an opaque core (the boss room cannot be seen through it),
  rolling fog puffs and rising motes; parts when the player walks through, dissipates when the boss dies
- **Bonfire**: drifting embers; a flare and ember burst when lit; ember swirl and golden restore particles when resting;
  a full-screen smoke curtain rolls in and clears while sitting down
- **Scene fog**: soft volumetric fog banks (low ground fog + faint fog in the air) that fade where they touch
  the floor and walls, distance fog and floating dust; torch and boss fire effects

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
| Enemies | `EnemyAI`, `EnemyHealth`, `EnemyAnimator`, `BossFight`, `BossIntro`, `BonePile`, `BoneScatter`, `EnemyArcher`, `ArcherIK`, `Arrow`, `EnemyShield`, `EnemyBerserker` |
| World | `Bonfire`, `Ladder`, `ShortcutDoor`, `FogGate`, `Bloodstain`, `WorldReset`, `DamageZone`, `KillZone`, `ItemPickup` |
| Feel / camera | `GameFeel`, `FootstepAudio`, `ThirdPersonCamera` |
| VFX / atmosphere | `VfxKit`, `FogGateVfx`, `BonfireVfx`, `BonfireRestSmoke`, `SceneAtmosphere`, `FireVfx`, `OssuaryWardenFX` |
| UI / save | `UI/TitleScreen`, `UI/PauseMenu`, `UI/PlayerHUD`, `UI/BossHealthBar`, `UI/LevelUpMenu`, `SaveSystem`, `GameSettings` |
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

## Known limitations & plans

Done so far:
- [x] Bone pit and chapel areas with a second bonfire, item pickups
- [x] New enemy types (shield skeleton, archer, berserker)
- [x] Title screen, pause menu, settings
- [x] Save system (3 slots)
- [x] Souls-style critical attacks and knockdown / execution of the player
- [x] Fog gate, bonfire and scene fog effects

Not done yet / to improve:
- [ ] **Level is unfinished** — still a greybox: upper walkway loop, illusory wall, lift down to an optional crypt with a mini-boss
- [ ] **Many models are still missing** — environment art (walls, floors, props), more enemy models; the level needs an art and lighting pass
- [ ] **No weapon / equipment switching** — one sword and shield only; no inventory or equipment menu
- [ ] **HUD is placeholder** — plain boxes for health / stamina / items, no UI art yet
- [ ] **Boss phase-2 transition is too simple** — needs a proper cutscene (camera, animation, effects)
- [ ] **Boss attacks need work** — more varied patterns, better tells and combo variations
- [ ] No parry / riposte
- [ ] The roll uses a placeholder animation (a fall-to-roll clip)
- [ ] No NPCs, item descriptions or story
- [ ] Performance pass (baked lighting, LODs) and more testing

---

## Opening the project

- Unity **6000.6.10f1**, Universal Render Pipeline
- Third-party art is **not included** in this repository (their licenses do not allow
  redistributing the raw files). To open the project with characters:
  1. Mixamo: the *Paladin J Nordstrom* character and the sword-and-shield animation pack
     (plus Drinking, Climbing Ladder, Climbing To Top, Falling To Roll) → `Assets/Animations/Mixamo/`
  2. Unity Asset Store: *Dungeon Skeletons* (demo) → `Assets/DungeonCharacters/`
  3. Optional: *Free Fire VFX URP* (Vefects) → `Assets/Vefects/`, background music packs (see Credits)
  4. In Unity run, in order: `Tools → Soul-like → Build Greybox Level`,
     `Setup Player Animation`, `Setup Enemy Animation`, `Setup Hit Feel and Sound`
     (and `Add Fire Effects`, `Setup Music` if you imported the optional packs)
- The Windows build on the Releases page includes everything and needs no setup.

## Credits

- Character and animations: [Mixamo](https://www.mixamo.com) (Adobe)
- Skeleton enemy model: Dungeon Skeletons (demo), Unity Asset Store
- Fire effects: Vefects — Free Fire VFX (URP), Unity Asset Store
- Some weapon / impact sounds: Demo Ancient Weapons Pack, SwordSoundPack (edited)
- Background music: *Dark Dungeon Ambient Music* (juanjo_sound), *Knight On Duty*
- Sword and shield models, boss models: made in Blender for this project
- Code, level, other sound effects and the boss music: made for this project
<!-- Optional, your call: "Developed with AI-assisted coding (Claude); game design, direction and testing by me." -->
