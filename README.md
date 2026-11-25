# Egg Crush

A cute browser game where painted Easter eggs spin like tops in a bowl arena and smash into each other. Crush every egg in the wave, pick an upgrade, and see how many waves you can survive.

![Main menu](Docs/screenshots/menu.jpg)

![Gameplay](Docs/screenshots/gameplay.jpg)

## How to play

| Action | Mouse and keyboard | Touch |
|---|---|---|
| Move | Your egg chases the pointer. WASD or the arrow keys also steer. | Touch and drag |
| Dash | Left click or Space | DASH button, a quick tap, or a second finger |
| Carrot Smash | E or right click | SMASH button |
| Pause | Esc or P | PAUSE button |

- Ram enemy eggs to crack their shells. The egg that brings more speed into a hit deals more damage and takes less.
- Slam an enemy into the rim to hurt it more. An egg you launch also damages the eggs it flies into.
- The Carrot Smash swings a giant carrot hammer in a full circle around you. It hits every enemy in reach once and recharges in 8 seconds.
- After each wave you pick 1 of 3 upgrades: a harder shell, more weight, more speed, a stronger dash, a bigger hammer, a shockwave when you crush an egg, and more.
- When your own shell breaks the run is over. Your best score is saved.

## What is in the game

- Three kinds of enemies: chasers, chargers that warn before they dash, and heavy tanks.
- Twelve upgrades that stack.
- One active ability with its own 3D hammer, trail and impact effects.
- A three stage spin effect on every egg: ribbons at low speed, a rainbow spiral at high speed, a comet trail and afterimages while dashing.
- Twenty two sound effects and a music loop, with separate sound and music switches.
- Main menu, how to play, pause and game over screens.
- Mouse, keyboard and touch controls, with layouts for landscape and portrait screens.
- The game pauses and goes silent when its tab is hidden or the window loses focus.

## How it is built

- Unity 6 (6000.3 LTS) with the Universal Render Pipeline, the new Input System and uGUI built from code. The target is a Web build.
- The fight runs on a small custom simulation written in plain C# instead of the physics engine: a fixed step 2D circle simulation with a bowl pull, rim bounces, a sideways spin kick, impact damage, wall slams and the hammer sweep. It is deterministic and has no per frame allocations.
- The scene holds a single object. Arena, eggs, effects, menus and sound are all created at runtime.
- 207 EditMode tests cover the simulation, the game loop, the anti-cheat checks and the camera math.

Project layout, under `Assets/Game`:

| Folder | What it holds |
|---|---|
| `Scripts/Core` | The shared types: simulation interface, events, stats, presets, palette, asset names, and the runner that drives everything |
| `Scripts/Sim` | The arena simulation and combat rules |
| `Scripts/View` | Input, camera, arena and egg visuals, spin and hammer effects, crush effects |
| `Scripts/Game` | Enemy brains, waves, upgrades, score, menus, HUD, touch controls, sound, anti-cheat |
| `Tests/Editor` | The tests |
| `Resources/EasterGame` | Menu art, logo, sounds, music and the hammer model |

## Running it

1. Clone the repository with Git LFS installed. The sounds, images and the hammer model are stored with Git LFS, so a plain ZIP download does not contain them.
2. Open the project with Unity 6000.3.
3. Open `Assets/Game/Scenes/Arena.unity` and press Play.

To make a Web build, switch the build target to Web and use the menu `Tools > Egg Crush > Build Web`. The build lands in `Builds/Web`. Zip the contents of that folder and upload the zip to itch.io as an HTML game.

## About cheating

This is a single player browser game with no server, so cheating can only be made harder, not impossible. What the game does:

- The score is kept as a masked value with a check, and the best score is saved with a keyed checksum, so an edit to either one is noticed.
- The simulation seals every egg's shell and timers after each step and checks the seal before the next one, so freezing the shell or a cooldown with a memory editor is noticed.
- Point values and rule limits are compile time constants, and a fingerprint of the tuning numbers and the upgrade table is taken when a run starts and compared when it ends.
- A clock check notices a game that runs faster than real time, and plausibility limits watch the score, the pace and the upgrade counts.

A run that fails any of these keeps playing, but it does not save a best score.

Known limits: slow motion cannot be detected by code that runs in the browser, a copied save is accepted, and the checksum key can be dug out of the build. A public leaderboard would need a server that checks the runs.

## How the art and sound were made

The concept art, the menu painting, the logo and the carrot hammer model were generated with Higgsfield (image generation and image to 3D), and the hammer was converted with Blender. The sound effects and the music loop were generated too, then trimmed and leveled inside Unity. Eggs, arena, patterns, faces and effects are procedural.
