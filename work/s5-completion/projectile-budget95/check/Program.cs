using System;
using System.Collections.Generic;
using DevGame.S1.Server;

int checks=0;
void Check(bool ok,string name) { if(!ok)throw new Exception(name);checks++; }
var budget=new S5ProjectileBudget();
Check(S5ProjectileBudget.Capacity>=S5ProjectileBudget.MaximumPlayers*(Math.Ceiling(S5ProjectileBudget.MaximumFlightSeconds/S5ProjectileBudget.MinimumFireIntervalSeconds)+1),"documented bound covers current cadence and flight lifetime");
var first=budget.TryReserve(64);
Check(first!=null&&budget.Holds(first)&&budget.Pending==1,"65th live round is no longer globally rejected");
first.Dispose();first.Dispose();
Check(budget.Pending==0&&!budget.Holds(first),"duplicate finally/dispose cannot underflow");
var held=new List<S5ProjectileBudget.Reservation>();
for(int i=0;i<S5ProjectileBudget.Capacity;i++) {
    var pending=budget.TryReserve(0);if(pending==null)throw new Exception("pending commit admitted too early or lost");held.Add(pending);
}
Check(budget.Pending==S5ProjectileBudget.Capacity&&budget.TryReserve(0)==null,"all pending persistence commits occupy slots before launch");
held[0].Dispose();
Check(budget.TryReserve(1)==null,"one committed/live round replaces released pending slot without overflow");
held[1].Dispose();
var replacement=budget.TryReserve(1);
Check(replacement!=null&&budget.TryReserve(1)==null,"failed commit frees exactly one slot");
Check(!new S5ProjectileBudget().Holds(replacement),"foreign budget cannot authorize a launch");
try { using var cancelled=replacement;throw new OperationCanceledException(); } catch(OperationCanceledException) { }
Check(!budget.Holds(replacement)&&budget.Pending==S5ProjectileBudget.Capacity-2,"cancellation/finally releases reservation");
foreach(var item in held)item.Dispose();
Check(budget.Pending==0,"all pending reservations drain");
Check(budget.TryReserve(S5ProjectileBudget.Capacity)==null,"live rounds alone fill capacity");
foreach(int invalid in new[]{-1,S5ProjectileBudget.Capacity+1}) {
    bool rejected=false;try{budget.TryReserve(invalid);}catch(InvalidOperationException e){rejected=e.Message=="S5_PROJECTILE_BUDGET_INVARIANT";}
    Check(rejected,"invalid live count rejected");
}
Check(budget.Pending==0,"invalid admission never changes pending count");
Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(new{status="PURE_RESERVATION_INTERLEAVING_CHECKS_PASS_NOT_CLIENT_LOAD",checks,capacity=S5ProjectileBudget.Capacity,pending=budget.Pending}));
