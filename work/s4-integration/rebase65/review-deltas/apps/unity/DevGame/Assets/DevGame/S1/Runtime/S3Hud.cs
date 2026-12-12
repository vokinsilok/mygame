--- Mac65
+++ S4-rebased65
@@ -107,5 +107,6 @@
         int tab,auctionMode,auctionDuration=1,groupKind,recruitment,rankPermissions,worldPermissions;
         string adminLotId="",traderId="",catalogId="",saleItem="",auctionItem="",questItem="",depositItem="",lotId="",runId="",groupId="",rankId="",bunkerId="",equipmentId="",containerId="",storedItem="",pointId="storage-main",destinationId="",adminKey="";
-        JObject anonymousAuthor;
+        JObject anonymousAuthor,corpseScopePage;
+        string unresolvedCorpse="",resolvedCorpseRoom="";
         string tradeAction="",quoteTrader="",quoteCatalog="",quoteItem="";
         int quoteQuantity;
@@ -139,5 +140,5 @@
             ResetDiagnosticWarningPaints();
 #endif
-            network=value;serverId=boundServerId??"";view=new JObject();anonymousAuthor=null;loaded=false;pending=null;deliveries.Clear();paintedWarnings.Clear();transferQuote=null;tradeQuote=null;ClearServiceQuote();ClearDataEditConfirmation();catalogEditorStamp="";questEditorStamp="";objectiveEditorStamp="";nextView=0;
+            network=value;serverId=boundServerId??"";view=new JObject();anonymousAuthor=null;corpseScopePage=null;unresolvedCorpse=resolvedCorpseRoom="";loaded=false;pending=null;deliveries.Clear();paintedWarnings.Clear();transferQuote=null;tradeQuote=null;ClearServiceQuote();ClearDataEditConfirmation();catalogEditorStamp="";questEditorStamp="";objectiveEditorStamp="";nextView=0;
             ClearS3PrivateViews();privateOwner=null;privateOwnerPublicId="";
             if(network==null||network.CustomMessagingManager==null||string.IsNullOrEmpty(serverId))return;
@@ -148,4 +149,45 @@
         }
         void OnDestroy(){if(network!=null&&network.CustomMessagingManager!=null)network.CustomMessagingManager.UnregisterNamedMessageHandler("s3-result");}
+        // Отмена только своего local retry; уже принятая миром операция не откатывается.
+        // Mandatory warning deliveries и pending другого экрана сохраняются.
+        public void CancelRequest(Guid exactOperation)
+        {
+            if (exactOperation != Guid.Empty && pending != null && pending.Operation == exactOperation) pending = null;
+        }
+        // Binding — часть immutable wire, args по-прежнему содержат только настоящий carcass UID.
+        public bool RequestPopulation(string action, Guid carcass, Guid operation, string intentBody, string intentAdmission)
+        {
+            ObserveS3PrivateOwner();
+            if(operation==Guid.Empty||carcass==Guid.Empty||!(action=="population-harvest-begin"||action=="population-harvest-cancel"||action=="population-harvest-complete")
+                ||!Guid.TryParse(intentBody,out var body)||body==Guid.Empty||string.IsNullOrEmpty(intentAdmission)||intentAdmission.Length>120||BlocksControl)return false;
+            var args=new JObject{["carcass"]=carcass.ToString("D")};
+            var next=Make(action,args,operation,false);var wire=JObject.Parse(next.Wire);
+            wire["populationBody"]=intentBody;wire["populationAdmission"]=intentAdmission;next.Wire=wire.ToString(Formatting.None);
+            if(pending!=null)
+            {
+                if(pending.Operation!=operation||pending.Wire!=next.Wire)return false;
+                pending.Sent=0;return true;
+            }
+            pending=next;return true;
+        }
+        float nextPopulationHold;
+        // Ephemeral heartbeat не занимает/не заменяет pending и не меняет nextSend/view/deliveries.
+        public bool SendPopulationHold(Guid carcass, S1Player expectedOwner, string admission, string body)
+        {
+            var owner=Game?.LocalPlayer;
+            if(carcass==Guid.Empty||owner==null||owner!=expectedOwner||!owner.IsOwner||!owner.IsSpawned||owner.Avatar==null||!owner.Avatar.Ready.Value||owner.Avatar.Health.Value<=0
+                ||owner.Life.Value!=(int)S2LifeState.Conscious||owner.Sleeping.Value||owner.ArrivalSelectionAllowed.Value||owner.S3ControlBlocked.Value||BlocksControl
+                ||Game.S3ClientAdmissionScope!=admission||owner.PopulationOwner.Value.Admission.ToString()!=admission||owner.PopulationOwner.Value.Body.ToString()!=body
+                ||network==null||network!=Game.Network||!network.IsConnectedClient||network.CustomMessagingManager==null||Time.unscaledTime<nextPopulationHold)return false;
+            nextPopulationHold=Time.unscaledTime+.2f;
+            try
+            {
+                var request=Make("population-harvest-hold",new JObject{["carcass"]=carcass.ToString("D")},Guid.NewGuid(),false);
+                int size=Encoding.UTF8.GetByteCount(request.Wire)*2+32;
+                using(var writer=new FastBufferWriter(size,Allocator.Temp)){writer.WriteValueSafe(request.Wire);network.CustomMessagingManager.SendNamedMessage("s3-command",NetworkManager.ServerClientId,writer,NetworkDelivery.ReliableFragmentedSequenced);}
+                return true;
+            }
+            catch(Exception){return false;}
+        }
         public void Request(string action,JObject args,Guid? operation=null)
         {
@@ -197,10 +239,25 @@
                 var incoming=JObject.Parse(json);if(S(incoming,"server")!=serverId)return;
                 ObserveS3PrivateOwner();
+                if(S(incoming,"type")=="population-command")
+                {
+                    var own=Game?.LocalPlayer;
+                    if(own==null||!own.IsOwner||!own.IsSpawned||own.PopulationOwner.Value.Admission.ToString()!=Game.S3ClientAdmissionScope
+                        ||S(incoming,"admission")!=Game.S3ClientAdmissionScope||S(incoming,"body")!=own.PopulationOwner.Value.Body.ToString()
+                        ||(ulong?)incoming["avatar"]!=own.NetworkObjectId)return;
+                }
                 // Unsolicited delivery не завершает чужой pending и не меняет mandatory warnings.
                 if(S(incoming,"type")=="documents-offer"){ReceiveS3OwnDocuments(incoming);return;}
                 if(S(incoming,"type")=="navigation-update"){ReceiveS3Navigation(incoming);return;}
+                if(S(incoming,"type")=="zone-state"){if(privateOwner!=null&&S(incoming,"clientContext")==clientProjectionContext)ResponseReceived?.Invoke((JObject)incoming.DeepClone());return;}
                 ReceiveS3OwnerProfile(incoming);
                 FilterS3Navigation(incoming);
                 Guid.TryParse(S(incoming,"operation"),out var op);Pending completed=null;
+                if(pending!=null&&pending.Operation==op&&V(view,"worldOperator") is JObject&&
+                    (pending.Action=="admin-change"||pending.Action=="admin-world-profile"||pending.Action=="admin-zone"||pending.Action=="admin-climate"||pending.Action=="admin-zone-calendar"))
+                {
+                    var terminal=V(incoming,"worldEdit");string outcome=S(terminal,"outcome");
+                    if(S(terminal,"operation")!=pending.Operation.ToString("D")||S(terminal,"action")!=pending.Action||outcome!="Accepted"&&outcome!="Rejected")
+                    {LastMessage=S(incoming,"error").Length>0?HumanError(S(incoming,"error")):"Исход изменения ещё не подтверждён. Повтор сохраняет ту же операцию.";pending.Sent=Time.unscaledTime;return;}
+                }
                 if(pending!=null&&pending.Operation==op){completed=pending;pending=null;}
                 if(deliveries.TryGetValue(op,out var delivered)){completed=delivered;deliveries.Remove(op);}
@@ -225,4 +282,7 @@
                     var detail=V(incoming,"detail") as JObject;
                     if(completed?.Action=="admin-reveal")anonymousAuthor=detail?["anonymous_author"] as JObject;
+                    if(completed?.Action=="admin-corpse-scope-view")corpseScopePage=detail?["corpseScope"] as JObject;
+                    if(completed?.Action=="admin-corpse-scope-resolve"){corpseScopePage=null;unresolvedCorpse="";}
+                    if((I(V(view,"settings"),"rights")&4)==0){corpseScopePage=null;unresolvedCorpse=resolvedCorpseRoom="";}
                     if(completed?.Action=="service-quote")ReceiveServiceQuote(detail?["service"] as JObject);
                     else if(completed!=null&&IsPaidService(completed.Action,completed.Args))ClearServiceQuote();
@@ -255,5 +315,5 @@
         void ClearS3PrivateViews()
         {
-            ownerProfile=null;ownerProfileScope="";
+            ownerProfile=null;ownerProfileScope="";corpseScopePage=null;unresolvedCorpse=resolvedCorpseRoom="";
             receivedDocuments.Clear();receivedDocumentTokens.Clear();documentsRecipient=destinationId="";
             view["nearbyDocuments"]=new JArray();view["map"]=new JObject();view.Remove("navigation");
@@ -675,4 +735,32 @@
             if(Button("note-delete:"+S(note,"id"),"Удалить"))Social(group?"DeleteGroupMark":"DeletePersonalNote",new JObject{["mark"]=S(note,"id")});GUILayout.EndHorizontal();
         }
+        void CorpseScopeAdministration(JToken settings,int rights)
+        {
+            if((rights&4)==0){corpseScopePage=null;return;}
+            if(!Fold("admin-corpse-space","Исходное пространство старого тела"))return;
+            GUILayout.Label("Подтверждайте только установленное исходное пространство смерти. Текущее место владельца и совпадение координат не доказывают его. Вещи и срок исчезновения сохраняются.",body);
+            if(Button("corpse-scope-first","Загрузить первые страницы"))Request("admin-corpse-scope-view",new JObject{["afterCorpses"]="",["afterRooms"]=""});
+            if(corpseScopePage==null)return;
+            var corpse=Choose(Rows(corpseScopePage,"corpses"),ref unresolvedCorpse,c=>S(c,"id")+" · смерть "+Date(N(c,"death")),"corpse-scope-body");
+            string nextBody=S(corpseScopePage,"nextCorpses");
+            if(nextBody.Length>0&&Button("corpse-scope-next-bodies","Следующие тела"))Request("admin-corpse-scope-view",new JObject{["afterCorpses"]=nextBody,["afterRooms"]=S(corpseScopePage,"afterRooms")});
+            if(!checks.ContainsKey("corpse-scope-surface"))checks["corpse-scope-surface"]=true;
+            bool surface=Check("corpse-scope-surface","Исходное пространство — поверхность");
+            JObject room=null;
+            if(!surface){
+                room=Choose(Rows(corpseScopePage,"rooms"),ref resolvedCorpseRoom,r=>S(r,"title")+(B(r,"closed")?" · закрыто":""),"corpse-scope-room");
+                string nextRoom=S(corpseScopePage,"nextRooms");
+                if(nextRoom.Length>0&&Button("corpse-scope-next-rooms","Следующие помещения"))Request("admin-corpse-scope-view",new JObject{["afterCorpses"]=S(corpseScopePage,"afterCorpses"),["afterRooms"]=nextRoom});
+            }
+            if(corpse==null){GUILayout.Label("На этой странице нет старых тел с неизвестным пространством.",body);return;}
+            GUILayout.Label("Тело v"+N(corpse,"version")+" · XYZ "+S(corpse,"x")+", "+S(corpse,"y")+", "+S(corpse,"z")+" · исчезнет "+Date(N(corpse,"expires")),body);
+            string reason=Field("corpse-scope-reason","Основание и источник подтверждения исходного пространства","",256);
+            string destination=surface?"Surface":room==null?"":S(room,"id");
+            bool current=N(settings,"revision")==N(corpseScopePage,"revision");
+            if(!current)GUILayout.Label("Настройки мира изменились. Загрузите страницу заново перед подтверждением.",body);
+            bool confirmed=Check("corpse-scope-confirm:"+S(corpse,"id")+":"+N(corpse,"version")+":"+destination+":"+N(settings,"revision"),"Подтверждаю установленное исходное пространство и запись основания в аудит");
+            if(Button("corpse-scope-resolve","Подтвердить пространство тела",current&&confirmed&&destination.Length>0&&reason.Trim().Length>=3))
+                Request("admin-corpse-scope-resolve",new JObject{["corpse"]=S(corpse,"id"),["version"]=N(corpse,"version"),["revision"]=N(settings,"revision"),["space"]=surface?"Surface":"Room",["room"]=surface?"":destination,["reason"]=reason.Trim()});
+        }
         void Administration()
         {
@@ -681,5 +769,7 @@
             if(entry!=null)
             {
-                if(previous!=adminKey)inputs["admin-value"]=S(entry,"value");GUILayout.Label(S(entry,"name")+" · допустимо "+S(entry,"min")+"…"+S(entry,"max")+" "+S(entry,"unit"),body);
+                if(previous!=adminKey)inputs["admin-value"]=S(entry,"value");GUILayout.Label(S(entry,"name")+" · допустимо "+S(entry,"min")+"…"+S(entry,"max")+" "+S(entry,"unit")+
+                    ((bool?)entry["integer"]==true?" · целое число":"")+" · исходное "+S(entry,"initial"),body);
+                if(entry["initial"]!=null&&Button("admin-initial","Подставить исходное значение"))inputs["admin-value"]=S(entry,"initial");
                 string value=Field("admin-value","Новое значение",S(entry,"value"),32),reason=Field("admin-reason","Основание изменения","",256);
                 if(Button("admin-change","Применить изменение",rights!=0)&&DecimalValue(value,out var number))Request("admin-change",new JObject{["revision"]=N(settings,"revision"),["key"]=adminKey,["value"]=number,["reason"]=reason.Trim()});
@@ -705,4 +795,5 @@
                 }
             }
+            CorpseScopeAdministration(settings,rights);
             if((rights&16)==0)anonymousAuthor=null;
             else if(Fold("admin-reveal","Раскрытие анонимного автора")){
@@ -712,7 +803,78 @@
                 if(anonymousAuthor!=null)GUILayout.Label("Автор: "+S(anonymousAuthor,"callsign")+" · "+S(anonymousAuthor,"public_id")+" · "+Date(N(anonymousAuthor,"at")),body);
             }
+            WorldOperatorView(rights);
             DataEditorsView(rights);
             if(Fold("admin-audit","Журнал изменений",true))foreach(var item in Rows("audit").Reverse().Take(50))GUILayout.Label(Date(N(item,"unix"))+" · "+Visible(S(item,"actor"))+" · "+AuditAction(S(item,"action"))+" · "+Visible(S(item,"reason"))+" · "+AuditValue(S(item,"before"))+" → "+AuditValue(S(item,"after")),body);
             if(rights==0)GUILayout.Label("Для этого персонажа локальные административные действия недоступны.",body);
+        }
+
+        static string WorldEventText(string value)=>value=="Emission"?"Выброс":value=="PsiStorm"?"Пси-буря":value=="Reform"?"Переформирование":value;
+        static string WorldWeatherText(string value)
+        {switch(value){case "Clear":return "ясно";case "Cloudy":return "облачно";case "Rain":return "дождь";case "Fog":return "туман";case "Wind":return "ветер";case "Thunderstorm":return "гроза";case "Snow":return "снег";case "Frost":return "мороз";default:return value;}}
+        void WorldOperatorView(int rights)
+        {
+            var world=V(view,"worldOperator") as JObject;if((rights&4)==0||world==null||world.Count==0)return;
+            long revision=N(world,"revision");
+            if(Fold("admin-world-operator","Зона, погода и календарь",true))
+            {
+                GUILayout.Label("Время суток: "+F(world,"hour").ToString("F2",CultureInfo.InvariantCulture)+" · погода: "+WorldWeatherText(S(world,"weather"))+
+                    " · очередь событий: "+Rows(world,"queue").Count(),body);
+                if(world["active"] is JObject active)GUILayout.Label("Сейчас: "+WorldEventText(S(active,"Kind"))+" / "+(S(active,"Phase")=="Warning"?"предупреждение":"вредная фаза")+" · осталось "+(N(active,"remaining")/1000)+" с",body);
+                string reason=Field("world-operator-reason","Основание операции","",256);
+                GUILayout.Label("События проходят общую очередь: предупреждение → вредная фаза. Вред получает только игрок; укрытие и специальная защита проверяются сервером.",small);
+                GUILayout.BeginHorizontal();
+                if(Button("admin-zone-emission","Поставить выброс"))WorldOperatorRequest("admin-zone",revision,reason,new JObject{["command"]="Emission"});
+                if(Button("admin-zone-psi","Поставить пси-бурю"))WorldOperatorRequest("admin-zone",revision,reason,new JObject{["command"]="PsiStorm"});
+                GUILayout.EndHorizontal();
+                bool reform=Check("world-reform-confirm","Подтверждаю одноразовое переформирование: существующие артефакты сохраняются, новые получат устойчивые UID");
+                if(Button("admin-zone-reform","Переформировать поля",reform))WorldOperatorRequest("admin-zone",revision,reason,new JObject{["command"]="Reform"});
+                string hour=Field("world-hour","Новый час суток · 0…24",F(world,"hour").ToString("F2",CultureInfo.InvariantCulture),16);
+                if(Button("admin-climate-time","Установить время суток")&&DecimalValue(hour,out var hours)&&hours>=0&&hours<24)
+                    WorldOperatorRequest("admin-climate",revision,reason,new JObject{["command"]="Time",["weather"]="Clear",["hour"]=hours});
+                string[] weather={"Clear","Cloudy","Rain","Fog","Wind","Thunderstorm","Snow","Frost"};
+                string[] weatherNames={"Ясно","Облачно","Дождь","Туман","Ветер","Гроза","Снег","Мороз"};
+                int weatherIndex=I(new JObject{["value"]=GetInput("world-weather","0")},"value");weatherIndex=Math.Max(0,Math.Min(7,weatherIndex));
+                for(int n=0;n<weather.Length;n++)if(Button("admin-weather-choice:"+n,(weatherIndex==n?"● ":"○ ")+weatherNames[n]))inputs["world-weather"]=n.ToString(CultureInfo.InvariantCulture);
+                GUILayout.Label("Выбрано: "+weatherNames[weatherIndex]+". Погода перейдёт плавно; календарные сроки останутся прежними.",small);
+                if(Button("admin-climate-weather","Начать переход погоды"))WorldOperatorRequest("admin-climate",revision,reason,new JObject{["command"]="Weather",["weather"]=weather[weatherIndex],["hour"]=0});
+                if(Fold("world-profile-groups","Связанные интервалы одной ревизией"))
+                {
+                    WorldProfileGroup(world,revision,reason,"day","День и ночь",new[]{"climate.day.seconds","climate.night.seconds"});
+                    WorldProfileGroup(world,revision,reason,"weather","Переход и интервалы погоды",new[]{"climate.transition.seconds","climate.weather.minimum.seconds","climate.weather.maximum.seconds"});
+                    WorldProfileGroup(world,revision,reason,"event","Фазы и интервалы событий",new[]{"zone.warning.seconds","zone.harm.seconds","zone.emission.minimum.seconds","zone.emission.maximum.seconds","zone.psi.minimum.seconds","zone.psi.maximum.seconds"});
+                    WorldProfileGroup(world,revision,reason,"detector","Поиск и проявление",new[]{"zone.detector.meters","zone.reveal.meters"});
+                }
+                if(Fold("world-calendar","Одноразовые события по календарю МСК"))
+                {
+                    string at=Field("world-calendar-at","Начало · ГГГГ-ММ-ДД ЧЧ:ММ МСК","",32);
+                    GUILayout.Label("Календарь задаёт срок постановки в общую очередь. После остановки мира просроченная запись исполняется один раз; выброс и буря начинают с предупреждения.",small);
+                    foreach(var command in new[]{"Emission","PsiStorm","Reform"})
+                        if(Button("world-calendar-add:"+command,"Назначить: "+(command=="Emission"?"выброс":command=="PsiStorm"?"пси-буря":"переформирование"))&&
+                            DateTime.TryParseExact(at,"yyyy-MM-dd HH:mm",CultureInfo.InvariantCulture,DateTimeStyles.None,out var date))
+                            WorldOperatorRequest("admin-zone-calendar",revision,reason,new JObject{["command"]="Add",["event"]=command,["id"]="",["at"]=new DateTimeOffset(DateTime.SpecifyKind(date,DateTimeKind.Unspecified),TimeSpan.FromHours(3)).ToUnixTimeSeconds()});
+                    foreach(var entry in Rows(world,"calendar"))
+                    {
+                        GUILayout.Label(Date(N(entry,"at"))+" · "+WorldEventText(S(entry,"event"))+" · "+(B(entry,"completed")?"Исполнено":"Ожидает"),body);
+                        if(Button("world-calendar-remove:"+S(entry,"id"),B(entry,"completed")?"Убрать исполненную запись · результат сохранится":"Удалить ожидающую запись"))
+                            WorldOperatorRequest("admin-zone-calendar",revision,reason,new JObject{["command"]="Remove",["event"]="Emission",["id"]=S(entry,"id"),["at"]=0});
+                    }
+                }
+            }
+        }
+        void WorldOperatorRequest(string action,long revision,string reason,JObject args)
+        {args["revision"]=revision;args["reason"]=reason.Trim();Request(action,args);}
+        void WorldProfileGroup(JObject world,long revision,string reason,string id,string title,string[] keys)
+        {
+            if(!Fold("world-profile:"+id,title))return;var values=new JObject();bool valid=true;
+            foreach(string key in keys)
+            {
+                var d=S4ZoneClimateConfiguration.Definitions.Single(x=>x.Key==key);string current=S(world["profile"],key);
+                string stamp=revision.ToString(CultureInfo.InvariantCulture);
+                if(GetInput("world-profile-stamp:"+id,"")!=stamp){foreach(string reset in keys)inputs["world-value:"+reset]=S(world["profile"],reset);inputs["world-profile-stamp:"+id]=stamp;}
+                string value=Field("world-value:"+key,d.Name+" · сейчас "+current+" · "+d.Minimum+"…"+d.Maximum+" "+d.Unit,current,32);
+                if(DecimalValue(value,out var number))values[key]=number;else valid=false;
+            }
+            GUILayout.Label("После подтверждения сохранятся текущая часть суток, доли оставшихся фаз и остатки уже выданного лечения. Прошлая доза и UID не пересчитываются.",small);
+            if(Button("world-profile-apply:"+id,"Применить связанные значения",valid))WorldOperatorRequest("admin-world-profile",revision,reason,new JObject{["values"]=values});
         }
 
