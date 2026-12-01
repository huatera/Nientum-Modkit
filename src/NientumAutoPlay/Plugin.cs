using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.Mono;
using HarmonyLib;
using UnityEngine;
using UnityEngine.InputSystem;

namespace NientumAutoPlay
{
    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    public sealed class Plugin : BaseUnityPlugin
    {
        public const string PluginGuid = "local.nientum.autoplay";
        public const string PluginName = "Nientum Auto Play";
        public const string PluginVersion = "1.4.0";

        internal static ManualLogSource Log;
        internal static bool Enabled = true;
        internal const float CoinJumpLead = 0f;
        internal static bool AutoAdvanceFlow = true;
        private static bool _startupPending;

        private void Awake()
        {
            Log = Logger;
            Log.LogInfo("[Nientum Auto Play] loading...");
            new Harmony(PluginGuid).PatchAll();
            Log.LogInfo("[Nientum Auto Play] Auto + MultiHit + coin-jump input enabled");
            Log.LogInfo("[Nientum Auto Play] Press F8 to toggle");
            _startupPending = true;
        }

        private void Update()
        {
            if (_startupPending && IsGameReady())
            {
                _startupPending = false;
                Toast.ShowStartup(Enabled);
            }
            var keyboard = Keyboard.current;
            if (keyboard != null && keyboard[Key.F8].wasPressedThisFrame)
            {
                Enabled = !Enabled;
                Toast.Show(Enabled);
            }
        }

        // Wait until the game reaches a real scene (not Init), so the startup
        // toast is not swallowed by the logo / disclaimer screens.
        private static bool IsGameReady()
        {
            try
            {
                var gm = GameMaster.Instance;
                if (gm == null) return false;
                return gm.eSceneType != ESceneType.Init;
            }
            catch { return false; }
        }
    }

    // Reads the speed rate from NientumSpeed plugin (separate assembly) via reflection.
    // Falls back to 1.0 when the speed plugin is not installed.
    internal static class SpeedBridge
    {
        private static System.Type _type;
        private static System.Reflection.FieldInfo _field;
        private static bool _searched;

        internal static float Rate
        {
            get
            {
                try
                {
                    if (!_searched)
                    {
                        _searched = true;
                        _type = System.Type.GetType("NientumSpeed.Plugin, NientumSpeed");
                        if (_type != null)
                        {
                            _field = _type.GetField("Rate",
                                System.Reflection.BindingFlags.Static |
                                System.Reflection.BindingFlags.Public |
                                System.Reflection.BindingFlags.NonPublic);
                        }
                    }
                    if (_field == null) return 1f;
                    object v = _field.GetValue(null);
                    if (v is float f && f > 0.01f) return f;
                    return 1f;
                }
                catch { return 1f; }
            }
        }

        // Time advanced per frame in song-time, at current speed.
        internal static float FrameStep
        {
            get { return Mathf.Max(0.0167f, Time.deltaTime) * Rate; }
        }

        // Adaptive tolerance window (song-time) so the press never falls between frames.
        internal static float Window
        {
            get { return Mathf.Max(0.04f, FrameStep * 2f); }
        }
    }

    // Confirm popup blocks: auto-mark closed so OnUpdate() calls ProcessBranch().
    [HarmonyPatch(typeof(Nientum.IngameFlowBlockConfirm), "OnUpdate")]
    internal static class AutoConfirmPatch
    {
        private static readonly System.Reflection.FieldInfo FClosed =
            typeof(Nientum.IngameFlowBlockConfirm).GetField("isClosed",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);

        private static bool _logged;

        private static void Prefix(Nientum.IngameFlowBlockConfirm __instance)
        {
            if (!Plugin.Enabled || !Plugin.AutoAdvanceFlow) return;
            try
            {
                if (FClosed == null) return;
                if ((bool)FClosed.GetValue(__instance)) return;
                FClosed.SetValue(__instance, true);
                if (!_logged) { _logged = true; Plugin.Log.LogInfo("[Flow] auto-confirm popup"); }
            }
            catch (System.Exception e) { Plugin.Log.LogWarning("[Flow] confirm: " + e.Message); }
        }
    }

    // Yes/No popup blocks: auto-pick Yes (first branch).
    [HarmonyPatch(typeof(Nientum.IngameFlowBlockYesNo), "OnUpdate")]
    internal static class AutoYesNoPatch
    {
        private static readonly System.Reflection.FieldInfo FFinished =
            typeof(Nientum.IngameFlowBlockYesNo).GetField("isFinished",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);

        private static bool _logged;

        private static void Prefix(Nientum.IngameFlowBlockYesNo __instance)
        {
            if (!Plugin.Enabled || !Plugin.AutoAdvanceFlow) return;
            try
            {
                if (FFinished == null) return;
                if ((bool)FFinished.GetValue(__instance)) return;
                FFinished.SetValue(__instance, true);
                if (!_logged) { _logged = true; Plugin.Log.LogInfo("[Flow] auto-yes popup"); }
            }
            catch (System.Exception e) { Plugin.Log.LogWarning("[Flow] yesno: " + e.Message); }
        }
    }
    // Flow segments (story) require BOTH Ground and Jump pressed to advance.
    // Pre-set both flags so OnUpdate() calls ProcessBranch() on the next frame.
    [HarmonyPatch(typeof(Nientum.IngameFlowBlockPressGroundAndJump), "OnInitialize")]
    internal static class AutoFlowPatch
    {
        private static readonly System.Reflection.FieldInfo FJump =
            typeof(Nientum.IngameFlowBlockPressGroundAndJump).GetField("isJumpPressed",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);

        private static readonly System.Reflection.FieldInfo FGround =
            typeof(Nientum.IngameFlowBlockPressGroundAndJump).GetField("isGroundPressed",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);

        private static void Postfix(Nientum.IngameFlowBlockPressGroundAndJump __instance)
        {
            if (!Plugin.Enabled || !Plugin.AutoAdvanceFlow) return;
            try
            {
                if (FJump != null) FJump.SetValue(__instance, true);
                if (FGround != null) FGround.SetValue(__instance, true);
                Plugin.Log.LogInfo("[Flow] auto-advance (ground+jump preset)");
            }
            catch (System.Exception e) { Plugin.Log.LogWarning("[Flow] " + e.Message); }
        }
    }
    [HarmonyPatch(typeof(GameMaster), "get_eGameControlMode")]
    internal static class AutoModePatch
    {
        private static void Postfix(ref EAutoMode __result)
        {
            if (Plugin.Enabled)
                __result = EAutoMode.Auto;
        }
    }

    [HarmonyPatch(typeof(MapBlockJudgeMultiHit), "JudgeAction",
        new[] { typeof(UserInput), typeof(UserInput), typeof(float) })]
    internal static class MultiHitPatch
    {
        private static void Prefix(
            MapBlockJudgeMultiHit __instance,
            ref UserInput groundInput,
            ref UserInput jumpInput,
            float time)
        {
            if (!Plugin.Enabled || __instance == null)
                return;

            float start = __instance.EventTime;
            float end = start + __instance.orbLength;
            float aimWindow = 0.5333f * SpeedBridge.Rate;

            if (time >= start && time < end - aimWindow)
            {
                groundInput = new UserInput(0, EInputState.Pressed);
                jumpInput = new UserInput(1, EInputState.Pressed);
            }
        }
    }

    [HarmonyPatch(typeof(IngameScene), "CheckJumpInput")]
    internal static class CoinJumpPatch
    {
        private static int activeCoinId = -1;
        private static MapBlockCollisionBase activeCoin;
        private static float activeCoinEventTime;
        private static float waitStartTime;
        private static float pressTime;
        private static bool pressIssued;
        private static bool outcomeLogged;

        private static void Postfix(IngameScene __instance, ref UserInput __result)
        {
            if (!Plugin.Enabled || __instance == null)
            {
                StopDump(__instance, "disabled");
                return;
            }

            if (__instance.GetGameState() != EGameState.Playing)
            {
                StopDump(__instance, "not-playing");
                return;
            }

            var controller = Traverse.Create(__instance)
                .Field("blockController")
                .GetValue<StageBlockController>();
            if (controller == null)
                return;

            float now = __instance.GetCurrentTime();
            float win = SpeedBridge.Window;
            CheckPreviousOutcome(now, win);

            var coins = controller.GetCollisionBlocks();
            MapBlockCollisionBase target = FindNextCoin(coins, now, win);
            if (target == null)
            {
                StopDump(__instance, "no-future-coin");
                return;
            }

            if (activeCoinId != target.BlockId)
            {
                StopDump(__instance, "next-coin");
                activeCoinId = target.BlockId;
                activeCoin = target;
                activeCoinEventTime = target.EventTime;
                waitStartTime = now;
                pressTime = 0f;
                pressIssued = false;
                outcomeLogged = false;
                Plugin.Log.LogInfo(string.Format(
                    "[CoinDump] START id={0} lane={1} now={2:F4} event={3:F4} lead={4:F4} rate={5:F2} win={6:F3}",
                    activeCoinId, target.Lane, now, target.EventTime, target.EventTime - now,
                    SpeedBridge.Rate, win));
            }

            if (target.Lane != ELaneType.Jump)
            {
                if (!pressIssued)
                {
                    pressIssued = true;
                    Plugin.Log.LogInfo(string.Format(
                        "[CoinDump] WAIT_GROUND id={0} now={1:F4} event={2:F4}",
                        target.BlockId, now, target.EventTime));
                }
                return;
            }

            float delta = target.EventTime - now;
            if (!pressIssued && delta <= Plugin.CoinJumpLead && delta >= -win &&
                __result.State != EInputState.Pressed)
            {
                pressIssued = true;
                pressTime = now;
                __result = new UserInput(1, EInputState.Pressed);
                Plugin.Log.LogInfo(string.Format(
                    "[CoinDump] PRESS_JUMP id={0} at={1:F4} offsetFromEvent={2:F4}",
                    activeCoinId, pressTime, pressTime - activeCoinEventTime));
            }
        }

        private static MapBlockCollisionBase FindNextCoin(
            System.Collections.Generic.List<MapBlockCollisionBase> coins,
            float now,
            float win)
        {
            MapBlockCollisionBase result = null;
            float bestTime = float.MaxValue;
            if (coins == null)
                return null;

            for (int i = 0; i < coins.Count; i++)
            {
                var coin = coins[i];
                if (coin == null || !coin.gameObject.activeInHierarchy)
                    continue;
                if (coin.EventTime < now - win * 3f)
                    continue;
                if (coin.EventTime < bestTime)
                {
                    bestTime = coin.EventTime;
                    result = coin;
                }
            }
            return result;
        }

        private static void CheckPreviousOutcome(float now, float win)
        {
            if (activeCoinId < 0 || outcomeLogged)
                return;

            if (activeCoin == null)
            {
                outcomeLogged = true;
                Plugin.Log.LogInfo(string.Format(
                    "[CoinDump] GROUND_COLLECTED id={0} at={1:F4}", activeCoinId, now));
                return;
            }

            if (activeCoin.Lane != ELaneType.Jump &&
                now > activeCoinEventTime + win * 3f)
            {
                outcomeLogged = true;
                Plugin.Log.LogWarning(string.Format(
                    "[CoinDump] GROUND_MISSED id={0} now={1:F4} event={2:F4}",
                    activeCoinId, now, activeCoinEventTime));
            }
        }

        private static void StopDump(IngameScene scene, string reason)
        {
            if (activeCoinId < 0)
                return;

            float now = scene != null ? scene.GetCurrentTime() : -1f;
            float duration = waitStartTime > 0f && now >= 0f
                ? now - waitStartTime
                : -1f;

            Plugin.Log.LogInfo(string.Format(
                "[CoinDump] STOP id={0} now={1:F4} duration={2:F4} reason={3}",
                activeCoinId, now, duration, reason));

            activeCoinId = -1;
            activeCoin = null;
            activeCoinEventTime = 0f;
            waitStartTime = 0f;
            pressTime = 0f;
            pressIssued = false;
            outcomeLogged = false;
        }
    }

    // Ground Pressed makes the character dive down to hit a ground coin.
    // Window scales with speed so high-rate playback never skips it.
    [HarmonyPatch(typeof(IngameScene), "CheckGroundInput")]
    internal static class GroundReturnPatch
    {
        private const float GroundReturnLead = 0.18f;
        private static int lastGroundReturnId = -1;

        private static void Postfix(IngameScene __instance, ref UserInput __result)
        {
            if (!Plugin.Enabled || __instance == null)
                return;
            if (__instance.GetGameState() != EGameState.Playing)
                return;

            if (__result.State == EInputState.Pressing)
                return;

            var controller = Traverse.Create(__instance)
                .Field("blockController")
                .GetValue<StageBlockController>();
            if (controller == null)
                return;

            float now = __instance.GetCurrentTime();
            float win = SpeedBridge.Window;
            var coins = controller.GetCollisionBlocks();
            if (coins == null)
                return;

            MapBlockCollisionBase nextGround = null;
            float bestTime = float.MaxValue;
            for (int i = 0; i < coins.Count; i++)
            {
                var coin = coins[i];
                if (coin == null || !coin.gameObject.activeInHierarchy)
                    continue;
                if (coin.Lane != ELaneType.Ground)
                    continue;
                if (coin.EventTime < now - win)
                    continue;
                if (coin.EventTime < bestTime)
                {
                    bestTime = coin.EventTime;
                    nextGround = coin;
                }
            }

            if (nextGround == null)
            {
                lastGroundReturnId = -1;
                return;
            }

            float untilGroundCoin = nextGround.EventTime - now;
            if (nextGround.BlockId != lastGroundReturnId &&
                untilGroundCoin <= GroundReturnLead && untilGroundCoin >= -win)
            {
                lastGroundReturnId = nextGround.BlockId;
                __result = new UserInput(0, EInputState.Pressed);
                Plugin.Log.LogInfo(string.Format(
                    "[CoinDump] PRESS_GROUND_RETURN id={0} now={1:F4} event={2:F4} offset={3:F4} rate={4:F2} win={5:F3}",
                    nextGround.BlockId, now, nextGround.EventTime,
                    now - nextGround.EventTime, SpeedBridge.Rate, win));
            }
        }
    }
    /// <summary>
    /// Screen-space toast drawn with Unity IMGUI. Independent of the game UI
    /// canvas and of which input system is active.
    /// </summary>
    internal class Toast : MonoBehaviour
    {
        private static Toast _inst;
        private static string _text;
        private static Color _color = Color.white;
        private static float _until;

        private const float HoldSeconds = 6.0f;
        private const float FadeSeconds = 0.5f;

        internal static void Show(bool enabled)
        {
            ShowText(enabled ? "\u81ea\u52a8\u6253\u6b4c\uff1a\u5df2\u5f00\u542f" : "\u81ea\u52a8\u6253\u6b4c\uff1a\u5df2\u5173\u95ed",
                enabled ? new Color(0.45f, 1f, 0.45f) : new Color(1f, 0.55f, 0.35f));
        }
        internal static void ShowStartup(bool enabled)
        {
            ShowText(enabled ? "\u81ea\u52a8\u6253\u6b4c\uff1a\u5df2\u5f00\u542f\uff08F8 \u5173\u95ed\uff09" : "\u81ea\u52a8\u6253\u6b4c\uff1a\u5df2\u5173\u95ed\uff08F8 \u5f00\u542f\uff09",
                enabled ? new Color(0.45f, 1f, 0.45f) : new Color(1f, 0.55f, 0.35f));
        }

        internal static void ShowText(string text, Color color)
        {
            if (_inst == null)
            {
                var go = new GameObject("NientumAutoPlayToast");
                UnityEngine.Object.DontDestroyOnLoad(go);
                _inst = go.AddComponent<Toast>();
            }
            _text = text;
            _color = color;
            _until = Time.unscaledTime + HoldSeconds + FadeSeconds;
        }

        private void OnGUI()
        {
            if (string.IsNullOrEmpty(_text)) return;

            float remain = _until - Time.unscaledTime;
            if (remain <= 0f) { _text = null; return; }

            float alpha = remain < FadeSeconds ? Mathf.Clamp01(remain / FadeSeconds) : 1f;

            var style = new GUIStyle(GUI.skin.label);
            style.alignment = TextAnchor.MiddleCenter;
            style.fontSize = 26;
            style.fontStyle = FontStyle.Bold;

            float w = 420f;
            float h = 54f;
            var rect = new Rect((Screen.width - w) * 0.5f, Screen.height * 0.13f, w, h);

            GUI.color = new Color(0f, 0f, 0f, 0.72f * alpha);
            GUI.DrawTexture(rect, Texture2D.whiteTexture);

            GUI.color = new Color(_color.r, _color.g, _color.b, alpha);
            GUI.DrawTexture(new Rect(rect.x, rect.y, 5f, rect.height), Texture2D.whiteTexture);

            GUI.color = new Color(_color.r, _color.g, _color.b, alpha);
            GUI.Label(rect, _text, style);

            GUI.color = Color.white;
        }
    }
}
