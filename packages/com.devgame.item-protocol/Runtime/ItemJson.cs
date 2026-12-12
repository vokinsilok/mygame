using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DevGame.ItemProtocol
{
    // Только wire предметов: decimal представлен строкой, JSON float запрещён.
    internal static class ItemJson
    {
        internal const long SafeInteger = 9007199254740991;
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
        internal static void Need(bool condition, string code = "ITEM_PROTOCOL_INVALID")
        { if (!condition) throw new ItemProtocolException(code); }
        internal static void Pattern(string value, string pattern)
        { Need(value != null && Regex.IsMatch(value, "\\A(?:" + pattern + ")\\z", RegexOptions.CultureInvariant)); }
        internal static void Scalar(string text)
        {
            Need(text != null);
            for (int i = 0; i < text.Length; i++)
                if (char.IsSurrogate(text[i]))
                { Need(char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1])); i++; }
        }
        private static int Hex4(string text, int start)
        { Need(start + 4 <= text.Length); int value; Need(int.TryParse(text.Substring(start, 4), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out value)); return value; }
        internal static JObject Parse(byte[] raw, int cap = 32768, bool legacyTransferNumbers = false)
        {
            Need(raw != null && raw.Length > 0 && raw.Length <= cap);
            try
            {
                string text = Utf8.GetString(raw);
                // Json.NET допускает single quotes/comments/leading zero; item wire их не допускает.
                char previous = '\0';
                for (int i = 0; i < text.Length; i++)
                {
                    char c = text[i];
                    if (c == ' ' || c == '\t' || c == '\r' || c == '\n') continue;
                    if (c == '"')
                    {
                        bool closed = false;
                        for (i++; i < text.Length; i++)
                        {
                            c = text[i]; Need(c >= 32);
                            if (c == '\\')
                            {
                                Need(++i < text.Length); char escape = text[i];
                                if (escape == 'u')
                                {
                                    int code = Hex4(text, i + 1); i += 4;
                                    if (code >= 0xD800 && code <= 0xDBFF)
                                    { Need(i + 6 < text.Length && text[i + 1] == '\\' && text[i + 2] == 'u'); int low = Hex4(text, i + 3); Need(low >= 0xDC00 && low <= 0xDFFF); i += 6; }
                                    else Need(code < 0xDC00 || code > 0xDFFF);
                                }
                                else Need("\"\\/bfnrt".IndexOf(escape) >= 0);
                                continue;
                            }
                            if (c == '"') { closed = true; break; }
                        }
                        Need(closed); previous = 's'; continue;
                    }
                    if ("{}[],:".IndexOf(c) >= 0)
                    { Need(!((c == '}' || c == ']') && previous == ',')); previous = c; continue; }
                    int start = i;
                    while (i < text.Length && "{}[],: \t\r\n".IndexOf(text[i]) < 0) i++;
                    string atom = text.Substring(start, i - start); i--;
                    Need(atom == "true" || atom == "false" || atom == "null" || Regex.IsMatch(atom, legacyTransferNumbers ? "\\A-?(?:0|[1-9][0-9]*)(?:\\.[0-9]+)?(?:[eE][+-]?[0-9]+)?\\z" : "\\A(?:0|-[1-9][0-9]*|[1-9][0-9]*)\\z"));
                    previous = 'a';
                }
                using (var reader = new JsonTextReader(new StringReader(text)))
                {
                    reader.DateParseHandling = DateParseHandling.None; reader.MaxDepth = 24;
                    var token = JToken.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error, CommentHandling = CommentHandling.Load });
                    Need(!reader.Read());
                    int count = 0;
                    foreach (var node in Object(token).DescendantsAndSelf())
                    {
                        Need(++count <= 8192);
                        Need(node.Type != JTokenType.Comment && (legacyTransferNumbers || node.Type != JTokenType.Float) && node.Type != JTokenType.Undefined && node.Type != JTokenType.Date && node.Type != JTokenType.Constructor);
                        if (node.Type == JTokenType.String) Scalar((string)node);
                        if (node is JProperty property) Scalar(property.Name);
                    }
                    return Object(token);
                }
            }
            catch (ItemProtocolException) { throw; }
            catch (Exception e) when (e is JsonException || e is DecoderFallbackException || e is ArgumentException || e is OverflowException)
            { throw new ItemProtocolException("ITEM_PROTOCOL_INVALID"); }
        }
        internal static JObject Object(JToken token) { Need(token is JObject); return (JObject)token; }
        internal static void Fields(JObject value, string fields)
        {
            var expected = fields.Split(' '); Need(value.Count == expected.Length);
            foreach (string field in expected) Need(value.Property(field, StringComparison.Ordinal) != null);
        }
        internal static string Text(JToken token, int max = 256)
        {
            Need(token != null && token.Type == JTokenType.String); var s = (string)token; Scalar(s);
            int scalars = 0; for (int i = 0; i < s.Length; i++) { scalars++; if (char.IsHighSurrogate(s[i])) i++; }
            Need(scalars <= max); return s;
        }
        internal static string Enum(JToken token, params string[] values)
        { string value = Text(token); Need(values.Contains(value)); return value; }
        internal static long Integer(JToken token, long min, long max)
        {
            Need(token != null && token.Type == JTokenType.Integer);
            long result; Need(long.TryParse(token.ToString(Formatting.None), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out result) && result >= min && result <= max); return result;
        }
        internal static long Long(JToken token, long min = 0)
        {
            string s = Text(token, 19); Pattern(s, "0|[1-9][0-9]{0,18}"); long result;
            Need(long.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out result) && result >= min); return result;
        }
        internal static string Long(long value, long min = 0) { Need(value >= min); return value.ToString(CultureInfo.InvariantCulture); }
        internal static Guid Uuid(JToken token)
        {
            string s = Text(token, 36); Pattern(s, "[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}");
            Guid id; Need(Guid.TryParseExact(s, "D", out id)); return id;
        }
        internal static string Id(JToken token) { string s = Text(token); Pattern(s, "[A-Za-z0-9._:/-]{1,256}"); return s; }
        internal static string Hash(JToken token) { string s = Text(token, 64); Pattern(s, "[0-9a-f]{64}"); return s; }
        internal static bool Bool(JToken token) { Need(token != null && token.Type == JTokenType.Boolean); return (bool)token; }
        internal static bool Null(JToken token) { Need(token != null); return token.Type == JTokenType.Null; }
        internal static decimal Decimal(JToken token)
        {
            string s = Text(token, 60); Pattern(s, "-?(0|[1-9][0-9]*)(\\.[0-9]*[1-9])?"); Need(s != "-0");
            decimal value; Need(decimal.TryParse(s, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value));
            Need(value.ToString("0.############################", CultureInfo.InvariantCulture) == s); return value;
        }
        internal static string Decimal(decimal value) => value.ToString("0.############################", CultureInfo.InvariantCulture);
        internal static JArray Array(JToken token, int max) { Need(token is JArray); var a = (JArray)token; Need(a.Count <= max); return a; }
        internal static string Sha(byte[] bytes) { using (var sha = SHA256.Create()) return string.Concat(sha.ComputeHash(bytes).Select(x => x.ToString("x2", CultureInfo.InvariantCulture))); }
        internal static byte[] Encode(JToken token, bool legacyTransferNumbers = false)
        { var sb = new StringBuilder(); Write(token, sb, legacyTransferNumbers); return Utf8.GetBytes(sb.ToString()); }
        private static void Quote(string s, StringBuilder sb)
        {
            Scalar(s); sb.Append('"');
            foreach (char c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break; case '\\': sb.Append("\\\\"); break;
                    case '\b': sb.Append("\\b"); break; case '\f': sb.Append("\\f"); break;
                    case '\n': sb.Append("\\n"); break; case '\r': sb.Append("\\r"); break; case '\t': sb.Append("\\t"); break;
                    default: if (c < 32) sb.Append("\\u" + ((int)c).ToString("x4", CultureInfo.InvariantCulture)); else sb.Append(c); break;
                }
            }
            sb.Append('"');
        }
        private static void Write(JToken t, StringBuilder sb, bool legacyTransferNumbers)
        {
            if (t is JValue nil && nil.Value == null) { sb.Append("null"); return; }
            if (t is JObject o)
            {
                sb.Append('{'); bool first = true;
                foreach (var p in o.Properties().OrderBy(p => p.Name, StringComparer.Ordinal))
                { if (!first) sb.Append(','); first = false; Quote(p.Name, sb); sb.Append(':'); Write(p.Value, sb, legacyTransferNumbers); }
                sb.Append('}');
            }
            else if (t is JArray a) { sb.Append('['); for (int i = 0; i < a.Count; i++) { if (i > 0) sb.Append(','); Write(a[i], sb, legacyTransferNumbers); } sb.Append(']'); }
            else if (t.Type == JTokenType.String) Quote((string)t, sb);
            else if (t.Type == JTokenType.Null) sb.Append("null");
            else if (t.Type == JTokenType.Boolean) sb.Append((bool)t ? "true" : "false");
            else { Need(t.Type == JTokenType.Integer || (legacyTransferNumbers && t.Type == JTokenType.Float)); sb.Append(t.ToString(Formatting.None)); }
        }
    }
}
