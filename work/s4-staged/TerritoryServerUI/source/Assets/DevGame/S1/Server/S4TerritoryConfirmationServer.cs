using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using DevGame.S2.Communication;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DevGame.S1.Server
{
    public sealed partial class S1Dedicated
    {
        const int S4MenuConfirmationLimit=8192,S4MenuOwnerConfirmationLimit=768;
        sealed class S4MenuConfirmation
        {
            public Session Owner;
            public string Scope,Action,Fingerprint;
            public JObject FixedArgs;
            public long Expires,MonotonicExpires,MinimumStart,MaximumStart;
            public int MaximumQuantity;
        }
        sealed class S4MenuRejected:InvalidOperationException
        {public S4MenuRejected(string message):base(message){}}
        sealed class S4MenuUnresolved:InvalidOperationException
        {public S4MenuUnresolved(string message):base(message){}}

        readonly byte[] s4MenuSigningKey=CreateS4MenuSigningKey();
        readonly Dictionary<string,S4MenuConfirmation> s4MenuConfirmations=new Dictionary<string,S4MenuConfirmation>(StringComparer.Ordinal);
        static byte[] CreateS4MenuSigningKey()
        {var value=new byte[32];using(var random=RandomNumberGenerator.Create())random.GetBytes(value);return value;}
        string S4MenuAdmissionScope(Session actor)=>actor?.Ticket==null?"":S2Communication.AdmissionScope((string)actor.Ticket["session_id"],(string)actor.Ticket["generation"]);
        JObject S4MenuOwnerScope(Session actor)=>new JObject{["serverId"]=worldId.ToString("D"),["publicId"]=actor?.State?.PublicCharacterId??"",
            ["clientContext"]=S3ClientProjectionContext(actor),["admissionScope"]=S4MenuAdmissionScope(actor)};
        string S4MenuScope(Session actor)=>S3Hash("S4_MENU_SCOPE_1:"+S4MenuOwnerScope(actor).ToString(Formatting.None)+":"+
            actor.Character.ToString("D")+":"+actor.State.BodyId.ToString("D"));
        string S4MenuSignature(string value)
        {using(var hmac=new HMACSHA256(s4MenuSigningKey))return BitConverter.ToString(hmac.ComputeHash(Encoding.UTF8.GetBytes(value))).Replace("-","").ToLowerInvariant();}
        static bool S4MenuSameSignature(string first,string second)
        {if(first==null||second==null||first.Length!=second.Length)return false;int difference=0;for(int i=0;i<first.Length;i++)difference|=first[i]^second[i];return difference==0;}

        void SweepS4MenuConfirmations()
        {
            long now=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),monotonic=S4Uptime;
            foreach(var pair in s4MenuConfirmations.Where(p=>p.Value.Expires<=now||p.Value.MonotonicExpires<=monotonic||
                !CurrentS3Admission(p.Value.Owner)||p.Value.Scope!=S4MenuScope(p.Value.Owner)).ToArray())s4MenuConfirmations.Remove(pair.Key);
        }
        void ClearS4MenuSession(Session actor)
        {foreach(var key in s4MenuConfirmations.Where(p=>ReferenceEquals(p.Value.Owner,actor)).Select(p=>p.Key).ToArray())s4MenuConfirmations.Remove(key);}
        void ClearS4MenuConfirmations()=>s4MenuConfirmations.Clear();

        JObject IssueS4MenuAction(Session actor,S4MenuDescription description,long expires,long monotonicExpires)
        {
            string nonce=Guid.NewGuid().ToString("N"),scope=S4MenuScope(actor),body=nonce+"."+scope;
            string token=body+"."+S4MenuSignature(body);
            var row=description.Row;row["key"]=nonce;((JObject)row["args"])["confirmation"]=token;
            if(description.Admission.Allowed)
            {
                while(s4MenuConfirmations.Values.Count(c=>ReferenceEquals(c.Owner,actor))>=S4MenuOwnerConfirmationLimit)
                    s4MenuConfirmations.Remove(s4MenuConfirmations.Where(p=>ReferenceEquals(p.Value.Owner,actor)).OrderBy(p=>p.Value.MonotonicExpires).First().Key);
                while(s4MenuConfirmations.Count>=S4MenuConfirmationLimit)s4MenuConfirmations.Remove(s4MenuConfirmations.OrderBy(p=>p.Value.MonotonicExpires).First().Key);
                s4MenuConfirmations.Add(nonce,new S4MenuConfirmation{Owner=actor,Scope=scope,Action=(string)row["action"],Fingerprint=description.Fingerprint,
                    FixedArgs=(JObject)description.FixedArgs.DeepClone(),Expires=expires,MonotonicExpires=monotonicExpires,
                    MinimumStart=(long)row["minimumStartUnixMs"],MaximumStart=(long)row["maximumStartUnixMs"],MaximumQuantity=description.Admission.MaximumQuantity});
            }
            return row;
        }

        // Scope/authenticity проверяется и для replay, но expiry/cache — только для fresh commit.
        // Подписанная opaque scope сохраняет same-admission replay после expiry/eviction, без неограниченного cache.
        string ValidateS4MenuReplayScope(Session actor,JObject args)
        {
            if(args["confirmation"]?.Type!=JTokenType.String||!CurrentS3Admission(actor)||S3ClientProjectionContext(actor).Length==0)
                throw new S4MenuUnresolved("Подтверждение относится к другому входу. Проверьте обновлённое состояние мира");
            string token=(string)args["confirmation"];var parts=token.Split('.');
            if(token.Length!=162||parts.Length!=3||!Guid.TryParseExact(parts[0],"N",out var nonce)||nonce==Guid.Empty||
                parts[1]!=S4MenuScope(actor)||!S4MenuSameSignature(parts[2],S4MenuSignature(parts[0]+"."+parts[1])))
                throw new S4MenuUnresolved("Подтверждение относится к другому входу или телу. Проверьте обновлённое состояние мира");
            return parts[0];
        }

        JObject PrepareS4MenuArgs(S3Work work,string action,JObject original)
        {
            if(!IsS4MenuCommand(action))return original;
            // ApplyS3Command уже закрыл boundary; прямой вызов handler тоже обязан делать это первым.
            StageS4TerritoryBoundary(work);
            var actor=work.Sessions.Single(s=>s.Character==work.Actor);
            string nonce=ValidateS4MenuReplayScope(actor,original);SweepS4MenuConfirmations();
            if(!s4MenuConfirmations.TryGetValue(nonce,out var bound)||!ReferenceEquals(bound.Owner,actor)||bound.Action!=action)
                throw new S4MenuRejected("Подтверждение истекло. Обновите сведения и подтвердите заново");
            var fixedArgs=(JObject)original.DeepClone();fixedArgs.Remove("confirmation");
            JToken input=null;string inputKey=action=="territory-declare"?"startUnixMs":action=="territory-claim-items"?"quantity":"";
            if(inputKey.Length>0){input=fixedArgs[inputKey];fixedArgs.Remove(inputKey);}
            if(!JToken.DeepEquals(fixedArgs,bound.FixedArgs))throw new S4MenuRejected(S4MenuChanged);
            var current=DescribeS4MenuAction(work,action,bound.FixedArgs);
            if(!current.Admission.Allowed||current.Fingerprint!=bound.Fingerprint)throw new S4MenuRejected(S4MenuChanged);
            if(action=="territory-declare")
            {
                if(input?.Type!=JTokenType.Integer)throw new S4MenuRejected("Требуется время начала в МСК");
                long start;
                try{start=(long)input;}catch(Exception){throw new S4MenuRejected("Недопустимое время начала");}
                if(start<bound.MinimumStart||start>bound.MaximumStart)throw new S4MenuRejected(S4MenuChanged);
                // Текущие lead/horizon/windows/queue ещё проверит Declare в неизменном rules handler.
            }
            if(action=="territory-claim-items")
            {
                if(input?.Type!=JTokenType.Integer)throw new S4MenuRejected("Требуется целое количество предметов");
                long quantity;
                try{quantity=(long)input;}catch(Exception){throw new S4MenuRejected("Недопустимое количество предметов");}
                if(quantity<1||quantity>bound.MaximumQuantity||quantity>current.Admission.MaximumQuantity||quantity>int.MaxValue)
                    throw new S4MenuRejected(S4MenuChanged);
            }
            // Outer work.Request/intent остаётся исходным. Strict RequireS4Args получает клон без одного поля.
            var result=(JObject)original.DeepClone();result.Remove("confirmation");return result;
        }
    }
}
