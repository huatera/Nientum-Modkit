# 探测插件

本页记录三个已收录的本地诊断插件。它们都只在本机运行；本仓库不收录 HAR、抓包日志、认证令牌、设备标识或真实 API 响应。

## NientumPathProbe

插件启动时将 BepInEx 路径、游戏与程序集目录、系统编码/区域设置、操作系统信息及 Doorstop 环境变量写入 BepInEx 日志。它不发起网络请求，也不写独立报告文件。

Doorstop 环境变量可能包含机器上的安装路径，日志也可能暴露用户名或目录结构。分享日志前先检查并脱敏这些信息。

## NientumResourceProbe

插件在启动约 6 秒后枚举游戏已经初始化的 Addressables locators，并在 BepInEx 根目录生成：

- `nientum_probe_full.csv`：去重后的资源位置、资源键、InternalId、Provider 和类型。
- `nientum_probe_failed.csv`：只读扫描时预留的失败列表；默认不会加载资源，通常只有标题行。

默认配置仅读取已经存在于内存中的 locator，不调用 `Addressables.InitializeAsync()`。如果游戏还没初始化 Addressables，插件不会主动初始化，以免初始化远程 catalog 或访问网络。默认也不加载资源、不遍历或加载 `StreamingAssets` 下的裸 AssetBundle。扫描所有已注册 key 仍可能耗时，结果中的 InternalId 可能是本机路径或远端 URL；请勿未经检查就公开报告。

## NientumSniffer

插件挂钩 `UnityWebRequest.SendWebRequest()` 和 `GameBase.WebResponse`，仅为 URL 中含 `queseragames` 的请求输出脱敏元数据。日志包括：去除查询参数和片段后的 endpoint、请求方法、已知请求头是否存在、请求/响应正文类型与长度、HTTP 状态、错误是否发生，以及最多四层、每层最多三项样例的 JSON 结构和数组长度。

以下内容不会进入日志：完整 URL、查询字符串、请求头值、设备标识、令牌、`Custom-RequestId` 的值、请求正文、响应正文、属性值、错误详情和被识别的敏感属性名。短 `id` 是由本次进程内随机 salt 与完整 URL 计算的关联指纹；它不显示原 URL，也无法跨进程追踪请求，但同一进程内便于关联一次请求与响应。插件不写 HAR 或其他独立抓包文件。

这是结构化诊断工具，不能用来还原完整请求载荷或服务器响应。JSON 结构仍会显示普通属性名和数组长度，因此分享日志前应检查是否包含业务敏感信息。对游戏请求执行挂钩会改变运行时行为；排查完成后移除插件并重启游戏。

### 安装与构建

1. 确认游戏使用 Mono 版 BepInEx 6 和 .NET Standard 2.1 兼容环境。
2. 从本机游戏目录及 BepInEx 安装目录准备相应引用 DLL，放入对应项目的 `Lib/` 目录。路径探测需 `BepInEx.Core.dll`、`BepInEx.Unity.Mono.dll`、`UnityEngine.dll`、`UnityEngine.CoreModule.dll`；资源探测还需 `Unity.Addressables.dll`、`Unity.ResourceManager.dll`、`UnityEngine.AssetBundleModule.dll`；Sniffer 需 `0Harmony.dll`、`Assembly-CSharp.dll`、`BepInEx.Core.dll`、`BepInEx.Unity.Mono.dll`、`UnityEngine.dll`、`UnityEngine.CoreModule.dll`、`UnityEngine.UnityWebRequestModule.dll`、`Newtonsoft.Json.dll`。`Lib/` 已由 `.gitignore` 排除，游戏 DLL 不会进入仓库。
3. 在仓库根目录分别构建：

   ```powershell
   dotnet build src/NientumPathProbe/NientumPathProbe.csproj -c Release
   dotnet build src/NientumResourceProbe/NientumResourceProbe.csproj -c Release
   dotnet build src/NientumSniffer/NientumSniffer.csproj -c Release
   ```

4. 将生成的对应 `NientumPathProbe.dll`、`NientumResourceProbe.dll` 或 `NientumSniffer.dll` 放到 `BepInEx/plugins/`。需要哪种诊断就只安装对应插件；检查完成后移除插件并重启游戏。

资源探测报告、Sniffer 日志和 BepInEx 日志都可能含本地环境或业务元数据。请勿把这些运行时输出直接提交到仓库。

原始 Sniffer 会原样记录认证头、设备标识、完整请求与响应正文；本仓库收录的是脱敏版本，默认禁用这些内容的输出。它仍属于逆向诊断代码，请只在获得授权的本地测试环境中使用。
