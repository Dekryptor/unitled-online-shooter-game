// -----------------------------------------------------------------------------
//  CS16Importer - BSPEntityParser.cs
//  Parses the ENTITIES lump ( { "key" "value" ... } blocks ). Runtime-safe.
// -----------------------------------------------------------------------------
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace CS16Importer
{
    /// <summary>One { } block from the ENTITIES lump.</summary>
    [Serializable]
    public class BspEntity
    {
        public int Index;
        public string ClassName = string.Empty;

        /// <summary>Last-wins key/value view. Keys are lower-cased.</summary>
        public readonly Dictionary<string, string> Values =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Every pair in file order (entities may repeat a key).</summary>
        public readonly List<KeyValuePair<string, string>> Pairs = new List<KeyValuePair<string, string>>();

        public bool Has(string key) => Values.ContainsKey(key);

        public string Get(string key, string fallback = "")
            => Values.TryGetValue(key, out var v) ? v : fallback;

        public float GetFloat(string key, float fallback = 0f)
        {
            if (Values.TryGetValue(key, out var v) &&
                float.TryParse(v.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float f))
                return f;
            return fallback;
        }

        public int GetInt(string key, int fallback = 0)
        {
            if (Values.TryGetValue(key, out var v) &&
                int.TryParse(v.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int i))
                return i;
            return fallback;
        }

        /// <summary>Parses "x y z" in raw GoldSrc space.</summary>
        public Vector3 GetVector3(string key, Vector3 fallback = default)
        {
            var n = GetNumbers(key);
            if (n.Length >= 3) return new Vector3(n[0], n[1], n[2]);
            return fallback;
        }

        public float[] GetNumbers(string key)
        {
            if (!Values.TryGetValue(key, out var v) || string.IsNullOrEmpty(v)) return Array.Empty<float>();
            var parts = v.Split(new[] { ' ', '\t', ',' }, StringSplitOptions.RemoveEmptyEntries);
            var result = new List<float>(parts.Length);
            foreach (var p in parts)
                if (float.TryParse(p, NumberStyles.Float, CultureInfo.InvariantCulture, out float f)) result.Add(f);
            return result.ToArray();
        }

        /// <summary>Index of the brush model ("*3") this entity uses, or -1 for point entities.</summary>
        public int BrushModelIndex
        {
            get
            {
                string m = Get("model");
                if (string.IsNullOrEmpty(m) || m[0] != '*') return -1;
                return int.TryParse(m.Substring(1), NumberStyles.Integer, CultureInfo.InvariantCulture, out int i) ? i : -1;
            }
        }

        public Vector3 Origin => GetVector3("origin", Vector3.zero);

        public string TargetName => Get("targetname");
        public string Target => Get("target");

        /// <summary>GoldSrc rotation: "angles" (pitch yaw roll) or the legacy "angle" (yaw).</summary>
        public Quaternion GetRotation()
        {
            var a = GetNumbers("angles");
            if (a.Length >= 3) return BspSpace.AnglesToUnity(new Vector3(a[0], a[1], a[2]));

            if (Values.TryGetValue("angle", out var angleRaw) &&
                float.TryParse(angleRaw.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float yaw))
            {
                // -1 = straight up, -2 = straight down (legacy Quake convention).
                if (Mathf.Approximately(yaw, -1f)) return Quaternion.Euler(-90f, 0f, 0f);
                if (Mathf.Approximately(yaw, -2f)) return Quaternion.Euler(90f, 0f, 0f);
                return BspSpace.YawToUnity(yaw);
            }
            return Quaternion.identity;
        }

        public override string ToString() => ClassName + (string.IsNullOrEmpty(TargetName) ? "" : " [" + TargetName + "]");
    }

    /// <summary>Coarse buckets the importer cares about.</summary>
    public enum BspEntityRole
    {
        Other,
        WorldSpawn,
        Light,
        SpawnPoint,
        BrushSolid,
        BrushIllusionary,
        BrushTrigger,
        TeleportDestination,
        Checkpoint
    }

    public static class BSPEntityParser
    {
        public static List<BspEntity> Parse(string text, BspLog log = null)
        {
            var result = new List<BspEntity>();
            if (string.IsNullOrEmpty(text)) return result;

            int i = 0;
            int len = text.Length;
            int malformed = 0;

            try
            {
                while (i < len)
                {
                    // Find the next '{'
                    while (i < len && text[i] != '{')
                    {
                        if (text[i] == '/' && i + 1 < len && text[i + 1] == '/')
                            while (i < len && text[i] != '\n') i++;
                        else i++;
                    }
                    if (i >= len) break;
                    i++; // consume '{'

                    var ent = new BspEntity { Index = result.Count };

                    while (i < len)
                    {
                        // skip whitespace / comments
                        while (i < len && char.IsWhiteSpace(text[i])) i++;
                        if (i < len && text[i] == '/' && i + 1 < len && text[i + 1] == '/')
                        {
                            while (i < len && text[i] != '\n') i++;
                            continue;
                        }
                        if (i >= len) break;
                        if (text[i] == '}') { i++; break; }

                        if (text[i] != '"')
                        {
                            // Unexpected token - skip it so a single bad entity cannot kill the import.
                            malformed++;
                            i++;
                            continue;
                        }

                        string key = ReadQuoted(text, ref i);

                        while (i < len && char.IsWhiteSpace(text[i])) i++;
                        if (i >= len || text[i] != '"') { malformed++; continue; }

                        string value = ReadQuoted(text, ref i);

                        if (key == null) continue;
                        ent.Pairs.Add(new KeyValuePair<string, string>(key, value ?? string.Empty));
                        ent.Values[key] = value ?? string.Empty;
                    }

                    ent.ClassName = ent.Get("classname");
                    result.Add(ent);
                }
            }
            catch (Exception e)
            {
                log?.Warn("Entity lump parsing stopped early: " + e.Message);
            }

            if (malformed > 0) log?.Warn($"Entity lump contained {malformed} malformed token(s); they were skipped.");
            log?.Info($"Entities: {result.Count} block(s) parsed.");
            return result;
        }

        static string ReadQuoted(string text, ref int i)
        {
            if (i >= text.Length || text[i] != '"') return null;
            i++; // opening quote
            var sb = new StringBuilder(32);
            while (i < text.Length && text[i] != '"')
            {
                sb.Append(text[i]);
                i++;
            }
            if (i < text.Length) i++; // closing quote
            return sb.ToString();
        }

        // ---------------------------------------------------------------------

        public static BspEntity FindWorldspawn(List<BspEntity> entities)
        {
            if (entities == null) return null;
            foreach (var e in entities)
                if (string.Equals(e.ClassName, "worldspawn", StringComparison.OrdinalIgnoreCase)) return e;
            return entities.Count > 0 ? entities[0] : null;
        }

        /// <summary>Splits the worldspawn "wad" key into individual file names.</summary>
        public static List<string> GetWadList(List<BspEntity> entities, BspLog log = null)
        {
            var list = new List<string>();
            var ws = FindWorldspawn(entities);
            if (ws == null) return list;

            string raw = ws.Get("wad");
            if (string.IsNullOrEmpty(raw)) return list;

            foreach (var part in raw.Split(';'))
            {
                string p = part.Trim();
                if (p.Length == 0) continue;
                list.Add(p);
            }

            if (list.Count > 0) log?.Info("worldspawn wad list: " + string.Join(" | ", list));
            return list;
        }

        public static string GetSkyName(List<BspEntity> entities)
        {
            var ws = FindWorldspawn(entities);
            return ws == null ? string.Empty : ws.Get("skyname");
        }

        // ---------------------------------------------------------------------

        static readonly HashSet<string> SpawnClasses = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "info_player_start",           // CS: counter-terrorist spawn
            "info_player_deathmatch",      // CS: terrorist spawn
            "info_player_counterterrorist",
            "info_player_terrorist",
            "info_player_coop",
            "info_deathmatch_spawn"
        };

        static readonly HashSet<string> LightClasses = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "light", "light_spot", "light_environment"
        };

        static readonly HashSet<string> IllusionaryClasses = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "func_illusionary", "func_mortar_field"
        };

        static readonly HashSet<string> CheckpointClasses = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "trigger_multiple", "trigger_once", "func_button", "trigger_relay", "trigger_counter"
        };

        public static BspEntityRole GetRole(BspEntity e)
        {
            if (e == null) return BspEntityRole.Other;
            string c = e.ClassName ?? string.Empty;

            if (c.Equals("worldspawn", StringComparison.OrdinalIgnoreCase)) return BspEntityRole.WorldSpawn;
            if (LightClasses.Contains(c)) return BspEntityRole.Light;
            if (SpawnClasses.Contains(c)) return BspEntityRole.SpawnPoint;
            if (c.Equals("info_teleport_destination", StringComparison.OrdinalIgnoreCase) ||
                c.Equals("info_target", StringComparison.OrdinalIgnoreCase))
                return BspEntityRole.TeleportDestination;

            if (e.BrushModelIndex > 0)
            {
                if (IllusionaryClasses.Contains(c)) return BspEntityRole.BrushIllusionary;
                if (c.StartsWith("trigger_", StringComparison.OrdinalIgnoreCase) ||
                    c.Equals("func_ladder", StringComparison.OrdinalIgnoreCase) ||
                    c.Equals("func_water", StringComparison.OrdinalIgnoreCase) ||
                    c.Equals("func_buyzone", StringComparison.OrdinalIgnoreCase) ||
                    c.Equals("func_bomb_target", StringComparison.OrdinalIgnoreCase) ||
                    c.Equals("func_hostage_rescue", StringComparison.OrdinalIgnoreCase) ||
                    c.Equals("func_escapezone", StringComparison.OrdinalIgnoreCase) ||
                    c.Equals("func_vip_safetyzone", StringComparison.OrdinalIgnoreCase))
                    return BspEntityRole.BrushTrigger;
                return BspEntityRole.BrushSolid;
            }

            if (CheckpointClasses.Contains(c)) return BspEntityRole.Checkpoint;
            return BspEntityRole.Other;
        }

        /// <summary>True for the brush entity classes that should not block the player.</summary>
        public static bool IsNonSolidBrush(string className)
        {
            if (string.IsNullOrEmpty(className)) return false;
            return IllusionaryClasses.Contains(className) ||
                   className.StartsWith("trigger_", StringComparison.OrdinalIgnoreCase) ||
                   className.Equals("func_ladder", StringComparison.OrdinalIgnoreCase) ||
                   className.Equals("func_water", StringComparison.OrdinalIgnoreCase) ||
                   className.Equals("func_buyzone", StringComparison.OrdinalIgnoreCase) ||
                   className.Equals("func_bomb_target", StringComparison.OrdinalIgnoreCase) ||
                   className.Equals("func_hostage_rescue", StringComparison.OrdinalIgnoreCase) ||
                   className.Equals("func_escapezone", StringComparison.OrdinalIgnoreCase) ||
                   className.Equals("func_vip_safetyzone", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Reads a GoldSrc light colour/brightness. Handles both the modern
        /// "_light" "R G B brightness" form and the legacy "light" "200" + "_color" form.
        /// </summary>
        public static void ReadLightValues(BspEntity e, out Color color, out float brightness)
        {
            color = Color.white;
            brightness = 200f;

            var l = e.GetNumbers("_light");
            if (l.Length >= 3)
            {
                color = new Color(l[0] / 255f, l[1] / 255f, l[2] / 255f, 1f);
                brightness = l.Length >= 4 ? l[3] : Mathf.Max(l[0], Mathf.Max(l[1], l[2]));
                if (l.Length < 4)
                {
                    // "R G B" without a brightness: the components carry it themselves.
                    float peak = Mathf.Max(0.0001f, Mathf.Max(l[0], Mathf.Max(l[1], l[2])));
                    color = new Color(l[0] / peak, l[1] / peak, l[2] / peak, 1f);
                }
            }
            else
            {
                if (e.Has("light")) brightness = e.GetFloat("light", 200f);
                else if (l.Length == 1) brightness = l[0];

                var c = e.GetNumbers("_color");
                if (c.Length >= 3)
                {
                    bool normalized = c[0] <= 1.001f && c[1] <= 1.001f && c[2] <= 1.001f;
                    float d = normalized ? 1f : 255f;
                    color = new Color(c[0] / d, c[1] / d, c[2] / d, 1f);
                }
            }

            if (brightness <= 0f) brightness = 1f;
        }
    }
}
