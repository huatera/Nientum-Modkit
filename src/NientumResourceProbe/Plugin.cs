using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity;
using BepInEx.Unity.Mono;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.ResourceManagement.ResourceLocations;

namespace NientumResourceProbe
{
    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    public class Plugin : BaseUnityPlugin
    {
        public const string PluginGuid = "com.nientum.resourceprobe";
        public const string PluginName = "Nientum Resource Probe";
        public const string PluginVersion = "3.1.0";

        // ===== 配置项 =====
        private static readonly bool ActuallyLoad = false; // 默认只枚举，不加载资源
        private static readonly int MaxLocations = 0;       // 0 = 扫全部
        private const int LogEvery = 100;            // 进度日志频率
        private const float StartDelay = 6f;         // 启动后延迟秒数
        private const float LoadTimeout = 15f;       // 单个资源加载超时（秒；启用加载时使用）
        private const int GcEvery = 200;             // 每 N 个资源强制 GC 一次
        private static readonly bool ScanStreamingBundles = false; // 默认不读/加载 StreamingAssets 下裸 AB

        internal static ManualLogSource Log;
        private static MethodInfo _loadAssetByLocationGeneric;
        private static MethodInfo _loadAssetByKeyGeneric;

        private void Awake()
        {
            Log = Logger;
            Log.LogInfo("[" + PluginName + "] v" + PluginVersion + " 加载完成，" + StartDelay + " 秒后开始扫描...");

            // 优先找按 IResourceLocation 加载的重载（更准），fallback 到按 object key 的重载
            foreach (var m in typeof(Addressables).GetMethods(BindingFlags.Public | BindingFlags.Static))
            {
                if (m.Name != "LoadAssetAsync") continue;
                if (!m.IsGenericMethodDefinition) continue;
                var ps = m.GetParameters();
                if (ps.Length != 1) continue;
                if (ps[0].ParameterType == typeof(IResourceLocation))
                    _loadAssetByLocationGeneric = m;
                else if (ps[0].ParameterType == typeof(object))
                    _loadAssetByKeyGeneric = m;
            }
            if (_loadAssetByLocationGeneric == null && _loadAssetByKeyGeneric == null)
                Log.LogWarning("[Probe] 找不到可用的 Addressables.LoadAssetAsync<T> 重载");

            StartCoroutine(RunFullProbe());
        }

        private static string Csv(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            bool needQuote = s.IndexOfAny(new[] { ',', '"', '\r', '\n' }) >= 0;
            s = s.Replace("\"", "\"\"");
            return needQuote ? "\"" + s + "\"" : s;
        }

        private IEnumerator RunFullProbe()
        {
            yield return new WaitForSeconds(StartDelay);

            // Read only locators that the game has already initialized. Calling
            // InitializeAsync here could download a remote catalog.
            if (Addressables.ResourceLocators == null)
            {
                Log.LogWarning("[Probe] 游戏尚未提供已初始化的 Addressables locators；为避免网络初始化，本次停止扫描。");
                yield break;
            }

            // === 2) 收集去重 location ===
            Log.LogInfo("[Probe] ====== 开始收集 Location ======");
            var locations = new List<IResourceLocation>();
            var seenSig = new HashSet<string>();
            int keyCount = 0;
            try
            {
                foreach (var loc in Addressables.ResourceLocators)
                {
                    if (loc == null || loc.Keys == null) continue;
                    foreach (var k in loc.Keys)
                    {
                        if (k == null) continue;
                        keyCount++;
                        IList<IResourceLocation> locs;
                        if (!loc.Locate(k, typeof(UnityEngine.Object), out locs)) continue;
                        if (locs == null) continue;
                        foreach (var l in locs)
                        {
                            if (l == null) continue;
                            string sig = (l.InternalId ?? "") + "|" + (l.ProviderId ?? "") + "|" +
                                         (l.ResourceType != null ? l.ResourceType.FullName : "");
                            if (seenSig.Add(sig)) locations.Add(l);
                        }
                    }
                }
            }
            catch (Exception e) { Log.LogError("[Probe] 收集 location 失败: " + e.Message); }
            Log.LogInfo("[Probe] 遍历 key 数量: " + keyCount + "，去重后 location 数量: " + locations.Count);

            int limit = locations.Count;
            if (MaxLocations > 0 && MaxLocations < limit) limit = MaxLocations;

            var sb = new StringBuilder();
            sb.AppendLine("index,primaryKey,internalId,provider,type,load_ok,error");
            var failList = new StringBuilder();
            failList.AppendLine("index,primaryKey,internalId,provider,type,error");
            int loaded = 0, failedLoad = 0, skipped = 0;

            // === 3) 主循环：逐个尝试加载 ===
            for (int i = 0; i < limit; i++)
            {
                yield return ProbeOne(i, locations[i], sb, failList,
                    v => { if (v == 1) loaded++; else if (v == 0) skipped++; else failedLoad++; });

                if ((i + 1) % LogEvery == 0)
                    Log.LogInfo("[Probe] 进度 " + (i + 1) + "/" + limit +
                                " (OK=" + loaded + " skip=" + skipped + " 失败=" + failedLoad + ")");
                if ((i + 1) % GcEvery == 0)
                {
                    Resources.UnloadUnusedAssets();
                    GC.Collect();
                    yield return null;
                }
            }

            // === 4) 扫描 StreamingAssets 下裸 UnityFS AssetBundle ===
            int bundleOk = 0, bundleFail = 0;
            var bundleReport = new StringBuilder();
            bundleReport.AppendLine("file,size,ok,asset_count,error");
            if (ScanStreamingBundles)
                yield return ScanStreaming(bundleReport, r => { bundleOk += r.ok; bundleFail += r.fail; });

            // === 5) 写文件 ===
            try
            {
                string root = Paths.BepInExRootPath;
                File.WriteAllText(Path.Combine(root, "nientum_probe_full.csv"), sb.ToString(), Encoding.UTF8);
                File.WriteAllText(Path.Combine(root, "nientum_probe_failed.csv"), failList.ToString(), Encoding.UTF8);
                if (ScanStreamingBundles)
                    File.WriteAllText(Path.Combine(root, "nientum_probe_bundles.csv"), bundleReport.ToString(), Encoding.UTF8);
                Log.LogInfo("[Probe] ====== 完成 ======");
                Log.LogInfo("[Probe] Addressables: OK=" + loaded + " skip=" + skipped + " 失败=" + failedLoad + " / 总=" + limit);
                if (ScanStreamingBundles)
                    Log.LogInfo("[Probe] 裸AssetBundle: OK=" + bundleOk + " 失败=" + bundleFail);
                Log.LogInfo("[Probe] 报告目录: " + root);
            }
            catch (Exception e) { Log.LogError("[Probe] 写 CSV 失败: " + e.Message); }
        }

        private struct BundleStat { public int ok; public int fail; }

        // 单个 location 的探测。result 回调：1=成功, 0=跳过, -1=失败
        private IEnumerator ProbeOne(int index, IResourceLocation l,
                                     StringBuilder sb, StringBuilder failList,
                                     Action<int> result)
        {
            string primaryKey = l.PrimaryKey ?? "";
            string internalId = l.InternalId ?? "";
            string provider = "";
            if (l.ProviderId != null)
            {
                var parts = l.ProviderId.Split('.');
                provider = parts[parts.Length - 1];
            }
            Type resType = l.ResourceType;
            string typeName = resType != null ? resType.Name : "";
            string loadOk = "no", err = "";
            int outcome = -1;

            bool shouldLoad = ActuallyLoad
                              && resType != null
                              && typeof(UnityEngine.Object).IsAssignableFrom(resType)
                              && typeName != "IAssetBundleResource"
                              && (resType.FullName == null || !resType.FullName.Contains("IAssetBundleResource"));

            if (!shouldLoad)
            {
                loadOk = "skip"; outcome = 0;
            }
            else
            {
                object handleObj = null;
                try
                {
                    if (_loadAssetByLocationGeneric != null)
                    {
                        var m = _loadAssetByLocationGeneric.MakeGenericMethod(resType);
                        handleObj = m.Invoke(null, new object[] { l });
                    }
                    else if (_loadAssetByKeyGeneric != null)
                    {
                        var m = _loadAssetByKeyGeneric.MakeGenericMethod(resType);
                        handleObj = m.Invoke(null, new object[] { primaryKey });
                    }
                }
                catch (Exception e)
                {
                    var inner = e.InnerException ?? e;
                    err = "load_start:" + inner.Message;
                }

                if (handleObj != null)
                {
                    var ht = handleObj.GetType();
                    var isDoneProp = ht.GetProperty("IsDone");
                    var statusProp = ht.GetProperty("Status");
                    var resultProp = ht.GetProperty("Result");
                    var exProp = ht.GetProperty("OperationException");

                    float start = Time.realtimeSinceStartup;
                    bool timedOut = false;
                    while (isDoneProp != null && !(bool)isDoneProp.GetValue(handleObj, null))
                    {
                        if (Time.realtimeSinceStartup - start > LoadTimeout) { timedOut = true; break; }
                        yield return null;
                    }

                    if (timedOut)
                    {
                        loadOk = "no"; outcome = -1;
                        if (string.IsNullOrEmpty(err)) err = "timeout:" + LoadTimeout + "s";
                    }
                    else
                    {
                        var status = statusProp != null ? statusProp.GetValue(handleObj, null) : null;
                        var statusStr = status != null ? status.ToString() : "";
                        var res = resultProp != null ? resultProp.GetValue(handleObj, null) : null;
                        if (statusStr == "Succeeded" && res != null) { loadOk = "yes"; outcome = 1; }
                        else
                        {
                            loadOk = "no"; outcome = -1;
                            if (string.IsNullOrEmpty(err))
                            {
                                if (exProp != null)
                                {
                                    var ex = exProp.GetValue(handleObj, null) as Exception;
                                    err = ex != null ? "load:" + ex.Message : "load:status=" + statusStr;
                                }
                                else err = "load:status=" + statusStr;
                            }
                        }
                    }

                    // 释放
                    try
                    {
                        var releaseM = typeof(Addressables).GetMethod("Release", new[] { ht });
                        if (releaseM != null) releaseM.Invoke(null, new[] { handleObj });
                    }
                    catch { }
                }
                else if (string.IsNullOrEmpty(err))
                {
                    err = "load_start:handle_null"; loadOk = "no"; outcome = -1;
                }
            }

            sb.Append(index).Append(',')
              .Append(Csv(primaryKey)).Append(',')
              .Append(Csv(internalId)).Append(',')
              .Append(Csv(provider)).Append(',')
              .Append(Csv(typeName)).Append(',')
              .Append(loadOk).Append(',')
              .Append(Csv(err)).AppendLine();

            if (outcome == -1)
            {
                failList.Append(index).Append(',')
                        .Append(Csv(primaryKey)).Append(',')
                        .Append(Csv(internalId)).Append(',')
                        .Append(Csv(provider)).Append(',')
                        .Append(Csv(typeName)).Append(',')
                        .Append(Csv(err)).AppendLine();
            }

            result?.Invoke(outcome);
        }

        // 扫描 StreamingAssets 下的裸 UnityFS AssetBundle
        private IEnumerator ScanStreaming(StringBuilder report, Action<BundleStat> onDone)
        {
            var stat = new BundleStat();
            string sa = Application.streamingAssetsPath;
            Log.LogInfo("[Probe] 扫描 StreamingAssets: " + sa);
            if (!Directory.Exists(sa)) { onDone?.Invoke(stat); yield break; }

            string[] files = null;
            try { files = Directory.GetFiles(sa, "*", SearchOption.AllDirectories); }
            catch (Exception e) { Log.LogError("[Probe] 枚举 StreamingAssets 失败: " + e.Message); }
            if (files == null) { onDone?.Invoke(stat); yield break; }

            for (int i = 0; i < files.Length; i++)
            {
                string f = files[i];
                long size = 0;
                bool isBundle = false;
                string err = "";
                int assetCount = 0;
                bool ok = false;

                try
                {
                    var fi = new FileInfo(f);
                    size = fi.Length;
                    if (size < 8) { continue; } // 太小不可能是 UnityFS
                    using (var fs = File.OpenRead(f))
                    {
                        byte[] header = new byte[7];
                        if (fs.Read(header, 0, 7) == 7 &&
                            Encoding.ASCII.GetString(header) == "UnityFS")
                        {
                            isBundle = true;
                        }
                    }
                }
                catch (Exception e) { err = "stat:" + e.Message; }

                if (!isBundle && string.IsNullOrEmpty(err)) continue;

                if (isBundle)
                {
                    AssetBundle ab = null;
                    try { ab = AssetBundle.LoadFromFile(f); }
                    catch (Exception e) { err = "load:" + e.Message; }

                    if (ab != null)
                    {
                        try { assetCount = ab.GetAllAssetNames().Length; ok = true; }
                        catch (Exception e) { err = "enum:" + e.Message; }
                        try { ab.Unload(true); } catch { }
                    }
                    else if (string.IsNullOrEmpty(err))
                    {
                        err = "load:null";
                    }
                }

                if (ok) stat.ok++; else stat.fail++;

                report.Append(Csv(f)).Append(',')
                      .Append(size).Append(',')
                      .Append(ok ? "yes" : "no").Append(',')
                      .Append(assetCount).Append(',')
                      .Append(Csv(err)).AppendLine();

                if ((i + 1) % 50 == 0) yield return null;
            }

            Log.LogInfo("[Probe] StreamingAssets 裸 AB 扫描: OK=" + stat.ok + " 失败=" + stat.fail);
            onDone?.Invoke(stat);
        }
    }
}
