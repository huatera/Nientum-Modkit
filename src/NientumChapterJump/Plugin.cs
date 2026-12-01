using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.Mono;
using HarmonyLib;
using QGCore;
using UnityEngine;

namespace NientumChapterJump
{
    [BepInPlugin(Guid, Name, Version)]
    public class Plugin : BaseUnityPlugin
    {
        public const string Guid = "local.nientum.chapterjump";
        public const string Name = "Nientum Chapter Jump";
        public const string Version = "4.0.0";

        internal static ManualLogSource Log;
        internal static Plugin Instance;

        internal static ConfigEntry<int> TargetAct;
        internal static ConfigEntry<int> TargetStage;
        internal static ConfigEntry<int> TargetDifficulty;
        internal static ConfigEntry<string> ToggleKey;
        internal static ConfigEntry<bool> ShowOnStart;
        internal static ConfigEntry<bool> Invincible;

        // 跳转时要带的额外参数（进入 Ingame 后生效）
        internal static int PendingPartNum = -1;
        internal static bool PendingNotDie = false;

        private void Awake()
        {
            Instance = this;
            Log = Logger;

            TargetAct = Config.Bind("Jump", "ActId", 1, "目标 ActId");
            TargetStage = Config.Bind("Jump", "StageNum", 0, "目标 StageNum（0 起）");
            TargetDifficulty = Config.Bind("Jump", "Difficulty", 0, "0=Normal, 1=Hard（UI 已隐藏，只能改配置文件）");
            ToggleKey = Config.Bind("UI", "ToggleKey", "F9", "显示/隐藏窗口的快捷键");
            ShowOnStart = Config.Bind("UI", "ShowOnStart", true, "启动时是否显示窗口");
            Invincible = Config.Bind("Cheat", "Invincible", false, "无敌：扣血后立即回满（不阻止受伤演出）");

            var go = new GameObject("NientumChapterJumpUI");
            DontDestroyOnLoad(go);
            go.hideFlags = HideFlags.HideAndDontSave;
            var ui = go.AddComponent<ChapterJumpUI>();
            ui.Init(Config);

            var probeGo = new GameObject("NientumCameraProbe");
            DontDestroyOnLoad(probeGo);
            probeGo.hideFlags = HideFlags.HideAndDontSave;
            probeGo.AddComponent<CameraProbe>();

            var camGo = new GameObject("NientumFreeCamera");
            DontDestroyOnLoad(camGo);
            camGo.hideFlags = HideFlags.HideAndDontSave;
            var fc = camGo.AddComponent<FreeCamera>();
            fc.Init(Config);

            var harmony = new Harmony(Guid);
            harmony.PatchAll(typeof(IngameReadyPatch));
            harmony.PatchAll(typeof(InvinciblePatch));

            Log.LogInfo($"[{Name}] v{Version} loaded (F9 = window)");
            Log.LogInfo("[ChapterJump] ===== \u5feb\u6377\u952e =====");
            Log.LogInfo("[ChapterJump]   F9  = \u6253\u5f00/\u5173\u95ed\u672c\u7a97\u53e3");
            Log.LogInfo("[ChapterJump]   F7  = \u81ea\u7531\u6444\u50cf\u673a\u5f00/\u5173\uff08\u5173\u5361\u5185\uff09");
            Log.LogInfo("[ChapterJump]   \u65b9\u5411\u952e = \u6444\u50cf\u673a\u79fb\u52a8\uff08\u81ea\u7531\u6444\u50cf\u673a\u5f00\u542f\u65f6\uff09");
            Log.LogInfo("[ChapterJump]   = / - = \u6444\u50cf\u673a\u653e\u5927/\u7f29\u5c0f\uff08\u6216\u6eda\u8f6e\uff09");
            Log.LogInfo($"[ChapterJump] ===== \u5f53\u524d\u914d\u7f6e =====");
            Log.LogInfo($"[ChapterJump]   \u65e0\u654c = {Invincible.Value}");
            Log.LogInfo($"[ChapterJump]   \u76ee\u6807 = Act {TargetAct.Value} / \u7b2c{TargetStage.Value + 1}\u5173 / {(TargetDifficulty.Value == 1 ? "Hard" : "Normal")}");
        }
    }

    // ================= 无敌 =================
    // 只拦 Die() 没用：HP 归零后每帧都在检测，游戏会卡在 HP=0 的状态。
    // 正确做法是让 HP 永远不归零 —— 扣血后立刻回满，保留受伤演出。
    [HarmonyPatch(typeof(UserDataManager), "SubtractHP")]
    internal static class InvinciblePatch
    {
        private static void Postfix(UserDataManager __instance)
        {
            if (Plugin.Invincible == null || !Plugin.Invincible.Value) return;
            try
            {
                if (__instance.GetHP() < Constants.MAX_HP)
                    __instance.RecoverHP(Constants.MAX_HP);
            }
            catch (Exception e) { Plugin.Log.LogError("[CJ] invincible failed: " + e.Message); }
        }
    }

    /// <summary>进入 Ingame 后应用 partNum / NotDie</summary>
    [HarmonyPatch(typeof(IngameScene), "SetDefaultGameModeAsync")]
    internal static class IngameReadyPatch
    {
        private static void Prefix(IngameScene __instance)
        {
            try
            {
                if (Plugin.PendingPartNum >= 0)
                {
                    GameMaster.Instance.SetIngameRestartTargetPart(Plugin.PendingPartNum);
                    Plugin.Log.LogInfo("[CJ] applying partNum=" + Plugin.PendingPartNum);
                    Plugin.PendingPartNum = -1;
                }

                if (Plugin.PendingNotDie)
                {
                    __instance.NotDie = true;
                    Plugin.Log.LogInfo("[CJ] NotDie = true");
                }
            }
            catch (Exception e) { Plugin.Log.LogError("[CJ] IngameReadyPatch failed: " + e); }
        }
    }

    /// <summary>运行时调试窗口（Unity OnGUI 实现）</summary>
    public class ChapterJumpUI : MonoBehaviour
    {
        private bool _visible;
        private Rect _win = new Rect(20f, 20f, 620f, 680f);
        private Vector2 _scroll;

        private KeyCode _toggle = KeyCode.F9;
        private UnityEngine.InputSystem.Key _toggleNew = UnityEngine.InputSystem.Key.F9;
        private float _lastToggleTime = -999f;

        // 章节数据
        private bool _loaded;
        private string _loadError;
        private List<ActInfo> _acts = new List<ActInfo>();

        private class StageInfo
        {
            public int Index;
            public string Key;
            public string Numstring;
            public int NormalLv;
            public int HardLv;
            public string Music;
        }

        private class ActInfo
        {
            public int Id;
            public string Name;
            public string Num;
            public List<StageInfo> Stages = new List<StageInfo>();
            public bool Foldout;
        }

        // 状态
        private int _selAct = 1;
        private int _selStage = 0;
        private string _partInput = "";
        private string _status = "";
        private float _statusUntil;
        private int _lastInvFrame = -1;

        // 样式
        private GUIStyle _header, _box, _btn, _small;
        private Texture2D _bg, _bgDark;

        public void Init(ConfigFile cfg)
        {
            _visible = Plugin.ShowOnStart.Value;
            _selAct = Plugin.TargetAct.Value;
            _selStage = Plugin.TargetStage.Value;

            try
            {
                var k = Plugin.ToggleKey.Value;
                if (!string.IsNullOrEmpty(k))
                {
                    _toggle = (KeyCode)Enum.Parse(typeof(KeyCode), k, true);
                    _toggleNew = (UnityEngine.InputSystem.Key)Enum.Parse(typeof(UnityEngine.InputSystem.Key), k, true);
                }
            }
            catch { }
        }

        private void Update()
        {
            bool pressed = false;

            try { pressed |= UnityEngine.Input.GetKeyDown(_toggle); } catch { }

            if (!pressed)
            {
                try
                {
                    var kb = UnityEngine.InputSystem.Keyboard.current;
                    if (kb != null) pressed = kb[_toggleNew].wasPressedThisFrame;
                }
                catch { }
            }

            if (pressed)
            {
                // \u51b7\u5374 200ms\uff0c\u9632\u6b62\u65b0\u65e7\u8f93\u5165 API \u53cc\u91cd\u89e6\u53d1
                if (Time.unscaledTime - _lastToggleTime >= 0.2f)
                {
                    _lastToggleTime = Time.unscaledTime;
                    _visible = !_visible;
                    Plugin.Log.LogInfo("[CJ] toggle -> visible=" + _visible);
                }
            }

            // F6 = 无敌开关（内存切换，立即生效）
            bool f6 = false;
            try
            {
                var kb2 = UnityEngine.InputSystem.Keyboard.current;
                if (kb2 != null && kb2[UnityEngine.InputSystem.Key.F6].wasPressedThisFrame) f6 = true;
            }
            catch { }
            if (f6 && Time.frameCount != _lastInvFrame)
            {
                _lastInvFrame = Time.frameCount;
                Plugin.Invincible.Value = !Plugin.Invincible.Value;
                Plugin.Log.LogInfo("[CJ] invincible -> " + Plugin.Invincible.Value);
            }


            if (!_loaded && ScriptDataManager.Instance != null)
            {
                try { LoadChapters(); }
                catch (Exception e) { _loadError = e.Message; }
            }
        }

        private void LoadChapters()
        {
            string actCsv = LoadCsv("GameAct");
            if (actCsv == null) return;
            string stageCsv = LoadCsv("GameStage");

            var acts = ParseCsv(actCsv);
            var stages = stageCsv == null ? new List<Dictionary<string, string>>() : ParseCsv(stageCsv);

            var byKey = new Dictionary<string, Dictionary<string, string>>();
            foreach (var s in stages)
            {
                string k = Get(s, "StageKey");
                if (!string.IsNullOrEmpty(k)) byKey[k] = s;
            }

            _acts.Clear();
            foreach (var a in acts)
            {
                var info = new ActInfo
                {
                    Id = ParseInt(Get(a, "Id")),
                    Name = Get(a, "ActName"),
                    Num = Get(a, "Numstring")
                };
                var keys = SplitList(Get(a, "StageKeyList"));
                for (int i = 0; i < keys.Count; i++)
                {
                    var si = new StageInfo { Index = i, Key = keys[i] };
                    Dictionary<string, string> row;
                    if (byKey.TryGetValue(keys[i], out row))
                    {
                        si.Numstring = Get(row, "Numstring");
                        si.NormalLv = ParseInt(Get(row, "NormalLevel"));
                        si.HardLv = ParseInt(Get(row, "HardLevel"));
                        si.Music = Get(row, "MusicName");
                    }
                    info.Stages.Add(si);
                }
                _acts.Add(info);
            }
            _loaded = true;
            Plugin.Log.LogInfo($"[CJ] loaded {_acts.Count} acts, {_acts.Sum(x => x.Stages.Count)} stages");
        }

        private void EnsureStyles()
        {
            if (_header != null) return;

            _bg = Solid(new Color(0.09f, 0.10f, 0.13f, 0.96f));
            _bgDark = Solid(new Color(0.05f, 0.06f, 0.08f, 1f));

            _header = new GUIStyle(GUI.skin.label)
            {
                fontSize = 16,
                fontStyle = FontStyle.Bold,
                normal = { textColor = new Color(0.55f, 0.85f, 1f) }
            };
            _box = new GUIStyle(GUI.skin.box) { padding = new RectOffset(8, 8, 6, 6) };
            _btn = new GUIStyle(GUI.skin.button) { fontSize = 12 };
            _small = new GUIStyle(GUI.skin.label) { fontSize = 11 };
            _small.normal.textColor = new Color(0.7f, 0.72f, 0.78f);
        }

        private static Texture2D Solid(Color c)
        {
            var t = new Texture2D(1, 1);
            t.SetPixel(0, 0, c);
            t.Apply();
            return t;
        }

        private void OnGUI()
        {
            if (!_visible) return;
            EnsureStyles();
            _win = GUI.Window(0x4E43, _win, DrawWindow, "");
        }

        private void DrawWindow(int id)
        {
            GUI.DrawTexture(new Rect(0, 0, _win.width, _win.height), _bg);
            GUI.DrawTexture(new Rect(0, 0, _win.width, 30f), _bgDark);

            GUI.Label(new Rect(12, 7, 400, 20), "Nientum Chapter Jump", _header);

            if (GUI.Button(new Rect(_win.width - 26, 6, 20, 18), "x")) _visible = false;

            GUILayout.BeginArea(new Rect(10, 34, _win.width - 20, _win.height - 44));

            // ---------- 状态 ----------
            GUILayout.BeginVertical(_box);
            string nowAct = "-", nowStage = "-", gmState = "-";
            try
            {
                if (GameMaster.Instance != null)
                {
                    gmState = GameMaster.Instance.eSceneType.ToString();
                    nowAct = GameMaster.Instance.ingameArg.actID.ToString();
                    nowStage = GameMaster.Instance.ingameArg.stageNum.ToString();
                }
            }
            catch { }
            GUILayout.Label($"当前场景: {gmState}    当前 Act: {nowAct}    Stage: {nowStage}", _small);
            if (!_loaded)
                GUILayout.Label(_loadError == null ? "正在加载章节表..." : "加载失败: " + _loadError, _small);
            else
                GUILayout.Label($"章节数: {_acts.Count}    关卡总数: {_acts.Sum(a => a.Stages.Count)}", _small);

            // 快捷键说明
            GUILayout.Space(2);
            GUILayout.Label("快捷键:  F9 窗口  |  F7 自由摄像机  |  方向键 移动  |  = / - 缩放", _small);
            GUILayout.BeginHorizontal(); if (GUILayout.Button((Plugin.Invincible.Value ? "[X] 无敌 (F6)" : "[  ] 无敌 (F6)"), _small, GUILayout.Width(120))) { Plugin.Invincible.Value = !Plugin.Invincible.Value; Plugin.Log.LogInfo("[CJ] invincible -> " + Plugin.Invincible.Value); } GUILayout.Label($"难度: {(Plugin.TargetDifficulty.Value == 1 ? "Hard" : "Normal")}   |   local.nientum.chapterjump.cfg", _small); GUILayout.EndHorizontal();
            GUILayout.EndVertical();

            GUILayout.Space(6);

            // ---------- 章节列表 ----------
            GUILayout.Label("选择章节 / 关卡", _header);
            // 滚动区高度自适应窗口，保证底部按钮始终可见
            float scrollH = Mathf.Max(120f, _win.height - 400f);
            _scroll = GUILayout.BeginScrollView(_scroll, GUILayout.Height(scrollH));
            foreach (var a in _acts)
            {
                bool isSel = (a.Id == _selAct);
                string title = $"Act {a.Id}  [{a.Num}] {a.Name}   ({a.Stages.Count} 关)";

                var style = new GUIStyle(GUI.skin.button);
                style.alignment = TextAnchor.MiddleLeft;
                style.fontSize = 12;
                if (isSel) style.normal.textColor = new Color(0.55f, 0.85f, 1f);

                if (GUILayout.Button((a.Foldout ? "v " : "> ") + title, style))
                {
                    a.Foldout = !a.Foldout;
                    _selAct = a.Id;
                }

                if (a.Foldout)
                {
                    GUILayout.BeginHorizontal();
                    GUILayout.Space(18);
                    GUILayout.BeginVertical();
                    foreach (var s in a.Stages)
                    {
                        bool sSel = (a.Id == _selAct && s.Index == _selStage);
                        string lv = s.HardLv > 0 ? $"N{s.NormalLv}/H{s.HardLv}" : $"N{s.NormalLv}";
                        string label = $"  {(sSel ? "*" : " ")} 第{s.Index + 1}关  {s.Numstring,-6} {s.Key,-22} {lv,-8} {s.Music}";
                        var st = new GUIStyle(GUI.skin.label) { fontSize = 11 };
                        st.normal.textColor = sSel ? new Color(0.55f, 0.85f, 1f) : new Color(0.82f, 0.84f, 0.88f);
                        if (GUILayout.Button(label, st))
                        {
                            _selAct = a.Id;
                            _selStage = s.Index;
                        }
                    }
                    GUILayout.EndVertical();
                    GUILayout.EndHorizontal();
                }
            }
            GUILayout.EndScrollView();

            GUILayout.Space(6);

            // ---------- 选项 ----------
            GUILayout.BeginVertical(_box);
            GUILayout.BeginHorizontal();
            GUILayout.Label($"目标:  ActId={_selAct}   第{_selStage + 1}关", GUILayout.Width(240));
            GUILayout.Label("从第几段开始 (留空=不指定):", GUILayout.Width(180));
            _partInput = GUILayout.TextField(_partInput, GUILayout.Width(60));
            GUILayout.EndHorizontal();
            GUILayout.EndVertical();

            GUILayout.Space(6);

            // ---------- 按钮 ----------
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("跳转到此关", _btn, GUILayout.Height(30)))
            {
                DoJump();
            }
            if (GUILayout.Button("写入配置", _btn, GUILayout.Height(30)))
            {
                Plugin.TargetAct.Value = _selAct;
                Plugin.TargetStage.Value = _selStage;
                Plugin.Instance.Config.Save();
                SetStatus("配置已保存");
            }
            if (GUILayout.Button("关闭", _btn, GUILayout.Height(30), GUILayout.Width(70)))
            {
                _visible = false;
            }
            GUILayout.EndHorizontal();

            if (!string.IsNullOrEmpty(_status) && Time.unscaledTime < _statusUntil)
            {
                GUILayout.Space(4);
                var st = new GUIStyle(GUI.skin.label) { fontSize = 12 };
                st.normal.textColor = new Color(0.5f, 0.95f, 0.5f);
                GUILayout.Label(_status, st);
            }

            GUILayout.EndArea();

            // 右下角缩放手柄
            HandleResize();
            GUI.Label(new Rect(_win.width - 16f, _win.height - 18f, 16f, 16f), "\u25e2");

            GUI.DragWindow(new Rect(0, 0, _win.width - 30, 26));
        }

        private bool _resizing;
        private Vector2 _resizeStart;
        private Vector2 _winSizeStart;

        private void HandleResize()
        {
            Event e = Event.current;
            if (e == null) return;
            Rect grip = new Rect(_win.width - 18f, _win.height - 20f, 18f, 20f);

            if (e.type == EventType.MouseDown && grip.Contains(e.mousePosition))
            {
                _resizing = true;
                _resizeStart = e.mousePosition;
                _winSizeStart = new Vector2(_win.width, _win.height);
                e.Use();
            }
            else if (_resizing && e.type == EventType.MouseDrag)
            {
                Vector2 delta = e.mousePosition - _resizeStart;
                _win.width = Mathf.Clamp(_winSizeStart.x + delta.x, 480f, 1400f);
                _win.height = Mathf.Clamp(_winSizeStart.y + delta.y, 420f, 1200f);
                e.Use();
            }
            else if (_resizing && e.type == EventType.MouseUp)
            {
                _resizing = false;
            }
        }

        private void DoJump()
        {
            try
            {
                if (GameMaster.Instance == null) { SetStatus("GameMaster 为空，游戏未就绪"); return; }

                // 游戏内部 stageNum 是 1-based（GetStageData 里做 StageKeyList[stageNum-1]）
                int stageNum1Based = _selStage + 1;

                // 难度从配置文件读，UI 不再提供
                var diff = Plugin.TargetDifficulty.Value == 1 ? EDifficulty.Hard : EDifficulty.Normal;

                int part = -1;
                if (!string.IsNullOrEmpty(_partInput))
                {
                    int tmp;
                    if (int.TryParse(_partInput.Trim(), out tmp) && tmp >= 0) part = tmp;
                }
                Plugin.PendingPartNum = part;
                Plugin.PendingNotDie = false;

                Plugin.Log.LogInfo($"[CJ] UI jump -> ActId={_selAct} StageNum(1-based)={stageNum1Based} (uiIndex={_selStage}) Diff={diff} PartNum={part}");
                GameMaster.Instance.SwitchSceneForCheat(_selAct, stageNum1Based, 0, 0f, diff).QGRunAsync();
                SetStatus($"已跳转 -> Act {_selAct} / 第 {stageNum1Based} 关" + (part >= 0 ? $" / 段 {part}" : ""));
            }
            catch (Exception e)
            {
                SetStatus("跳转失败: " + e.Message);
                Plugin.Log.LogError("[CJ] UI jump failed: " + e);
            }
        }

        private void SetStatus(string s)
        {
            _status = s;
            _statusUntil = Time.unscaledTime + 4f;
        }

        // ================= CSV =================
        private static int ParseInt(string s)
        {
            int v;
            return int.TryParse(s, out v) ? v : 0;
        }

        private static string Get(Dictionary<string, string> row, string key)
        {
            string v; return row.TryGetValue(key, out v) ? v : "";
        }

        private static List<string> SplitList(string raw)
        {
            var list = new List<string>();
            if (string.IsNullOrEmpty(raw)) return list;
            foreach (var p in raw.Split(',')) { var t = p.Trim(); if (t.Length > 0) list.Add(t); }
            return list;
        }

        private static List<Dictionary<string, string>> ParseCsv(string text)
        {
            var rows = new List<Dictionary<string, string>>();
            if (text == null) return rows;
            var lines = SplitCsvLines(text);
            if (lines.Count == 0) return rows;
            var header = ParseCsvLine(lines[0]);
            for (int i = 1; i < lines.Count; i++)
            {
                if (string.IsNullOrWhiteSpace(lines[i])) continue;
                var cols = ParseCsvLine(lines[i]);
                var d = new Dictionary<string, string>();
                for (int j = 0; j < header.Count; j++) d[header[j]] = j < cols.Count ? cols[j] : "";
                rows.Add(d);
            }
            return rows;
        }

        private static List<string> SplitCsvLines(string text)
        {
            var result = new List<string>();
            var cur = new StringBuilder();
            bool inQuote = false;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c == '"') { inQuote = !inQuote; cur.Append(c); continue; }
                if (!inQuote && (c == '\n' || c == '\r'))
                {
                    if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                    result.Add(cur.ToString()); cur.Clear(); continue;
                }
                cur.Append(c);
            }
            if (cur.Length > 0) result.Add(cur.ToString());
            return result;
        }

        private static List<string> ParseCsvLine(string line)
        {
            var cols = new List<string>();
            var cur = new StringBuilder();
            bool inQuote = false;
            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i];
                if (c == '"')
                {
                    if (inQuote && i + 1 < line.Length && line[i + 1] == '"') { cur.Append('"'); i++; }
                    else inQuote = !inQuote;
                    continue;
                }
                if (c == ',' && !inQuote) { cols.Add(cur.ToString().Trim()); cur.Clear(); continue; }
                cur.Append(c);
            }
            cols.Add(cur.ToString().Trim());
            return cols;
        }

        private static string LoadCsv(string key)
        {
            try
            {
                var h = UnityEngine.AddressableAssets.Addressables.LoadAssetAsync<TextAsset>(key);
                h.WaitForCompletion();
                if (h.Status == UnityEngine.ResourceManagement.AsyncOperations.AsyncOperationStatus.Succeeded && h.Result != null)
                {
                    var bytes = h.Result.bytes;
                    string s = (bytes.Length > 3 && bytes[0] == 239 && bytes[1] == 187 && bytes[2] == 191)
                        ? Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3)
                        : Encoding.UTF8.GetString(bytes);
                    UnityEngine.AddressableAssets.Addressables.Release(h);
                    return s;
                }
                UnityEngine.AddressableAssets.Addressables.Release(h);
            }
            catch (Exception e) { Plugin.Log.LogWarning("[CJ] load " + key + " failed: " + e.Message); }
            return null;
        }
    }
}
