# 探测插件

本页记录两个已收录的本地诊断插件。两者都只在本机运行；本仓库不收录 HAR、抓包日志、认证令牌、设备标识或真实 API 响应。

## NientumPathProbe

插件启动时将 BepInEx 路径、游戏与程序集目录、系统编码/区域设置、操作系统信息及 Doorstop 环境变量写入 BepInEx 日志。它不发起网络请求，也不写独立报告文件。

Doorstop 环境变量可能包含机器上的安装路径，日志也可能暴露用户名或目录结构。分享日志前先检查并脱敏这些信息。

## NientumResourceProbe

插件在启动约 6 秒后枚举游戏已经初始化的 Addressables locators，并在 BepInEx 根目录生成：

- `nientum_probe_full.csv`：去重后的资源位置、资源键、InternalId、Provider 和类型。
- `nientum_probe_failed.csv`：只读扫描时预留的失败列表；默认不会加载资源，通常只有标题行。

默认配置仅读取已经存在于内存中的 locator，不调用 `Addressables.InitializeAsync()`。如果游戏还没初始化 Addressables，插件不会主动初始化，以免初始化远程 catalog 或访问网络。默认也不加载资源、不遍历或加载 `StreamingAssets` 下的裸 AssetBundle。扫描所有已注册 key 仍可能耗时，结果中的 InternalId 可能是本机路径或远端 URL；请勿未经检查就公开报告。

### 安装与构建

1. 确认游戏使用 Mono 版 BepInEx 6 和 .NET Standard 2.1 兼容环境。
2. 从本机游戏目录及 BepInEx 安装目录准备相应引用 DLL，放入对应项目的 `Lib/` 目录。路径探测需 `BepInEx.Core.dll`、`BepInEx.Unity.Mono.dll`、`UnityEngine.dll`、`UnityEngine.CoreModule.dll`；资源探测还需 `Unity.Addressables.dll`、`Unity.ResourceManager.dll`、`UnityEngine.AssetBundleModule.dll`。`Lib/` 已由 `.gitignore` 排除，游戏 DLL 不会进入仓库。
3. 在仓库根目录分别构建：

   ```powershell
   dotnet build src/NientumPathProbe/NientumPathProbe.csproj -c Release
   dotnet build src/NientumResourceProbe/NientumResourceProbe.csproj -c Release
   ```

4. 将生成的 `NientumPathProbe.dll` 或 `NientumResourceProbe.dll` 放到 `BepInEx/plugins/`。需要哪种诊断就只安装对应插件；检查完成后移除插件并重启游戏。

资源探测报告和 BepInEx 日志都可能含本地环境信息。请勿把这些运行时输出直接提交到仓库。

## 未收录：NientumSniffer

本地 Sniffer 原实现会记录 `Custom-UserToken`、`Device-Identifier` 等请求头、请求 URL/正文以及响应正文。即使不附带 HAR，发布这种默认记录敏感数据的代码也容易造成凭证泄漏，因此本仓库暂不收录该插件。若未来要加入，应先改成默认脱敏、限制记录范围，并提供明确的本地日志提示。
