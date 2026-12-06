# Rebound

A top-down tank battle that plays itself. Two AI teams fight on a new arena every round. Shells bounce off walls, crates break, and shells that meet in mid-air knock each other out. Click any tank to take it over.

Built in Unity 6 with C#. The game rules are plain C# with no Unity code.

## How it's put together

| Folder | What's in it |
|---|---|
| `Assets/TankArena/Scripts/Sim` | The game itself, as a pure C# assembly (`noEngineReferences`). A fixed 60 Hz `World`, a seeded `MapGenerator`, `ShellPhysics` (grid ray casts and bounces), `Match` (best of 5), and the AI. Same seed and inputs, same result. |
| `Assets/TankArena/Scripts/Game` | The Unity side: steps the simulation, draws between ticks, reads input, and plays effects. |
| `Assets/TankArena/Tests/EditMode` | NUnit tests for bounces, collisions, map fairness, determinism, the AI and the pathfinder. |
| `Assets/TankArena/Editor` | Builds the scene and art asset from code, plus the WebGL build script. |

Some of the parts that are worth a look:

- **The AI (`Sim/Ai/TacticalAi`).** Each tank scores the tiles it can reach (a `DistanceField` from its position) for range, cover and exposure, and commits to a choice instead of re-picking every tick. Teammates share a `TeamBoard`. `ShotEval` checks moving-target shots and where a shell would end up if the target dodges, so the AI doesn't hit itself or a teammate. Personalities (Brawler, Sniper, Guardian) weigh the scores differently, and `AiSkill.Roll` gives both teams new sliders every match.
- **Measured behaviour.** `AiBehaviourTests` plays whole AI rounds and counts turns, rapid flips, time stuck and friendly fire, so a change to the AI shows up as numbers.
- **Dev View (Tab).** Draws each tank's tile scores, path, planned shot and the shells it's dodging, plus the AI's cost per tick.

- **One shell model for the game and the AI.** `ShellPhysics.Move` advances a shell through the grid, reflecting off walls. The simulation calls it every tick, and the AI's `ShotPredictor` calls it to plan bank shots. A test checks that every live shell stays on its predicted path.
- **Fair random arenas.** Each arena has 180° symmetry and a clear area around every spawn. Every open tile can be reached from every spawn, with crates counted as solid. Tests check 300 seeds for each setting.
- **Shells can't tunnel.** Shell-to-shell hits use the closest approach of the two moves in that tick, so fast shells flying head-on still collide.

## Running

Open the project in Unity **6000.0.58f2**, then open `Assets/TankArena/Scenes/Arena.unity`.

- **Rebuild the scene:** menu **Tank Arena → Rebuild Scene and Assets**.
- **Run the tests:** Test Runner → EditMode, or from the command line:
  ```
  Unity.exe -batchmode -projectPath . -runTests -testPlatform EditMode -testResults TestResults.xml
  ```
- **Web build:**
  ```
  Unity.exe -batchmode -quit -projectPath . -buildTarget WebGL -executeMethod TankArena.EditorTools.PortfolioBuild.BuildWebGL -outPath Builds/rebound
  ```

The UI uses a private toolkit (`Assets/GameKit`, a git submodule) that contains paid Asset Store packages: Layer Lab GUI Pro – Casual Game and Odin Inspector. These are not redistributed here, so the project won't compile from a plain clone. The simulation and the tests do not depend on them.

## Credits

Tank, arena and effect sprites: [Top-down Tanks Redux](https://kenney.nl/assets/top-down-tanks-redux) by Kenney (CC0).
Sound effects are synthesised by `Tools/make_sounds.py` (no third-party audio).
