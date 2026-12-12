from pathlib import Path
import hashlib,json
D=Path('/Users/vokinsilok/DevGame/work/s5-completion/fists-combat');rel='apps/unity/DevGame/Assets/DevGame/S1/Server/S2CombatServer.cs';frags=[]
for folder,name in [('before','Before'),('proposed','After')]:
 p=D/folder/rel;s=p.read_text();i=s.index('        static byte[] CombatReceipt(');a=s.index('{',i);n=1;b=a+1
 while n:
  n+=int(s[b]=='{')-int(s[b]=='}');b+=1
 raw=s[i:b];frags.append({'file':str(p),'fileSha256':hashlib.sha256(p.read_bytes()).hexdigest(),'fragmentSha256':hashlib.sha256(raw.encode()).hexdigest(),'method':raw.replace('static byte[] CombatReceipt(','public static byte[] '+name+'(',1)})
source='''using DevGame.S1;
public static class ReceiptFixtures
{
 public sealed class Actor {public Guid Character;}
 public sealed class CombatHit
 {
  public Guid Operation,SourceOperation,Shooter,VictimBody,Knife,ActorBody,PopulationAgent;
  public Actor Victim;
  public S2BodyPart Part;
  public float Damage,Penetration,Cos;
  public bool Mutant,BareHands;
 }
'''+ '\n'.join(x['method'] for x in frags)+'\n}\n';p=D/'probe/ReceiptSource.generated.cs';p.write_text(source)
(D/'probe/RECEIPT-SCOPE.json').write_text(json.dumps({'scope':'exact before/after private CombatReceipt function bodies, declaration renamed only; minimal data-only Hit/Actor containers, not runtime queue or gameplay','sources':[{k:v for k,v in x.items() if k!='method'} for x in frags],'generatedSha256':hashlib.sha256(p.read_bytes()).hexdigest()},indent=2)+'\n')
p=D/'probe/Program.cs';old=p.read_bytes();(D/'probe/Program.before-receipts.cs.txt').write_bytes(old);s=old.decode();marker='Console.WriteLine(JsonSerializer.Serialize';i=s.index(marker)
add='''// Legacy receipt must remain byte-exact for bullets, knife and population variants.
for(int variant=0;variant<8;variant++){
 var h=new ReceiptFixtures.CombatHit{SourceOperation=Guid.NewGuid(),Shooter=Guid.NewGuid(),VictimBody=Guid.NewGuid(),ActorBody=Guid.NewGuid(),Knife=(variant&1)!=0?Guid.NewGuid():Guid.Empty,
  PopulationAgent=(variant&2)!=0?Guid.NewGuid():Guid.Empty,Victim=(variant&4)!=0?new ReceiptFixtures.Actor{Character=Guid.NewGuid()}:null,
  Part=S2BodyPart.Chest,Damage=30,Penetration=0,Cos=1,Mutant=(variant&4)==0};
 byte[] legacy=ReceiptFixtures.Before(h),current=ReceiptFixtures.After(h);
 Need(legacy.SequenceEqual(current),"all existing receipt bytes unchanged "+variant);
 h.BareHands=true;byte[] fist=ReceiptFixtures.After(h);
 Need(!fist.SequenceEqual(legacy)&&fist.Take(legacy.Length).SequenceEqual(legacy),"fist appends distinct style binding "+variant);
 h.ActorBody=Guid.NewGuid();Need(!ReceiptFixtures.After(h).SequenceEqual(fist),"fist binds actor body "+variant);
 h.BareHands=false;Need(ReceiptFixtures.Before(h).SequenceEqual(ReceiptFixtures.After(h)),"old semantics preserved after mutation "+variant);
}
''';s=s[:i]+add+s[i:];p.write_text(s);print('exact legacy receipt fragments added; no runtime source changed')
