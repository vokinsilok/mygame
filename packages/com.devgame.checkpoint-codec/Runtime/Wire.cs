using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
namespace DevGame.Checkpoints
{
    internal static class Wire
    {
        internal const long SafeInteger=9007199254740991;
        private static readonly UTF8Encoding Utf8=new UTF8Encoding(false,true);
        internal static void Need(bool value,string code="CHECKPOINT_INVALID"){if(!value)throw new CheckpointException(code);}
        internal static void Pattern(string s,string pattern)=>Need(s!=null&&Regex.IsMatch(s,"\\A(?:"+pattern+")\\z",RegexOptions.CultureInvariant));
        internal static void Id(string s)=>Pattern(s,"[A-Za-z0-9._:/-]{1,256}");
        internal static void Hash(string s)=>Pattern(s,"[0-9a-f]{64}");
        internal static void Members(JObject o,string keys){var names=keys.Split(' ');Need(o!=null&&o.Count==names.Length&&o.Properties().All(p=>names.Contains(p.Name)));}
        internal static JObject Obj(JToken t){Need(t is JObject);return (JObject)t;}
        internal static string Text(JToken t){Need(t?.Type==JTokenType.String);return (string)t;}
        internal static bool Bool(JToken t){Need(t?.Type==JTokenType.Boolean);return (bool)t;}
        internal static long Integer(JToken t,long min,long max){Need(t?.Type==JTokenType.Integer);var raw=t.ToString();Need(long.TryParse(raw,NumberStyles.AllowLeadingSign,CultureInfo.InvariantCulture,out var n)&&n>=min&&n<=max);return n;}
        internal static long Long(JToken t){string s=Text(t);Pattern(s,"0|[1-9][0-9]{0,18}");Need(long.TryParse(s,NumberStyles.None,CultureInfo.InvariantCulture,out var n));return n;}
        internal static string Long(long n){Need(n>=0);return n.ToString(CultureInfo.InvariantCulture);}
        internal static Guid GuidValue(JToken t){string s=Text(t);Pattern(s,"[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}");return Guid.ParseExact(s,"D");}
        internal static string Decimal(decimal d)=>d==0?"0":d.ToString("0.############################",CultureInfo.InvariantCulture);
        internal static decimal Decimal(JToken t)
        {
            string s=Text(t);Need(s.Length<=60&&s!="-0");Pattern(s,"-?(0|[1-9][0-9]*)(\\.[0-9]*[1-9])?");
            string digits=s.Replace("-","").Replace(".","");int point=s.IndexOf('.'),scale=point<0?0:s.Length-point-1;
            Need(scale<=28&&BigInteger.Parse(digits,CultureInfo.InvariantCulture)<=BigInteger.Parse("79228162514264337593543950335"));
            Need(decimal.TryParse(s,NumberStyles.AllowLeadingSign|NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out var value));Need(Decimal(value)==s);return value;
        }
        private static bool JsonSpace(char c)=>c==' '||c=='\t'||c=='\r'||c=='\n';
        private static bool End(char c)=>c==','||c==']'||c=='}'||JsonSpace(c);
        internal static JObject Parse(byte[] raw)
        {
            try
            {
                Need(raw!=null&&raw.Length<=16384);string text=Utf8.GetString(raw);bool quoted=false,escaped=false;
                for(int i=0;i<text.Length;i++)
                {
                    char c=text[i];if(quoted){if(escaped)escaped=false;else if(c=='\\')escaped=true;else if(c=='"')quoted=false;}
                    else if(c=='"')quoted=true;
                    // Вне строк JSON-синтаксис ASCII; из controls допустимы только TAB/CR/LF.
                    else if(c>127||char.IsControl(c))Need(JsonSpace(c));
                    else if(c=='-'||c=='+'||c=='.'||(c>='0'&&c<='9'))
                    {int start=i;while(i+1<text.Length&&!End(text[i+1]))i++;int n=start;if(text[n]=='-')n++;Need(n<=i&&text[n]>='0'&&text[n]<='9'&&!(text[n]=='0'&&n!=i));for(;n<=i;n++)Need(text[n]>='0'&&text[n]<='9');}
                    else if(c==','){int n=i+1;while(n<text.Length&&JsonSpace(text[n]))n++;Need(n>=text.Length||(text[n]!='}'&&text[n]!=']'));}
                }
                using(var scan=Reader(text))while(scan.Read())Need(scan.TokenType!=JsonToken.Comment&&scan.TokenType!=JsonToken.Float&&scan.TokenType!=JsonToken.Undefined&&scan.TokenType!=JsonToken.StartConstructor&&(!(scan.TokenType==JsonToken.PropertyName||scan.TokenType==JsonToken.String)||scan.QuoteChar=='"'));
                using(var reader=Reader(text)){var o=JObject.Load(reader,new JsonLoadSettings{DuplicatePropertyNameHandling=DuplicatePropertyNameHandling.Error});Need(!reader.Read());return o;}
            }
            catch(CheckpointException){throw;}
            catch(Exception e) when(e is JsonException||e is ArgumentException||e is FormatException||e is OverflowException){throw new CheckpointException("CHECKPOINT_INVALID");}
        }
        private static JsonTextReader Reader(string text)=>new JsonTextReader(new StringReader(text)){DateParseHandling=DateParseHandling.None,MaxDepth=16};
        internal static string Checksum(JObject o){using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(Canonical(o))).Replace("-","").ToLowerInvariant();}
        internal static byte[] Canonical(JToken t){var b=new StringBuilder();Write(b,t);return Utf8.GetBytes(b.ToString());}
        private static void Write(StringBuilder b,JToken t)
        {
            if(t is JObject o){b.Append('{');bool comma=false;foreach(var p in o.Properties().OrderBy(p=>p.Name,ScalarOrder.Instance)){if(comma)b.Append(',');comma=true;String(b,p.Name);b.Append(':');Write(b,p.Value);}b.Append('}');}
            else if(t is JArray a){b.Append('[');for(int i=0;i<a.Count;i++){if(i>0)b.Append(',');Write(b,a[i]);}b.Append(']');}
            else if(t.Type==JTokenType.String)String(b,(string)t);
            else if(t.Type==JTokenType.Boolean)b.Append((bool)t?"true":"false");
            else if(t.Type==JTokenType.Null)b.Append("null");
            else {Need(t.Type==JTokenType.Integer);b.Append(((IFormattable)((JValue)t).Value).ToString(null,CultureInfo.InvariantCulture));}
        }
        private static void String(StringBuilder b,string s)
        {
            b.Append('"');for(int i=0;i<s.Length;i++)
            {
                char c=s[i];if(c=='"')b.Append("\\\"");else if(c=='\\')b.Append("\\\\");else if(c=='\b')b.Append("\\b");else if(c=='\f')b.Append("\\f");else if(c=='\n')b.Append("\\n");else if(c=='\r')b.Append("\\r");else if(c=='\t')b.Append("\\t");else if(c<32)b.Append("\\u"+((int)c).ToString("x4"));
                else if(char.IsHighSurrogate(c)){Need(i+1<s.Length&&char.IsLowSurrogate(s[i+1]));b.Append(c).Append(s[++i]);}
                else {Need(!char.IsLowSurrogate(c));b.Append(c);}
            }b.Append('"');
        }
        private sealed class ScalarOrder:System.Collections.Generic.IComparer<string>
        {
            public static readonly ScalarOrder Instance=new ScalarOrder();
            public int Compare(string a,string b){int i=0,j=0;while(i<a.Length&&j<b.Length){int x=char.ConvertToUtf32(a,i),y=char.ConvertToUtf32(b,j);if(x!=y)return x.CompareTo(y);i+=x>65535?2:1;j+=y>65535?2:1;}return (a.Length-i).CompareTo(b.Length-j);}
        }
    }
}
