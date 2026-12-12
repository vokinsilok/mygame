from pathlib import Path
R=Path('/Users/vokinsilok/DevGame');D=Path(__file__).parent
paths=['apps/unity/DevGame/Assets/DevGame/S3/Verification/S3GameplayProbe.cs','apps/unity/DevGame/Assets/DevGame/S1/Runtime/S2Controls.cs','apps/unity/DevGame/Assets/DevGame/S3/Presentation/S3GameplayPresentationAdapter.cs']
for path in paths:
 for kind in ['before','proposed']:
  p=D/kind/path;p.parent.mkdir(parents=True,exist_ok=True);assert not p.exists();p.write_bytes((R/path).read_bytes())
p=D/'proposed'/paths[0];s=p.read_text();a='''                bool lost=(bool?)command["allow_ack_lost"]??false;
                if(expected<1''';b='''                bool lost=(bool?)command["allow_ack_lost"]??false;
                if(command["owner_nv_commit"]!=null&&command["owner_nv_commit"].Type!=JTokenType.Boolean)throw new IOException("WEAPON_OWNER_NV_FLAG_INVALID");
                bool ownerNvOnly=(bool?)command["owner_nv_commit"]??false;
                if(ownerNvOnly&&lost)throw new IOException("WEAPON_OWNER_NV_CANNOT_PROVE_LOST_ACK");
                if(expected<1''';assert a in s;s=s.replace(a,b)
a='''                    var context=WeaponTraceContext();weaponTraceBase=weaponTraceScan=context==null?0:(int)context["max_sequence"];''';b='''                    if(ownerNvOnly&&player.LastWeaponOperation.Value.ToString()==operation.ToString("D"))throw new IOException("WEAPON_OWNER_OPERATION_NOT_FRESH");
                    var context=WeaponTraceContext();weaponTraceBase=weaponTraceScan=context==null?0:(int)context["max_sequence"];''';assert a in s;s=s.replace(a,b)
a='''                if(weaponAckProof==null)
                {
                    var context=WeaponTraceContext();'''
b='''                if(ownerNvOnly)
                {
                    if(ownerOperation!=operation.ToString("D")||!ownerChanged)return;
                    if(ownerResult!=1&&ownerResult!=2)return;
                    if(ownerResult!=expected)throw new IOException("WEAPON_OWNER_RESULT_UNEXPECTED");
                    int observedShots=player.Shots.Value-beforeShots,expectedShots=ownerResult==2?0:shotDelta;
                    if(observedShots>expectedShots)throw new IOException("WEAPON_UNEXPECTED_EXTRA_SHOTS");
                    if(observedShots!=expectedShots)return;
                    response=new JObject{["operation"]=operation.ToString("D"),["result"]=(int)ownerResult,["expected_result"]=expected,
                        ["fresh_owner_nv"]=true,["fresh_server_ack_trace"]=false,["owner_nv_changed"]=true,
                        ["owner_nv_before"]=new JObject{["operation"]=weaponBeforeOwnerOperation,["result"]=(int)weaponBeforeOwnerResult},
                        ["owner_nv_after"]=new JObject{["operation"]=ownerOperation,["result"]=(int)ownerResult},
                        ["new_timer_observed"]=weaponPendingObserved,["maximum_action_end"]=weaponMaximumActionEnd,["shots_delta"]=observedShots,
                        ["sent_aim"]=new JObject{["x"]=weaponSentAim.x,["y"]=weaponSentAim.y,["z"]=weaponSentAim.z}};
                    Finish(ownerResult==1?"weapon_action_owner_confirmed":"weapon_action_owner_rejected");return;
                }
                if(weaponAckProof==null)
                {
                    var context=WeaponTraceContext();''';assert a in s;s=s.replace(a,b);p.write_text(s)
p=D/'proposed'/paths[1];s=p.read_text();assert 'Открыть / закрыть затвор M700' in s;s=s.replace('Открыть / закрыть затвор M700','Открыть / закрыть затвор').replace('Перезарядить / снарядить M700','Перезарядить / снарядить');p.write_text(s)
p=D/'proposed'/paths[2];s=p.read_text();a='''FireMode = m700 ? (actor.WeaponBolt.Value == (byte)S3BoltState.Open ? "Затвор открыт" : "Затвор закрыт") : rifle ? "Одиночный" : "",''';b='''FireMode = m700 ? (actor.WeaponBolt.Value == (byte)S3BoltState.Open ? "Затвор открыт" : "Затвор закрыт") : rifle ? (actor.WeaponBolt.Value == (byte)S3BoltState.Open ? "Затвор открыт" : "Одиночный") : "",''';assert a in s;s=s.replace(a,b);p.write_text(s)
print('staged explicit fresh owner-NV verification mode, existing fault-trace mode retained; K1 controls/HUD wording corrected')
