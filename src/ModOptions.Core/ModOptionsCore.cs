using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace ModOptions.Core
{
    public enum ApplyMode
    {
        Live = 0,
        NextLoad = 1,
        Restart = 2
    }

    public enum OptionType
    {
        Bool = 0,
        Int = 1,
        Float = 2,
        String = 3,
        Enum = 4
    }

    public sealed class OptionDescriptor
    {
        public string Key { get; set; }
        public string Label { get; set; }
        public string Tooltip { get; set; }
        public string Section { get; set; }
        public OptionType Type { get; set; }
        public object DefaultValue { get; set; }
        public object Value { get; set; }
        public double? Min { get; set; }
        public double? Max { get; set; }
        public double? Step { get; set; }
        public string[] Choices { get; set; }
        public ApplyMode ApplyMode { get; set; }
        public string ReflectType { get; set; }
        public string ReflectMember { get; set; }

        public OptionDescriptor Clone()
        {
            return new OptionDescriptor
            {
                Key = Key,
                Label = Label,
                Tooltip = Tooltip,
                Section = Section,
                Type = Type,
                DefaultValue = DefaultValue,
                Value = Value,
                Min = Min,
                Max = Max,
                Step = Step,
                Choices = Choices == null ? null : (string[])Choices.Clone(),
                ApplyMode = ApplyMode,
                ReflectType = ReflectType,
                ReflectMember = ReflectMember
            };
        }
    }

    public sealed class ModOptionsManifest
    {
        public string ModId { get; set; }
        public string ModName { get; set; }
        public string Description { get; set; }
        public string ModFolder { get; set; }
        public string SettingsFile { get; set; }
        public string SettingsFormat { get; set; } // "mod.json", "json", "ini"
        public string JsonRootPath { get; set; }   // e.g. "Settings" for mod.json
        public bool IgnoreAll { get; set; }
        public HashSet<string> IgnoreKeys { get; set; }
        public List<OptionDescriptor> Options { get; set; }
        public string SourceKind { get; set; }     // "author", "profile", "auto"

        public ModOptionsManifest()
        {
            IgnoreKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Options = new List<OptionDescriptor>();
        }

        public string SettingsFullPath
        {
            get
            {
                if (string.IsNullOrEmpty(ModFolder) || string.IsNullOrEmpty(SettingsFile))
                    return null;
                return Path.GetFullPath(Path.Combine(ModFolder, SettingsFile));
            }
        }
    }

    /// <summary>Order-preserving JSON object backed by key/value pairs and a case-sensitive/insensitive lookup.</summary>
    public sealed class JsonObject : IEnumerable<KeyValuePair<string, object>>
    {
        private readonly List<KeyValuePair<string, object>> _entries = new List<KeyValuePair<string, object>>();
        private readonly Dictionary<string, int> _index = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly Dictionary<string, int> _indexIgnoreCase = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        public int Count { get { return _entries.Count; } }

        public object this[string key]
        {
            get
            {
                object val;
                if (TryGetValue(key, out val))
                    return val;
                throw new KeyNotFoundException(key);
            }
            set { Set(key, value); }
        }

        public bool ContainsKey(string key)
        {
            if (key == null) return false;
            return _index.ContainsKey(key) || _indexIgnoreCase.ContainsKey(key);
        }

        public bool TryGetValue(string key, out object value)
        {
            int idx;
            if (key != null && (_index.TryGetValue(key, out idx) || _indexIgnoreCase.TryGetValue(key, out idx)))
            {
                value = _entries[idx].Value;
                return true;
            }
            value = null;
            return false;
        }

        public void Set(string key, object value)
        {
            if (key == null) throw new ArgumentNullException("key");
            int idx;
            if (_index.TryGetValue(key, out idx) || _indexIgnoreCase.TryGetValue(key, out idx))
            {
                string existingKey = _entries[idx].Key;
                _entries[idx] = new KeyValuePair<string, object>(existingKey, value);
                return;
            }
            int newIdx = _entries.Count;
            _entries.Add(new KeyValuePair<string, object>(key, value));
            _index[key] = newIdx;
            if (!_indexIgnoreCase.ContainsKey(key))
                _indexIgnoreCase[key] = newIdx;
        }

        public string GetString(string key, string fallback = null)
        {
            object v;
            if (!TryGetValue(key, out v) || v == null) return fallback;
            return Convert.ToString(v, CultureInfo.InvariantCulture);
        }

        public bool GetBool(string key, bool fallback = false)
        {
            object v;
            if (!TryGetValue(key, out v) || v == null) return fallback;
            if (v is bool) return (bool)v;
            bool parsed;
            if (bool.TryParse(Convert.ToString(v, CultureInfo.InvariantCulture), out parsed))
                return parsed;
            return fallback;
        }

        public double? GetNullableDouble(string key)
        {
            object v;
            if (!TryGetValue(key, out v) || v == null) return null;
            if (v is long) return (double)(long)v;
            if (v is int) return (double)(int)v;
            if (v is double) return (double)v;
            if (v is float) return (double)(float)v;
            double d;
            if (double.TryParse(Convert.ToString(v, CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out d))
                return d;
            return null;
        }

        public JsonObject GetObject(string key)
        {
            object v;
            return TryGetValue(key, out v) ? v as JsonObject : null;
        }

        public List<object> GetArray(string key)
        {
            object v;
            return TryGetValue(key, out v) ? v as List<object> : null;
        }

        public IEnumerator<KeyValuePair<string, object>> GetEnumerator()
        {
            return _entries.GetEnumerator();
        }

        IEnumerator IEnumerable.GetEnumerator()
        {
            return _entries.GetEnumerator();
        }
    }

    /// <summary>Zero-dependency JSON parser/writer supporting UTF-8 BOM, // and /* */ comments, and trailing commas.</summary>
    public static class MiniJson
    {
        public static object Parse(string text)
        {
            if (string.IsNullOrEmpty(text))
                return null;
            if (text[0] == '\uFEFF')
                text = text.Substring(1);
            int pos = 0;
            SkipTrivia(text, ref pos);
            if (pos >= text.Length)
                return null;
            object result = ParseValue(text, ref pos);
            SkipTrivia(text, ref pos);
            return result;
        }

        public static string Serialize(object value)
        {
            var sb = new StringBuilder();
            WriteValue(sb, value, 0);
            sb.AppendLine();
            return sb.ToString();
        }

        private static void SkipTrivia(string s, ref int pos)
        {
            while (pos < s.Length)
            {
                char c = s[pos];
                if (c == ' ' || c == '\t' || c == '\r' || c == '\n')
                {
                    pos++;
                    continue;
                }
                if (c == '/' && pos + 1 < s.Length)
                {
                    if (s[pos + 1] == '/')
                    {
                        pos += 2;
                        while (pos < s.Length && s[pos] != '\n') pos++;
                        continue;
                    }
                    if (s[pos + 1] == '*')
                    {
                        pos += 2;
                        while (pos + 1 < s.Length && !(s[pos] == '*' && s[pos + 1] == '/')) pos++;
                        pos = Math.Min(s.Length, pos + 2);
                        continue;
                    }
                }
                break;
            }
        }

        private static object ParseValue(string s, ref int pos)
        {
            SkipTrivia(s, ref pos);
            if (pos >= s.Length) throw new FormatException("Unexpected end of JSON.");
            char c = s[pos];
            if (c == '{') return ParseObject(s, ref pos);
            if (c == '[') return ParseArray(s, ref pos);
            if (c == '"') return ParseString(s, ref pos);
            if (c == 't' && MatchLiteral(s, ref pos, "true")) return true;
            if (c == 'f' && MatchLiteral(s, ref pos, "false")) return false;
            if (c == 'n' && MatchLiteral(s, ref pos, "null")) return null;
            if (c == '-' || (c >= '0' && c <= '9')) return ParseNumber(s, ref pos);
            throw new FormatException("Unexpected token '" + c + "' at position " + pos + ".");
        }

        private static bool MatchLiteral(string s, ref int pos, string literal)
        {
            if (pos + literal.Length > s.Length) return false;
            for (int i = 0; i < literal.Length; i++)
                if (s[pos + i] != literal[i]) return false;
            if (pos + literal.Length < s.Length && char.IsLetterOrDigit(s[pos + literal.Length]))
                return false;
            pos += literal.Length;
            return true;
        }

        private static JsonObject ParseObject(string s, ref int pos)
        {
            var obj = new JsonObject();
            pos++; // '{'
            while (true)
            {
                SkipTrivia(s, ref pos);
                if (pos >= s.Length) throw new FormatException("Unterminated JSON object.");
                if (s[pos] == '}') { pos++; return obj; }
                string key = ParseString(s, ref pos);
                SkipTrivia(s, ref pos);
                if (pos >= s.Length || s[pos] != ':') throw new FormatException("Expected ':' after key '" + key + "' at " + pos + ".");
                pos++;
                object val = ParseValue(s, ref pos);
                obj.Set(key, val);
                SkipTrivia(s, ref pos);
                if (pos < s.Length && s[pos] == ',')
                {
                    pos++;
                    SkipTrivia(s, ref pos);
                    if (pos < s.Length && s[pos] == '}') { pos++; return obj; }
                }
                else if (pos < s.Length && s[pos] == '}')
                {
                    pos++;
                    return obj;
                }
                else
                {
                    throw new FormatException("Expected ',' or '}' at position " + pos + ".");
                }
            }
        }

        private static List<object> ParseArray(string s, ref int pos)
        {
            var list = new List<object>();
            pos++; // '['
            while (true)
            {
                SkipTrivia(s, ref pos);
                if (pos >= s.Length) throw new FormatException("Unterminated JSON array.");
                if (s[pos] == ']') { pos++; return list; }
                list.Add(ParseValue(s, ref pos));
                SkipTrivia(s, ref pos);
                if (pos < s.Length && s[pos] == ',')
                {
                    pos++;
                    SkipTrivia(s, ref pos);
                    if (pos < s.Length && s[pos] == ']') { pos++; return list; }
                }
                else if (pos < s.Length && s[pos] == ']')
                {
                    pos++;
                    return list;
                }
                else
                {
                    throw new FormatException("Expected ',' or ']' at position " + pos + ".");
                }
            }
        }

        private static string ParseString(string s, ref int pos)
        {
            if (pos >= s.Length || s[pos] != '"') throw new FormatException("Expected '\"' at position " + pos + ".");
            pos++;
            var sb = new StringBuilder();
            while (pos < s.Length)
            {
                char c = s[pos++];
                if (c == '"') return sb.ToString();
                if (c == '\\')
                {
                    if (pos >= s.Length) throw new FormatException("Unterminated escape in string.");
                    char esc = s[pos++];
                    switch (esc)
                    {
                        case '"': sb.Append('"'); break;
                        case '\\': sb.Append('\\'); break;
                        case '/': sb.Append('/'); break;
                        case 'b': sb.Append('\b'); break;
                        case 'f': sb.Append('\f'); break;
                        case 'n': sb.Append('\n'); break;
                        case 'r': sb.Append('\r'); break;
                        case 't': sb.Append('\t'); break;
                        case 'u':
                            if (pos + 4 > s.Length) throw new FormatException("Incomplete unicode escape.");
                            string hex = s.Substring(pos, 4);
                            pos += 4;
                            sb.Append((char)int.Parse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                            break;
                        default:
                            sb.Append(esc);
                            break;
                    }
                }
                else
                {
                    sb.Append(c);
                }
            }
            throw new FormatException("Unterminated JSON string.");
        }

        private static object ParseNumber(string s, ref int pos)
        {
            int start = pos;
            if (s[pos] == '-') pos++;
            while (pos < s.Length && char.IsDigit(s[pos])) pos++;
            bool isFloat = false;
            if (pos < s.Length && s[pos] == '.')
            {
                isFloat = true;
                pos++;
                while (pos < s.Length && char.IsDigit(s[pos])) pos++;
            }
            if (pos < s.Length && (s[pos] == 'e' || s[pos] == 'E'))
            {
                isFloat = true;
                pos++;
                if (pos < s.Length && (s[pos] == '+' || s[pos] == '-')) pos++;
                while (pos < s.Length && char.IsDigit(s[pos])) pos++;
            }
            string raw = s.Substring(start, pos - start);
            if (!isFloat)
            {
                long l;
                if (long.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out l))
                    return l;
            }
            double d;
            if (double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out d))
                return d;
            throw new FormatException("Invalid JSON number '" + raw + "'.");
        }

        private static void WriteValue(StringBuilder sb, object value, int indent)
        {
            if (value == null) { sb.Append("null"); return; }
            if (value is bool) { sb.Append(((bool)value) ? "true" : "false"); return; }
            if (value is string) { WriteString(sb, (string)value); return; }
            if (value is int || value is long) { sb.Append(Convert.ToInt64(value, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture)); return; }
            if (value is float || value is double || value is decimal)
            {
                double d = Convert.ToDouble(value, CultureInfo.InvariantCulture);
                if (double.IsNaN(d) || double.IsInfinity(d)) { sb.Append("0"); return; }
                string formatted = d.ToString("G15", CultureInfo.InvariantCulture);
                if (formatted.IndexOf('.') < 0 && formatted.IndexOf('E') < 0 && formatted.IndexOf('e') < 0)
                    formatted += ".0";
                sb.Append(formatted);
                return;
            }
            var obj = value as JsonObject;
            if (obj != null)
            {
                if (obj.Count == 0) { sb.Append("{}"); return; }
                sb.Append('{').AppendLine();
                int i = 0;
                foreach (var kv in obj)
                {
                    AppendIndent(sb, indent + 1);
                    WriteString(sb, kv.Key);
                    sb.Append(": ");
                    WriteValue(sb, kv.Value, indent + 1);
                    if (++i < obj.Count) sb.Append(',');
                    sb.AppendLine();
                }
                AppendIndent(sb, indent);
                sb.Append('}');
                return;
            }
            var list = value as IList;
            if (list != null)
            {
                if (list.Count == 0) { sb.Append("[]"); return; }
                bool compact = list.Count <= 6 && AllSimpleScalars(list);
                sb.Append('[');
                if (!compact) sb.AppendLine();
                for (int i = 0; i < list.Count; i++)
                {
                    if (!compact) AppendIndent(sb, indent + 1);
                    WriteValue(sb, list[i], indent + 1);
                    if (i + 1 < list.Count) sb.Append(compact ? ", " : ",");
                    if (!compact) sb.AppendLine();
                }
                if (!compact) AppendIndent(sb, indent);
                sb.Append(']');
                return;
            }
            WriteString(sb, Convert.ToString(value, CultureInfo.InvariantCulture));
        }

        private static bool AllSimpleScalars(IList list)
        {
            for (int i = 0; i < list.Count; i++)
            {
                object v = list[i];
                if (v is JsonObject || v is IList) return false;
            }
            return true;
        }

        private static void AppendIndent(StringBuilder sb, int level)
        {
            for (int i = 0; i < level; i++) sb.Append("  ");
        }

        private static void WriteString(StringBuilder sb, string s)
        {
            sb.Append('"');
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < ' ')
                            sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        else
                            sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
        }
    }

    /// <summary>Comment-preserving INI parser and writer supporting [Section] and Key=Value.</summary>
    public static class MiniIni
    {
        public static Dictionary<string, string> Read(string content)
        {
            var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrEmpty(content)) return result;
            string section = "";
            string[] lines = content.Replace("\r\n", "\n").Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string trimmed = lines[i].Trim();
                if (trimmed.Length == 0 || trimmed[0] == ';' || trimmed[0] == '#') continue;
                if (trimmed[0] == '[' && trimmed[trimmed.Length - 1] == ']')
                {
                    section = trimmed.Substring(1, trimmed.Length - 2).Trim();
                    continue;
                }
                int eq = trimmed.IndexOf('=');
                if (eq <= 0) continue;
                string key = trimmed.Substring(0, eq).Trim();
                string val = trimmed.Substring(eq + 1).Trim();
                string fullKey = section.Length > 0 ? section + "." + key : key;
                result[fullKey] = val;
            }
            return result;
        }

        public static string Update(string content, IDictionary<string, string> updates)
        {
            string eol = (content != null && content.IndexOf("\r\n", StringComparison.Ordinal) >= 0) ? "\r\n" : "\n";
            var lines = string.IsNullOrEmpty(content)
                ? new List<string>()
                : new List<string>(content.Replace("\r\n", "\n").Split('\n'));
            if (lines.Count > 0 && lines[lines.Count - 1] == "")
                lines.RemoveAt(lines.Count - 1);

            var remaining = new Dictionary<string, string>(updates, StringComparer.OrdinalIgnoreCase);
            string section = "";
            for (int i = 0; i < lines.Count; i++)
            {
                string raw = lines[i];
                string trimmed = raw.Trim();
                if (trimmed.Length == 0 || trimmed[0] == ';' || trimmed[0] == '#') continue;
                if (trimmed[0] == '[' && trimmed[trimmed.Length - 1] == ']')
                {
                    section = trimmed.Substring(1, trimmed.Length - 2).Trim();
                    continue;
                }
                int eq = raw.IndexOf('=');
                if (eq <= 0) continue;
                string keyPart = raw.Substring(0, eq);
                string key = keyPart.Trim();
                string fullKey = section.Length > 0 ? section + "." + key : key;
                string newVal;
                if (remaining.TryGetValue(fullKey, out newVal))
                {
                    bool spaceAround = eq > 0 && keyPart[keyPart.Length - 1] == ' ';
                    lines[i] = keyPart + (spaceAround ? "= " : "=") + (newVal ?? "");
                    remaining.Remove(fullKey);
                }
            }

            if (remaining.Count > 0)
            {
                var bySection = new Dictionary<string, List<KeyValuePair<string, string>>>(StringComparer.OrdinalIgnoreCase);
                foreach (var kv in remaining)
                {
                    int dot = kv.Key.LastIndexOf('.');
                    string sec = dot > 0 ? kv.Key.Substring(0, dot) : "";
                    string k = dot > 0 ? kv.Key.Substring(dot + 1) : kv.Key;
                    List<KeyValuePair<string, string>> list;
                    if (!bySection.TryGetValue(sec, out list))
                    {
                        list = new List<KeyValuePair<string, string>>();
                        bySection[sec] = list;
                    }
                    list.Add(new KeyValuePair<string, string>(k, kv.Value));
                }
                foreach (var secKv in bySection)
                {
                    if (secKv.Key.Length > 0)
                        lines.Add("[" + secKv.Key + "]");
                    foreach (var kv in secKv.Value)
                        lines.Add(kv.Key + "=" + (kv.Value ?? ""));
                }
            }

            return string.Join(eol, lines.ToArray()) + eol;
        }
    }

    public static class ModOptionsDiscovery
    {
        private const int MaxAutoDepth = 3;
        private const int MaxAutoEntriesPerMod = 80;

        private static readonly HashSet<string> SkipModFolders = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".modtek", ".port", "ModTek", "ModOptions", "UCU Official Mods"
        };

        private static readonly string[] StandaloneJsonNames =
        {
            "settings.user.json",
            "settings.json",
            "Settings.json",
            "config.json",
            "options.json"
        };

        private static readonly HashSet<string> SkipIniNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "desktop.ini",
            "doorstop_config.ini"
        };

        public static List<ModOptionsManifest> ScanMods(string modsDir, string profilesDir = null, IEnumerable<string> runtimeIgnoredMods = null, Func<string, IEnumerable<string>> runtimeIgnoredKeys = null)
        {
            var results = new List<ModOptionsManifest>();
            if (string.IsNullOrEmpty(modsDir) || !Directory.Exists(modsDir))
                return results;

            var runtimeModSet = runtimeIgnoredMods != null
                ? new HashSet<string>(runtimeIgnoredMods, StringComparer.OrdinalIgnoreCase)
                : new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            var candidateDirs = new List<string>();
            string[] topDirs = Directory.GetDirectories(modsDir);
            Array.Sort(topDirs, StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < topDirs.Length; i++)
            {
                string name = Path.GetFileName(topDirs[i]);
                if (name.StartsWith(".", StringComparison.Ordinal) || SkipModFolders.Contains(name))
                    continue;
                candidateDirs.Add(topDirs[i]);
            }

            string officialDir = Path.Combine(modsDir, "UCU Official Mods");
            if (Directory.Exists(officialDir))
            {
                string[] offDirs = Directory.GetDirectories(officialDir);
                Array.Sort(offDirs, StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < offDirs.Length; i++)
                {
                    string name = Path.GetFileName(offDirs[i]);
                    if (name.StartsWith(".", StringComparison.Ordinal) || string.Equals(name, "ModOptions", StringComparison.OrdinalIgnoreCase))
                        continue;
                    candidateDirs.Add(offDirs[i]);
                }
            }

            var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < candidateDirs.Count; i++)
            {
                ModOptionsManifest manifest = InspectModFolder(candidateDirs[i], profilesDir, runtimeModSet, runtimeIgnoredKeys);
                if (manifest == null || manifest.IgnoreAll || manifest.Options.Count == 0)
                    continue;
                if (!seenIds.Add(manifest.ModId))
                    continue;
                ModOptionsStore.LoadValues(manifest);
                results.Add(manifest);
            }

            results.Sort((a, b) => string.Compare(a.ModName, b.ModName, StringComparison.OrdinalIgnoreCase));
            return results;
        }

        public static ModOptionsManifest InspectModFolder(string modFolder, string profilesDir = null, HashSet<string> runtimeIgnoredMods = null, Func<string, IEnumerable<string>> runtimeIgnoredKeys = null)
        {
            if (string.IsNullOrEmpty(modFolder) || !Directory.Exists(modFolder))
                return null;

            string folderName = Path.GetFileName(modFolder);
            string modJsonPath = Path.Combine(modFolder, "mod.json");
            JsonObject modJson = TryParseJsonFile(modJsonPath);

            string modId = modJson != null ? (modJson.GetString("Name") ?? folderName) : folderName;
            if (string.Equals(modId, "ModOptions", StringComparison.OrdinalIgnoreCase))
                return null;
            if (runtimeIgnoredMods != null && runtimeIgnoredMods.Contains(modId))
                return null;

            string modOptionsPath = Path.Combine(modFolder, "modoptions.json");
            JsonObject authorFile = TryParseJsonFile(modOptionsPath);
            JsonObject inlineAuthor = modJson != null ? modJson.GetObject("ModOptions") : null;

            var manifest = new ModOptionsManifest
            {
                ModId = modId,
                ModName = modId,
                Description = modJson != null ? modJson.GetString("Description") : null,
                ModFolder = modFolder
            };

            // Merge author overrides (modoptions.json + mod.json["ModOptions"])
            if ((authorFile != null && authorFile.GetBool("ignoreAll")) ||
                (inlineAuthor != null && inlineAuthor.GetBool("ignoreAll")))
            {
                manifest.IgnoreAll = true;
                return manifest;
            }

            CollectIgnoreKeys(authorFile, manifest.IgnoreKeys);
            CollectIgnoreKeys(inlineAuthor, manifest.IgnoreKeys);
            if (runtimeIgnoredKeys != null)
            {
                IEnumerable<string> extra = runtimeIgnoredKeys(modId);
                if (extra != null)
                {
                    foreach (string k in extra)
                        if (!string.IsNullOrWhiteSpace(k)) manifest.IgnoreKeys.Add(k.Trim());
                }
            }

            // Determine author-specified file/name/description overrides
            ApplyMetaOverride(manifest, inlineAuthor);
            ApplyMetaOverride(manifest, authorFile);

            // Check profile file if present
            JsonObject profileObj = null;
            if (!string.IsNullOrEmpty(profilesDir) && Directory.Exists(profilesDir))
            {
                string profilePath = Path.Combine(profilesDir, SanitizeFileName(modId) + ".json");
                if (File.Exists(profilePath))
                    profileObj = TryParseJsonFile(profilePath);
            }

            List<object> authorOptions = (authorFile != null ? authorFile.GetArray("options") : null)
                ?? (inlineAuthor != null ? inlineAuthor.GetArray("options") : null);

            if (authorOptions != null && authorOptions.Count > 0)
            {
                if (string.IsNullOrEmpty(manifest.SettingsFile))
                    InferSettingsTarget(manifest, modJson);
                if (string.IsNullOrEmpty(manifest.SettingsFile))
                    return null;
                manifest.SourceKind = "author";
                BuildOptionsFromDescriptorArray(manifest, authorOptions);
                return manifest;
            }

            if (profileObj != null)
            {
                if (profileObj.GetBool("ignoreAll"))
                {
                    manifest.IgnoreAll = true;
                    return manifest;
                }
                CollectIgnoreKeys(profileObj, manifest.IgnoreKeys);
                if (string.IsNullOrEmpty(manifest.SettingsFile))
                    ApplyMetaOverride(manifest, profileObj);
                if (string.IsNullOrEmpty(manifest.SettingsFile))
                    InferSettingsTarget(manifest, modJson);
                List<object> profOptions = profileObj.GetArray("options");
                if (profOptions != null && profOptions.Count > 0 && !string.IsNullOrEmpty(manifest.SettingsFile))
                {
                    manifest.SourceKind = "profile";
                    BuildOptionsFromDescriptorArray(manifest, profOptions);
                    return manifest;
                }
            }

            if (string.IsNullOrEmpty(manifest.SettingsFile))
                InferSettingsTarget(manifest, modJson);
            if (string.IsNullOrEmpty(manifest.SettingsFile))
                return null;

            manifest.SourceKind = "auto";
            AutoDiscoverOptions(manifest, modJson);
            return manifest;
        }

        private static void ApplyMetaOverride(ModOptionsManifest manifest, JsonObject obj)
        {
            if (obj == null) return;
            string name = obj.GetString("name") ?? obj.GetString("displayName");
            if (!string.IsNullOrWhiteSpace(name)) manifest.ModName = name;
            string desc = obj.GetString("description");
            if (!string.IsNullOrWhiteSpace(desc)) manifest.Description = desc;
            string sf = obj.GetString("settingsFile");
            if (!string.IsNullOrWhiteSpace(sf)) manifest.SettingsFile = sf;
            string fmt = obj.GetString("settingsFormat");
            if (!string.IsNullOrWhiteSpace(fmt)) manifest.SettingsFormat = fmt.ToLowerInvariant();
            object rootPath;
            if (obj.TryGetValue("jsonRootPath", out rootPath) && rootPath != null)
                manifest.JsonRootPath = Convert.ToString(rootPath, CultureInfo.InvariantCulture);
        }

        private static void CollectIgnoreKeys(JsonObject obj, HashSet<string> target)
        {
            if (obj == null) return;
            List<object> arr = obj.GetArray("ignore");
            if (arr == null) return;
            for (int i = 0; i < arr.Count; i++)
            {
                string s = arr[i] as string;
                if (!string.IsNullOrWhiteSpace(s))
                    target.Add(s.Trim());
            }
        }

        private static void InferSettingsTarget(ModOptionsManifest manifest, JsonObject modJson)
        {
            // 1. Standalone settings JSON (prefer settings.user.json / settings.json / Settings.json / <ModId>Settings.json)
            for (int i = 0; i < StandaloneJsonNames.Length; i++)
            {
                string candidate = Path.Combine(manifest.ModFolder, StandaloneJsonNames[i]);
                if (File.Exists(candidate))
                {
                    manifest.SettingsFile = StandaloneJsonNames[i];
                    manifest.SettingsFormat = "json";
                    manifest.JsonRootPath = manifest.JsonRootPath ?? "";
                    return;
                }
            }

            string[] jsonFiles = Directory.GetFiles(manifest.ModFolder, "*Settings.json");
            Array.Sort(jsonFiles, StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < jsonFiles.Length; i++)
            {
                string fileName = Path.GetFileName(jsonFiles[i]);
                if (fileName.EndsWith(".help.json", StringComparison.OrdinalIgnoreCase) ||
                    fileName.EndsWith(".last.json", StringComparison.OrdinalIgnoreCase))
                    continue;
                manifest.SettingsFile = fileName;
                manifest.SettingsFormat = "json";
                manifest.JsonRootPath = manifest.JsonRootPath ?? "";
                return;
            }

            // 2. mod.json -> "Settings"
            if (modJson != null)
            {
                JsonObject settingsObj = modJson.GetObject("Settings");
                if (settingsObj != null && settingsObj.Count > 0)
                {
                    manifest.SettingsFile = "mod.json";
                    manifest.SettingsFormat = "mod.json";
                    manifest.JsonRootPath = "Settings";
                    return;
                }
            }

            // 3. Top-level INI files
            string[] iniFiles = Directory.GetFiles(manifest.ModFolder, "*.ini");
            Array.Sort(iniFiles, StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < iniFiles.Length; i++)
            {
                string fileName = Path.GetFileName(iniFiles[i]);
                if (SkipIniNames.Contains(fileName))
                    continue;
                manifest.SettingsFile = fileName;
                manifest.SettingsFormat = "ini";
                return;
            }
        }

        private static void BuildOptionsFromDescriptorArray(ModOptionsManifest manifest, List<object> arr)
        {
            for (int i = 0; i < arr.Count; i++)
            {
                var d = arr[i] as JsonObject;
                if (d == null) continue;
                string key = d.GetString("key");
                if (string.IsNullOrWhiteSpace(key) || IsKeyIgnored(key, manifest.IgnoreKeys))
                    continue;

                OptionType type = ParseOptionType(d.GetString("type"));
                ApplyMode applyMode = ParseApplyMode(d.GetString("applyMode"));
                string[] choices = null;
                List<object> choicesList = d.GetArray("choices");
                if (choicesList != null && choicesList.Count > 0)
                {
                    choices = choicesList.Where(c => c != null).Select(c => Convert.ToString(c, CultureInfo.InvariantCulture)).ToArray();
                    type = OptionType.Enum;
                }

                object defVal;
                d.TryGetValue("default", out defVal);

                manifest.Options.Add(new OptionDescriptor
                {
                    Key = key,
                    Label = d.GetString("label") ?? HumanizeKey(key),
                    Tooltip = d.GetString("tooltip"),
                    Section = d.GetString("section") ?? SectionFromKey(key),
                    Type = type,
                    DefaultValue = defVal,
                    Value = defVal,
                    Min = d.GetNullableDouble("min"),
                    Max = d.GetNullableDouble("max"),
                    Step = d.GetNullableDouble("step"),
                    Choices = choices,
                    ApplyMode = applyMode,
                    ReflectType = d.GetString("reflectType"),
                    ReflectMember = d.GetString("reflectMember")
                });
            }
        }

        private static void AutoDiscoverOptions(ModOptionsManifest manifest, JsonObject modJson)
        {
            string fullPath = manifest.SettingsFullPath;
            if (string.IsNullOrEmpty(fullPath) || !File.Exists(fullPath))
                return;

            if (string.Equals(manifest.SettingsFormat, "ini", StringComparison.OrdinalIgnoreCase))
            {
                string content = ReadAllTextUtf8(fullPath);
                Dictionary<string, string> ini = MiniIni.Read(content);
                foreach (var kv in ini)
                {
                    if (manifest.Options.Count >= MaxAutoEntriesPerMod) break;
                    if (IsKeyIgnored(kv.Key, manifest.IgnoreKeys)) continue;
                    OptionType t;
                    object val = InferScalarFromIniString(kv.Value, out t);
                    manifest.Options.Add(new OptionDescriptor
                    {
                        Key = kv.Key,
                        Label = HumanizeKey(kv.Key),
                        Section = SectionFromKey(kv.Key),
                        Type = t,
                        DefaultValue = val,
                        Value = val,
                        ApplyMode = ApplyMode.Restart
                    });
                }
                return;
            }

            JsonObject root = string.Equals(manifest.SettingsFormat, "mod.json", StringComparison.OrdinalIgnoreCase) && modJson != null
                ? modJson
                : TryParseJsonFile(fullPath);
            if (root == null) return;

            JsonObject target = string.IsNullOrEmpty(manifest.JsonRootPath)
                ? root
                : ResolveJsonPath(root, manifest.JsonRootPath);
            if (target == null) return;

            WalkJsonOptions(target, "", 0, manifest);
        }

        private static void WalkJsonOptions(JsonObject obj, string prefix, int depth, ModOptionsManifest manifest)
        {
            if (obj == null || depth > MaxAutoDepth || obj.Count > MaxAutoEntriesPerMod)
                return;

            foreach (var kv in obj)
            {
                if (manifest.Options.Count >= MaxAutoEntriesPerMod)
                    return;

                string fullKey = string.IsNullOrEmpty(prefix) ? kv.Key : prefix + "." + kv.Key;
                if (IsKeyIgnored(fullKey, manifest.IgnoreKeys))
                    continue;

                object val = kv.Value;
                if (val == null)
                    continue;

                var nested = val as JsonObject;
                if (nested != null)
                {
                    if (depth + 1 <= MaxAutoDepth && nested.Count > 0 && nested.Count <= 40)
                        WalkJsonOptions(nested, fullKey, depth + 1, manifest);
                    continue;
                }

                if (val is IList)
                    continue;

                OptionType t;
                if (val is bool) t = OptionType.Bool;
                else if (val is int || val is long) t = OptionType.Int;
                else if (val is float || val is double || val is decimal) t = OptionType.Float;
                else t = OptionType.String;

                manifest.Options.Add(new OptionDescriptor
                {
                    Key = fullKey,
                    Label = HumanizeKey(kv.Key),
                    Section = string.IsNullOrEmpty(prefix) ? "General" : prefix,
                    Type = t,
                    DefaultValue = val,
                    Value = val,
                    ApplyMode = ApplyMode.Restart
                });
            }
        }

        public static bool IsKeyIgnored(string key, HashSet<string> ignoreKeys)
        {
            if (string.IsNullOrEmpty(key) || ignoreKeys == null || ignoreKeys.Count == 0)
                return false;
            if (ignoreKeys.Contains(key))
                return true;
            foreach (string pattern in ignoreKeys)
            {
                if (pattern.EndsWith(".*", StringComparison.Ordinal))
                {
                    string prefix = pattern.Substring(0, pattern.Length - 1); // keep trailing '.'
                    if (key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(key, pattern.Substring(0, pattern.Length - 2), StringComparison.OrdinalIgnoreCase))
                        return true;
                }
            }
            return false;
        }

        private static object InferScalarFromIniString(string raw, out OptionType type)
        {
            if (string.Equals(raw, "true", StringComparison.OrdinalIgnoreCase)) { type = OptionType.Bool; return true; }
            if (string.Equals(raw, "false", StringComparison.OrdinalIgnoreCase)) { type = OptionType.Bool; return false; }
            long l;
            if (long.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out l)) { type = OptionType.Int; return l; }
            double d;
            if (double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out d)) { type = OptionType.Float; return d; }
            type = OptionType.String;
            return raw ?? "";
        }

        private static OptionType ParseOptionType(string raw)
        {
            if (string.Equals(raw, "bool", StringComparison.OrdinalIgnoreCase)) return OptionType.Bool;
            if (string.Equals(raw, "int", StringComparison.OrdinalIgnoreCase)) return OptionType.Int;
            if (string.Equals(raw, "float", StringComparison.OrdinalIgnoreCase)) return OptionType.Float;
            if (string.Equals(raw, "enum", StringComparison.OrdinalIgnoreCase)) return OptionType.Enum;
            return OptionType.String;
        }

        private static ApplyMode ParseApplyMode(string raw)
        {
            if (string.Equals(raw, "live", StringComparison.OrdinalIgnoreCase)) return ApplyMode.Live;
            if (string.Equals(raw, "nextLoad", StringComparison.OrdinalIgnoreCase)) return ApplyMode.NextLoad;
            return ApplyMode.Restart;
        }

        private static string SectionFromKey(string key)
        {
            if (string.IsNullOrEmpty(key)) return "General";
            int dot = key.LastIndexOf('.');
            return dot > 0 ? key.Substring(0, dot) : "General";
        }

        private static string HumanizeKey(string key)
        {
            if (string.IsNullOrEmpty(key)) return "";
            int dot = key.LastIndexOf('.');
            string leaf = dot >= 0 ? key.Substring(dot + 1) : key;
            var sb = new StringBuilder(leaf.Length + 8);
            for (int i = 0; i < leaf.Length; i++)
            {
                char c = leaf[i];
                if (c == '_' || c == '-')
                {
                    if (sb.Length > 0 && sb[sb.Length - 1] != ' ') sb.Append(' ');
                    continue;
                }
                if (i == 0)
                {
                    sb.Append(char.ToUpperInvariant(c));
                    continue;
                }
                char prev = leaf[i - 1];
                if (char.IsUpper(c) && (char.IsLower(prev) || (i + 1 < leaf.Length && char.IsLower(leaf[i + 1]) && char.IsUpper(prev))))
                    sb.Append(' ');
                sb.Append(c);
            }
            return sb.ToString();
        }

        private static string SanitizeFileName(string name)
        {
            if (string.IsNullOrEmpty(name)) return "mod";
            char[] invalid = Path.GetInvalidFileNameChars();
            var sb = new StringBuilder(name.Length);
            for (int i = 0; i < name.Length; i++)
            {
                char c = name[i];
                bool bad = false;
                for (int j = 0; j < invalid.Length; j++)
                    if (c == invalid[j]) { bad = true; break; }
                sb.Append(bad ? '_' : c);
            }
            return sb.ToString();
        }

        internal static JsonObject TryParseJsonFile(string path)
        {
            try
            {
                if (!File.Exists(path)) return null;
                string text = ReadAllTextUtf8(path);
                return MiniJson.Parse(text) as JsonObject;
            }
            catch
            {
                return null;
            }
        }

        internal static JsonObject ResolveJsonPath(JsonObject root, string dottedPath)
        {
            if (root == null || string.IsNullOrEmpty(dottedPath)) return root;
            string[] parts = dottedPath.Split(new[] { '.' }, StringSplitOptions.RemoveEmptyEntries);
            JsonObject cur = root;
            for (int i = 0; i < parts.Length; i++)
            {
                cur = cur.GetObject(parts[i]);
                if (cur == null) return null;
            }
            return cur;
        }

        internal static string ReadAllTextUtf8(string path)
        {
            return File.ReadAllText(path, Encoding.UTF8);
        }
    }

    public static class ModOptionsStore
    {
        public static void LoadValues(ModOptionsManifest manifest)
        {
            if (manifest == null) return;
            string fullPath = manifest.SettingsFullPath;
            if (string.IsNullOrEmpty(fullPath) || !File.Exists(fullPath)) return;

            if (string.Equals(manifest.SettingsFormat, "ini", StringComparison.OrdinalIgnoreCase))
            {
                Dictionary<string, string> ini = MiniIni.Read(ModOptionsDiscovery.ReadAllTextUtf8(fullPath));
                for (int i = 0; i < manifest.Options.Count; i++)
                {
                    OptionDescriptor opt = manifest.Options[i];
                    string raw;
                    if (ini.TryGetValue(opt.Key, out raw))
                        opt.Value = CoerceValue(raw, opt.Type, opt.DefaultValue);
                }
                return;
            }

            JsonObject root = ModOptionsDiscovery.TryParseJsonFile(fullPath);
            if (root == null) return;
            JsonObject target = string.IsNullOrEmpty(manifest.JsonRootPath)
                ? root
                : ModOptionsDiscovery.ResolveJsonPath(root, manifest.JsonRootPath);
            if (target == null) return;

            for (int i = 0; i < manifest.Options.Count; i++)
            {
                OptionDescriptor opt = manifest.Options[i];
                object raw;
                if (TryGetNested(target, opt.Key, out raw))
                    opt.Value = CoerceValue(raw, opt.Type, opt.DefaultValue);
            }
        }

        public static void SaveValues(ModOptionsManifest manifest, IDictionary<string, object> changes)
        {
            if (manifest == null) throw new ArgumentNullException("manifest");
            if (changes == null || changes.Count == 0) return;
            string fullPath = manifest.SettingsFullPath;
            if (string.IsNullOrEmpty(fullPath))
                throw new InvalidOperationException("No target settings file for " + manifest.ModName + ".");

            if (string.Equals(manifest.SettingsFormat, "ini", StringComparison.OrdinalIgnoreCase))
            {
                string existing = File.Exists(fullPath) ? ModOptionsDiscovery.ReadAllTextUtf8(fullPath) : "";
                var strUpdates = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var kv in changes)
                    strUpdates[kv.Key] = FormatIniValue(kv.Value);
                string updated = MiniIni.Update(existing, strUpdates);
                WriteAtomicUtf8(fullPath, updated);
            }
            else
            {
                JsonObject root = File.Exists(fullPath) ? (ModOptionsDiscovery.TryParseJsonFile(fullPath) ?? new JsonObject()) : new JsonObject();
                JsonObject target = root;
                if (!string.IsNullOrEmpty(manifest.JsonRootPath))
                    target = EnsureJsonPath(root, manifest.JsonRootPath);
                foreach (var kv in changes)
                    SetNested(target, kv.Key, kv.Value);
                WriteAtomicUtf8(fullPath, MiniJson.Serialize(root));
            }

            for (int i = 0; i < manifest.Options.Count; i++)
            {
                OptionDescriptor opt = manifest.Options[i];
                object newVal;
                if (changes.TryGetValue(opt.Key, out newVal))
                    opt.Value = CoerceValue(newVal, opt.Type, opt.DefaultValue);
            }
        }

        public static object CoerceValue(object raw, OptionType type, object fallback)
        {
            if (raw == null) return fallback;
            switch (type)
            {
                case OptionType.Bool:
                    if (raw is bool) return (bool)raw;
                    bool b;
                    if (bool.TryParse(Convert.ToString(raw, CultureInfo.InvariantCulture), out b)) return b;
                    return fallback is bool ? fallback : false;
                case OptionType.Int:
                    if (raw is long) return (long)raw;
                    if (raw is int) return (long)(int)raw;
                    long l;
                    if (long.TryParse(Convert.ToString(raw, CultureInfo.InvariantCulture), NumberStyles.Integer, CultureInfo.InvariantCulture, out l)) return l;
                    double ld;
                    if (double.TryParse(Convert.ToString(raw, CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out ld)) return (long)Math.Round(ld);
                    return fallback is long || fallback is int ? Convert.ToInt64(fallback, CultureInfo.InvariantCulture) : 0L;
                case OptionType.Float:
                    if (raw is double) return (double)raw;
                    if (raw is float) return (double)(float)raw;
                    if (raw is long) return (double)(long)raw;
                    if (raw is int) return (double)(int)raw;
                    double d;
                    if (double.TryParse(Convert.ToString(raw, CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out d)) return d;
                    return fallback != null ? Convert.ToDouble(fallback, CultureInfo.InvariantCulture) : 0.0;
                case OptionType.Enum:
                case OptionType.String:
                default:
                    return Convert.ToString(raw, CultureInfo.InvariantCulture) ?? "";
            }
        }

        private static string FormatIniValue(object value)
        {
            if (value == null) return "";
            if (value is bool) return ((bool)value) ? "true" : "false";
            return Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
        }

        private static bool TryGetNested(JsonObject root, string dottedKey, out object value)
        {
            string[] parts = dottedKey.Split('.');
            JsonObject cur = root;
            for (int i = 0; i < parts.Length - 1; i++)
            {
                cur = cur.GetObject(parts[i]);
                if (cur == null) { value = null; return false; }
            }
            return cur.TryGetValue(parts[parts.Length - 1], out value);
        }

        private static void SetNested(JsonObject root, string dottedKey, object value)
        {
            string[] parts = dottedKey.Split('.');
            JsonObject cur = root;
            for (int i = 0; i < parts.Length - 1; i++)
            {
                JsonObject next = cur.GetObject(parts[i]);
                if (next == null)
                {
                    next = new JsonObject();
                    cur.Set(parts[i], next);
                }
                cur = next;
            }
            cur.Set(parts[parts.Length - 1], value);
        }

        private static JsonObject EnsureJsonPath(JsonObject root, string dottedPath)
        {
            string[] parts = dottedPath.Split(new[] { '.' }, StringSplitOptions.RemoveEmptyEntries);
            JsonObject cur = root;
            for (int i = 0; i < parts.Length; i++)
            {
                JsonObject next = cur.GetObject(parts[i]);
                if (next == null)
                {
                    next = new JsonObject();
                    cur.Set(parts[i], next);
                }
                cur = next;
            }
            return cur;
        }

        private static void WriteAtomicUtf8(string path, string content)
        {
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);
            string tmp = path + ".tmp." + Guid.NewGuid().ToString("N");
            File.WriteAllText(tmp, content, new UTF8Encoding(false));
            if (File.Exists(path))
            {
                try
                {
                    File.Replace(tmp, path, null);
                    return;
                }
                catch
                {
                    File.Delete(path);
                }
            }
            File.Move(tmp, path);
        }
    }
}
