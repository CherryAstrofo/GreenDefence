# GreenDefence · VR 联调说明（OpenXR）

本工程已为 VR 头显做好代码与配置准备：**有头显时自动进入 VR 模式，没有头显时保持原来的键鼠 PC 版本**，两种模式共用同一场景与同一份代码，不需要维护两个工程。

---

## 1. 已加入的文件

| 文件 | 作用 |
|---|---|
| `Assets/Scripts/VR/VrMode.cs` | 判断当前是否处于 VR：`XRSettings.isDeviceActive`、是否存在 `XRHMD` 输入设备（含 XR Device Simulator 的模拟 HMD）、或启动参数 `-vr-force` |
| `Assets/Scripts/VR/VrInput.cs` | 输入统一入口：每个 InputAction 同时绑定键鼠与 OpenXR 手柄，所有玩法脚本都从这里读输入 |
| `Assets/Scripts/VR/VrRuntime.cs` + `VrRigBootstrap.cs` | VR 运行时总控：给主相机挂 `TrackedPoseDriver`（`<XRHMD>/centerEyePosition` / `centerEyeRotation`）、请求 Floor 追踪原点（必要时自动补 1.6 m 眼高）、把 `PlayerBody` 切到 `ShadowOnly`（只留影子）、给相机挂 HUD 适配器；场景重载后自动重新应用 |
| `Assets/Scripts/VR/VrHudAdapter.cs` | 把所有运行时创建的 `ScreenSpaceOverlay` 画布（共 7 个：HUD、商店、准星、交互提示、快捷栏、波次横幅、Game Over）自动转为 `World Space`，挂在眼前 1.4 m、宽 1.5 m 的世界空间平面上，按 `sortingOrder` 错开深度避免闪烁 |
| `Assets/Editor/VrSetupMenu.cs` | 菜单 `CS423/VR/...`：安装 XR 包、为 Windows 启用 OpenXR Loader、VR 就绪检查、打开本说明 |
| `Packages/manifest.json` | 已加入 `com.unity.xr.management 4.7.0`、`com.unity.xr.openxr 1.19.0`、`com.unity.xr.interaction.toolkit 3.7.0`（XRI 仅用于 XR Device Simulator，可选） |

被修改的原脚本（只改了输入读取与光标判断，玩法逻辑不变）：
`FirstPersonController`、`PlayerInteractor`、`PlayerShovel`、`PlantPlacer`、`PlayerCarryItem`、`LadderClimb`、`PlantSelectionUI`、`GameOverController`、`ShopHud`。

---

## 2. 手柄映射

| 操作 | PC 键鼠 | VR 手柄（Touch 风格布局） |
|---|---|---|
| 移动 | W A S D | 左摇杆（方向跟随头部朝向） |
| 转身 | 鼠标 X | 右摇杆 X（每次 45° 分段转身） |
| 跳跃 / 喷气背包上升 | Space / 按住 Space | 右 A（按住即飞） |
| 种植 / 铲子攻击僵尸 / 放花盆 | 鼠标左键 | 右扳机 Trigger |
| 铲子铲除植物 | 鼠标右键 | 右握持 Grip |
| 拾取 / 购买 / 爬梯 | E | 左握持 Grip |
| 爬梯上下 | W / S | 左摇杆上 / 下（按住左 Grip 可松手） |
| 切换快捷栏 | 1–9 / 滚轮 | 左 X（上一个）/ 右 B（下一个） |
| Game Over 重开 | R | 左扳机 Trigger |

HUD 上的提示文字在 VR 模式下会自动换成手柄提示（如 `[L GRIP] BUY`、`TRIGGER TO PLANT · X / B TO SWITCH`）。

---

## 3. 头显到手后的连接步骤（3 分钟）

1. **打开工程**，等包解析完成。XR 包（XR Plug-in Management 4.7.0 / OpenXR 1.19.0 / XR Interaction Toolkit 3.7.0）和 Windows 的 OpenXR Loader 已由本机自动写入并启用（`Assets/XR/XRGeneralSettingsPerBuildTarget.asset`，`Init Manager On Start` 已勾选）。
2. 菜单 `CS423 > VR > 3. VR Readiness Check` 复核：三个包 OK、OpenXR loader (Windows) OK。若不是 OK：先执行 `CS423 > VR > 1. Install XR Packages`，再执行 `CS423 > VR > 2. Enable OpenXR Loader (Windows)`（等价于在 `Edit > Project Settings > XR Plug-in Management` 的 Windows 页勾选 OpenXR）。
3. 左侧 `XR Plug-in Management > OpenXR` → **Interaction Profiles** 点 `+`，添加你手柄对应的配置（Quest：`Oculus Touch`；Valve：`Valve Index`；PICO：`PICO` 系列）。若列表里找不到某品牌，安装对应的 OpenXR Feature 包即可。
4. 安装头显厂商的 OpenXR Runtime：
   - Quest（PC 串流）：Meta Quest Link 设为默认 OpenXR Runtime；
   - Valve Index / 其他 SteamVR：SteamVR 设为默认 OpenXR Runtime；
   - PICO：PICO 互联 / 官方串流软件。
5. 戴上头显，点 Play。Console 出现 `[VR] Headset runtime ready. ...` 即成功；`.cs` 脚本若在 Console 报 `[VR] HUD canvas '...' -> World Space` 说明 HUD 已迁移。

### Quest 一体机（Android 独立构建，可选）
1. `File > Build Profiles` 切到 **Android**；
2. Android 标签页的 XR Plug-in Management 同样勾选 **OpenXR**；
3. `Project Settings > XR Plug-in Management > OpenXR` 勾选 **Meta Quest Support**（或 PICO 对应 Feature）；
4. 添加 `Oculus Touch` Interaction Profile，`Player Settings` 里把 Graphics API 设为 **Vulkan**、关闭 Auto Graphics API；
5. 打包 APK 安装到一体机即可（手柄映射与 PC 串流完全相同）。

---

## 4. 没有头显时如何验证 VR 代码路径

### 4.1 XR Device Simulator（编辑器内模拟 HMD + 双手柄）
1. 确认 `CS423/VR/2` 中 XR Interaction Toolkit 为 OK；
2. 在场景里新建空物体 → 添加组件 **XR Device Simulator**（脚本来自 XRI，命名空间 `UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation`）；
3. Play。VrMode 会检测到 `XRSimulatedHMD` 输入设备并自动进入 VR 模式；Console 应出现 `[VR] Headset runtime ready` 与各画布的 `-> World Space` 日志；
4. 模拟器默认键位（XRI 3.x）：HMD 移动 `WASD` + 右键拖动视角，手柄移动/旋转用 `T/Y`、`G/H` 切换左右手，`Tab` 在屏幕上的虚拟手柄面板里点按钮；用它把 `trigger`、`grip`、`primary2DAxis` 都试一遍即可验证上表的全部映射。

> 说明：模拟器本身只用于联调输入与 HUD；模拟器退出后 VrMode 自动回到 false，游戏恢复键鼠模式。

### 4.2 不想装 Simulator 时
- 直接 Play 原键鼠版本，确认行为与之前完全一致（VR 相关代码在非 VR 下全部跳过，`VrInput` 的键鼠绑定与旧代码逐项对应）。
- 命令行参数 `-vr-force` 可强制走 VR 分支，但此时没有 HMD 设备，相机停在原点，仅用于检查代码分支，不建议日常使用。

---

## 5. 验收清单

- [ ] 非 VR 启动：键鼠操作、HUD 正常，与修改前一致。
- [ ] VR（真机或 Simulator）启动：Console 有 `[VR] Headset runtime ready`。
- [ ] 7 个 HUD 画布全部打印 `-> World Space`（若数量不足，等 0.2 秒后 VrHudAdapter 会自动重扫新创建的面板）。
- [ ] 头部转动 6DoF 正常，地面物体高度正确（站在草坪上视线约 1.6 m）。
- [ ] 左摇杆移动方向跟随视线；右摇杆 45° 分段转身；A 跳跃、持喷气背包时按住 A 上升。
- [ ] 准星对准可交互物显示 `[L GRIP]`，左 Grip 拾取铲子/购买/上梯；右扳机种植与攻击僵尸；右 Grip 铲植物；X/B 切快捷栏。
- [ ] Game Over 面板在 VR 中可见，左扳机重开。

---

## 6. 已知限制 / 可调项

- **没有真机测过运动控制**：本机无头显，所有 OpenXR 绑定按 Unity 官方 Input System 的通用 `XRController` 控制名编写（`primary2DAxis / trigger / grip / primaryButton / secondaryButton`），Quest Touch、Index、PICO 的默认 OpenXR profile 都映射到这些通用控制；如某个键在你的头显上无反应，只需改 `VrInput.cs` 里对应的一行绑定路径。
- **准星与 HUD 是“头戴固定”的**：HUD 平面作为相机的子物体始终在眼前，未实现“注视某物体才出现”或空间锚定；如需更沉浸，可后续改成挂在玩家前方 2 m 的世界锚点。
- **手感参数**：`FirstPersonController` Inspector 新增 `vrSnapTurnAngle`（45°）、`vrSnapTurnThreshold`（0.65）、`vrSnapTurnCooldown`（0.25 s）；`VrHudAdapter` 的 `hudWidthMeters / hudDistanceMeters / hudVerticalOffset` 控制 HUD 大小与距离，真机上字偏小就加大宽度或拉近。
- **舒适项**：移动仍是瞬移式的连续移动，没有隧道视野暗角；眩晕敏感者可后续加 vignette。
- **性能**：URP 默认 Forward 渲染；VR 建议在 `Project Settings > XR Plug-in Management > OpenXR` 关闭 HDR/MSAA，并在 URP Asset 里开启 Single-Pass Instanced。当前场景为 10×10 草坪 + 单屋顶，顶点数与 draw call 很低，无需额外批处理即可跑满头显刷新率。
- **玩家身体**：`PlayerBody` 在 VR 中自动切换为 `ShadowOnly`（地面保留 Crazy Dave 的影子，相机内不渲染身体和头）；想隐藏整个影子可在 `PlayerBody` Inspector 手动切 `ShadowOnly` → 删除组件。

---

## 7. 回滚方法

- 想完全回到纯 PC 版本：删掉 `Assets/Scripts/VR/` 整个文件夹与 `Assets/Editor/VrSetupMenu.cs`，把 `Packages/manifest.json` 里三行 `com.unity.xr.*` 删除即可；被修改的 8 个玩法脚本中 `VrInput` 替换回原来的 `Keyboard/Mouse` 写法（修改点见各文件注释）。
- 不改代码也可以：不连接头显、不启用 XR Plug-in Management 中的 OpenXR，游戏就始终运行键鼠模式。