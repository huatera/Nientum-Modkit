using System;
using System.Collections.Generic;
using System.Text;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Unity.Mono;
using HarmonyLib;
using QGCore;
using UnityEngine;

namespace NientumChapterJump
{
    /// <summary>\u81ea\u7531\u6444\u50cf\u673a + \u7f29\u653e\uff08Ingame \u5185\u6709\u6548\uff09</summary>
    public class FreeCamera : MonoBehaviour
    {
        private StageCameraController _scc;
        private Transform _root;
        private Camera _cam;

        private bool _active;
        private Vector3 _pos;
        private float _baseFov = 60f;
        private float _fov = 60f;

        private ConfigEntry<string> _keyToggle;
        private ConfigEntry<float> _speed;
        private ConfigEntry<float> _zoomStep;
        private ConfigEntry<float> _minFov;
        private ConfigEntry<float> _maxFov;
        private ConfigEntry<string> _keyZoomIn;
        private ConfigEntry<string> _keyZoomOut;

        private KeyCode _key = KeyCode.F7;
        private UnityEngine.InputSystem.Key _keyNew = UnityEngine.InputSystem.Key.F7;
        private KeyCode _keyIn = KeyCode.Equals;
        private UnityEngine.InputSystem.Key _keyInNew = UnityEngine.InputSystem.Key.Equals;
        private KeyCode _keyOut = KeyCode.Minus;
        private UnityEngine.InputSystem.Key _keyOutNew = UnityEngine.InputSystem.Key.Minus;
        private int _lastFrame = -1;
        private float _lastToggleTime = -999f;

        public void Init(ConfigFile cfg)
        {
            _keyToggle = cfg.Bind("Camera", "FreeCameraKey", "F7", "\u5207\u6362\u81ea\u7531\u6444\u50cf\u673a");
            _speed = cfg.Bind("Camera", "MoveSpeed", 12f, "\u79fb\u52a8\u901f\u5ea6\uff08\u5355\u4f4d/\u79d2\uff09");
            _zoomStep = cfg.Bind("Camera", "ZoomStep", 0.08f, "\u6bcf\u6b21\u7f29\u653e\u6b65\u957f\uff08\u6309\u4f4f\u8fde\u7eed\uff09");
            _minFov = cfg.Bind("Camera", "MinFov", 10f, "\u6700\u5c0f FOV\uff08\u8d8a\u5c0f\u8d8a\u653e\u5927\uff09");
            _maxFov = cfg.Bind("Camera", "MaxFov", 90f, "\u6700\u5927 FOV\uff08\u8d8a\u5927\u8d8a\u7f29\u5c0f\uff09");
            _keyZoomIn = cfg.Bind("Camera", "ZoomInKey", "Equals", "\u653e\u5927\u952e");
            _keyZoomOut = cfg.Bind("Camera", "ZoomOutKey", "Minus", "\u7f29\u5c0f\u952e");

            ParseKey(_keyToggle.Value, ref _key, ref _keyNew);
            ParseKey(_keyZoomIn.Value, ref _keyIn, ref _keyInNew);
            ParseKey(_keyZoomOut.Value, ref _keyOut, ref _keyOutNew);
        }

        private static void ParseKey(string s, ref KeyCode kc, ref UnityEngine.InputSystem.Key nk)
        {
            try
            {
                if (string.IsNullOrEmpty(s)) return;
                kc = (KeyCode)Enum.Parse(typeof(KeyCode), s, true);
                nk = (UnityEngine.InputSystem.Key)Enum.Parse(typeof(UnityEngine.InputSystem.Key), s, true);
            }
            catch { }
        }

        private void Update()
        {
            // 切换开关
            if (PressedThisFrame(_key, _keyNew) && Time.frameCount != _lastFrame)
            {
                _lastFrame = Time.frameCount;
                if (Time.unscaledTime - _lastToggleTime >= 0.2f)
                {
                    _lastToggleTime = Time.unscaledTime;
                    SetActive(!_active);
                }
            }

            if (!_active) return;

            if (_root == null || _cam == null)
            {
                Resolve();
                if (_root == null || _cam == null) { SetActive(false); return; }
            }

            float dt = Time.unscaledDeltaTime;

            // ---- 移动 ----
            Vector3 move = Vector3.zero;
            if (Held(KeyCode.LeftArrow, UnityEngine.InputSystem.Key.LeftArrow)) move.x -= 1f;
            if (Held(KeyCode.RightArrow, UnityEngine.InputSystem.Key.RightArrow)) move.x += 1f;
            if (Held(KeyCode.UpArrow, UnityEngine.InputSystem.Key.UpArrow)) move.y += 1f;
            if (Held(KeyCode.DownArrow, UnityEngine.InputSystem.Key.DownArrow)) move.y -= 1f;

            if (move.sqrMagnitude > 0f)
            {
                _pos += move.normalized * _speed.Value * dt;
            }

            // ---- 缩放（FOV）----
            bool changed = false;
            if (Held(_keyIn, _keyInNew)) { _fov -= _zoomStep.Value * 60f * dt; changed = true; }
            if (Held(_keyOut, _keyOutNew)) { _fov += _zoomStep.Value * 60f * dt; changed = true; }

            float scroll = 0f;
            try { scroll = UnityEngine.Input.mouseScrollDelta.y; } catch { }
            if (Mathf.Abs(scroll) > 0.01f)
            {
                _fov -= scroll * _zoomStep.Value * 30f;
                changed = true;
            }

            if (changed) _fov = Mathf.Clamp(_fov, _minFov.Value, _maxFov.Value);

            Apply();
        }

        private bool PressedThisFrame(KeyCode old, UnityEngine.InputSystem.Key ni)
        {
            bool p = false;
            try { p |= UnityEngine.Input.GetKeyDown(old); } catch { }
            if (!p)
            {
                try
                {
                    var kb = UnityEngine.InputSystem.Keyboard.current;
                    if (kb != null) p = kb[ni].wasPressedThisFrame;
                }
                catch { }
            }
            return p;
        }

        private bool Held(KeyCode old, UnityEngine.InputSystem.Key ni)
        {
            try { if (UnityEngine.Input.GetKey(old)) return true; } catch { }
            try
            {
                var kb = UnityEngine.InputSystem.Keyboard.current;
                if (kb != null && kb[ni].isPressed) return true;
            }
            catch { }
            return false;
        }

        private void Resolve()
        {
            if (IngameScene.Instance == null) return;

            if (_scc == null)
            {
                var all = UnityEngine.Object.FindObjectsOfType<StageCameraController>();
                if (all != null && all.Length > 0) _scc = all[0];
            }
            if (_scc == null) return;

            var tr = Traverse.Create(_scc);
            _root = tr.Field("CameraRoot").GetValue<StageCameraRoot>()?.transform;

            if (_cam == null)
            {
                var cams = UnityEngine.Object.FindObjectsOfType<Camera>();
                if (cams != null && cams.Length > 0) _cam = cams[0];
            }
        }

        private void SetActive(bool on)
        {
            _active = on;
            Plugin.Log.LogInfo("[Cam] free camera = " + on);

            if (on)
            {
                Resolve();
                if (_root == null || _cam == null) { _active = false; Plugin.Log.LogWarning("[Cam] resolve failed"); return; }

                _pos = _root.localPosition;
                _baseFov = _cam.fieldOfView;
                _fov = _baseFov;
                Plugin.Log.LogInfo($"[Cam] base pos={_pos} fov={_baseFov}");

                // 停止谱面跟随
                try
                {
                    var tr = Traverse.Create(_scc);
                    var f = tr.Field("eCameraFixState");
                    f.SetValue(Enum.ToObject(f.GetValueType(), 2));   // Fixed
                }
                catch (Exception e) { Plugin.Log.LogError("[Cam] set fix state failed: " + e.Message); }
            }
            else
            {
                try
                {
                    if (_cam != null) _cam.fieldOfView = _baseFov;   // 恢复视野
                    if (_scc != null) _scc.ReleaseFixed();            // 恢复跟随
                    Plugin.Log.LogInfo("[Cam] released, fov restored to " + _baseFov);
                }
                catch (Exception e) { Plugin.Log.LogError("[Cam] release failed: " + e.Message); }
            }
        }

        private void Apply()
        {
            if (_root == null) return;
            _root.localPosition = new Vector3(_pos.x, _pos.y, -10f);
            if (_cam != null) _cam.fieldOfView = _fov;
        }
    }
}
