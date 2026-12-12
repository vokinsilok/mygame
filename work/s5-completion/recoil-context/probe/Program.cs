using DevGame.S1;
using System.Text.Json;
int checks=0;
void Need(bool v,string label){if(!v)throw new Exception(label);checks++;}
float Kick(S1ItemTemplate w,byte stance=0,int weight=12000,int limit=30000,float h=100,float m=100,float arms=1)=>S5WeaponRecoil.Degrees(w,stance,weight,limit,h,m,arms);
foreach(var weapon in new[]{S1ItemTemplate.Rifle,S1ItemTemplate.M700}){
 float standing=Kick(weapon),crouch=Kick(weapon,1),prone=Kick(weapon,2);
 Need(standing>crouch&&crouch>prone&&prone>0,"posture support");
 Need(Kick(weapon,weight:30000)>standing,"load increases kick");
 Need(Kick(weapon,weight:60000)>Kick(weapon,weight:30000),"overload bounded penalty");
 Need(Kick(weapon,weight:int.MaxValue)==Kick(weapon,weight:60000),"load bounded");
 Need(Kick(weapon,h:20)>standing,"worn weapon penalty");
 Need(Kick(weapon,arms:2)>standing,"injury penalty");
 Need(Kick(weapon,2,60000,30000,1,100,100)<=8,"extreme kick bounded");
 foreach(float bad in new[]{float.NaN,float.PositiveInfinity,float.NegativeInfinity}){
  Need(Kick(weapon,h:bad)==0,"bad H");Need(Kick(weapon,m:bad)==0,"bad M");Need(Kick(weapon,arms:bad)==0,"bad injury");
 }
 Need(Kick(weapon,h:0)==0&&Kick(weapon,m:0)==0,"broken weapon");
 Need(Kick(weapon,3)==0&&Kick(weapon,weight:-1)==0&&Kick(weapon,limit:0)==0,"invalid posture and weights");
}
Need(Kick(S1ItemTemplate.M700)>Kick(S1ItemTemplate.Rifle),"weapon profiles distinct");
Need(Kick(S1ItemTemplate.Knife)==0&&Kick(S1ItemTemplate.Food)==0,"non firearm no kick");
Console.WriteLine(JsonSerializer.Serialize(new{checks,status="PURE_RECOIL_INVARIANTS_PASS_NOT_NATIVE_OR_GAME"}));
