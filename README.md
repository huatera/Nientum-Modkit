# Nientum Modkit

《Nientum - Op.ZERO》的非官方 BepInEx 插件套件与逆向分析笔记。

> 仅用于个人学习与逆向工程研究。请支持正版。

---

## 插件一览

| 项目 | 版本 | 功能 | 快捷键 |
|---|---|---|---|
| `NientumOfflineEmbedded` | 3.1.0 | 离线登录 + 内嵌曲目数据，解决无网环境「网络错误」 | — |
| `NientumAutoPlay` | 1.4.0 | 自动打歌（音符 / MultiHit / 星星），含 Flow 段自动推进 | `F8` |
| `NientumChapterJump` | 4.0.0 | 章节跳转 / 无敌 / 自由摄像机 | `F9` `F6` `F7` |
| `NientumSpeed` | 1.0.0 | 倍速播放（**实验性**） | `PageUp/Down/Home` |
| `NientumBypass` | 1.1.0 | 版本绕过 + 谱面扫描工具（研究用） | — |
| `NientumPathProbe` | 1.0.0 | 输出 BepInEx、运行时和 Doorstop 路径信息（诊断用） | — |
| `NientumResourceProbe` | 3.1.0 | 枚举游戏已初始化的 Addressables 资源位置（只读模式） | — |
| `NientumSniffer` | 1.1.0 | 输出 API 请求与响应的脱敏元数据和 JSON 结构（诊断用） | — |

### 快捷键总表

| 键 | 功能 | 归属 |
|---|---|---|
| `F6` | 无敌开/关 | ChapterJump |
| `F7` | 自由摄像机开/关 | ChapterJump |
| `F8` | 自动打歌开/关 | AutoPlay |
| `F9` | 章节跳转窗口 | ChapterJump |
| `方向键` / `=` `-` / 滚轮 | 摄像机移动与缩放（F7 开启时） | ChapterJump |
| `PageUp` / `PageDown` / `Home` | 倍速 +0.25 / -0.25 / 归 1.0x | Speed |

---

## 环境要求

- 游戏：Nientum - Op.ZERO（Unity 6000.0.66f2，**Mono** 后端）
- 框架：BepInEx 6.0.0-be.785（Mono 版）
- 编译：.NET SDK 8+（目标 `netstandard2.1`）

## 编译

```bash
cd src/NientumAutoPlay
dotnet build -c Release
```

产物在 `bin/Release/<项目名>.dll`，复制到 `BepInEx/plugins/` 即可。

完整套件 Release `v1.2.0` 的 8 个插件均按游戏 Build 26614335 的 `Assembly-CSharp.dll` 构建。`NientumBypass` 与 `NientumOfflineEmbedded` 会拦截部分相同方法，请勿同时安装这两个插件。离线插件嵌入仓库中的脱敏样本数据，不使用本机 HAR 或真实 token。

### 依赖 DLL

各项目 `Lib/` 目录需从游戏 `Nientum_Data/Managed/` 拷贝：

```
0Harmony.dll
Assembly-CSharp.dll      <- 必须与当前游戏版本一致
BepInEx.Core.dll
BepInEx.Unity.Mono.dll
Newtonsoft.Json.dll
Unity.Addressables.dll
Unity.ResourceManager.dll
Unity.InputSystem.dll
UnityEngine.dll
UnityEngine.CoreModule.dll
UnityEngine.IMGUIModule.dll
UnityEngine.InputLegacyModule.dll
UnityEngine.TextRenderingModule.dll
```

---

## 插件说明

### NientumOfflineEmbedded

运行时替换三个关键方法，跳过网络请求：

| 方法 | 处理 |
|---|---|
| `User.TryLogin()` | 注入假 Token，跳过 Steam 登录 |
| `User.UpdateInitialInfo(Action<bool>)` | 从内嵌 JSON 构造 Items/Products/Tracks/ItemUnlocks/UserItems |
| `User.GetTrackAsync(Action)` | 从内嵌 JSON 注入自由选曲曲目 |

编译时将仓库内 `docs/offline_data_sample.json`（认证 token 已替换为占位符）作为 `EmbeddedResource` 打包。该样本保留离线初始化所需的数据结构，不包含真实认证凭据。

数据结构（服务器 `/api/initialinfo` 响应）：

```json
{
  "token": "...",
  "initialinfo": {
    "items": [],
    "products": [],
    "tracks": [],
    "itemUnlocks": [],
    "userItems": []
  },
  "track": { "Track": [] }
}
```

**注意**：`ApiGetInitialInfo.Finished()` 解析的字段名是**小写**（`items` / `products` / `tracks` / `itemUnlocks` / `userItems`），不是旧版的 PascalCase。

### NientumAutoPlay

复用游戏内置 `EAutoMode.Auto` 分支，再补四处：

1. **Auto 模式强制**：`GameMaster.get_eGameControlMode` Prefix 返回 `Auto`
2. **星星收集**：`CheckGroundInput` Postfix 检测临近地面星，发一个 `Ground Pressed` 让角色主动落地去撞
3. **MultiHit**：`MapBlockJudgeMultiHit.JudgeAction` Prefix 在击打窗口内喂 `Pressed`
4. **Flow 段自动推进**：
   - `IngameFlowBlockPressGroundAndJump`：`OnInitialize` 后把 `isJumpPressed` / `isGroundPressed` 设为 `true`
   - `IngameFlowBlockConfirm`：`OnUpdate` 前设 `isClosed = true`
   - `IngameFlowBlockYesNo`：`OnUpdate` 前设 `isFinished = true`

**关键**：星星不经输入判定，只靠 `OnTriggerStay2D` 物理碰撞。补 `Ground Pressed` 是让角色落进星的碰撞范围，不是直接触发收集。

### NientumChapterJump

- **章节跳转**：`GameMaster.SwitchSceneForCheat(actNum, stageNum, partNum, second, difficulty)`
  - `actNum` **1-based**（对应 `chapter_map.txt` 的 ActId 列）
  - `stageNum` **1-based**（内部 `StageKeyList[stageNum - 1]`）
  - `partNum` / `second` 是**死参数**（全项目零读取）
- **无敌**：`UserDataManager.SubtractHP` Postfix，扣血后立即 `RecoverHP(Constants.MAX_HP)`
  - 不拦 `Die()`，因为扣血才是真痛点
  - `F6` 运行时切换，不写配置
- **自由摄像机**：先设 `StageCameraController.eCameraFixState = Fixed`（枚举值 2）停止谱面跟随，再写 `CameraRoot.localPosition` 和 `Camera.fov`
  - 这是**透视摄像机**，改 `localScale` 会产生畸变，必须改 `fov`

### NientumSpeed （实验性）

改 FMOD 音频事件 pitch：

```csharp
currentBgm.setPitch(rate);   // FMOD Studio EventInstance
```

FMOD 的 pitch 同步改变播放速度和 timeline 推进，因此谱面时间也跟着加速。

**已知问题**：

- **>1.5x 时物理判定会乱**。星星收集依赖 Unity 2D 物理，物理按固定步长模拟（默认 0.02s），与音频速率无关，倍速后碰撞窗口和谱面时间错位。
- 这**不是插件能修的**，是物理引擎的固有约束。
- 建议只在 1.0x~1.5x 使用。

### NientumBypass（研究工具）

- `TryLogin` / `GetTrackAsync` 拦截（与 OfflineEmbedded 功能重叠，仅作对比参考）
- **谱面扫描器**：遍历 `GamePartTableDataHolder`，输出每个 part 的 Normal/Hard/Extreme 谱面是否存在，并分析可达性
  - 报告写入 `BepInEx/nientum_pattern_report.txt`
  - 开关：`Plugin.EnablePatternScan`

### NientumPathProbe（诊断工具）

启动时把 BepInEx 路径、运行时目录、系统区域设置及 Doorstop 环境变量写入 BepInEx 日志。Doorstop 环境变量可能包含本机路径；日志仅用于本地诊断，分享前请检查并删去用户名、目录等个人信息。

### NientumResourceProbe（只读资源目录探测）

启动约 6 秒后枚举**游戏已经初始化**的 Addressables locators，并在 BepInEx 根目录写入 `nientum_probe_full.csv` 和 `nientum_probe_failed.csv`。默认不调用 Addressables 初始化、不加载资源，也不扫描 `StreamingAssets` 裸 AssetBundle；如果游戏尚未初始化 locators，插件会记录提示并停止。这样可避免插件为获取目录而触发远程 catalog 初始化。资源键和 InternalId 仍可能包含本机路径或远端地址，报告应保留在本地，分享前先检查。

完整源码、依赖准备和限制见 [`docs/probe-plugins.md`](docs/probe-plugins.md)。`NientumSniffer` 是脱敏诊断版本，只输出 endpoint、请求方法、头字段是否存在、正文长度、JSON 形状和响应状态，不输出查询参数、凭据、设备标识或正文值。本仓库不包含 HAR、抓包日志或真实令牌。

---

## 逆向分析成果

### 本地自由模式曲谱资源盘点

仓库提供 `tools/scan_freeplay_catalog.py`，可离线读取游戏 ZIP、解压后的游戏目录或 `catalog.bin`，提取 Addressables 中登记的 `FreePlay_track` 曲谱键，并可与 `docs/offline_data_sample.json` 的曲目元数据对照。脚本只读本地文件，不发起网络请求，也不需要 HAR。

```bash
python tools/scan_freeplay_catalog.py "path/to/Nientum build.zip" \
  --metadata docs/offline_data_sample.json \
  --build 26614335 \
  --output docs/freeplay_catalog_build_26614335.md
```

本仓库附带的 [Build 26614335 盘点结果](docs/freeplay_catalog_build_26614335.md) 找到 33 个曲谱资源键，其中 30 个能与内嵌曲目元数据对应；另外 3 个只有资源键（`test`、`testfreeplaymusic`、`theaterdoll`），不能仅凭资源存在就当成新增可玩曲目。该报告不代表服务器歌单，也不会自动修改离线插件数据。

### 游戏架构

```
ESceneType = { Title, Ingame, Outgame, StageResult, FreePlay, Init }
```

`Ingame` 是唯一打歌场景，关卡靠 `GameMaster.ingameArg` 参数区分。

一关由多个 Part 拼成：

```
EIngamePartType = { Directing, Action, Flow }
```

`Flow` = 剧情段（`currentTime` 不推进，需玩家操作），`Action` / `Directing` = 谱面段。

### 谱面资源命名

```
PatternName_0   -> Normal
PatternName_1   -> Hard
PatternName_2   -> Extreme
```

`PatternName` 格式：`Liora_<StageKey><a/d><序号><变体名>`，例如 `Liora_Act0St0Aa7Universe`。

### 谱面扫描结果（Build 26614335 / v1.0.20）

| 指标 | 数值 |
|---|---|
| GamePart 条目 | 403 |
| Normal 谱面 | 338 |
| Hard 谱面 | 327 |
| **Extreme 谱面** | **0** |
| 仅 Normal | 11 |

**Extreme 难度是预留功能，当前没有任何谱面。**

### 难度解锁链（自由选曲）

```csharp
switch (GetFreePlayDifficultyUnlock())
{
    case 0:
        if (miss == 0) SetFreePlayDifficultyUnlock(1);      // 全连/全完美 -> 解锁 Hard
        break;
    case 1:
        if (rankIndex >= 3) SetFreePlayDifficultyUnlock(2); // 任意评价 -> 解锁 Extreme
        break;
}
```

注意 `rankIndex >= 3` 实际等于「打一遍就行」（最差 B 级 = 3）。

即使解锁到 2，**歌曲本身 `ExtremDifficulty` 必须 > 0** 才能选，当前全部为 0。

### 曲目清单

**30 首**（新旧版本一致，1.0.20 未加新歌）：

```
track.luckycoaster                track.runintheshining
track.heartcore                   track.nientumfortunewaltz
track.theaterdollflipcrack        track.flameoftheheretic
track.anaudiencewithhades         track.catscatsseesaw
track.idontbelieveineternity      track.waltzofthecinder
track.fantasiasonatazero          track.pupa
track.funkotsusaishincasino       track.devourer
track.bouncingstars               track.xenoscars
track.reendofadream               track.pupasakuzyolatinremix
track.littlewitchsworkshop        track.viceversa
track.furfur                      track.lafictionmecanique
track.hinadori                    track.odearlittlewitch
track.secretbasilica              track.illsayitforyou
track.christmasoftheoldones       track.asongofbluelightwithinthebrambles
track.singingofeternity           track.astoryofamoment
```

三路交叉验证：

1. `catalog.bin` 字符串搜索 -> 34 个 key（30 正式 + 2 测试 + 2 变体）
2. `AtlasTrackThumbnail` 图集运行时反推 -> 30
3. 服务器 `initialinfo.tracks` -> 30

### 可达性分析

| 指标 | 数值 |
|---|---|
| `GameStage` 表 stage 数 | 60 |
| `GameAct` 可跳转 | 57 |
| 孤立 stage | 4 |

跳不到的 5 个（结局/特殊内容）：

```
ActTLoopending            轮回结局
ActTSmalltheaterending    小剧场结局
ActTUniverseending        宇宙结局
DemoMedley                试玩版混剪
ActUSt21                  有谱面但未登记 stage
```

### API

```
Base: https://nientumprodapi.queseragames.kr/api/

POST /api/login          platform / steamId / nickname / ticket
GET  /api/initialinfo    items / products / tracks / itemUnlocks / userItems
GET  /api/track          返回字段名是 nientumTracks，游戏读 Track（bug，且零调用）
POST /api/exchange
```

**必需请求头**：

```
Custom-UserToken      登录后才有
Custom-ClientVersion  1.0.10 = 900001，1.0.20 = 900010
Runtime-Platform      WindowsPlayer
Accept-Language       schinese 等
Device-Identifier     SystemInfo.deviceUniqueIdentifier
Custom-RequestId      GUID
Custom-Timeout        秒数
```

**接口状态（2026-12 实测）**：

- `POST /api/login` 用 JSON body 且不带 `Custom-ClientVersion` -> `Your version of the game is outdated`
- 带 `Custom-ClientVersion` -> `Wrong Access`
- 用 multipart 表单 -> `Wrong Access`
- 结论：**服务器已加严校验，Goldberg（GSE）假票据无法通过**

### 其他确认事项

- **内购在 PC 上不可用**：Unity IAP 5.x 只有 Apple / Google Play / FakeStore，无 Windows Store 实现
  - `autoGrantOnPc: true` 使服务器自动授予 `package.main_chapter`
  - `OnPurchasePending` 里 `iAPProduct = null` 导致 `SendReceipt` 永远 `yield break`
- **Android 版是 IL2CPP**（`libil2cpp.so` 81.6 MB + `global-metadata.dat` 13.8 MB）
  - 无 PairIP 加固，metadata version 31
  - 结构与 PC Mono 版高度一致（`User.TryLogin` / `UpdateInitialInfo` / `GetTrackAsync` 同名同序）
- **手机版问题**：音频延迟（Android 40~150ms）+ 触摸延迟叠加，判定窗口被吃掉；`SetResolutionMobile()` 强制锁 720p；触屏 UI 是补丁式悬浮层

---

## 踩坑记录

| 坑 | 说明 |
|---|---|
| `_characterController` vs `characterRoot` | `IngameScene` 里是 `_characterController`（带下划线），`StageCharacterController` 里是 `_characterRoot` |
| `Lane` 不代表高度 | `Lane` = `formatData.iTrackIndexStart % 2`，只有 0/1，与空间高度无关 |
| 星 `transform.position` 是加载时的绝对坐标 | 不随角色移动更新，不能用来算相对距离 |
| MultiHit 会关闭角色碰撞体 | `TurnOffCharacterCollision()` -> `boxCollider.enabled = false`，此后 `OnTriggerStay2D` 永不触发 |
| `stageNum` 是 1-based | `GetStageData` 内部 `StageKeyList[stageNum - 1]`，传 0 会 `ArgumentOutOfRangeException` |
| `partNum` 是死参数 | `partNumForCheat` / `secondForCheat` / `isCheatExecution` 全项目零读取 |
| `BepInPlugin` 的 `Version` 常量名冲突 | 与 `BaseUnityPlugin.Version` 属性撞名会导致插件被跳过（`version is invalid`），改用 `Ver` 等别名 |
| `Input.GetKeyDown` 在本作失效 | 游戏用 New Input System，必须用 `Keyboard.current[Key.X].wasPressedThisFrame` |
| `ConfigEntry` 做开关会被持久化 | 误触一次就永久生效，运行时开关应用独立内存字段 |
| BepInEx 递归扫描 plugins 子目录 | 禁用插件要移出目录或改扩展名 |
| EFS 加密目录 | 某些目录被设为「新文件自动加密」，写入报 `EPERM`，`cipher /d` 也可能失败；遇到就换目录 |

---

## 目录结构

```
src/
  NientumAutoPlay/          自动打歌
  NientumChapterJump/       章节跳转 + 无敌 + 摄像机
  NientumOfflineEmbedded/   离线登录
  NientumSpeed/             倍速（实验性）
  NientumBypass/            版本绕过 + 谱面扫描
  NientumPathProbe/         BepInEx 与运行时路径诊断
  NientumResourceProbe/     已初始化 Addressables 目录探测
  NientumSniffer/           API 元数据与 JSON 结构诊断
docs/
  nientum_pattern_report.txt   谱面扫描报告
```

## 构建说明

`Lib/` 目录不在本仓库中（体积大且受版权限制）。请自行从游戏安装目录拷贝，见上方「依赖 DLL」清单。

**`Assembly-CSharp.dll` 必须与目标游戏版本匹配**，跨版本编译出的插件可能因元数据不匹配而运行失败。

---

## 免责声明

本项目仅供**个人学习与逆向工程研究**。游戏程序集、抓包数据等版权归 `QueseraGames` 所有。

请勿用于商业用途或传播破解版本。请支持正版。
