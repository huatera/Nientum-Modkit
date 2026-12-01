using System;
using System.IO;
using System.Reflection;
using System.Text;
using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity;
using BepInEx.Unity.Mono;
using UnityEngine;

namespace NientumPathProbe
{
    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    public class Plugin : BaseUnityPlugin
    {
        public const string PluginGuid = "com.nientum.pathprobe";
        public const string PluginName = "Nientum Path Probe";
        public const string PluginVersion = "1.0.0";

        private void Awake()
        {
            var log = Logger;
            log.LogInfo("========== BepInEx 路径信息 ==========");
            try { log.LogInfo("Paths.BepInExRootPath      = " + Paths.BepInExRootPath); } catch (Exception e) { log.LogWarning("BepInExRootPath err: " + e.Message); }
            try { log.LogInfo("Paths.BepInExAssemblyPath  = " + Paths.BepInExAssemblyPath); } catch (Exception e) { log.LogWarning("BepInExAssemblyPath err: " + e.Message); }
            try { log.LogInfo("Paths.PluginPath           = " + Paths.PluginPath); } catch (Exception e) { log.LogWarning("PluginPath err: " + e.Message); }
            try { log.LogInfo("Paths.PatcherPluginPath    = " + Paths.PatcherPluginPath); } catch (Exception e) { log.LogWarning("PatcherPluginPath err: " + e.Message); }
            try { log.LogInfo("Paths.ConfigPath           = " + Paths.ConfigPath); } catch (Exception e) { log.LogWarning("ConfigPath err: " + e.Message); }
            try { log.LogInfo("Paths.CachePath            = " + Paths.CachePath); } catch (Exception e) { log.LogWarning("CachePath err: " + e.Message); }
            try { log.LogInfo("Paths.GameRootPath         = " + Paths.GameRootPath); } catch (Exception e) { log.LogWarning("GameRootPath err: " + e.Message); }
            try { log.LogInfo("Paths.ManagedPath          = " + Paths.ManagedPath); } catch (Exception e) { log.LogWarning("ManagedPath err: " + e.Message); }
            try { log.LogInfo("Paths.ExecutablePath       = " + Paths.ExecutablePath); } catch (Exception e) { log.LogWarning("ExecutablePath err: " + e.Message); }

            log.LogInfo("---------- 运行时环境 ----------");
            log.LogInfo("AppDomain.BaseDirectory    = " + AppDomain.CurrentDomain.BaseDirectory);
            log.LogInfo("Directory.CurrentDirectory = " + Directory.GetCurrentDirectory());
            log.LogInfo("Environment.CurrentDirectory = " + Environment.CurrentDirectory);
            log.LogInfo("Process CommandLine        = " + Environment.CommandLine);
            log.LogInfo("Assembly.Location          = " + Assembly.GetExecutingAssembly().Location);
            log.LogInfo("Application.dataPath       = " + Application.dataPath);
            log.LogInfo("Application.persistentDataPath = " + Application.persistentDataPath);

            log.LogInfo("---------- 系统编码/区域 ----------");
            log.LogInfo("Encoding.Default           = " + Encoding.Default.EncodingName + " (CodePage=" + Encoding.Default.CodePage + ")");
            log.LogInfo("CurrentCulture             = " + System.Globalization.CultureInfo.CurrentCulture.Name);
            log.LogInfo("CurrentUICulture           = " + System.Globalization.CultureInfo.CurrentUICulture.Name);
            log.LogInfo("OSVersion                  = " + Environment.OSVersion);
            log.LogInfo("Is64BitProcess             = " + Environment.Is64BitProcess);

            // These values can disclose machine-local paths. Keep them in the local BepInEx log only.
            log.LogInfo("---------- Doorstop 环境变量（可能包含本机路径） ----------");
            foreach (var name in new[] { "DOORSTOP_INVOKE_DLL_PATH", "DOORSTOP_MANAGED_FOLDER_DIR", "DOORSTOP_PROCESS_PATH", "DOORSTOP_MONO_LIB_PATH", "DOORSTOP_DLL_SEARCH_DIRS" })
            {
                var v = Environment.GetEnvironmentVariable(name);
                log.LogInfo("  " + name + " = " + (v ?? "<null>"));
            }
            log.LogInfo("========== 路径信息打印完毕 ==========");
        }
    }
}
