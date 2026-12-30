using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using Newtonsoft.Json.Linq;

namespace WeaponBuildBridge
{
    /// <summary>One flat preset item, the same shape the game saves in a preset.</summary>
    internal sealed class FlatEntry
    {
        public string Id;
        public string TemplateId;
        public string ParentId;   // null for the root
        public string SlotId;     // null for the root
        public JToken Location;   // may be null
        public JToken Upd;        // may be null (game defaults)
    }

    internal sealed class PresetData
    {
        public string Name = "";
        public string RootId;
        public readonly List<FlatEntry> Items = new List<FlatEntry>();
    }

    /// <summary>
    /// The game's preset name rule. The build editor's name field is a
    /// ValidationInputField with EValidationType.BuildName, which allows
    /// Latin letters, digits, spaces, hyphens and underscores, with no
    /// leading or trailing space (BuildName = Numbers | Latin | Space |
    /// Hyphen | Underscore | NotStartWithSpace | NotEndWithSpace). Korean
    /// and other characters cannot be typed into the field at all, and a
    /// name carrying them is rejected or stripped by its validation. The
    /// web app applies the same rule, so names agree on both sides. The
    /// server does not validate the name; the client field is the gate.
    /// </summary>
    internal static class PresetNameRules
    {
        // Length cap shared with the web app, confirmed by typing in the
        // game: 30 characters fit. The mod also reads the live field's
        // limits on import and truncates to them if they are stricter.
        public const int MaxLength = 30;

        /// <summary>Drops every character the game field would not accept.</summary>
        public static string Sanitize(string name)
        {
            if (string.IsNullOrEmpty(name))
                return "";
            var builder = new StringBuilder(name.Length);
            foreach (var ch in name)
            {
                if (ch >= 'a' && ch <= 'z' || ch >= 'A' && ch <= 'Z' ||
                    ch >= '0' && ch <= '9' || ch == ' ' || ch == '-' || ch == '_')
                    builder.Append(ch);
            }
            return Truncate(builder.ToString().Trim(' '), MaxLength);
        }

        /// <summary>Cuts a name to a length limit, dropping a trailing space the cut may leave.</summary>
        public static string Truncate(string name, int maxLength)
        {
            if (string.IsNullOrEmpty(name) || maxLength <= 0 || name.Length <= maxLength)
                return name ?? "";
            return name.Substring(0, maxLength).TrimEnd(' ');
        }
    }

    /// <summary>
    /// The clipboard holds several presets but a single import was asked
    /// for. Distinct from a format error so the caller can point the
    /// player at Import all instead of reporting a generic failure.
    /// </summary>
    internal sealed class MultiplePresetsException : FormatException
    {
        public int Count { get; }

        public MultiplePresetsException(int count)
            : base($"The clipboard holds {count} presets, not one.")
        {
            Count = count;
        }
    }

    /// <summary>
    /// Reads what the web app exports: a short code (WBB1. + base64url(gzip(JSON)))
    /// or a full preset JSON ({ Root, Items, Id, Name }).
    /// The short code payload is [name, node]; a node is
    /// [templateId, children?, ammo?, upd?] where children are [slotId, node]
    /// pairs and ammo is [templateId, count]. Ids are not in the code and are
    /// made here, the same way the web app makes them on export.
    /// </summary>
    internal static class PresetDataReader
    {
        public static PresetData Parse(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                throw new FormatException("The clipboard is empty.");

            var trimmed = text.Trim();
            if (trimmed.StartsWith("WBB", StringComparison.OrdinalIgnoreCase))
            {
                // One code may wrap across lines, so count code headers,
                // not lines: export-all puts one WBB1. header per preset.
                var count = CountOccurrences(trimmed, "WBB1.");
                if (count > 1)
                    throw new MultiplePresetsException(count);
                return ParseShortCode(trimmed);
            }
            if (trimmed.StartsWith("[", StringComparison.Ordinal))
            {
                var array = JArray.Parse(trimmed);
                if (array.Count > 1)
                    throw new MultiplePresetsException(array.Count);
                if (array.Count == 1)
                    return ParseFullJson(
                        array[0].ToString(Newtonsoft.Json.Formatting.None));
                throw new FormatException(
                    "The clipboard holds neither a WBB1. code nor a preset JSON.");
            }
            if (trimmed.StartsWith("{", StringComparison.Ordinal))
            {
                var chunks = SplitJsonObjects(trimmed);
                if (chunks.Count > 1)
                    throw new MultiplePresetsException(chunks.Count);
                return ParseFullJson(chunks[0]);
            }
            throw new FormatException("The clipboard holds neither a WBB1. code nor a preset JSON.");
        }

        private static int CountOccurrences(string text, string needle)
        {
            var count = 0;
            var index = 0;
            while ((index = text.IndexOf(
                       needle, index, StringComparison.OrdinalIgnoreCase)) >= 0)
            {
                count++;
                index += needle.Length;
            }
            return count;
        }

        /// <summary>
        /// Reads every preset in the clipboard: short codes one per line
        /// (the web app's export-all shape), a JSON array of presets, or
        /// several preset JSON objects back to back. A single code or
        /// JSON reads as a one-preset list.
        /// </summary>
        public static List<PresetData> ParseMany(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                throw new FormatException("The clipboard is empty.");

            var trimmed = text.Trim();
            var presets = new List<PresetData>();
            if (trimmed.StartsWith("WBB", StringComparison.OrdinalIgnoreCase))
            {
                foreach (var line in trimmed.Split('\n'))
                {
                    var code = line.Trim();
                    if (code.Length == 0)
                        continue;
                    presets.Add(ParseShortCode(code));
                }
            }
            else if (trimmed.StartsWith("[", StringComparison.Ordinal))
            {
                foreach (var item in JArray.Parse(trimmed))
                    presets.Add(ParseFullJson(item.ToString(Newtonsoft.Json.Formatting.None)));
            }
            else if (trimmed.StartsWith("{", StringComparison.Ordinal))
            {
                foreach (var chunk in SplitJsonObjects(trimmed))
                    presets.Add(ParseFullJson(chunk));
            }
            if (presets.Count == 0)
                throw new FormatException(
                    "The clipboard holds no WBB1. codes or preset JSON.");
            return presets;
        }

        /// <summary>Splits back-to-back JSON objects by brace depth, string-aware.</summary>
        private static List<string> SplitJsonObjects(string text)
        {
            var chunks = new List<string>();
            var depth = 0;
            var start = -1;
            var inString = false;
            var escaped = false;
            for (var i = 0; i < text.Length; i++)
            {
                var ch = text[i];
                if (inString)
                {
                    if (escaped) escaped = false;
                    else if (ch == '\\') escaped = true;
                    else if (ch == '"') inString = false;
                    continue;
                }
                if (ch == '"') inString = true;
                else if (ch == '{')
                {
                    if (depth == 0) start = i;
                    depth++;
                }
                else if (ch == '}' && --depth == 0 && start >= 0)
                {
                    chunks.Add(text.Substring(start, i - start + 1));
                    start = -1;
                }
            }
            if (chunks.Count == 0)
                throw new FormatException("The clipboard JSON is incomplete.");
            return chunks;
        }

        private static PresetData ParseShortCode(string text)
        {
            var compact = RemoveWhitespace(text);
            var dot = compact.IndexOf('.');
            if (dot < 0 || !compact.Substring(0, dot).Equals("WBB1", StringComparison.OrdinalIgnoreCase))
                throw new FormatException("Unsupported short code version. Only WBB1. codes are understood.");

            var bytes = Base64UrlDecode(compact.Substring(dot + 1));
            string payloadText;
            using (var input = new MemoryStream(bytes))
            using (var gzip = new GZipStream(input, CompressionMode.Decompress))
            using (var output = new MemoryStream())
            {
                var buffer = new byte[8192];
                int read;
                while ((read = gzip.Read(buffer, 0, buffer.Length)) > 0)
                {
                    output.Write(buffer, 0, read);
                    if (output.Length > 2_000_000)
                        throw new FormatException("The short code expands to something far too large.");
                }
                payloadText = Encoding.UTF8.GetString(output.ToArray());
            }

            var payload = JArray.Parse(payloadText);
            if (payload.Count != 2 || payload[0].Type != JTokenType.String)
                throw new FormatException("The short code's contents are invalid.");

            var preset = new PresetData { Name = (string)payload[0] ?? "" };
            var ids = new IdGenerator();
            var count = 0;
            preset.RootId = ReadNode(payload[1], null, null, preset, ids, 0, ref count);
            return preset;
        }

        private static string ReadNode(JToken data, string parentId, string slotId,
            PresetData preset, IdGenerator ids, int depth, ref int count)
        {
            if (depth > 64 || ++count > 5000 || data is not JArray node ||
                node.Count < 1 || node.Count > 4 ||
                node[0].Type != JTokenType.String || string.IsNullOrEmpty((string)node[0]))
                throw new FormatException("The short code's contents are invalid.");

            var entry = new FlatEntry
            {
                Id = ids.Next(),
                TemplateId = (string)node[0],
                ParentId = parentId,
                SlotId = slotId,
            };
            if (node.Count > 3 && node[3].Type != JTokenType.Null)
                entry.Upd = node[3].DeepClone();
            preset.Items.Add(entry);

            if (node.Count > 1)
            {
                if (node[1] is not JArray children)
                    throw new FormatException("The short code's contents are invalid.");
                foreach (var child in children)
                {
                    if (child is not JArray pair || pair.Count != 2 ||
                        (pair[0].Type != JTokenType.String && pair[0].Type != JTokenType.Null))
                        throw new FormatException("The short code's contents are invalid.");
                    var childSlot = pair[0].Type == JTokenType.Null ? null : (string)pair[0];
                    if (string.IsNullOrEmpty(childSlot))
                        continue; // a part without a slot cannot be placed; skip it like an unknown slot
                    ReadNode(pair[1], entry.Id, childSlot, preset, ids, depth + 1, ref count);
                }
            }

            if (node.Count > 2 && node[2].Type != JTokenType.Null)
            {
                if (node[2] is not JArray ammo || ammo.Count != 2 ||
                    ammo[0].Type != JTokenType.String || string.IsNullOrEmpty((string)ammo[0]))
                    throw new FormatException("The short code's contents are invalid.");
                var rounds = ammo[1].Value<double>();
                if (rounds > 0)
                {
                    preset.Items.Add(new FlatEntry
                    {
                        Id = ids.Next(),
                        TemplateId = (string)ammo[0],
                        ParentId = entry.Id,
                        SlotId = "cartridges",
                        Location = 0,
                        Upd = new JObject { ["StackObjectsCount"] = (int)Math.Round(rounds) },
                    });
                }
            }

            return entry.Id;
        }

        private static PresetData ParseFullJson(string text)
        {
            var data = JObject.Parse(text);
            if (data["Items"] is not JArray items || items.Count == 0)
                throw new FormatException("Couldn't find a preset format in the clipboard JSON.");

            var preset = new PresetData { Name = (string)data["Name"] ?? "" };
            foreach (var item in items)
            {
                if (item is not JObject obj)
                    throw new FormatException("Couldn't find a preset format in the clipboard JSON.");
                // Some external presets write slotid with a small d; read either spelling.
                preset.Items.Add(new FlatEntry
                {
                    Id = (string)Field(obj, "_id"),
                    TemplateId = (string)Field(obj, "_tpl"),
                    ParentId = (string)Field(obj, "parentId"),
                    SlotId = (string)Field(obj, "slotId"),
                    Location = Field(obj, "location")?.DeepClone(),
                    Upd = Field(obj, "upd")?.DeepClone(),
                });
            }

            preset.RootId = (string)data["Root"] ?? preset.Items[0].Id;
            foreach (var entry in preset.Items)
            {
                if (string.IsNullOrEmpty(entry.Id) || string.IsNullOrEmpty(entry.TemplateId))
                    throw new FormatException("A preset item is missing its id or template.");
                if (entry.Id == preset.RootId)
                {
                    entry.ParentId = null;
                    entry.SlotId = null;
                }
            }
            return preset;
        }

        private static JToken Field(JObject obj, string name)
        {
            if (obj.TryGetValue(name, out var value))
                return value;
            foreach (var property in obj.Properties())
            {
                if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
                    return property.Value;
            }
            return null;
        }

        private static string RemoveWhitespace(string text)
        {
            var builder = new StringBuilder(text.Length);
            foreach (var ch in text)
            {
                if (!char.IsWhiteSpace(ch))
                    builder.Append(ch);
            }
            return builder.ToString();
        }

        private static byte[] Base64UrlDecode(string text)
        {
            var base64 = text.Replace('-', '+').Replace('_', '/');
            while (base64.Length % 4 != 0)
                base64 += "=";
            try
            {
                return Convert.FromBase64String(base64);
            }
            catch (FormatException)
            {
                throw new FormatException("The short code is not valid base64.");
            }
        }

        /// <summary>24-hex ids shaped like the game's: time, random, counter.</summary>
        internal sealed class IdGenerator
        {
            private readonly string _prefix;
            private int _counter;

            public IdGenerator()
            {
                var time = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString("x8");
                var random = new byte[5];
                using (var rng = System.Security.Cryptography.RandomNumberGenerator.Create())
                    rng.GetBytes(random);
                _prefix = time + BitConverter.ToString(random).Replace("-", "").ToLowerInvariant();
                _counter = new Random().Next(0xffffff);
            }

            public string Next() => _prefix + (_counter++ & 0xffffff).ToString("x6");
        }
    }

    /// <summary>
    /// Writes the short code the web app imports: WBB1. + base64url(gzip(JSON)).
    /// The payload is [name, node]; a node is [templateId, children?, ammo?, upd?]
    /// where children are [slotId, node] pairs and ammo is [templateId, count].
    /// This mirrors the web app's sharePayload exactly, including trailing
    /// empty entries being omitted and upd being included only when it differs
    /// from the default upd for that template (the caller supplies the default,
    /// computed the same way the web app computes it). Ids are not in the code.
    /// </summary>
    internal static class PresetDataWriter
    {
        public static string EncodeShortCode(string name, string rootId,
            List<FlatEntry> items, Func<string, bool, JToken> defaultUpd)
        {
            var childrenOf = new Dictionary<string, List<FlatEntry>>();
            FlatEntry root = null;
            foreach (var entry in items)
            {
                if (string.IsNullOrEmpty(entry.Id) || string.IsNullOrEmpty(entry.TemplateId))
                    throw new FormatException("A preset item is missing its id or template.");
                if (entry.Id == rootId || string.IsNullOrEmpty(entry.ParentId))
                    root = entry;
            }
            if (root == null)
                throw new FormatException("The weapon body was not found in the build.");
            foreach (var entry in items)
            {
                if (entry == root || string.IsNullOrEmpty(entry.ParentId))
                    continue;
                if (!childrenOf.TryGetValue(entry.ParentId, out var list))
                    childrenOf[entry.ParentId] = list = new List<FlatEntry>();
                list.Add(entry);
            }

            var count = 0;
            var payload = new JArray(name ?? "",
                EncodeNode(root, true, childrenOf, defaultUpd, 0, ref count));
            var payloadBytes = Encoding.UTF8.GetBytes(
                payload.ToString(Newtonsoft.Json.Formatting.None));
            byte[] gzipped;
            using (var output = new MemoryStream())
            {
                using (var gzip = new GZipStream(output, CompressionLevel.Optimal))
                    gzip.Write(payloadBytes, 0, payloadBytes.Length);
                gzipped = output.ToArray();
            }
            return "WBB1." + Convert.ToBase64String(gzipped)
                .Replace('+', '-').Replace('/', '_').TrimEnd('=');
        }

        private static JArray EncodeNode(FlatEntry entry, bool isRoot,
            Dictionary<string, List<FlatEntry>> childrenOf,
            Func<string, bool, JToken> defaultUpd, int depth, ref int count)
        {
            if (depth > 64 || ++count > 5000)
                throw new FormatException("The build is nested too deeply to export.");

            var children = new JArray();
            JArray ammo = null;
            if (childrenOf.TryGetValue(entry.Id, out var childEntries))
            {
                foreach (var child in childEntries)
                {
                    if (child.SlotId == "cartridges")
                    {
                        // The web model holds one ammo stack per part. Mixed
                        // stacks collapse to the largest one, the same way the
                        // web app normalizes chamber ammo.
                        var rounds = AmmoCount(child);
                        if (ammo == null || rounds > ammo[1].Value<double>())
                            ammo = new JArray(child.TemplateId,
                                rounds == Math.Floor(rounds) ? (JToken)(long)rounds : rounds);
                        continue;
                    }
                    if (string.IsNullOrEmpty(child.SlotId))
                        continue; // a part without a slot cannot be placed on import
                    children.Add(new JArray(child.SlotId,
                        EncodeNode(child, false, childrenOf, defaultUpd, depth + 1, ref count)));
                }
            }

            var hasUpd = entry.Upd != null &&
                !SameJson(entry.Upd, defaultUpd?.Invoke(entry.TemplateId, isRoot));
            var node = new JArray(entry.TemplateId);
            if (children.Count > 0 || ammo != null || hasUpd)
                node.Add(children);
            if (ammo != null || hasUpd)
                node.Add(ammo != null ? (JToken)ammo : JValue.CreateNull());
            if (hasUpd)
                node.Add(entry.Upd.DeepClone());
            return node;
        }

        /// <summary>
        /// Writes the full preset JSON in the game's own shape
        /// ({ Root, Items, Id, Name }), the same form the web app exports
        /// and a profile stores. Item ids are reissued (24-hex, root
        /// first) so the result can be inserted into a profile without
        /// colliding with the preset it came from, and a missing upd is
        /// filled with the template default like the web app does.
        /// </summary>
        public static JObject EncodeFullJson(string name, string rootId,
            List<FlatEntry> items, Func<string, bool, JToken> defaultUpd)
        {
            FlatEntry root = null;
            foreach (var entry in items)
            {
                if (string.IsNullOrEmpty(entry.Id) || string.IsNullOrEmpty(entry.TemplateId))
                    throw new FormatException("A preset item is missing its id or template.");
                if (entry.Id == rootId || string.IsNullOrEmpty(entry.ParentId))
                    root = entry;
            }
            if (root == null)
                throw new FormatException("The weapon body was not found in the build.");

            var ids = new PresetDataReader.IdGenerator();
            var newIds = new Dictionary<string, string>();
            foreach (var entry in items)
                newIds[entry.Id] = ids.Next();

            var itemsOut = new JArray();
            // Root first is the hard requirement; the rest keep game order.
            var ordered = new List<FlatEntry> { root };
            foreach (var entry in items)
            {
                if (entry != root)
                    ordered.Add(entry);
            }
            foreach (var entry in ordered)
            {
                var obj = new JObject
                {
                    ["_id"] = newIds[entry.Id],
                    ["_tpl"] = entry.TemplateId,
                };
                if (entry != root && !string.IsNullOrEmpty(entry.ParentId) &&
                    newIds.TryGetValue(entry.ParentId, out var parentId))
                {
                    obj["parentId"] = parentId;
                    obj["slotId"] = entry.SlotId;
                }
                if (entry.Location != null)
                    obj["location"] = entry.Location.DeepClone();
                var upd = entry.Upd ?? defaultUpd?.Invoke(entry.TemplateId, entry == root);
                if (upd != null)
                    obj["upd"] = upd.DeepClone();
                itemsOut.Add(obj);
            }
            return new JObject
            {
                ["Root"] = newIds[root.Id],
                ["Items"] = itemsOut,
                ["Id"] = ids.Next(),
                ["Name"] = name ?? "",
            };
        }

        private static double AmmoCount(FlatEntry entry)
        {
            var count = (entry.Upd as JObject)?["StackObjectsCount"];
            return count != null && count.Type != JTokenType.Null
                ? count.Value<double>()
                : 1;
        }

        /// <summary>The web app's sameJson: structural equality, numbers by value.</summary>
        internal static bool SameJson(JToken a, JToken b)
        {
            if (a == null || a.Type == JTokenType.Null)
                return b == null || b.Type == JTokenType.Null;
            if (b == null || b.Type == JTokenType.Null)
                return false;
            if (a is JObject objA && b is JObject objB)
            {
                if (objA.Count != objB.Count)
                    return false;
                foreach (var property in objA.Properties())
                {
                    if (!objB.TryGetValue(property.Name, out var other) ||
                        !SameJson(property.Value, other))
                        return false;
                }
                return true;
            }
            if (a is JArray arrA && b is JArray arrB)
            {
                if (arrA.Count != arrB.Count)
                    return false;
                for (var i = 0; i < arrA.Count; i++)
                {
                    if (!SameJson(arrA[i], arrB[i]))
                        return false;
                }
                return true;
            }
            if (a is JValue valA && b is JValue valB)
            {
                if (IsNumber(valA) && IsNumber(valB))
                    return valA.Value<double>() == valB.Value<double>();
                return Equals(valA.Value, valB.Value);
            }
            return false;
        }

        private static bool IsNumber(JValue value) =>
            value.Type == JTokenType.Integer || value.Type == JTokenType.Float;
    }
}
