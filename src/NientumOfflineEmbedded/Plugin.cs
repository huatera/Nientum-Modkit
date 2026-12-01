using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.Mono;
using GameBase;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using Nientum.Models;

namespace NientumOfflineEmbedded
{
    [BepInPlugin(Guid, Name, Version)]
    public class Plugin : BaseUnityPlugin
    {
        public const string Guid = "local.nientum.offline.embedded";
        public const string Name = "Nientum Offline";
        public const string Version = "3.1.0";

        internal static ManualLogSource Log;

        private void Awake()
        {
            Log = Logger;

            try
            {
                OfflineData.LoadEmbedded();
            }
            catch (Exception e)
            {
                Log.LogError($"[{Name}] embedded data load FAILED, plugin inactive: {e}");
                return;
            }

            var harmony = new Harmony(Guid);
            harmony.PatchAll(typeof(OfflineLoginPatch));
            harmony.PatchAll(typeof(OfflineInitialInfoPatch));
            harmony.PatchAll(typeof(OfflineTrackPatch));

            Log.LogInfo($"[{Name}] v{Version} ready -> {OfflineData.Summary()}");
        }
    }

    // ================= offline data (embedded) =================
    internal static class OfflineData
    {
        private const string ResourceName = "NientumOfflineEmbedded.offline_data.json";

        // \u4fdd\u5e95\u503c\uff1a\u5373\u4f7f\u6570\u636e\u91cc\u7684 token \u4e3a\u7a7a\uff0c\u4e5f\u4fdd\u8bc1 Global.User.Token \u975e\u7a7a\uff0c
        // \u907f\u514d InitUIScene \u7684 IsNullOrEmpty \u5224\u65ad\u5931\u8d25\u800c\u5361\u5728\u521d\u59cb\u5316\u573a\u666f\u3002
        private const string FallbackToken = "OFFLINE_TOKEN";

        public static string FallbackTokenValue => FallbackToken;

        public static string Token = FallbackToken;
        public static JToken InitialInfo;
        public static JToken TrackList;

        public static void LoadEmbedded()
        {
            var asm = typeof(Plugin).Assembly;
            using (var stream = asm.GetManifestResourceStream(ResourceName))
            {
                if (stream == null)
                {
                    var names = string.Join(", ", asm.GetManifestResourceNames());
                    throw new Exception($"embedded resource '{ResourceName}' not found. available: [{names}]");
                }
                using (var reader = new StreamReader(stream, Encoding.UTF8))
                {
                    var root = JObject.Parse(reader.ReadToEnd());

                    // Token \u5728\u6574\u4e2a\u9879\u76ee\u91cc\u53ea\u6709\u4e00\u4e2a\u7528\u9014\uff1a
                    // InitUIScene \u91cc\u7684 !string.IsNullOrEmpty(Global.User.Token)
                    // \u6240\u4ee5\u5b83\u53ea\u9700\u8981\u975e\u7a7a\u5373\u53ef\uff0c\u5185\u5bb9\u672c\u8eab\u6ca1\u6709\u4efb\u4f55\u610f\u4e49\u3002
                    // \u5fc5\u987b\u7528 IsNullOrEmpty \u800c\u4e0d\u662f ??\uff0c\u5426\u5219 "token":"" \u4f1a\u5bfc\u81f4\u5361\u6b7b\u3002
                    var t = root["token"]?.Value<string>();
                    Token = string.IsNullOrEmpty(t) ? FallbackToken : t;

                    InitialInfo = root["initialinfo"];
                    TrackList = root["track"];
                }
            }
            if (InitialInfo == null) throw new Exception("initialinfo missing in embedded data");
            if (string.IsNullOrEmpty(Token)) Token = FallbackToken;
        }

        public static string Summary()
        {
            int t = (InitialInfo?["tracks"] as JArray)?.Count ?? -1;
            int tl = (TrackList?["Track"] as JArray)?.Count ?? -1;
            int ui = (InitialInfo?["userItems"] as JArray)?.Count ?? -1;
            return $"tracks={t} freeTracks={tl} userItems={ui}";
        }

        public static void SetProp(object target, string propName, object value)
        {
            var f = AccessTools.Field(target.GetType(), $"<{propName}>k__BackingField");
            if (f == null) throw new Exception($"backing field not found: {propName}");
            f.SetValue(target, value);
        }
    }

    [HarmonyPatch(typeof(User), "TryLogin")]
    internal static class OfflineLoginPatch
    {
        private static bool Prefix(User __instance, ref IEnumerator __result)
        {
            // \u5373\u4f7f\u8d4b\u503c\u5931\u8d25\u4e5f\u5fc5\u987b\u8fd4\u56de\u4e00\u4e2a\u975e\u7a7a Token\uff0c
            // \u5426\u5219 InitUIScene \u7684 IsNullOrEmpty \u4f1a\u628a\u6e38\u620f\u5361\u5728\u521d\u59cb\u5316\u573a\u666f\u3002
            try
            {
                OfflineData.SetProp(__instance, "Token", OfflineData.Token);
            }
            catch (Exception e)
            {
                Plugin.Log.LogError($"[offline] set Token failed: {e.Message}");
                try { OfflineData.SetProp(__instance, "Token", OfflineData.FallbackTokenValue); }
                catch { /* \u65e0\u6cd5\u5199\u5165\u65f6\u53ea\u80fd\u653e\u5f03\uff0c\u4f46\u81f3\u5c11\u4e0d\u4f1a\u629b\u5f02\u5e38 */ }
            }

            Plugin.Log.LogInfo("[offline] login skipped");
            __result = Empty();
            return false;
        }
        private static IEnumerator Empty() { yield break; }
    }

    [HarmonyPatch(typeof(User), "UpdateInitialInfo")]
    internal static class OfflineInitialInfoPatch
    {
        private static bool Prefix(User __instance, Action<bool> onEnd, ref IEnumerator __result)
        {
            try
            {
                var d = OfflineData.InitialInfo;
                if (d == null) throw new Exception("initialinfo missing");

                var items = new List<Item>();
                foreach (var t in (JArray)d["items"]) items.Add(new Item(t));

                var products = new List<Product>();
                foreach (var t in (JArray)d["products"]) products.Add(new Product(t));

                var tracks = new List<Track>();
                foreach (var t in (JArray)d["tracks"]) tracks.Add(new Track(t));

                var unlocks = new List<ItemUnlock>();
                foreach (var t in (JArray)d["itemUnlocks"]) unlocks.Add(new ItemUnlock(t));

                var userItems = new List<UserItem>();
                foreach (var t in (JArray)d["userItems"])
                {
                    var ui = new UserItem(t);
                    if (ui.State != UserItemState.DELETED) userItems.Add(ui);
                }

                OfflineData.SetProp(__instance, "Items", items);
                OfflineData.SetProp(__instance, "Products", products);
                OfflineData.SetProp(__instance, "Tracks", tracks);
                OfflineData.SetProp(__instance, "ItemUnlocks", unlocks);
                OfflineData.SetProp(__instance, "UserItems", userItems);

                // \u6700\u540e\u4e00\u9053\u4fdd\u9669\uff1aToken \u5fc5\u987b\u975e\u7a7a\n                try { OfflineData.SetProp(__instance, "Token", OfflineData.Token); } catch { }

                Plugin.Log.LogInfo($"[offline] initialinfo: items={items.Count} products={products.Count} tracks={tracks.Count} unlocks={unlocks.Count} userItems={userItems.Count}");
            }
            catch (Exception e)
            {
                Plugin.Log.LogError($"[offline] initialinfo failed: {e}");
            }

            // onEnd \u5fc5\u987b\u8c03\u7528\uff0c\u5426\u5219\u8c03\u7528\u65b9\u7684\u6807\u5fd7\u4f4d\u6c38\u8fdc\u662f false\uff0c\u6e38\u620f\u5361\u5728\u521d\u59cb\u5316\u3002
            // \u5373\u4f7f\u6570\u636e\u6784\u9020\u5931\u8d25\u4e5f\u8981\u901a\u77e5\uff0c\u8ba9\u6e38\u620f\u81ea\u5df1\u53bb\u62a5\u9519\u800c\u4e0d\u662f\u65e0\u58f0\u5361\u6b7b\u3002
            try
            {
                onEnd?.Invoke(true);
            }
            catch (Exception e)
            {
                Plugin.Log.LogError($"[offline] onEnd callback threw: {e}");
            }

            __result = Empty();
            return false;
        }
        private static IEnumerator Empty() { yield break; }
    }

    [HarmonyPatch(typeof(User), "GetTrackAsync")]
    internal static class OfflineTrackPatch
    {
        private static bool Prefix(User __instance, Action actionFail, ref IEnumerator __result)
        {
            try
            {
                var arr = OfflineData.TrackList?["Track"] as JArray;
                if (arr == null) throw new Exception("track list missing");
                var list = new List<Track>();
                foreach (var t in arr) list.Add(new Track(t));
                OfflineData.SetProp(__instance, "Tracks", list);
                Plugin.Log.LogInfo($"[offline] free-play tracks: {list.Count}");
            }
            catch (Exception e)
            {
                Plugin.Log.LogError($"[offline] track list failed: {e}");
                actionFail?.Invoke();
            }
            __result = Empty();
            return false;
        }
        private static IEnumerator Empty() { yield break; }
    }
}
