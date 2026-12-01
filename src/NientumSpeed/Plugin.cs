using System;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.Mono;
using HarmonyLib;
using UnityEngine;
using UnityEngine.InputSystem;

namespace NientumSpeed
{
    [BepInPlugin(Guid, Name, Ver)]
    public sealed class Plugin : BaseUnityPlugin
    {
        public const string Guid = "local.nientum.speed";
        public const string Name = "Nientum Speed";
        public const string Ver = "1.0.0.0";

        internal static ManualLogSource Log;

        internal static ConfigEntry<float> Speed;
        internal static ConfigEntry<KeyCode> SpeedUpKey;
        internal static ConfigEntry<KeyCode> SpeedDownKey;
        internal static ConfigEntry<KeyCode> ResetKey;
        internal static ConfigEntry<float> Step;

        internal static float Rate = 1f;
        private static float _applied = -1f;
        private static int _frame = -1;

        private static UnityEngine.InputSystem.Key _kUp = UnityEngine.InputSystem.Key.None;
        private static UnityEngine.InputSystem.Key _kDown = UnityEngine.InputSystem.Key.None;
        private static UnityEngine.InputSystem.Key _kReset = UnityEngine.InputSystem.Key.None;
        private static string _nUp, _nDown, _nReset;

        private void Awake()
        {
            Log = Logger;
            Speed = Config.Bind("General", "Speed", 1f, "Initial speed rate (1 = normal)");
            Step = Config.Bind("General", "Step", 0.25f, "Step per key press");
            SpeedUpKey = Config.Bind("Hotkey", "SpeedUp", KeyCode.PageUp, "Speed up");
            SpeedDownKey = Config.Bind("Hotkey", "SpeedDown", KeyCode.PageDown, "Speed down");
            ResetKey = Config.Bind("Hotkey", "Reset", KeyCode.Home, "Reset to 1.0x");

            Rate = Mathf.Clamp(Speed.Value, 0.1f, 4f);
            new Harmony(Guid).PatchAll();

            Log.LogInfo("[Speed] v" + Ver + " loaded | rate=" + Rate.ToString("F2") + "x");
            Log.LogInfo("[Speed] PageUp = faster | PageDown = slower | Home = 1.0x");
        }

        private void Update()
        {
            try
            {
                var kb = Keyboard.current;
                if (kb == null) return;

                if (Time.frameCount == _frame) return;

                bool changed = false;
                if (Pressed(kb, SpeedUpKey.Value, ref _kUp, ref _nUp))
                {
                    Rate = Mathf.Clamp(Rate + Step.Value, 0.1f, 4f);
                    changed = true;
                }
                if (Pressed(kb, SpeedDownKey.Value, ref _kDown, ref _nDown))
                {
                    Rate = Mathf.Clamp(Rate - Step.Value, 0.1f, 4f);
                    changed = true;
                }
                if (Pressed(kb, ResetKey.Value, ref _kReset, ref _nReset))
                {
                    Rate = 1f;
                    changed = true;
                }

                if (changed)
                {
                    _frame = Time.frameCount;
                    ApplyNow();
                    Log.LogInfo("[Speed] rate = " + Rate.ToString("F2") + "x");
                }
            }
            catch (Exception e) { Log.LogWarning("[Speed] upd: " + e.Message); }
        }

        private static bool Pressed(Keyboard kb, KeyCode code, ref UnityEngine.InputSystem.Key cache, ref string name)
        {
            try
            {
                string s = code.ToString();
                if (name != s)
                {
                    cache = (UnityEngine.InputSystem.Key)Enum.Parse(typeof(UnityEngine.InputSystem.Key), s, true);
                    name = s;
                }
                return kb[cache].wasPressedThisFrame;
            }
            catch { return false; }
        }

        internal static void ApplyNow()
        {
            _applied = -1f;
            TryApply();
        }

        internal static void TryApply()
        {
            if (Mathf.Approximately(_applied, Rate)) return;
            var snd = GetSound();
            if (snd == null) return;
            try
            {
                snd.SetTrackSoundPitch(Rate);
                _applied = Rate;
                Log.LogInfo("[Speed] applied pitch = " + Rate.ToString("F2"));
            }
            catch (Exception e) { Log.LogWarning("[Speed] apply: " + e.Message); }
        }

        internal static StageSoundController GetSound()
        {
            var scene = IngameScene.Instance;
            if (scene == null) return null;
            try
            {
                var fi = typeof(IngameScene).GetField("_soundController",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
                if (fi == null) return null;
                return fi.GetValue(scene) as StageSoundController;
            }
            catch { return null; }
        }
    }

    // Re-apply pitch every frame while playing (FMOD may reset it)
    [HarmonyPatch(typeof(IngameScene), "OnSceneUnorderedUpdate")]
    internal static class KeepPitchPatch
    {
        private static void Postfix(IngameScene __instance)
        {
            if (__instance == null) return;
            if (!Mathf.Approximately(Plugin.Rate, 1f)) Plugin.TryApply();
        }
    }

    // Resume() sets pitch back to 1f -> restore our rate
    [HarmonyPatch(typeof(StageSoundController), "Resume")]
    internal static class ResumePatch
    {
        private static void Postfix()
        {
            if (!Mathf.Approximately(Plugin.Rate, 1f))
            {
                Plugin.ApplyNow();
                Plugin.Log.LogInfo("[Speed] restored after Resume");
            }
        }
    }

    // Pause() sets pitch to 0 -> that is correct, but our per-frame apply must not fight it
    [HarmonyPatch(typeof(StageSoundController), "Pause")]
    internal static class PausePatch
    {
        private static void Postfix()
        {
            Plugin.Log.LogInfo("[Speed] paused (pitch 0)");
        }
    }
}
