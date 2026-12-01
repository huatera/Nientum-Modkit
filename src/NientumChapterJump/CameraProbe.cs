using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.Mono;
using HarmonyLib;
using QGCore;
using UnityEngine;

namespace NientumChapterJump
{
    /// <summary>\u8f93\u51fa\u6444\u50cf\u673a\u5c42\u7ea7\u7ed3\u6784\uff0c\u65b9\u4fbf\u505a\u81ea\u7531\u6444\u50cf\u673a</summary>
    public class CameraProbe : MonoBehaviour
    {
        private float _nextCheck;
        private bool _dumpedOnce;

        private void Update()
        {
            if (Time.unscaledTime < _nextCheck) return;
            _nextCheck = Time.unscaledTime + 1f;

            if (IngameScene.Instance == null) return;
            if (_dumpedOnce) return;

            try
            {
                if (Dump()) _dumpedOnce = true;
            }
            catch (Exception e) { Plugin.Log.LogError("[Cam] " + e); }
        }

        private bool Dump()
        {
            var cams = UnityEngine.Object.FindObjectsOfType<Camera>();
            if (cams == null || cams.Length == 0) return false;   // \u6444\u50cf\u673a\u8fd8\u6ca1\u5c31\u7eea

            var sb = new StringBuilder();
            sb.AppendLine("===== CAMERA DUMP =====");
            sb.AppendLine("Camera count = " + cams.Length);
            foreach (var cam in cams)
            {
                sb.AppendLine("--- " + cam.name + "  tag=" + cam.tag + "  enabled=" + cam.enabled + "  depth=" + cam.depth);
                Transform t = cam.transform;
                int depth = 0;
                while (t != null && depth < 8)
                {
                    sb.AppendLine($"  [{depth}] {t.name}  localPos={t.localPosition}  worldPos={t.position}");
                    var comps = t.GetComponents<Component>();
                    var names = new List<string>();
                    foreach (var c in comps)
                    {
                        if (c == null || c is Transform) continue;
                        names.Add(c.GetType().Name);
                    }
                    sb.AppendLine("       " + string.Join(", ", names));
                    t = t.parent;
                    depth++;
                }
            }

            sb.AppendLine("===== StageCameraController =====");
            var scc = UnityEngine.Object.FindObjectOfType<StageCameraController>();
            if (scc == null) sb.AppendLine("  not found");
            else
            {
                var tr = Traverse.Create(scc);
                var root = tr.Field("CameraRoot").GetValue<StageCameraRoot>();
                sb.AppendLine("  CameraRoot = " + (root == null ? "null" : root.name));
                if (root != null)
                {
                    sb.AppendLine("  CameraRoot worldPos = " + root.transform.position);
                    sb.AppendLine("  CameraRoot localPos = " + root.transform.localPosition);
                    sb.AppendLine("  CameraRoot scale = " + root.transform.localScale);
                    var p = root.transform.parent;
                    sb.AppendLine("  parent = " + (p == null ? "null" : p.name));
                }
                sb.AppendLine("  eCameraFixState = " + tr.Field("eCameraFixState").GetValue());
                var child = tr.Field("_child").GetValue<Transform>();
                sb.AppendLine("  _child = " + (child == null ? "null" : child.name));
                var followRoot = tr.Field("_cameraFollowingRoot").GetValue<Transform>();
                sb.AppendLine("  _cameraFollowingRoot = " + (followRoot == null ? "null" : followRoot.name));
            }

            Plugin.Log.LogInfo(sb.ToString());
            return true;
        }
    }
}
