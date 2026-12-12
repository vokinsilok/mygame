from pathlib import Path
f=Path(__file__).parent/'proposed/apps/unity/DevGame/Assets/DevGame/S1/Runtime/S3Hud.cs';s=f.read_text()
s=s.replace('            DataEditorsView(rights);','            WorldOperatorView(rights);\n            DataEditorsView(rights);')
i=s.index('        void DataEditorsView(int rights)')
s=s[:i]+'''        void WorldOperatorView(int rights)
        {
            var world=V(view,"worldOperator") as JObject;if((rights&4)==0||world==null||world.Count==0)return;
            long revision=N(world,"revision");
            if(Fold("admin-world-operator","Зона, погода и календарь",true))
            {
                GUILayout.Label("Время суток: "+F(world,"hour").ToString("F2",CultureInfo.InvariantCulture)+" · погода: "+S(world,"weather")+
                    " · очередь событий: "+Rows(world,"queue").Count,body);
                if(world["active"] is JObject active)GUILayout.Label("Сейчас: "+S(active,"Kind")+" / "+S(active,"Phase")+" · осталось "+(N(active,"remaining")/1000)+" с",body);
                string reason=Field("world-operator-reason","Основание операции","",256);
                GUILayout.Label("События проходят общую очередь: предупреждение → вредная фаза. Вред получает только игрок; укрытие и специальная защита проверяются сервером.",small);
                GUILayout.BeginHorizontal();
                if(Button("admin-zone-emission","Поставить выброс"))WorldOperatorRequest("admin-zone",revision,reason,new JObject{["command"]="Emission"});
                if(Button("admin-zone-psi","Поставить пси-бурю"))WorldOperatorRequest("admin-zone",revision,reason,new JObject{["command"]="PsiStorm"});
                GUILayout.EndHorizontal();
                bool reform=Check("world-reform-confirm","Подтверждаю одноразовое переформирование: существующие артефакты сохраняются, новые получат устойчивые UID");
                if(Button("admin-zone-reform","Переформировать поля",reform))WorldOperatorRequest("admin-zone",revision,reason,new JObject{["command"]="Reform"});
                string hour=Field("world-hour","Новый час суток · 0…24",F(world,"hour").ToString("F2",CultureInfo.InvariantCulture),16);
                if(Button("admin-climate-time","Установить время суток")&&DecimalValue(hour,out var hours)&&hours>=0&&hours<24)
                    WorldOperatorRequest("admin-climate",revision,reason,new JObject{["command"]="Time",["weather"]="Clear",["hour"]=hours});
                string[] weather={"Clear","Cloudy","Rain","Fog","Wind","Thunderstorm","Snow","Frost"};
                string[] weatherNames={"Ясно","Облачно","Дождь","Туман","Ветер","Гроза","Снег","Мороз"};
                int weatherIndex=I(new JObject{["value"]=GetInput("world-weather","0")},"value");weatherIndex=Math.Max(0,Math.Min(7,weatherIndex));
                for(int n=0;n<weather.Length;n++)if(Button("admin-weather-choice:"+n,(weatherIndex==n?"● ":"○ ")+weatherNames[n]))inputs["world-weather"]=n.ToString(CultureInfo.InvariantCulture);
                GUILayout.Label("Выбрано: "+weatherNames[weatherIndex]+". Погода перейдёт плавно; календарные сроки останутся прежними.",small);
                if(Button("admin-climate-weather","Начать переход погоды"))WorldOperatorRequest("admin-climate",revision,reason,new JObject{["command"]="Weather",["weather"]=weather[weatherIndex],["hour"]=0});
                if(Fold("world-profile-groups","Связанные интервалы одной ревизией"))
                {
                    WorldProfileGroup(world,revision,reason,"day","День и ночь",new[]{"climate.day.seconds","climate.night.seconds"});
                    WorldProfileGroup(world,revision,reason,"weather","Переход и интервалы погоды",new[]{"climate.transition.seconds","climate.weather.minimum.seconds","climate.weather.maximum.seconds"});
                    WorldProfileGroup(world,revision,reason,"event","Фазы и интервалы событий",new[]{"zone.warning.seconds","zone.harm.seconds","zone.emission.minimum.seconds","zone.emission.maximum.seconds","zone.psi.minimum.seconds","zone.psi.maximum.seconds"});
                    WorldProfileGroup(world,revision,reason,"detector","Поиск и проявление",new[]{"zone.detector.meters","zone.reveal.meters"});
                }
                if(Fold("world-calendar","Одноразовые события по календарю МСК"))
                {
                    string at=Field("world-calendar-at","Начало · ГГГГ-ММ-ДД ЧЧ:ММ МСК","",32);
                    GUILayout.Label("Календарь задаёт срок постановки в общую очередь. После остановки мира просроченная запись исполняется один раз; выброс и буря начинают с предупреждения.",small);
                    foreach(var command in new[]{"Emission","PsiStorm","Reform"})
                        if(Button("world-calendar-add:"+command,"Назначить: "+(command=="Emission"?"выброс":command=="PsiStorm"?"пси-буря":"переформирование"))&&
                            DateTime.TryParseExact(at,"yyyy-MM-dd HH:mm",CultureInfo.InvariantCulture,DateTimeStyles.None,out var date))
                            WorldOperatorRequest("admin-zone-calendar",revision,reason,new JObject{["command"]="Add",["event"]=command,["id"]="",["at"]=new DateTimeOffset(DateTime.SpecifyKind(date,DateTimeKind.Unspecified),TimeSpan.FromHours(3)).ToUnixTimeSeconds()});
                    foreach(var entry in Rows(world,"calendar"))
                    {
                        GUILayout.Label(Date(N(entry,"at"))+" · "+S(entry,"event")+" · "+(B(entry,"completed")?"Исполнено":"Ожидает"),body);
                        if(!B(entry,"completed")&&Button("world-calendar-remove:"+S(entry,"id"),"Удалить ожидающую запись"))
                            WorldOperatorRequest("admin-zone-calendar",revision,reason,new JObject{["command"]="Remove",["event"]="Emission",["id"]=S(entry,"id"),["at"]=0});
                    }
                }
            }
        }
        void WorldOperatorRequest(string action,long revision,string reason,JObject args)
        {args["revision"]=revision;args["reason"]=reason.Trim();Request(action,args);}
        void WorldProfileGroup(JObject world,long revision,string reason,string id,string title,string[] keys)
        {
            if(!Fold("world-profile:"+id,title))return;var values=new JObject();bool valid=true;
            foreach(string key in keys)
            {
                var d=S4ZoneClimateConfiguration.Definitions.Single(x=>x.Key==key);string current=S(world["profile"],key);
                string stamp="profile:"+id+":"+revision;
                if(!checks.ContainsKey(stamp)){foreach(string reset in keys)inputs["world-value:"+reset]=S(world["profile"],reset);checks[stamp]=true;}
                string value=Field("world-value:"+key,d.Name+" · сейчас "+current+" · "+d.Minimum+"…"+d.Maximum+" "+d.Unit,current,32);
                if(DecimalValue(value,out var number))values[key]=number;else valid=false;
            }
            GUILayout.Label("После подтверждения сохранятся текущая часть суток, доли оставшихся фаз и остатки уже выданного лечения. Прошлая доза и UID не пересчитываются.",small);
            if(Button("world-profile-apply:"+id,"Применить связанные значения",valid))WorldOperatorRequest("admin-world-profile",revision,reason,new JObject{["values"]=values});
        }

'''+s[i:];f.write_text(s)
