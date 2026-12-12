using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DevGame.CheckpointRecovery
{
    public sealed class RecoveryException : Exception
    {
        public string Code { get; }
        public RecoveryException(string code, Exception inner = null) : base(code, inner) { Code = code; }
    }

    internal static class RecoveryWire
    {
        internal const long SafeInteger = 9007199254740991;
        internal static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
        internal static void Require(bool condition, string code = "RECOVERY_WIRE_INVALID")
        { if (!condition) throw new RecoveryException(code); }
        internal static string Text(JToken token)
        { Require(token != null && token.Type == JTokenType.String); return (string)token; }
        internal static JObject Object(JToken token)
        { Require(token is JObject); return (JObject)token; }
        internal static void Members(JObject value, string names)
        {
            var allowed = names.Split(' ');
            Require(value.Count == allowed.Length && value.Properties().All(p => allowed.Contains(p.Name)));
        }
        internal static string Pattern(JToken token, string pattern)
        {
            string value = Text(token);
            Require(Regex.IsMatch(value, "\\A(?:" + pattern + ")\\z", RegexOptions.CultureInvariant));
            return value;
        }
        internal static Guid Uuid(JToken token) => Guid.ParseExact(Pattern(token,
            "[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}"), "D");
        internal static string Hash(JToken token) => Pattern(token, "[0-9a-f]{64}");
        internal static string Id(JToken token) => Pattern(token, "[A-Za-z0-9._:/-]{1,256}");
        internal static long Long(JToken token, long minimum = 0)
        {
            string raw = Pattern(token, "0|[1-9][0-9]{0,18}");
            Require(long.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out var value) && value >= minimum);
            return value;
        }
        internal static long Integer(JToken token, long minimum, long maximum)
        {
            Require(token != null && token.Type == JTokenType.Integer);
            Require(long.TryParse(token.ToString(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var n)
                && n >= minimum && n <= maximum);
            return n;
        }
        internal static void Life(JToken token)
        {
            var life = Object(token); Members(life, "life_id life_epoch");
            Uuid(life["life_id"]); Long(life["life_epoch"], 1);
        }
        internal static void Runtime(JToken token)
        {
            var runtime = Object(token);
            Members(runtime, "runtime_id runtime_lease_id deployment_generation runtime_epoch runtime_release_id profile_lock_revision");
            Uuid(runtime["runtime_id"]); Uuid(runtime["runtime_lease_id"]);
            Integer(runtime["deployment_generation"], 1, SafeInteger); Integer(runtime["runtime_epoch"], 1, SafeInteger);
            Id(runtime["runtime_release_id"]); Id(runtime["profile_lock_revision"]);
        }
        internal static void Authority(JToken token)
        {
            var authority = Object(token);
            Members(authority, "environment server_id runtime_binding connection_id character_session_id character_epoch");
            string environment = Text(authority["environment"]);
            Require(environment == "test" || environment == "staging" || environment == "production");
            Id(authority["server_id"]); Runtime(authority["runtime_binding"]);
            Uuid(authority["connection_id"]); Uuid(authority["character_session_id"]);
            Integer(authority["character_epoch"], 1, SafeInteger);
        }
        internal static string Digest(byte[] raw)
        {
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(raw)).Replace("-", "").ToLowerInvariant();
        }
        internal static byte[] Encode(JObject value) => Utf8.GetBytes(value.ToString(Formatting.None));
        internal static byte[] Base64(JToken token, int limit)
        {
            string encoded = Text(token); Require(encoded.Length <= ((limit + 2) / 3) * 4);
            byte[] raw;
            try { raw = Convert.FromBase64String(encoded); }
            catch (FormatException e) { throw new RecoveryException("RECOVERY_WIRE_INVALID", e); }
            Require(raw.Length <= limit && Convert.ToBase64String(raw) == encoded);
            return raw;
        }
        internal static JObject Parse(byte[] raw, int limit)
        {
            Require(raw != null && raw.Length > 0 && raw.Length <= limit);
            try
            {
                string text = Utf8.GetString(raw);
                // Newtonsoft принимает расширения JSON; wire допускает только строгий JSON без дробных чисел вне строк.
                bool quoted = false, escaped = false;
                for (int i = 0; i < text.Length; i++)
                {
                    char c = text[i];
                    if (quoted)
                    {
                        if (escaped)
                        {
                            Require(c == '"' || c == '\\' || c == '/' || c == 'b' || c == 'f' || c == 'n' || c == 'r' || c == 't' || c == 'u');
                            if (c == 'u')
                            {
                                Require(i + 4 < text.Length && Regex.IsMatch(text.Substring(i + 1, 4), "\\A[0-9A-Fa-f]{4}\\z"));
                                int scalar = int.Parse(text.Substring(i + 1, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                                if (scalar >= 0xD800 && scalar <= 0xDBFF)
                                {
                                    Require(i + 10 < text.Length && text[i + 5] == '\\' && text[i + 6] == 'u' &&
                                        Regex.IsMatch(text.Substring(i + 7, 4), "\\A[0-9A-Fa-f]{4}\\z"));
                                    int low = int.Parse(text.Substring(i + 7, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                                    Require(low >= 0xDC00 && low <= 0xDFFF); i += 10;
                                }
                                else { Require(scalar < 0xDC00 || scalar > 0xDFFF); i += 4; }
                            }
                            escaped = false;
                        }
                        else if (c == '\\') escaped = true;
                        else if (c == '"') quoted = false;
                        else Require(c >= 32);
                    }
                    else if (c == '"') quoted = true;
                    else if (c == ',')
                    {
                        int next = i + 1; while (next < text.Length && Space(text[next])) next++;
                        Require(next < text.Length && text[next] != '}' && text[next] != ']');
                    }
                    else if (c == '-' || (c >= '0' && c <= '9'))
                    {
                        int start = i;
                        while (i + 1 < text.Length && !Space(text[i + 1]) && text[i + 1] != ',' && text[i + 1] != ']' && text[i + 1] != '}') i++;
                        Require(Regex.IsMatch(text.Substring(start, i - start + 1), "\\A-?(0|[1-9][0-9]*)\\z"));
                    }
                    else Require(Space(c) || c == '{' || c == '}' || c == '[' || c == ']' || c == ':' ||
                        c == 't' || c == 'r' || c == 'u' || c == 'e' || c == 'f' || c == 'a' || c == 'l' || c == 's' || c == 'n');
                }
                using (var scan = Reader(text))
                    while (scan.Read()) Require(scan.TokenType != JsonToken.Comment && scan.TokenType != JsonToken.Float &&
                        scan.TokenType != JsonToken.Undefined && scan.TokenType != JsonToken.StartConstructor &&
                        (!(scan.TokenType == JsonToken.String || scan.TokenType == JsonToken.PropertyName) || scan.QuoteChar == '"'));
                using (var reader = Reader(text))
                {
                    var result = JObject.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
                    Require(!reader.Read()); return result;
                }
            }
            catch (Exception e) when (e is JsonException || e is ArgumentException || e is FormatException || e is OverflowException)
            { throw new RecoveryException("RECOVERY_WIRE_INVALID", e); }
        }
        private static bool Space(char c) => c == ' ' || c == '\t' || c == '\r' || c == '\n';
        private static JsonTextReader Reader(string text) => new JsonTextReader(new StringReader(text))
        { DateParseHandling = DateParseHandling.None, MaxDepth = 20 };
    }
}
