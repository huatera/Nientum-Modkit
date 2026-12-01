using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity;
using BepInEx.Unity.Mono;
using GameBase;
using Nientum.Models;
using HarmonyLib;
using System;
using System.Collections;
using System.Reflection;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.Networking;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.ResourceManagement.ResourceLocations;
using UnityEngine.U2D;

namespace NientumBypass
{
    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    public class Plugin : BaseUnityPlugin
    {
        public const string PluginGuid    = "local.nientum.versionbypass";
        public const string PluginName    = "Nientum Version Bypass";
        public const string PluginVersion = "1.1.0";

        internal static ManualLogSource Log;

        // 谱面扫描：启动后 3 秒枚举 GamePart 表，输出每首歌 x 每难度的谱面存在情况
        public const bool EnablePatternScan = true;

        private void Awake()
        {
            Log = Logger;
            Log.LogInfo($"[{PluginName}] 加载中...");

            var harmony = new Harmony(PluginGuid);
            harmony.PatchAll(typeof(TryLoginPatch));
            harmony.PatchAll(typeof(GetTrackAsyncPatch));

            Log.LogInfo($"[{PluginName}] Patch 完成，本地歌单 {GetTrackAsyncPatch.LocalTracks.Length} 首");

            if (EnablePatternScan)
            {
                Log.LogInfo("[PatternScan] 3 秒后开始谱面扫描");
                StartCoroutine(PatternScanner.Run());
            }
        }
    }

    /// <summary>
    /// 谱面扫描：遍历 GamePart 表，输出每首歌 Normal/Hard/Extreme 三个难度
    /// 是否有谱面（PatternName_0 / _1 / _2 是否存在于 Addressables）。
    /// 报告写入 BepInEx/nientum_pattern_report.txt
    /// </summary>
    internal static class PatternScanner
    {
        public static IEnumerator Run()
        {
            yield return new WaitForSeconds(3f);

            var sb = new StringBuilder();
            sb.AppendLine("# Nientum Pattern Scan");
            sb.AppendLine("# generated: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            sb.AppendLine("# stageKey | partNum | patternName | Normal | Hard | Extreme");
            sb.AppendLine();

            HashSet<string> allKeys = null;
            try
            {
                allKeys = new HashSet<string>();
                foreach (var locator in Addressables.ResourceLocators)
                {
                    if (locator == null || locator.Keys == null) continue;
                    foreach (object k in locator.Keys)
                    {
                        if (k == null) continue;
                        allKeys.Add(k.ToString());
                    }
                }
                Plugin.Log.LogInfo("[PatternScan] Addressables keys 总数: " + allKeys.Count);
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("[PatternScan] 枚举 keys 失败: " + e.Message);
            }

            int totalParts = 0, withN = 0, withH = 0, withE = 0;
            var partStageMap = new Dictionary<string, int>();
            int onlyNCount = 0;

            try
            {
                var holder = ScriptDataManager.Instance.GetTableData<GamePartTableDataHolder>();
                if (holder == null)
                {
                    Plugin.Log.LogError("[PatternScan] GamePartTableDataHolder 为 null");
                }
                else
                {
                    var fld = typeof(GamePartTableDataHolder).GetField("_data",
                        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                    var dict = fld?.GetValue(holder) as Dictionary<int, GamePartTableDataHolder.Data>;
                    if (dict == null)
                    {
                        Plugin.Log.LogError("[PatternScan] 无法取得 _data 字典");
                    }
                    else
                    {
                        var rows = new List<string>();
                        Plugin.Log.LogInfo("[PatternScan] GamePart 条目数: " + dict.Count);
                        foreach (var kv in dict)
                        {
                            var d = kv.Value;
                            if (d == null) continue;
                            if (!string.IsNullOrEmpty(d.StageKey) && !string.IsNullOrEmpty(d.PatternName))
                            {
                                int c; partStageMap.TryGetValue(d.StageKey, out c); partStageMap[d.StageKey] = c + 1;
                            }
                            totalParts++;

                            bool hasN = HasPattern(allKeys, d.PatternName, 0);
                            bool hasH = HasPattern(allKeys, d.PatternName, 1);
                            bool hasE = HasPattern(allKeys, d.PatternName, 2);

                            if (hasN) withN++;
                            if (hasH) withH++;
                            if (hasE) withE++;
                            if (hasN && !hasH && !hasE) onlyNCount++;

                            rows.Add(string.Format("{0} | {1} | {2} | {3} | {4} | {5}",
                                d.StageKey, d.Num, d.PatternName,
                                hasN ? "Y" : "-", hasH ? "Y" : "-", hasE ? "Y" : "-"));
                        }

                        rows.Sort();
                        foreach (var r in rows) sb.AppendLine(r);
                    }
                }
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("[PatternScan] 扫描异常: " + e);
            }

            var jumpable = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                var actHolder = ScriptDataManager.Instance.GetTableData<GameActTableDataHolder>();
                var actFld = typeof(GameActTableDataHolder).GetField("_data", System.Reflection.BindingFlags.Instance | BindingFlags.NonPublic);
                var actDict = actFld == null ? null : actFld.GetValue(actHolder) as Dictionary<int, GameActTableDataHolder.Data>;
                if (actDict != null)
                    foreach (var kv2 in actDict)
                    {
                        var a = kv2.Value;
                        if (a == null || a.StageKeyList == null) continue;
                        foreach (var sk in a.StageKeyList) if (!string.IsNullOrEmpty(sk)) jumpable.Add(sk);
                    }
            }
            catch (Exception ex) { Plugin.Log.LogWarning("[PatternScan] GameAct: " + ex.Message); }

            var allStages = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                var stHolder = ScriptDataManager.Instance.GetTableData<GameStageTableDataHolder>();
                var stFld = typeof(GameStageTableDataHolder).GetField("_data", System.Reflection.BindingFlags.Instance | BindingFlags.NonPublic);
                var stDict = stFld == null ? null : stFld.GetValue(stHolder) as Dictionary<int, GameStageTableDataHolder.Data>;
                if (stDict != null)
                    foreach (var kv3 in stDict)
                    {
                        var s = kv3.Value;
                        if (s != null && !string.IsNullOrEmpty(s.StageKey)) allStages.Add(s.StageKey);
                    }
            }
            catch (Exception ex) { Plugin.Log.LogWarning("[PatternScan] GameStage: " + ex.Message); }

            var notInAct = new List<string>();
            foreach (var s in allStages) if (!jumpable.Contains(s)) notInAct.Add(s);
            notInAct.Sort();

            var partOnly = new List<string>();
            foreach (var kv4 in partStageMap) if (!allStages.Contains(kv4.Key)) partOnly.Add(kv4.Key);
            partOnly.Sort();

            sb.AppendLine();
            sb.AppendLine("# ===== REACHABILITY =====");
            sb.AppendLine("# GameStage total: " + allStages.Count);
            sb.AppendLine("# GameAct jumpable: " + jumpable.Count);
            sb.AppendLine("# ORPHAN (in GameStage, not in any Act): " + notInAct.Count);
            foreach (var s in notInAct) sb.AppendLine("#   ORPHAN " + s);
            sb.AppendLine("# PATTERN_ONLY (has pattern, not in GameStage): " + partOnly.Count);
            foreach (var s in partOnly) sb.AppendLine("#   PATTERN_ONLY " + s);
            sb.AppendLine();
            sb.AppendLine(string.Format("SUMMARY: parts={0} Normal={1} Hard={2} Extreme={3} onlyNormal={4}",
                totalParts, withN, withH, withE, onlyNCount));

            try
            {
                string outPath = Path.Combine(BepInEx.Paths.BepInExRootPath, "nientum_pattern_report.txt");
                File.WriteAllText(outPath, sb.ToString(), Encoding.UTF8);
                Plugin.Log.LogInfo("[PatternScan] 报告已写入: " + outPath);
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("[PatternScan] 写报告失败: " + e.Message);
            }

            Plugin.Log.LogInfo(string.Format(
                "[PatternScan] ===== 完成 ===== parts={0} Normal={1} Hard={2} Extreme={3}",
                totalParts, withN, withH, withE));
        }

        private static bool HasPattern(HashSet<string> keys, string patternName, int difficulty)
        {
            if (string.IsNullOrEmpty(patternName) || keys == null) return false;
            string addr = patternName + "_" + difficulty;
            if (keys.Contains(addr)) return true;
            foreach (var k in keys)
            {
                if (k == addr || k.EndsWith("/" + addr, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }
    }

    [HarmonyPatch(typeof(GameBase.User), "TryLogin")]
    internal static class TryLoginPatch
    {
        private static bool Prefix(GameBase.User __instance, ref IEnumerator __result)
        {
            Plugin.Log.LogInfo("[NientumBypass] TryLogin 被拦截，注入假 Token 跳过服务器登录");
            var tokenProp = typeof(GameBase.User).GetProperty("Token",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public);
            if (tokenProp != null && tokenProp.CanWrite)
            {
                tokenProp.SetValue(__instance, "OFFLINE_FAKE_TOKEN");
            }
            else
            {
                var backing = typeof(GameBase.User).GetField("<Token>k__BackingField",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                backing?.SetValue(__instance, "OFFLINE_FAKE_TOKEN");
            }
            __result = EmptyEnumerator();
            return false;
        }

        private static IEnumerator EmptyEnumerator() { yield break; }
    }

    [HarmonyPatch(typeof(GameBase.User), "GetTrackAsync")]
    internal static class GetTrackAsyncPatch
    {
        public static readonly (int pk, string key, string title, string titleSuffix, string artist, string orderString, int diff0, int diff1, int diff2)[] LocalTracks = new (int, string, string, string, string, string, int, int, int)[]
        {
            ( 3, "track.luckycoaster",           "Lucky Coaster",               "",              "seatrus",                                "luckycoaster",           3,  7, 0),
            ( 4, "track.runintheshining",        "Run in the Shining!",         "",              "Halv",                                   "runintheshining",        4,  9, 0),
            ( 8, "track.heartcore",              "Heartcore",                   "feat. 모구구",  "Roy Mikelate & FidgetSpinny",            "heartcore",              3,  7, 0),
            ( 9, "track.nientumfortunewaltz",    "Nientum Fortune Waltz",       "",              "PYKAMIA",                                "nientumfortunewaltz",    3,  8, 0),
            (12, "track.theaterdollflipcrack",   "Theater Doll",                "~Flip-Crack~",  "Kagetora. feat. Sera Amagi & Scarlette", "theaterdollfipcrack",    2,  8, 0),
            (14, "track.flameoftheheretic",      "Flame of the Heretic",        "",              "Scarlette",                              "flameoftheheretic",      6, 10, 0),
            (15, "track.anaudiencewithhades",    "An Audience with Hades",      "",              "Scarlette",                              "anaudiencewithhades",    5,  7, 0),
            (16, "track.catscatsseesaw",         "Cats, Cats, See-saw?",        "feat. MYULee",  "Scarlette",                              "catscatsseesaw",         4,  7, 0),
            (17, "track.idontbelieveineternity", "I Don't Believe in Eternity", "",              "Scarlette",                              "idontbelieveineternity", 5, 10, 0),
            (18, "track.waltzofthecinder",       "Waltz of the Cinder",         "feat. Sennzai", "Scarlette",                              "waltzofthecinder",       3,  7, 0),
        };

        private static bool Prefix(GameBase.User __instance, Action actionFail, ref IEnumerator __result)
        {
            Plugin.Log.LogInfo($"[NientumBypass] GetTrackAsync 被拦截，注入本地 {LocalTracks.Length} 首歌单");
            try
            {
                var trackList = BuildFakeTracks();
                var allFields = typeof(GameBase.User).GetFields(
                    System.Reflection.BindingFlags.Instance |
                    System.Reflection.BindingFlags.NonPublic |
                    System.Reflection.BindingFlags.Public);
                bool tracksFieldSet = false;
                foreach (var f in allFields)
                {
                    if (f.Name.Contains("Tracks") || f.FieldType.FullName.Contains("IEnumerable`1[[Track"))
                    {
                        f.SetValue(__instance, trackList);
                        tracksFieldSet = true;
                    }
                }
                if (!tracksFieldSet) Plugin.Log.LogWarning("[NientumBypass] 没找到 Tracks 的 backing field");
                Plugin.Log.LogInfo($"[NientumBypass] 已注入 {trackList.Count} 首");
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("[NientumBypass] GetTrackAsync 注入失败: " + e);
            }
            __result = EmptyEnumerator();
            return false;
        }

        private static List<Track> BuildFakeTracks()
        {
            var list = new List<Track>();
            var releaseDate = new DateTime(2025, 11, 23, 15, 0, 0, DateTimeKind.Utc);
            foreach (var t in LocalTracks)
            {
                var jo = new Newtonsoft.Json.Linq.JObject();
                jo["pk"] = t.pk;
                jo["trackItemKey"] = t.key;
                jo["title"] = t.title;
                jo["localizedTitle"] = "";
                jo["titleSuffix"] = t.titleSuffix;
                jo["orderString"] = t.orderString;
                jo["artist"] = t.artist;
                jo["state"] = 1;
                jo["difficulty0"] = t.diff0;
                jo["difficulty1"] = t.diff1;
                jo["difficulty2"] = t.diff2;
                jo["playVisualPartsSetType"] = 0;
                jo["new"] = 0;
                jo["collaboration"] = 0;
                jo["original"] = 1;
                jo["dlcKey"] = "dlc.default";
                jo["clientVersion"] = 0;
                jo["createdAt"] = releaseDate;
                jo["updatedAt"] = null;
                try
                {
                    list.Add(new Track(jo));
                }
                catch (Exception ex)
                {
                    Plugin.Log.LogWarning($"  Track build FAILED for {t.key}: {ex.Message}");
                }
            }
            return list;
        }

        private static IEnumerator EmptyEnumerator() { yield break; }
    }
}
