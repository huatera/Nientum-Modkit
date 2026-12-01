using System;
using System.Text;
using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.Mono;
using HarmonyLib;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine.Networking;

namespace NientumSniffer
{
    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    public class Plugin : BaseUnityPlugin
    {
        public const string PluginGuid = "nientum.sniffer";
        public const string PluginName = "Nientum API Metadata Sniffer";
        public const string PluginVersion = "1.1.0";

        internal static ManualLogSource Log;

        private void Awake()
        {
            Log = Logger;
            Log.LogInfo($"[{PluginName}] Loading metadata-only request logging.");

            var harmony = new Harmony(PluginGuid);
            harmony.PatchAll(typeof(SendWebRequestPatch));
            harmony.PatchAll(typeof(WebResponseCtorPatch));
        }
    }

    internal static class SnifferFormatter
    {
        public static bool IsGameApi(string url)
        {
            return !string.IsNullOrEmpty(url) &&
                   url.IndexOf("queseragames", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public static string SafeEndpoint(string url)
        {
            int query = url.IndexOf('?');
            int fragment = url.IndexOf('#');
            int end = url.Length;
            if (query >= 0) end = query;
            if (fragment >= 0 && fragment < end) end = fragment;
            return url.Substring(0, end);
        }

        public static string CorrelationId(string url)
        {
            if (string.IsNullOrEmpty(url)) return "00000000";

            // The process-local salt prevents the ID from becoming a stable
            // identifier for a particular request across sessions.
            string input = _correlationSalt + "\n" + url;
            uint hash = 2166136261u;
            for (int i = 0; i < input.Length; i++)
            {
                hash ^= input[i];
                hash *= 16777619u;
            }
            return hash.ToString("x8");
        }

        private static readonly string _correlationSalt = Guid.NewGuid().ToString("N");

        public static string BodySummary(byte[] data)
        {
            if (data == null || data.Length == 0) return "empty";
            bool looksText = true;
            int sampleLength = Math.Min(data.Length, 256);
            for (int i = 0; i < sampleLength; i++)
            {
                byte b = data[i];
                if (b == 0 || (b < 0x09) || (b > 0x0d && b < 0x20))
                {
                    looksText = false;
                    break;
                }
            }

            return (looksText ? "text" : "binary") + ", " + data.Length + " bytes";
        }

        public static string BodySummary(string text)
        {
            if (string.IsNullOrEmpty(text)) return "empty";
            return "text, " + text.Length + " chars";
        }

        public static string JsonShape(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return "<empty>";
            string trimmed = text.TrimStart();
            if (trimmed.Length == 0 || (trimmed[0] != '{' && trimmed[0] != '[')) return "<non-json>";

            try
            {
                using (var reader = new JsonTextReader(new System.IO.StringReader(text)))
                {
                    reader.DateParseHandling = DateParseHandling.None;
                    JToken shape = ShapeToken(reader, 0);
                    if (reader.Read() && reader.TokenType != JsonToken.Comment) return "<non-json>";
                    return shape.ToString(Formatting.None);
                }
            }
            catch (JsonException)
            {
                return "<invalid-json>";
            }
        }

        private static JToken ShapeToken(JsonReader reader, int depth)
        {
            if (!reader.Read()) throw new JsonReaderException("Unexpected end of JSON.");
            if (depth >= 4) return "<depth-limit>";

            switch (reader.TokenType)
            {
                case JsonToken.StartObject:
                    var properties = new JObject();
                    while (reader.Read() && reader.TokenType != JsonToken.EndObject)
                    {
                        if (reader.TokenType != JsonToken.PropertyName) return "<malformed>";
                        string name = RedactPropertyName((string)reader.Value);
                        properties[name] = ShapeToken(reader, depth + 1);
                    }
                    return properties;
                case JsonToken.StartArray:
                    var items = new JArray();
                    int count = 0;
                    while (reader.Read() && reader.TokenType != JsonToken.EndArray)
                    {
                        count++;
                        JToken item = ShapeToken(reader, depth + 1);
                        if (count <= 3) items.Add(item);
                        else if (items.Last.Type != JTokenType.String ||
                                 !string.Equals((string)items.Last, "<more>", StringComparison.Ordinal))
                            items.Add("<more>");
                    }
                    return new JObject
                    {
                        ["length"] = count,
                        ["items"] = items
                    };
                case JsonToken.Integer:
                case JsonToken.Float:
                case JsonToken.Boolean:
                    return "<" + reader.TokenType.ToString().ToLowerInvariant() + ">";
                case JsonToken.String:
                    return "<string>";
                case JsonToken.Null:
                    return "<null>";
                default:
                    return "<" + reader.TokenType.ToString().ToLowerInvariant() + ">";
            }
        }

        private static string RedactPropertyName(string name)
        {
            if (string.IsNullOrEmpty(name)) return "<empty>";
            string lower = name.ToLowerInvariant();
            if (lower.IndexOf("token", StringComparison.Ordinal) >= 0 ||
                lower.IndexOf("auth", StringComparison.Ordinal) >= 0 ||
                lower.IndexOf("device", StringComparison.Ordinal) >= 0 ||
                lower.IndexOf("secret", StringComparison.Ordinal) >= 0 ||
                lower.IndexOf("ticket", StringComparison.Ordinal) >= 0)
                return "<redacted-field>";
            return name;
        }

        public static string HeaderSummary(string name, string value)
        {
            if (string.IsNullOrEmpty(value)) return "<absent>";
            return IsSensitiveHeader(name) ? "<redacted>" : "present, " + value.Length + " chars";
        }

        private static bool IsSensitiveHeader(string name)
        {
            string header = (name ?? string.Empty).ToLowerInvariant();
            return header.IndexOf("token", StringComparison.Ordinal) >= 0 ||
                   header.IndexOf("auth", StringComparison.Ordinal) >= 0 ||
                   header.IndexOf("device", StringComparison.Ordinal) >= 0 ||
                   header.IndexOf("cookie", StringComparison.Ordinal) >= 0 ||
                   header.IndexOf("secret", StringComparison.Ordinal) >= 0 ||
                   header.IndexOf("signature", StringComparison.Ordinal) >= 0;
        }
    }

    [HarmonyPatch(typeof(UnityWebRequest), "SendWebRequest")]
    internal static class SendWebRequestPatch
    {
        private static void Prefix(UnityWebRequest request)
        {
            try
            {
                if (request == null || !SnifferFormatter.IsGameApi(request.url)) return;

                var log = new StringBuilder();
                log.AppendLine("===== [Sniff] REQUEST =====");
                log.AppendLine("id: " + SnifferFormatter.CorrelationId(request.url));
                log.AppendLine("method: " + request.method);
                log.AppendLine("endpoint: " + SnifferFormatter.SafeEndpoint(request.url));

                string[] headers =
                {
                    "Custom-UserToken", "Custom-ClientVersion", "Runtime-Platform",
                    "Accept-Language", "Device-Identifier", "Custom-RequestId",
                    "Custom-Timeout", "Content-Type", "User-Agent"
                };
                foreach (string name in headers)
                {
                    log.AppendLine("header[" + name + "]: " +
                                   SnifferFormatter.HeaderSummary(name, request.GetRequestHeader(name)));
                }

                byte[] upload = request.uploadHandler != null ? request.uploadHandler.data : null;
                log.AppendLine("body: " + SnifferFormatter.BodySummary(upload));
                log.AppendLine("===========================");
                Plugin.Log.LogInfo(log.ToString());
            }
            catch (Exception)
            {
                Plugin.Log.LogError("[Sniff] Request metadata unavailable; exception details redacted.");
            }
        }
    }

    [HarmonyPatch(typeof(GameBase.WebResponse), MethodType.Constructor,
        new Type[] { typeof(UnityWebRequest), typeof(bool) })]
    internal static class WebResponseCtorPatch
    {
        private static void Postfix(UnityWebRequest request, bool useGZipOption)
        {
            try
            {
                if (request == null || !SnifferFormatter.IsGameApi(request.url)) return;

                var log = new StringBuilder();
                log.AppendLine("===== [Sniff] RESPONSE =====");
                log.AppendLine("id: " + SnifferFormatter.CorrelationId(request.url));
                log.AppendLine("endpoint: " + SnifferFormatter.SafeEndpoint(request.url));
                log.AppendLine("httpCode: " + request.responseCode);
                log.AppendLine("result: " + request.result);
                log.AppendLine("error: " + (string.IsNullOrEmpty(request.error) ? "<none>" : "<present, redacted>"));
                log.AppendLine("gzip: " + useGZipOption);

                if (request.downloadHandler != null)
                {
                    log.AppendLine("body: " + SnifferFormatter.BodySummary(request.downloadHandler.text));
                    log.AppendLine("shape: " + SnifferFormatter.JsonShape(request.downloadHandler.text));
                }
                else
                    log.AppendLine("body: <absent>");

                log.AppendLine("============================");
                Plugin.Log.LogInfo(log.ToString());
            }
            catch (Exception)
            {
                Plugin.Log.LogError("[Sniff] Response metadata unavailable; exception details redacted.");
            }
        }
    }
}
