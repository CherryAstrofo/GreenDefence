# GreenDefence · VR Setup Guide (OpenXR)

This project is already configured for VR headsets: **it enters VR mode automatically when a headset is present and stays on the original mouse-and-keyboard PC build when none is connected**. Both modes share the same scene and the same code — there is no second project to maintain.

---

## 1. Files Added

| File | Purpose |
|---|---|
| `Assets/Scripts/VR/VrMode.cs` | Detects whether VR is active: `XRSettings.isDeviceActive`, presence of an `XRHMD` input device (including the simulated HMD from XR Device Simulator), or the `-vr-force` launch argument |
| `Assets/Scripts/VR/VrInput.cs` | Single input entry point: every InputAction is bound to both keyboard/mouse and OpenXR controllers; all gameplay scripts read input from here |
| `Assets/Scripts/VR/VrRuntime.cs` + `VrRigBootstrap.cs` | VR runtime controller: attaches a `TrackedPoseDriver` to the main camera (`<XRHMD>/centerEyePosition` / `centerEyeRotation`), requests a Floor tracking origin (adds a 1.6 m eye height if needed), switches `PlayerBody` to `ShadowOnly` (shadow only), and attaches the HUD adapter to the camera; re-applied automatically after scene reloads |
| `Assets/Scripts/VR/VrHudAdapter.cs` | Automatically converts every runtime-created `ScreenSpaceOverlay` canvas (7 in total: HUD, shop, crosshair, interaction prompt, hotbar, wave banner, Game Over) to `World Space`, placed on a plane 1.4 m in front of the eyes and 1.5 m wide, with depth staggered by `sortingOrder` to avoid flicker |
| `Assets/Editor/VrSetupMenu.cs` | Menu `CS423/VR/...`: install XR packages, enable the OpenXR Loader for Windows, run the VR readiness check, open this guide |
| `Packages/manifest.json` | Adds `com.unity.xr.management 4.7.0`, `com.unity.xr.openxr 1.19.0`, and `com.unity.xr.interaction.toolkit 3.7.0` (XRI is only needed for the optional XR Device Simulator) |

Existing scripts modified (only input reading and cursor handling changed; gameplay logic is untouched):
`FirstPersonController`, `PlayerInteractor`, `PlayerShovel`, `PlantPlacer`, `PlayerCarryItem`, `LadderClimb`, `PlantSelectionUI`, `GameOverController`, `ShopHud`.

---

## 2. Controller Mapping

| Action | PC (keyboard + mouse) | VR controller (Touch-style layout) |
|---|---|---|
| Move | W A S D | Left stick (direction follows head yaw) |
| Turn | Mouse X | Right stick X (45° snap turn per flick) |
| Jump / jetpack ascend | Space / hold Space | Right A (hold to fly) |
| Plant / shovel-attack zombie / place flower pot | Left Mouse Button | Right Trigger |
| Shovel-remove a plant | Right Mouse Button | Right Grip |
| Pick up / buy / climb ladder | E | Left Grip |
| Climb ladder up / down | W / S | Left stick up / down (hold Left Grip to let go) |
| Switch hotbar slot | 1–9 / Mouse Wheel | Left X (previous) / Right B (next) |
| Restart on Game Over | R | Left Trigger |

In VR mode, HUD hint text automatically switches to controller hints (e.g. `[L GRIP] BUY`, `TRIGGER TO PLANT · X / B TO SWITCH`).

---

## 3. Connecting a Headset

1. **Open the project** and wait for package resolution to finish. The XR packages (XR Plug-in Management 4.7.0 / OpenXR 1.19.0 / XR Interaction Toolkit 3.7.0) and the Windows OpenXR Loader are already written and enabled (`Assets/XR/XRGeneralSettingsPerBuildTarget.asset`, with `Init Manager On Start` checked).
2. Re-check with `CS423 > VR > 3. VR Readiness Check`: all three packages OK, OpenXR loader (Windows) OK. If anything is not OK: run `CS423 > VR > 1. Install XR Packages` first, then `CS423 > VR > 2. Enable OpenXR Loader (Windows)` (equivalent to ticking OpenXR on the Windows tab of `Edit > Project Settings > XR Plug-in Management`).
3. On the left, `XR Plug-in Management > OpenXR` → **Interaction Profiles** → click `+` and add the profile matching your controllers (Quest: `Oculus Touch`; Valve: `Valve Index`; PICO: `PICO` series). If your brand is missing from the list, install the corresponding OpenXR Feature package.
4. Install your headset vendor's OpenXR Runtime:
   - Quest (PC streaming): set Meta Quest Link as the default OpenXR Runtime;
   - Valve Index / other SteamVR headsets: set SteamVR as the default OpenXR Runtime;
   - PICO: PICO Link / the official streaming app.
5. Put on the headset and press Play. Success is confirmed by `[VR] Headset runtime ready. ...` in the Console; a Console log of `[VR] HUD canvas '...' -> World Space` means the HUD has been migrated.

### Standalone Quest (Android build, optional)
1. Switch `File > Build Profiles` to **Android**;
2. On the Android tab, tick **OpenXR** under XR Plug-in Management as well;
3. Under `Project Settings > XR Plug-in Management > OpenXR`, tick **Meta Quest Support** (or the matching PICO feature);
4. Add the `Oculus Touch` Interaction Profile, set the Graphics API to **Vulkan** in `Player Settings`, and disable Auto Graphics API;
5. Build the APK and install it on the headset (controller mapping is identical to PC streaming).

---

## 4. Verifying the VR Code Path Without a Headset

### 4.1 XR Device Simulator (simulates HMD + two controllers in the editor)
1. Confirm XR Interaction Toolkit shows OK in `CS423/VR/2`;
2. Create an empty object in the scene and add the **XR Device Simulator** component (script from XRI, namespace `UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation`);
3. Press Play. VrMode detects the `XRSimulatedHMD` input device and enters VR mode automatically; the Console should show `[VR] Headset runtime ready` and a `-> World Space` log for each canvas;
4. Simulator default keys (XRI 3.x): move the HMD with `WASD` + right-click drag to look, move/rotate controllers with `T/Y`, switch hands with `G/H`, and click buttons in the on-screen virtual controller panel with `Tab`. Exercise `trigger`, `grip`, and `primary2DAxis` to verify every mapping in the table above.

> Note: the simulator is only for testing input and HUD. Once it exits, VrMode returns to false and the game goes back to keyboard/mouse mode.

### 4.2 Without the Simulator
- Just Play the keyboard/mouse build and confirm it behaves exactly as before (all VR code is skipped outside VR; `VrInput`'s keyboard/mouse bindings match the old code one-to-one).
- The `-vr-force` command-line argument forces the VR branch, but with no HMD device the camera stays at the origin — use it only to inspect the code path, not for daily play.

---

## 5. Acceptance Checklist

- [ ] Non-VR launch: keyboard/mouse controls and HUD work as before the changes.
- [ ] VR launch (real headset or Simulator): Console shows `[VR] Headset runtime ready`.
- [ ] All 7 HUD canvases print `-> World Space` (if fewer appear, VrHudAdapter rescans for newly created panels after 0.2 s).
- [ ] Head tracking is 6DoF and ground objects are at the right height (eye level about 1.6 m when standing on the lawn).
- [ ] Left-stick movement follows the view direction; right-stick snap-turns 45°; A jumps, and holding A ascends when carrying the jetpack.
- [ ] Aiming the crosshair at an interactable shows `[L GRIP]`; Left Grip picks up the shovel / buys / climbs the ladder; Right Trigger plants and attacks zombies; Right Grip removes plants; X/B switch hotbar slots.
- [ ] The Game Over panel is visible in VR and Left Trigger restarts.

---

## 6. Known Limitations / Tunables

- **Motion controls untested on real hardware**: no headset was available on this machine, so all OpenXR bindings are written against Unity's generic `XRController` control names (`primary2DAxis / trigger / grip / primaryButton / secondaryButton`), which the default OpenXR profiles for Quest Touch, Index, and PICO all map to. If a button does not respond on your headset, change the corresponding binding path line in `VrInput.cs`.
- **Crosshair and HUD are head-locked**: the HUD plane is a child of the camera and always sits in front of the eyes; there is no "show on gaze" or spatial anchoring yet. For more immersion you could later anchor it to a world point 2 m ahead of the player.
- **Feel parameters**: `FirstPersonController` gains `vrSnapTurnAngle` (45°), `vrSnapTurnThreshold` (0.65), and `vrSnapTurnCooldown` (0.25 s) in the Inspector; `VrHudAdapter`'s `hudWidthMeters / hudDistanceMeters / hudVerticalOffset` control HUD size and distance — if text looks small on the headset, increase the width or move it closer.
- **Comfort**: movement is still continuous (non-teleport) with no tunnel-vision vignette; a vignette could be added later for motion-sensitive players.
- **Performance**: URP uses Forward rendering by default; for VR, consider disabling HDR/MSAA under `Project Settings > XR Plug-in Management > OpenXR` and enabling Single-Pass Instanced in the URP Asset. The current scene is a 10×10 lawn plus a single roof with very low vertex and draw-call counts, so it should hit full headset refresh rate without extra batching.
- **Player body**: `PlayerBody` automatically switches to `ShadowOnly` in VR (Crazy Dave's shadow stays on the ground while the body and head are not rendered to the camera); to hide the shadow entirely, manually change `ShadowOnly` in the `PlayerBody` Inspector → remove the component.

---

## 7. How to Roll Back

- To return fully to the PC-only build: delete the entire `Assets/Scripts/VR/` folder and `Assets/Editor/VrSetupMenu.cs`, and remove the three `com.unity.xr.*` lines from `Packages/manifest.json`; in the 8 modified gameplay scripts, replace `VrInput` back with the original `Keyboard/Mouse` code (change points are noted in comments in each file).
- Without touching code: simply never connect a headset and leave OpenXR disabled in XR Plug-in Management — the game then always runs in keyboard/mouse mode.