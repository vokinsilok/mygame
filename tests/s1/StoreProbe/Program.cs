using DevGame.World.Server;
using DevGame.S1;
using Npgsql;
using System.Data;
var store=new PostgreSqlCharacterStore(()=>new NpgsqlConnection(Environment.GetEnvironmentVariable("DEVGAME_WORLD_DATABASE")));
var world=Guid.NewGuid();var character=Guid.NewGuid(); var token=CancellationToken.None; int checks=0;
void Check(bool value,string name){if(!value)throw new Exception(name);Console.WriteLine("PASS "+name);checks++;}
var state=ExpeditionState.Create(character,0,0,0); var rifle=state.RifleId;var detector=state.DetectorId;
CharacterCommit Commit(Guid op,long version,ExpeditionState s)=>new(world,character,op,version,ExpeditionState.Format,s.Encode(),new byte[]{1,2,3});
var initial=Commit(Guid.NewGuid(),0,state);await store.CommitAsync(initial,token);
state=ExpeditionRules.Propose(state,ExpeditionAction.TakeQuest,out _);await store.CommitAsync(Commit(Guid.NewGuid(),1,state),token);
state=ExpeditionRules.Propose(state,ExpeditionAction.RecoverArtifact,out _,(await store.EnsureResourceAsync(world,"qa.legacy-rules-source",token)).ItemId);await store.CommitAsync(Commit(Guid.NewGuid(),2,state),token);
state=ExpeditionRules.Propose(state,ExpeditionAction.CompleteQuest,out _);var reward=Commit(Guid.NewGuid(),3,state);
// Lost ACK simulation: complete actual commit, discard response, retry original request concurrently.
await store.CommitAsync(reward,token);
var repeats=await Task.WhenAll(Enumerable.Range(0,8).Select(_=>store.CommitAsync(reward,token)));
Check(repeats.All(r=>r.Replayed&&r.Version==4),"lost ACK and concurrent reward retry replay durable commit");
var persisted=await store.LoadAsync(world,character,token);state=ExpeditionState.Decode(persisted.State);
Check(state.Money==1500&&state.Quest==2&&state.ArtifactId==Guid.Empty,"one reward atomically removes artifact and completes quest");
Check(state.RifleId==rifle&&state.DetectorId==detector&&persisted.Version==4,"starter UIDs survive reload");
try{ExpeditionRules.Propose(state,ExpeditionAction.CompleteQuest,out _);throw new Exception("repeat accepted");}catch(InvalidOperationException){Check(true,"new operation cannot award completed quest");}
var mismatch=state.Copy();mismatch.Money++;
try{await store.CommitAsync(Commit(reward.OperationId,3,mismatch),token);throw new Exception("mismatch accepted");}catch(InvalidOperationException){Check(true,"same operation different state rejected");}
async Task<bool> Race(){try{await store.CommitAsync(Commit(Guid.NewGuid(),4,state),token);return true;}catch(DBConcurrencyException){return false;}}
var race=await Task.WhenAll(Race(),Race());Check(race.Count(x=>x)==1,"CAS competing distinct operations exactly one winner");
Check((await store.LoadAsync(world,character,token)).Version==5,"CAS loser cannot alter state");
var journal=await store.LoadOperationAsync(world,reward.OperationId,token);Check(journal.CharacterId==character&&journal.Version==4,"durable journal resolves uncertain outcome after new store instance");
var restarted=new PostgreSqlCharacterStore(()=>new NpgsqlConnection(Environment.GetEnvironmentVariable("DEVGAME_WORLD_DATABASE")));
Check((await restarted.LoadOperationAsync(world,reward.OperationId,token)).Version==4,"new store resolves prior commit without initial memory");
try{await store.CommitAsync(new CharacterCommit(world,Guid.NewGuid(),reward.OperationId,3,ExpeditionState.Format,state.Encode(),new byte[]{1,2,3}),token);throw new Exception("owner mismatch accepted");}catch(InvalidOperationException){Check(true,"operation cannot be rebound to another character");}
var authority=new DevGame.Prototype.Core.AuthorityWindow(30);
Check(authority.IsActive(29)&&!authority.TryExtend(30,60)&&!authority.IsActive(31),"late renew cannot revive expired authority");
var revoked=new DevGame.Prototype.Core.AuthorityWindow(30);revoked.Revoke();Check(!revoked.TryExtend(10,60),"revoked authority cannot resume");
Console.WriteLine($"checks={checks}");
