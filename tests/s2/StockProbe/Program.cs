using DevGame.S1;
int checks=0;void Check(bool b,string name){if(!b)throw new Exception(name);Console.WriteLine("PASS "+name);checks++;}
void At(int count,double elapsed,double dt,bool harvest,int expected,double remainder,string name){var r=S2StockRules.Advance(count,elapsed,dt,harvest);Check(r.Count==expected&&Math.Abs(r.ElapsedWorkingSeconds-remainder)<1e-8,name);}
void Reject(Action f,string name){try{f();}catch(ArgumentOutOfRangeException){Check(true,name);return;}throw new Exception("ACCEPTED "+name);}
At(0,0,1799,true,0,1799,"harvest no refill before full working period");
At(0,1799,1,true,2,0,"harvest boundary adds2 rather than resetting5");
At(0,1700,123,true,2,23,"elapsed remainder carried through boundary");
At(0,0,3600,true,4,0,"harvest two periods fixed +4");
At(0,0,5401,true,5,1,"harvest three periods saturate5 keep remainder");
At(4,0,1800,true,5,0,"harvest increment capped without overflow");
At(10,0,0,false,10,0,"legacy NPC10 no workingtime stays10");
At(10,1799,1,false,30,0,"NPC existing10 advances by20 toward100");
At(0,0,7200,false,80,0,"NPC four periods add80");
At(95,1790,20,false,100,10,"NPC saturates100 retains10seconds");
At(100,123,3607,false,100,130,"full NPC retains clock through multiple periods");
At(5,1790,30,true,5,20,"full harvest advances remainder");
var full=S2StockRules.Advance(5,1790,30,true);At(3,full.ElapsedWorkingSeconds,1779,true,3,1799,"consumption from full does not erase refill clock");At(3,full.ElapsedWorkingSeconds,1780,true,5,0,"post consumption same clock reaches next boundary");
var split=S2StockRules.Advance(0,500,1400,false);split=S2StockRules.Advance(split.Count,split.ElapsedWorkingSeconds,5701,false);var together=S2StockRules.Advance(0,500,7101,false);Check(split.Count==together.Count&&split.ElapsedWorkingSeconds==together.ElapsedWorkingSeconds,"workingtime partition independent across restart checkpoints");
var frozen=S2StockRules.Advance(12,987.5,0,false);Check(frozen.Count==12&&frozen.ElapsedWorkingSeconds==987.5,"no wallclock/offline grant when supplied workingtime0");
foreach(bool harvest in new[]{true,false}){var huge=S2StockRules.Advance(0,1799,double.MaxValue,harvest);Check(huge.Count==(harvest?5:100)&&double.IsFinite(huge.ElapsedWorkingSeconds)&&huge.ElapsedWorkingSeconds>=0&&huge.ElapsedWorkingSeconds<1800,"maximum finite interval bounded "+harvest);}
Reject(()=>S2StockRules.Advance(-1,0,0,true),"negative count rejected");Reject(()=>S2StockRules.Advance(6,0,0,true),"harvest over capacity rejected");Reject(()=>S2StockRules.Advance(101,0,0,false),"NPC over capacity rejected");
foreach(var bad in new[]{-1d,1800,double.NaN,double.PositiveInfinity,double.NegativeInfinity})Reject(()=>S2StockRules.Advance(0,bad,0,true),"invalid saved elapsed rejected "+bad);
foreach(var bad in new[]{-1d,double.NaN,double.PositiveInfinity,double.NegativeInfinity})Reject(()=>S2StockRules.Advance(0,0,bad,false),"invalid working interval rejected "+bad);
Console.WriteLine("checks="+checks);
