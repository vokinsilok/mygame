using System;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using DevGame.V01.GameplayTransport;
using Newtonsoft.Json.Linq;
namespace DevGame.V01.QA.GameplayTransport
{
    public static class WalletNumericChecks
    {
        public static async Task<JObject> Run(string output,WalletActorContext actor,WalletTransferRequest original,Func<ServerWalletTransport> create)
        {
            var results=new JObject();var client=create();byte[] before=original.GetPreparedBytes();
            try
            {
                foreach(var mode in new[]{"num_hex","num_hex_upper","num_octal","num_leading_zero","num_plus","num_float","num_exp","num_neg_octal","num_revision_hex","num_amount_octal","num_signed_octal","num_schema_hex","num_line_octal"})
                {
                    File.WriteAllText(Path.Combine(output,"fault-mode"),mode);
                    try { await client.TransferAsync(original).ConfigureAwait(false);throw new Exception("NUMERIC_ACCEPTED_"+mode); }
                    catch(WalletException e)
                    {
                        if(e.Code!="PROTOCOL_INVALID" || e.Outcome!="unknown" || !ReferenceEquals(e.OriginalRequest,original) || e.OriginalRequest.OperationId!=original.OperationId || Convert.ToBase64String(e.OriginalRequest.GetPreparedBytes())!=Convert.ToBase64String(before))throw;
                        results[mode]=new JObject{["code"]=e.Code,["outcome"]=e.Outcome,["operation_id"]=e.OriginalRequest.OperationId.ToString(),["request_id"]=e.OriginalRequest.RequestId.ToString(),["original_bytes_equal"]=true};
                    }
                }
                foreach(var mode in new[]{"num_state_zero","num_state_negative_zero","num_state_max"})
                {
                    File.WriteAllText(Path.Combine(output,"fault-mode"),mode);var state=await client.BalanceAsync(new WalletBalanceRequest(actor,Guid.NewGuid())).ConfigureAwait(false);
                    long expected=mode=="num_state_max"?9007199254740991:0;if(state.Balance!=expected || state.Revision!=expected)throw new Exception("NUMERIC_CONTROL_"+mode);
                    results[mode]=true;
                }
                foreach(var mode in new[]{"num_negative_ledger","num_escaped"})
                {
                    File.WriteAllText(Path.Combine(output,"fault-mode"),mode);var receipt=await client.TransferAsync(original).ConfigureAwait(false);
                    if(!receipt.Succeeded || receipt.Entry.SignedAmount!=-25)throw new Exception("NUMERIC_CONTROL_"+mode);results[mode]=true;
                }
                File.WriteAllText(Path.Combine(output,"fault-mode"),"num_negative_ledger");
                var max=new WalletTransferRequest(actor,Guid.NewGuid(),Guid.NewGuid(),original.RecipientRpUid,9007199254740991);
                if((await client.TransferAsync(max).ConfigureAwait(false)).Entry.SignedAmount!=-9007199254740991)throw new Exception("SIGNED_SAFE_MAX");results["signed_safe_max"]=true;
                // Изолированный parser control для разрешённых строк, не валидный wallet DTO с произвольными полями.
                string text="quote\" 010 +1 0x1 1e3 \\ path";var raw=new JObject{["text"]=text}.ToString();
                var type=typeof(ServerWalletTransport).Assembly.GetType("DevGame.V01.GameplayTransport.WalletWire");
                var parsed=(JObject)type.GetMethod("Parse",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,new object[]{Encoding.UTF8.GetBytes(raw)});
                if((string)parsed["text"]!=text)throw new Exception("ESCAPED_STRING_CONTROL");results["escaped_quote_numberlike_string_parser_control"]=true;
            }
            finally { await client.CloseAsync().ConfigureAwait(false);File.WriteAllText(Path.Combine(output,"numeric-result.json"),results.ToString()); }
            return results;
        }
    }
}
