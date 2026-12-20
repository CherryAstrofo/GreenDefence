# GreenDefence

A first-person tower-defense game built with **Unity 6 (6000.4.10f1)** and **URP**, inspired by *Plants vs. Zombies*. Defend a backyard and its rooftop from waves of zombies across a full day–night cycle — playable on desktop with mouse and keyboard, or in VR with an OpenXR headset.

## Features

- **First-person controls** — walk, jump, look around, and interact with everything in the scene
- **Planting grid** — plant Sunflowers, Peashooters, Wallnuts, and Chompers on the 10×10 meadow
- **Shovel & combat** — dig up plants, attack zombies, and watch zombies chew through your defenses
- **Day–night cycle** — a 4-phase clock ring drives lighting, zombie behavior, and rooftop waves
- **Economy & shop** — collect sunlight and coins, buy items from the shop stand, and unlock the jetpack
- **Roof defense** — climb the ladder, place flower pots on the roof grid, and survive rooftop spawns
- **HUD** — hotbar, interaction prompts, wave announcements, and Game Over / restart screen
- **VR mode (OpenXR)** — automatically switches to VR when a headset is detected; desktop mode is untouched otherwise

## Requirements

- Unity **6000.4.10f1** (Unity 6) with Windows Build Support
- Packages are restored automatically from `Packages/manifest.json` (URP, Input System, XR Interaction Toolkit, OpenXR)

## Getting Started

1. Clone the repository:
   ```bash
   git clone https://github.com/CherryAstrofo/GreenDefence.git
   ```
2. In Unity Hub, click **Add → Add project from disk** and select the cloned folder.
3. Open `Assets/Scenes/SampleScene.unity` and press **Play**.

The `Library/` folder is not committed and will be rebuilt the first time you open the project.

## Controls (Desktop)

| Action | Input |
|---|---|
| Move | `W` `A` `S` `D` |
| Look around | Mouse |
| Jump / hold to fly (with jetpack) | `Space` |
| Plant / attack zombie with shovel | Left Mouse Button |
| Remove a plant with shovel | Right Mouse Button |
| Interact (pick up, buy, climb ladder) | `E` |
| Climb ladder | `W` / `S` |
| Switch hotbar slot | `1`–`9` / Mouse Wheel |
| Restart (Game Over) | `R` |

## VR Mode

OpenXR is preconfigured for Windows. Connect a headset (Quest Link, SteamVR, or PICO) and press Play — the game switches to VR automatically, and stays on the desktop build when no headset is detected. The same scene and code run in both modes.

### VR Controls

Controller mapping uses a Touch-style layout (Quest Touch, Valve Index, and PICO controllers all map to the same generic OpenXR controls):

| Action | VR Controller | Desktop Equivalent |
|---|---|---|
| Move | Left stick (direction follows head yaw) | `W` `A` `S` `D` |
| Turn | Right stick X (45° snap turn per flick) | Mouse |
| Jump / jetpack ascend | Right **A** (hold to fly) | `Space` |
| Plant / attack zombie with shovel / place flower pot | Right **Trigger** | Left Mouse Button |
| Remove a plant with shovel | Right **Grip** | Right Mouse Button |
| Pick up / buy / climb ladder | Left **Grip** | `E` |
| Climb ladder up / down | Left stick up / down (hold Left Grip to let go) | `W` / `S` |
| Switch hotbar slot | Left **X** (previous) / Right **B** (next) | `1`–`9` / Mouse Wheel |
| Restart (Game Over) | Left **Trigger** | `R` |

HUD hint text switches to controller hints automatically in VR (e.g. `[L GRIP] BUY`, `TRIGGER TO PLANT · X / B TO SWITCH`), and all HUD canvases are converted to world-space planes locked in front of the view.

### Getting VR Running

1. In `Edit > Project Settings > XR Plug-in Management > OpenXR`, add the **Interaction Profile** for your controllers (`Oculus Touch`, `Valve Index`, or `PICO`).
2. Set your headset vendor's runtime as the default OpenXR Runtime (Meta Quest Link, SteamVR, or PICO Link).
3. Put on the headset and press Play — the Console logs `[VR] Headset runtime ready.` when VR mode is active.

No headset handy? Add the **XR Device Simulator** component to an empty object in the scene to test VR input and HUD in the editor. Detailed setup, the acceptance checklist, tunables, and rollback steps are in [`VR_Setup_Guide.md`](VR_Setup_Guide.md).

## Project Structure

```
Assets/
  Scenes/      SampleScene.unity — the playable scene
  Scripts/     Gameplay code (Core, Player, Plants, Zombies, Level, Shop, UI, VR, …)
  Editor/      Editor tools (CS423 menu: scene setup, collision, VR setup, …)
  Prefabs/     Plants, zombies, pickups, shovel, flower pot
  Model/       Models and textures
  Audio/       Music and sound effects
  XR/          OpenXR settings
ArtSource/     Blender source files for custom art
ProjectSettings/  Unity project configuration
```