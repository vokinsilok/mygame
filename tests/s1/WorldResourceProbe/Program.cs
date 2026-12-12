using DevGame.World.Server;
using DevGame.S1;
using Npgsql;
using System.Data;
using System.Security.Cryptography;
var connection=Environment.GetEnvironmentVariable("DEVGAME_WORLD_DATABASE")!;var ct=CancellationToken.None;
var store=new PostgreSqlCharacterStore(()=>new NpgsqlConnection(connection));var server=Guid.NewGuid();const string key="zone.s1.pump-field";int checks=0;
void Check(bool condition,string label){if(!condition)throw new Exception(label);Console.WriteLine("PASS "+label);checks++;}
CharacterCommit Request(Guid id,long version,ExpeditionState state,WorldResourceMutation? mutation=null,Guid? op=null)=>new(server,id,op??Guid.NewGuid(),version,ExpeditionState.Format,state.Encode(),new byte[]{42},mutation);
var ids=new[]{Guid.NewGuid(),Guid.NewGuid()};var states=ids.Select(id=>ExpeditionRules.Propose(ExpeditionState.Create(id,0,0,0),ExpeditionAction.TakeQuest,out _)).ToArray();
foreach(var s in states){await store.CommitAsync(Request(s.CharacterId,0,s),ct);}
Check(await store.LoadResourceAsync(server,key,ct)==null,"load does not mint missing resource");
var ensures=await Task.WhenAll(Enumerable.Range(0,8).Select(_=>store.EnsureResourceAsync(server,key,ct)));var resource=ensures[0];
Check(ensures.All(x=>x.ItemId==resource.ItemId&&x.Generation==1),"concurrent bootstrap mints one shared UID");
try{ExpeditionRules.Propose(states[0],ExpeditionAction.RecoverArtifact,out _);throw new Exception("mint accepted");}catch(InvalidOperationException){Check(true,"rules cannot mint artifact without persistent source");}
async Task<bool> Claim(int i){var next=ExpeditionRules.Propose(states[i],ExpeditionAction.RecoverArtifact,out _,resource.ItemId);try{await store.CommitAsync(Request(ids[i],1,next,WorldResourceMutation.Claim(key,1,resource.ItemId)),ct);return true;}catch(DBConcurrencyException){return false;}}
var claims=await Task.WhenAll(Claim(0),Claim(1));Check(claims.Count(x=>x)==1,"two characters race same UID: exactly one claim wins");
int winner=claims[0]?0:1,loser=1-winner;var loaded=await store.LoadAsync(server,ids[winner],ct);var owned=ExpeditionState.Decode(loaded.State);var lost=await store.LoadAsync(server,ids[loser],ct);
Check(lost.Version==1&&lost.State.SequenceEqual(states[loser].Encode()),"loser character state and version unchanged");
Check(owned.ArtifactId==resource.ItemId&&loaded.Version==2,"winner receives exact source UID");
var current=await store.LoadResourceAsync(server,key,ct);Check(current.OwnerCharacterId==ids[winner]&&current.State==WorldResourceState.Owned,"shared field persists winner ownership");
var sold=ExpeditionRules.Propose(owned,ExpeditionAction.CompleteQuest,out _);var eventId=Guid.NewGuid();var newId=Guid.NewGuid();var sale=Request(ids[winner],2,sold,WorldResourceMutation.ConsumeAndReform(key,1,resource.ItemId,eventId,newId));
await store.CommitAsync(sale,ct);var replay=await Task.WhenAll(Enumerable.Range(0,8).Select(_=>store.CommitAsync(sale,ct)));
Check(replay.All(x=>x.Replayed&&x.Version==3),"concurrent sale replay does not reform twice");
var after=await store.LoadAsync(server,ids[winner],ct);var paid=ExpeditionState.Decode(after.State);current=await store.LoadResourceAsync(server,key,ct);
Check(paid.Money==1500&&paid.ArtifactId==Guid.Empty&&paid.Quest==2&&after.Version==3&&current.Generation==2&&current.ItemId==newId&&current.PreparedEventId==eventId&&current.State==WorldResourceState.Unclaimed,"sale atomically pays clears UID and reforms new generation/UID/event");
// Second generation claimed by previous loser; invalid reform must roll back its character update and world mutation.
var second=ExpeditionRules.Propose(states[loser],ExpeditionAction.RecoverArtifact,out _,newId);await store.CommitAsync(Request(ids[loser],1,second,WorldResourceMutation.Claim(key,2,newId)),ct);
async Task Rejected(WorldResourceMutation mutation,string label){var proposal=ExpeditionRules.Propose(second,ExpeditionAction.CompleteQuest,out _);try{await store.CommitAsync(Request(ids[loser],2,proposal,mutation),ct);throw new Exception("invalid reform accepted");}catch(PostgresException e)when(e.SqlState=="23505"){var prior=await store.LoadAsync(server,ids[loser],ct);var r=await store.LoadResourceAsync(server,key,ct);Check(prior.Version==2&&prior.State.SequenceEqual(second.Encode())&&r.Generation==2&&r.State==WorldResourceState.Owned,label);}}
await Rejected(WorldResourceMutation.ConsumeAndReform(key,2,newId,eventId,Guid.NewGuid()),"prepared event reuse rejected; character/resource rollback");
await Rejected(WorldResourceMutation.ConsumeAndReform(key,2,newId,Guid.NewGuid(),resource.ItemId),"consumed UID reuse rejected; character/resource rollback");
try{await store.CommitAsync(Request(ids[winner],2,sold,WorldResourceMutation.ConsumeAndReform(key,1,resource.ItemId,Guid.NewGuid(),Guid.NewGuid()),sale.OperationId),ct);throw new Exception("mismatch accepted");}catch(InvalidOperationException){Check(true,"same operation changed reform payload rejected");}
// Explicit previous fingerprint layout, manually seeded old operation; null mutation must replay it byte-for-byte.
var legacyId=Guid.NewGuid();var old=ExpeditionState.Create(legacyId,0,0,0);var legacyOp=Guid.NewGuid();var legacy=Request(legacyId,0,old,op:legacyOp);byte[] hash;
using(var stream=new MemoryStream()){using(var w=new BinaryWriter(stream,System.Text.Encoding.UTF8,true)){w.Write(server.ToByteArray());w.Write(legacyId.ToByteArray());w.Write(0L);w.Write(ExpeditionState.Format);w.Write(legacy.State.Length);w.Write(legacy.State);w.Write(1);w.Write((byte)42);}hash=SHA256.HashData(stream.ToArray());}
await using(var db=new NpgsqlConnection(connection)){await db.OpenAsync();await using var command=new NpgsqlCommand("WITH legacy_character AS (INSERT INTO devgame_world.characters VALUES($1,$2,1,$3,$4) RETURNING character_id) INSERT INTO devgame_world.operations(server_id,operation_id,fingerprint,character_id,version,result) VALUES($1,$5,$6,$2,1,$7)",db);foreach(var v in new object[]{server,legacyId,ExpeditionState.Format,legacy.State,legacyOp,hash,new byte[]{42}})command.Parameters.Add(new NpgsqlParameter{Value=v});await command.ExecuteNonQueryAsync();}
Check((await store.CommitAsync(legacy,ct)).Replayed,"pre-resource legacy fingerprint replays through new null-mutation API");
Check((await store.CommitAsync(new CharacterCommit(server,legacyId,legacyOp,0,ExpeditionState.Format,legacy.State,new byte[]{42}),ct)).Replayed,"old constructor remains replay-compatible");
await using(var db=new NpgsqlConnection(connection)){await db.OpenAsync();await using var q=new NpgsqlCommand("SELECT count(*),count(*) FILTER(WHERE is_current),count(*) FILTER(WHERE state='consumed') FROM devgame_world.resource_generations WHERE server_id=$1 AND resource_key=$2",db);q.Parameters.AddWithValue(server);q.Parameters.AddWithValue(key);await using var reader=await q.ExecuteReaderAsync();await reader.ReadAsync();Check(reader.GetInt64(0)==2&&reader.GetInt64(1)==1&&reader.GetInt64(2)==1,"SQL history preserves consumed UID and exactly one current generation");}
Console.WriteLine($"checks={checks}");
