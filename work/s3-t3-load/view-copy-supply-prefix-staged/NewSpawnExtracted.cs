using System;using System.Collections.Generic;using DevGame.S1;using Newtonsoft.Json;using Newtonsoft.Json.Linq;
using S3SpawnRules=NewSpawnRules;
public sealed class NewSpawnPreview {
 sealed class Session {public Guid Character;}
 sealed class Realm {public S3SpawnState Spawn;public S3SocietyState Society;}
 Realm s3Realm;long TestNow;
 static string S3Json(object value)=>JsonConvert.SerializeObject(value,Formatting.None);
 public JObject Project(ExpeditionState state,Guid actor,string spawn,string society,string settings,string access,string kind,string id,bool group,long now) {
 s3Realm=new Realm{Spawn=JsonConvert.DeserializeObject<S3SpawnState>(spawn),Society=JsonConvert.DeserializeObject<S3SocietyState>(society)};
 var cfg=JsonConvert.DeserializeObject<S3SpawnSettings>(settings,new JsonSerializerSettings{ObjectCreationHandling=ObjectCreationHandling.Replace});if(!JToken.DeepEquals(JToken.Parse(settings),JToken.Parse(S3Json(cfg))))throw new InvalidOperationException("TEST_SETTINGS_ROUNDTRIP_CHANGED");var rights=JsonConvert.DeserializeObject<S3SpawnAccess>(access);TestNow=now;
 string before=S3Json(s3Realm),configBefore=S3Json(cfg),accessBefore=S3Json(rights);byte[] stateBefore=state.Encode();
 JObject result;try{result=SpawnOffer(new Session{Character=actor},state,cfg,rights,(S3SpawnKind)Enum.Parse(typeof(S3SpawnKind),kind),id,"Проверка",123,456,group);}
 catch(Exception error){result=new JObject{["uncaught_type"]=error.GetType().Name,["uncaught_message"]=error.Message};}
 if(before!=S3Json(s3Realm)||configBefore!=S3Json(cfg)||accessBefore!=S3Json(rights)||!System.Linq.Enumerable.SequenceEqual(stateBefore,state.Encode()))throw new InvalidOperationException("PREVIEW_INPUT_MUTATION");
 return result;
 }
        JObject SpawnOffer(Session session,ExpeditionState state,S3SpawnSettings settings,S3SpawnAccess access,S3SpawnKind kind,string id,string name,int price,long duration,bool group)
        {
            bool can=false;string reason="";
            try{
                long personalNow=group?0:TestNow;Guid personalOperation=group?Guid.Empty:Guid.NewGuid();
                if(!group)S3SpawnRules.RequirePersonalPurchaseSupply(s3Realm.Spawn,s3Realm.Society,
                    new Dictionary<Guid,ExpeditionState>{{session.Character,state}},session.Character,personalOperation,personalNow,access,settings);
                var spawn=JsonConvert.DeserializeObject<S3SpawnState>(S3Json(s3Realm.Spawn));var society=JsonConvert.DeserializeObject<S3SocietyState>(S3Json(s3Realm.Society));var characters=new Dictionary<Guid,ExpeditionState>{{session.Character,state.Copy()}};long now=group?TestNow:personalNow;
                if(group)S3SpawnRules.PurchaseGroupPoint(spawn,society,characters,session.Character,Guid.NewGuid(),now,id,access,settings);else S3SpawnRules.Purchase(spawn,society,characters,session.Character,personalOperation,now,kind,id,access,settings);can=true;
            }catch(InvalidOperationException e){reason=e.Message;}
            return new JObject{["kind"]=kind.ToString(),["id"]=id,["name"]=name,["price"]=price,["duration"]=duration,["group"]=group,["available"]=can,["reason"]=reason};
        }
}
