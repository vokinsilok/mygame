from pathlib import Path
R=Path('/Users/vokinsilok/DevGame');D=Path(__file__).parent
paths=['apps/unity/DevGame/Assets/DevGame/S1/Server/S3CommandsServer.cs','apps/unity/DevGame/Assets/DevGame/S1/Server/S3DataEditorServer.cs','apps/unity/DevGame/Assets/DevGame/S1/Runtime/S3Hud.cs']
for path in paths:
 for kind in ['before','proposed']:
  p=D/kind/path;p.parent.mkdir(parents=True,exist_ok=True);assert not p.exists();p.write_bytes((R/path).read_bytes())
p=D/'proposed'/paths[0];s=p.read_text();needle='            if(action=="admin-corpse-scope-view")';i=s.index(needle);s=s[:i]+'''            if(action=="admin-nlr-view"){await ProjectNlrRestriction(work,args);return true;}
            if(action=="admin-nlr-correct"){await CorrectNlrRestriction(work,args);return false;}
'''+s[i:];p.write_text(s)
p=D/'proposed'/paths[1];s=p.read_text();a='void RecordS3DataEdit(S3Work work,string action,string reason,JObject before,JObject after)';assert s.count(a)==1;s=s.replace(a,a[:-1]+',Guid subject=default)');a='Id=work.Operation,Actor=work.Actor,Unix=work.Now,Revision=admin.Revision,Action=action,Reason=reason,Before=before.ToString(Formatting.None),After=after.ToString(Formatting.None)';assert s.count(a)==1;s=s.replace(a,'Id=work.Operation,Actor=work.Actor,Subject=subject,Unix=work.Now,Revision=admin.Revision,Action=action,Reason=reason,Before=before.ToString(Formatting.None),After=after.ToString(Formatting.None)');p.write_text(s)
p=D/'proposed'/paths[2];s=p.read_text();s=s.replace('JObject anonymousAuthor,corpseScopePage;','JObject anonymousAuthor,corpseScopePage,nlrRestrictionPage;')
for a,b in [('anonymousAuthor=null;corpseScopePage=null;unresolvedCorpse=resolvedCorpseRoom="";loaded=false;','anonymousAuthor=null;corpseScopePage=null;nlrRestrictionPage=null;unresolvedCorpse=resolvedCorpseRoom="";loaded=false;'),('ownerProfile=null;ownerProfileScope="";corpseScopePage=null;unresolvedCorpse=resolvedCorpseRoom="";','ownerProfile=null;ownerProfileScope="";corpseScopePage=null;nlrRestrictionPage=null;unresolvedCorpse=resolvedCorpseRoom="";')]:assert a in s;s=s.replace(a,b)
a='                    if(completed?.Action=="admin-corpse-scope-view")';i=s.index(a);s=s[:i]+'''                    if(completed?.Action=="admin-nlr-view"||completed?.Action=="admin-nlr-correct")nlrRestrictionPage=detail?["nlrRestriction"] as JObject;
                    if((I(V(view,"settings"),"rights")&1)==0)nlrRestrictionPage=null;
'''+s[i:]
a='            CorpseScopeAdministration(settings,rights);';assert a in s;s=s.replace(a,'            NlrRestrictionAdministration(settings,rights);\n'+a)
a='        void Administration()';i=s.index(a);method='''        void NlrRestrictionAdministration(JToken settings,int rights)
        {
            if((rights&1)==0){nlrRestrictionPage=null;return;}
            if(!Fold("admin-nlr","Коррекция ограничения NLR"))return;
            string recipient=Field("admin-nlr-recipient","Публичный ID игрока","",64).Trim();
            if(Button("admin-nlr-view","Проверить ограничение NLR",recipient.Length>0))Request("admin-nlr-view",new JObject{["recipient"]=recipient});
            if(nlrRestrictionPage==null||!string.Equals(recipient,S(nlrRestrictionPage,"recipient"),StringComparison.OrdinalIgnoreCase))return;
            if(!B(nlrRestrictionPage,"active")){GUILayout.Label("Активного ограничения NLR нет.",body);return;}
            GUILayout.Label("Ограничение доступа к этому миру до "+Date(N(nlrRestrictionPage,"until"))+". После снятия действует обычный порядок возрождения.",body);
            string reason=Field("admin-nlr-reason","Основание коррекции","",256).Trim();
            bool current=N(settings,"revision")==N(nlrRestrictionPage,"revision");
            if(!current)GUILayout.Label("Настройки изменились. Проверьте ограничение заново.",body);
            bool confirm=Check("admin-nlr-confirm:"+recipient+":"+N(nlrRestrictionPage,"version")+":"+S(nlrRestrictionPage,"operation")+":"+N(settings,"revision"),"Подтверждаю снятие выбранного ограничения и запись основания в аудит");
            if(Button("admin-nlr-correct","Снять ограничение с аудитом",current&&confirm&&reason.Length>=3))Request("admin-nlr-correct",new JObject{["recipient"]=recipient,["version"]=N(nlrRestrictionPage,"version"),["banOperation"]=S(nlrRestrictionPage,"operation"),["revision"]=N(settings,"revision"),["reason"]=reason});
        }
''';s=s[:i]+method+s[i:];p.write_text(s)
print('staged moderation UI/dispatch/audit subject edits; active candidate82 untouched')
