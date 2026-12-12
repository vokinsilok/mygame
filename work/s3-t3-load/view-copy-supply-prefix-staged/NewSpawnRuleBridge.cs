using System;using System.Collections.Generic;using System.Reflection;using System.Runtime.ExceptionServices;using DevGame.S1;
public static class NewSpawnRules {
 static void Call(string name,params object[] args){var method=typeof(DevGame.S1.S3SpawnRules).GetMethod(name,BindingFlags.NonPublic|BindingFlags.Static)??throw new InvalidOperationException("PRODUCTION_PRIVATE_PREFIX_NOT_FOUND");try{method.Invoke(null,args);}catch(TargetInvocationException error){ExceptionDispatchInfo.Capture(error.InnerException).Throw();}}
 static void MutateContext(S3SpawnState state,S3SocietyState society,Guid actor,Guid operation,long now,S3SpawnAccess access,S3SpawnSettings settings)=>Call("MutateContext",state,society,actor,operation,now,access,settings);
 static void RequireSupply(IDictionary<Guid,ExpeditionState> characters,Guid actor,S3SpawnAccess access)=>Call("RequireSupply",characters,actor,access);
 public static S3SpawnRight Purchase(S3SpawnState state,S3SocietyState society,IDictionary<Guid,ExpeditionState> characters,Guid actor,Guid operation,long now,S3SpawnKind kind,string id,S3SpawnAccess access,S3SpawnSettings settings)=>DevGame.S1.S3SpawnRules.Purchase(state,society,characters,actor,operation,now,kind,id,access,settings);
 public static S3SpawnRight PurchaseGroupPoint(S3SpawnState state,S3SocietyState society,IDictionary<Guid,ExpeditionState> characters,Guid actor,Guid operation,long now,string id,S3SpawnAccess access,S3SpawnSettings settings)=>DevGame.S1.S3SpawnRules.PurchaseGroupPoint(state,society,characters,actor,operation,now,id,access,settings);
        public static void RequirePersonalPurchaseSupply(S3SpawnState state,S3SocietyState society,IDictionary<Guid,ExpeditionState> characters,Guid actor,Guid operation,long now,S3SpawnAccess access,S3SpawnSettings settings)
        {MutateContext(state,society,actor,operation,now,access,settings);RequireSupply(characters,actor,access);}
}
