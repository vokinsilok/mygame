from pathlib import Path
p=Path(__file__).parent/'proposed/apps/unity/DevGame/Assets/DevGame/S1';new=Path(__file__).parent/'source/apps/unity/DevGame/Assets/DevGame/S1'
def change(f,a,b):
 s=f.read_text();assert a in s,(f,a[:70]);f.write_text(s.replace(a,b))
change(p/'Runtime/S3Hud.cs','Rows(world,"queue").Count,body','Rows(world,"queue").Count(),body')
# Same revision can be prepared once before authored content initialization, then once after it.
change(p/'Server/S4LiveConfigurationServer.cs','S4PublishedProfile s4PublishedProfile,s4VehiclePublishedProfile;','S4PublishedProfile s4PublishedProfile,s4VehiclePublishedProfile;\n        S4VehicleSettings s4PreparedVehicleContent;\n        S4ClimateSettings s4PreparedClimateContent;')
change(p/'Server/S4LiveConfigurationServer.cs','current.AdministrationRevision==realm.Administration.Revision)return current;','current.AdministrationRevision==realm.Administration.Revision&&ReferenceEquals(s4PreparedVehicleContent,s4VehicleBaseSettings)&&ReferenceEquals(s4PreparedClimateContent,s4ClimateAuthored))return current;')
change(p/'Server/S4LiveConfigurationServer.cs','s4PublishedProfile=prepared;return prepared;', 's4PreparedVehicleContent=s4VehicleBaseSettings;s4PreparedClimateContent=s4ClimateAuthored;s4PublishedProfile=prepared;return prepared;')
change(p/'Server/S3ProjectionServer.cs','S3Administration.Definitions.Where(d=>S3Administration.Has(admin,worldId,actor,d.Permission))','S3Administration.Definitions.Where(d=>(S4WorldEnabled||!d.Key.StartsWith("zone.",StringComparison.Ordinal)&&!d.Key.StartsWith("climate.",StringComparison.Ordinal))&&S3Administration.Has(admin,worldId,actor,d.Permission))')
change(p/'Server/S3CommandsServer.cs','if(action=="admin-change")entry=S3Administration.Change(', 'if(action=="admin-change"&&!S4WorldEnabled&&S4ZoneClimateConfiguration.Definitions.Any(d=>d.Key==(string)args["key"]))throw new InvalidOperationException("Настройки Зоны доступны в мире S4");\n                    if(action=="admin-change")entry=S3Administration.Change(')
# Keep completed calendar records removable without undoing their durable event/UID/receipt.
change(new/'Server/S4ZoneClimateAdministrationServer.cs','if(entry.Completed)throw new InvalidOperationException("Состоявшееся событие не отменяется");calendar.Remove(entry);','calendar.Remove(entry);')
change(p/'Runtime/S3Hud.cs','if(!B(entry,"completed")&&Button("world-calendar-remove:"+S(entry,"id"),"Удалить ожидающую запись"))','if(Button("world-calendar-remove:"+S(entry,"id"),B(entry,"completed")?"Убрать исполненную запись · результат сохранится":"Удалить ожидающую запись"))')
change(new/'Runtime/S4ZoneClimateConfiguration.cs','b.RadiationMedicineSeconds=b.RadiationMedicineSeconds*b.RadiationMedicineRate/rate;b.PsiMedicineSeconds=b.PsiMedicineSeconds*b.PsiMedicineRate/rate;', 'if(b.RadiationMedicineRate!=rate)b.RadiationMedicineSeconds=b.RadiationMedicineSeconds*b.RadiationMedicineRate/rate;\n                if(b.PsiMedicineRate!=rate)b.PsiMedicineSeconds=b.PsiMedicineSeconds*b.PsiMedicineRate/rate;')
# Typed terminal keeps the existing in-game Pending.Wire/operation for UNKNOWN/queue pressure.
f=new/'Server/S4ZoneClimateAdministrationServer.cs'
change(f,'        void RefreshS4ZoneClimateConfiguration(','''        JObject S4WorldEditReply(JObject request,Guid operation,JObject reply,string outcome,S3Work work=null)
        {
            if(S4WorldEnabled&&IsS4WorldEdit((string)request["action"]))
            {
                if(work?.S4MenuDurableAcknowledged==true){outcome="Accepted";reply["error"]="";reply["message"]=work.Message;}
                reply["worldEdit"]=new JObject{["operation"]=operation.ToString("D"),["action"]=(string)request["action"],["outcome"]=outcome};
            }
            return reply;
        }
        void RefreshS4ZoneClimateConfiguration(''')
change(f,'SendS3(actor,new JObject{["operation"]=operation.ToString("D"),["error"]=error.Message});','SendS3(actor,S4WorldEditReply(request,operation,new JObject{["operation"]=operation.ToString("D"),["error"]=error.Message},error.Message.StartsWith("Нет локального",StringComparison.Ordinal)?"Rejected":"RetrySameOperation"));')
change(f,'SendS3(actor,new JObject{["operation"]=operation.ToString("D"),["error"]="Изменение не подтверждено. Повторите ту же операцию"});','SendS3(actor,S4WorldEditReply(request,operation,new JObject{["operation"]=operation.ToString("D"),["error"]="Изменение не подтверждено. Повторите ту же операцию"},"RetrySameOperation"));')
f=p/'Server/S3WorldServer.cs'
change(f,'SendS3(actor,replay);return;}','SendS3(actor,S4WorldEditReply(request,operation,replay,"Accepted"));return;}')
change(f,'reply["message"]=work.Message;SendS3(actor,reply);','reply["message"]=work.Message;SendS3(actor,S4WorldEditReply(request,operation,reply,"Accepted",work));')
change(f,'catch(InvalidOperationException e){SendS3(actor,new JObject{["operation"]=operation.ToString("D"),["error"]=e.Message});}', 'catch(InvalidOperationException e){SendS3(actor,S4WorldEditReply(request,operation,new JObject{["operation"]=operation.ToString("D"),["error"]=e.Message},"Rejected",work));}')
change(f,'catch(DBConcurrencyException){SendS3(actor,new JObject{["operation"]=operation.ToString("D"),["error"]="Объект изменился. Обновите окно и подтвердите заново"});}', 'catch(DBConcurrencyException){SendS3(actor,S4WorldEditReply(request,operation,new JObject{["operation"]=operation.ToString("D"),["error"]="Объект изменился. Обновите окно и подтвердите заново"},"Rejected",work));}')
change(f,'SendS3(actor,new JObject{["operation"]=operation.ToString("D"),["error"]="Операция не подтверждена. Повторите с тем же идентификатором"});}', 'SendS3(actor,S4WorldEditReply(request,operation,new JObject{["operation"]=operation.ToString("D"),["error"]="Операция не подтверждена. Повторите с тем же идентификатором"},"RetrySameOperation",work));}')
f=p/'Runtime/S3Hud.cs'
change(f,'if(pending!=null&&pending.Operation==op){completed=pending;pending=null;}', '''if(pending!=null&&pending.Operation==op&&V(view,"worldOperator") is JObject&&
                    (pending.Action=="admin-change"||pending.Action=="admin-world-profile"||pending.Action=="admin-zone"||pending.Action=="admin-climate"||pending.Action=="admin-zone-calendar"))
                {
                    var terminal=V(incoming,"worldEdit");string outcome=S(terminal,"outcome");
                    if(S(terminal,"operation")!=pending.Operation.ToString("D")||S(terminal,"action")!=pending.Action||outcome!="Accepted"&&outcome!="Rejected")
                    {LastMessage=S(incoming,"error").Length>0?HumanError(S(incoming,"error")):"Исход изменения ещё не подтверждён. Повтор сохраняет ту же операцию.";pending.Sent=Time.unscaledTime;return;}
                }
                if(pending!=null&&pending.Operation==op){completed=pending;pending=null;}''')
