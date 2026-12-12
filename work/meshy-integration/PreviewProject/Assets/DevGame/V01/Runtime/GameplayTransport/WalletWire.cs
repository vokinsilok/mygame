#if UNITY_EDITOR || UNITY_SERVER
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DevGame.V01.GameplayTransport
{
    internal static class WalletWire
    {
        internal const long Max=9007199254740991;
        internal static void Pattern(string value,string pattern) { if(value==null || !Regex.IsMatch(value,pattern.Replace("$", "\\z"),RegexOptions.CultureInvariant))throw new ArgumentException("WIRE_STRING_INVALID"); }
        internal static void Uuid(Guid value) => Pattern(value.ToString(),"^[0-9a-f]{8}-[0-9a-f]{4}-4[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$");
        internal static void Label(string value) => Pattern(value,"^[A-Za-z0-9][A-Za-z0-9._:-]{0,127}$");
        internal static void Counter(long value,long min) { if(value<min || value>Max)throw new ArgumentOutOfRangeException(nameof(value)); }
        private static JsonTextReader Reader(string text) => new JsonTextReader(new StringReader(text)) { DateParseHandling=DateParseHandling.None,FloatParseHandling=FloatParseHandling.Decimal,MaxDepth=10,SupportMultipleContent=false };
        private static bool NumberEnd(char c)=>c==',' || c==']' || c=='}' || c==' ' || c=='\t' || c=='\r' || c=='\n';
        private static JObject Parse(byte[] raw)
        {
            var text=new UTF8Encoding(false,true).GetString(raw);
            // Newtonsoft допускает комментарии/float; wire их запрещает, независимо от DTO coercion.
            bool quoted=false,escaped=false;
            for(int i=0;i<text.Length;i++)
            {
                char c=text[i];if(quoted) { if(escaped)escaped=false;else if(c=='\\')escaped=true;else if(c=='"')quoted=false; }
                else if(c=='"')quoted=true;
                else if(c=='-' || c=='+' || c=='.' || (c>='0' && c<='9'))
                {
                    // Проверяем исходный токен: Newtonsoft уже преобразует hex/octal в Integer.
                    int start=i;
                    while(i+1<text.Length && !NumberEnd(text[i+1]))i++;
                    int digit=start;if(text[digit]=='-')digit++;
                    if(digit>i || text[digit]<'0' || text[digit]>'9' || (text[digit]=='0' && digit!=i))throw new FormatException();
                    for(;digit<=i;digit++)if(text[digit]<'0' || text[digit]>'9')throw new FormatException();
                }
                else if(c==',') { int next=i+1;while(next<text.Length && char.IsWhiteSpace(text[next]))next++;if(next<text.Length && (text[next]=='}' || text[next]==']'))throw new FormatException(); }
            }
            using(var scan=Reader(text))while(scan.Read())
                if(scan.TokenType==JsonToken.Comment || scan.TokenType==JsonToken.Float || scan.TokenType==JsonToken.Undefined || scan.TokenType==JsonToken.StartConstructor ||
                    ((scan.TokenType==JsonToken.PropertyName || scan.TokenType==JsonToken.String) && scan.QuoteChar!='"'))throw new FormatException();
            using(var reader=Reader(text))
            {
                var root=JObject.Load(reader,new JsonLoadSettings { DuplicatePropertyNameHandling=DuplicatePropertyNameHandling.Error });
                if(reader.Read())throw new FormatException();return root;
            }
        }
        private static void Members(JObject obj,string names)
        {
            var expected=names.Split(' ');if(obj.Count!=expected.Length || obj.Properties().Any(p=>!expected.Contains(p.Name)))throw new FormatException();
        }
        private static string Text(JObject obj,string name) { var t=obj[name];if(t?.Type!=JTokenType.String)throw new FormatException();return (string)t; }
        private static void Equal(JObject obj,string name,string value) { if(Text(obj,name)!=value)throw new FormatException(); }
        private static long Number(JObject obj,string name,long min=0,long max=Max)
        { var t=obj[name];if(t?.Type!=JTokenType.Integer)throw new FormatException();long n=t.Value<long>();if(n<min || n>max)throw new FormatException();return n; }
        private static Guid Id(JObject obj,string name) { string text=Text(obj,name);Pattern(text,"^[0-9a-f]{8}-[0-9a-f]{4}-4[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$");return Guid.Parse(text); }
        internal static WalletState Response(byte[] raw,int status,WalletRequest request)
        {
            try
            {
                var b=Parse(raw);if(Number(b,"schema_version",1,1)!=1)throw new FormatException();
                if(status!=200)
                {
                    Members(b,"type schema_version code correlation_id retryable outcome");Equal(b,"type","wallet_error");
                    string code=Text(b,"code");string[] codes={"MALFORMED","INVALID_COMMAND","INVALID_CREDENTIAL","LOCAL_ACCESS_DENIED","SCOPE_MISMATCH","STALE_AUTHORITY","OPERATION_CONFLICT","IDEMPOTENCY_CONFLICT","AUTHORITY_CONFLICT","MEMBERSHIP_CONFLICT","OPERATION_BINDING_REQUIRED","LEASE_EXPIRED","RATE_LIMITED","TRUST_STALE","CLOCK_UNTRUSTED","RECOVERY_REQUIRED","DIRECTORY_UNAVAILABLE","ECONOMY_UNAVAILABLE","CHARACTER_NOT_FOUND"};
                    if(!codes.Contains(code) || status<400 || status>599 || b["retryable"]?.Type!=JTokenType.Boolean)throw new FormatException();
                    int expectedStatus=code=="MALFORMED" || code=="INVALID_COMMAND"?400:
                        code=="INVALID_CREDENTIAL"?401:code=="LOCAL_ACCESS_DENIED" || code=="SCOPE_MISMATCH"?403:
                        code=="CHARACTER_NOT_FOUND"?404:code=="LEASE_EXPIRED"?410:code=="RATE_LIMITED"?429:
                        code=="TRUST_STALE" || code=="CLOCK_UNTRUSTED" || code=="RECOVERY_REQUIRED" || code=="DIRECTORY_UNAVAILABLE" || code=="ECONOMY_UNAVAILABLE"?503:409;
                    if(status!=expectedStatus)throw new FormatException();
                    var outcome=Text(b,"outcome");if(outcome!="rejected" && outcome!="unknown" && outcome!="pending")throw new FormatException();
                    throw new WalletException(code,outcome,request,status,(bool)b["retryable"],Id(b,"correlation_id"));
                }
                Equal(b,"environment",request.Actor.Environment);Equal(b,"server_id",request.Actor.ServerId);Equal(b,"currency","credit.v1");
                if(Id(b,"request_id")!=request.RequestId)throw new FormatException();long balance=Number(b,"balance"),revision=Number(b,"revision");
                var transfer=request as WalletTransferRequest;
                if(transfer==null)
                {
                    Members(b,"type schema_version environment server_id request_id currency balance revision");Equal(b,"type","wallet_state");return new WalletState(balance,revision);
                }
                Members(b,"type schema_version environment server_id request_id currency balance revision operation_id recipient_rp_uid amount reason status code entry");
                Equal(b,"type","wallet_transfer_receipt");Equal(b,"recipient_rp_uid",transfer.RecipientRpUid);Equal(b,"reason","character_transfer.v1");
                if(Id(b,"operation_id")!=transfer.OperationId || Number(b,"amount",1)!=transfer.Amount)throw new FormatException();
                string state=Text(b,"status"),receiptCode=Text(b,"code");WalletLedgerEntry entry=null;
                if(state=="succeeded" && receiptCode=="TRANSFERRED")
                {
                    var e=b["entry"] as JObject;if(e==null)throw new FormatException();Members(e,"operation_id ledger_revision line created_at signed_amount counterparty_rp_uid reason");
                    if(Id(e,"operation_id")!=transfer.OperationId || Number(e,"signed_amount",-Max,Max)!=-transfer.Amount || Number(e,"ledger_revision",1)!=revision)throw new FormatException();
                    Equal(e,"counterparty_rp_uid",transfer.RecipientRpUid);Equal(e,"reason","character_transfer.v1");
                    entry=new WalletLedgerEntry(revision,-transfer.Amount,Number(e,"created_at",0,253402300799),(int)Number(e,"line",1,2));
                }
                else if(state!="rejected" || (receiptCode!="INSUFFICIENT_FUNDS" && receiptCode!="BALANCE_OVERFLOW") || b["entry"]?.Type!=JTokenType.Null)throw new FormatException();
                return new WalletTransferReceipt(balance,revision,transfer.OperationId.Value,receiptCode,entry);
            }
            catch(WalletException) { throw; }
            catch(Exception e) when(e is JsonException || e is FormatException || e is ArgumentException || e is OverflowException || e is InvalidCastException)
            { throw new WalletException("PROTOCOL_INVALID","unknown",request,status,inner:e); }
        }
    }
}
#endif
