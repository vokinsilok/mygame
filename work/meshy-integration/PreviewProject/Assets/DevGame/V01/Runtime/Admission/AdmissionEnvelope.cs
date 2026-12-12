using System;
using System.Linq;
using System.Text;
using Newtonsoft.Json.Linq;
namespace DevGame.V01.Admission
{
    public sealed class AdmissionEnvelope
    {
        public const int MaximumBytes=16384;
        public JObject Data { get; }
        public long ExpiresUnixMilliseconds => (long)Data["expires_unix_ms"];
        public AdmissionEnvelope(byte[] bytes)
        {
            if(bytes==null||bytes.Length==0||bytes.Length>MaximumBytes)throw new FormatException("FRAME_SIZE");
            var source=new UTF8Encoding(false,true).GetString(bytes);
            StrictAdmissionJson.Validate(source);
            Data=JObject.Parse(source,new JsonLoadSettings { DuplicatePropertyNameHandling=DuplicatePropertyNameHandling.Error });
            string[] names={"type","schema_version","environment","server_id","generation","runtime_release","profile_lock","launch_id","admission_grant","expires_unix_ms"};
            if(!Data.Properties().Select(p=>p.Name).OrderBy(s=>s).SequenceEqual(names.OrderBy(s=>s)))throw new FormatException("SCHEMA_FIELDS");
            foreach(string name in names.Where(n=>n!="schema_version"&&n!="generation"&&n!="expires_unix_ms"))
                if(Data[name].Type!=JTokenType.String||string.IsNullOrEmpty((string)Data[name]))throw new FormatException("SCHEMA_STRING");
            foreach(string name in new[]{"schema_version","generation","expires_unix_ms"})
                if(Data[name].Type!=JTokenType.Integer)throw new FormatException("SCHEMA_INTEGER");
            if((string)Data["type"]!="unity.admission"||(long)Data["schema_version"]!=1||(long)Data["generation"]<=0||!Guid.TryParseExact((string)Data["launch_id"],"D",out _))throw new FormatException("SCHEMA_VALUE");
        }
    }
    // Только ограниченный admission object; проверка исходной лексики до Newtonsoft.
    public static class StrictAdmissionJson
    {
        public static void Validate(string source) { var p=new Lexer(source);p.Object(0);p.White();if(!p.End)throw new FormatException("JSON_TRAILING"); }
        sealed class Lexer
        {
            readonly string text;int at,nodes;
            public Lexer(string value) { text=value; }
            public bool End=>at==text.Length;
            public void White() { while(!End&&(text[at]==' '||text[at]=='\t'||text[at]=='\r'||text[at]=='\n'))at++; }
            void Need(char c) { White();if(End||text[at++]!=c)throw new FormatException("JSON_SYNTAX"); }
            bool Take(char c) { White();if(!End&&text[at]==c) { at++;return true; }return false; }
            void String()
            {
                Need('"');while(!End)
                {
                    char c=text[at++];if(c=='"')return;if(c<32)throw new FormatException("JSON_STRING");
                    if(c=='\\') { if(End)break;c=text[at++];if(c=='u') { for(int i=0;i<4;i++)if(End||!Uri.IsHexDigit(text[at++]))throw new FormatException("JSON_ESCAPE"); }else if("\"\\/bfnrt".IndexOf(c)<0)throw new FormatException("JSON_ESCAPE"); }
                }
                throw new FormatException("JSON_STRING");
            }
            void Integer()
            {
                White();if(Take('-')&&End)throw new FormatException("JSON_INTEGER");
                if(End||text[at]<'0'||text[at]>'9')throw new FormatException("JSON_INTEGER");
                if(text[at]=='0')at++;else while(!End&&text[at]>='0'&&text[at]<='9')at++;
                if(!End&&" \t\r\n,}]".IndexOf(text[at])<0)throw new FormatException("JSON_INTEGER_LEXEME");
            }
            void Literal()
            {
                string word=text[at]=='t'?"true":text[at]=='f'?"false":"null";
                foreach(char c in word)if(End||text[at++]!=c)throw new FormatException("JSON_LITERAL");
                if(!End&&" \t\r\n,}]".IndexOf(text[at])<0)throw new FormatException("JSON_LITERAL");
            }
            void Value(int depth)
            {
                if(++nodes>64||depth>8)throw new FormatException("JSON_LIMIT");White();if(End)throw new FormatException("JSON_VALUE");
                if(text[at]=='"')String();else if(text[at]=='{')Object(depth+1);else if(text[at]=='[')throw new FormatException("JSON_ARRAY");else if(text[at]=='t'||text[at]=='f'||text[at]=='n')Literal();else Integer();
            }
            public void Object(int depth)
            {
                Need('{');if(Take('}'))return;
                do { String();Need(':');Value(depth);if(Take('}'))return;Need(','); }while(true);
            }
        }
    }
}
