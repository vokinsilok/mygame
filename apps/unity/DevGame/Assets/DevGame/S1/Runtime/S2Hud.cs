using System;
using System.Linq;
using UnityEngine;
using Newtonsoft.Json.Linq;
using DevGame.S2.Communication;
namespace DevGame.S1
{
    public sealed class S2Hud : MonoBehaviour
    {
        public S1Game Game;
        public bool Open {get;private set;}
        Guid selected;
        S2BodyPart part=S2BodyPart.Chest;
        ulong target=ulong.MaxValue;
        Vector2 scroll;
        float scrollViewportHeight;
        static readonly string[] TabLabels={"Вещи / лечение","Изготовление","Рация","Персонажи","Связь","Профиль","Настройки","Мир / RP"};
        int tab;
        bool workbenchDeclared;float nextWorkbenchPulse;
#if DEVELOPMENT_BUILD || UNITY_EDITOR
        public void PresentVerificationTab(int value){if(Environment.GetEnvironmentVariable("DEVGAME_SYNTHETIC_TEST")!="1")return;tab=Mathf.Clamp(value,0,7);Open=true;ResetMenu();}
#endif
        int radioFrequencyKhz=30000;
        readonly S2HudNavigation navigation=new S2HudNavigation();
        bool KeyCapture=>S2SettingsPanel.IsCapturing||(Game?.CommunicationOverlay?.IsCapturing??false);
        string callsign = "", biography = "";
        int appearance, skin, hair;
        bool profileLoaded, profileConfirm, giveUpConfirm;
        S1Player profileOwner;
        S3Hud profileSource;
        string profilePublicId="",profileScope="";
        void ResetProfileEditor(){profileLoaded=false;profileConfirm=false;callsign=biography="";appearance=skin=hair=0;}
        void TrackProfileOwner(S1Player player)
        {
            var source=Game!=null?Game.GetComponent<S3Hud>():null;
            string publicId=player?.PublicId.Value.ToString()??"",scope=source!=null?source.OwnerProfileScope(player):"";
            if(ReferenceEquals(player,profileOwner)&&ReferenceEquals(source,profileSource)&&publicId==profilePublicId&&scope==profileScope)return;
            ResetProfileEditor();profileOwner=player;profileSource=source;profilePublicId=publicId;profileScope=scope;
        }
        void HydrateProfile(S1Player player)
        {
            TrackProfileOwner(player);if(profileLoaded||profileSource==null||profileScope.Length==0)return;
            var profile=profileSource.ReadOwnerProfile(player,profileScope);if(profile==null)return;
            callsign=(string)profile["callsign"];biography=(string)profile["biography"];
            appearance=(int)profile["appearance"];skin=(int)profile["skin"];hair=(int)profile["hair"];
            profileConfirm=false;profileLoaded=true;
        }
        S1Player confirmationPlayer;int confirmationLife=int.MinValue;
        void TrackConfirmationEpisode(S1Player player){int life=player==null?int.MinValue:player.Life.Value;if(confirmationPlayer!=player||confirmationLife!=life){giveUpConfirm=false;confirmationPlayer=player;confirmationLife=life;}}
        void ResetMenu(){giveUpConfirm=false;navigation.Reset();}
        public void OpenTab(int value){tab=Mathf.Clamp(value,0,7);Open=true;ResetMenu();Game?.SuppressActionsUntilReleased();}
        public void Close(){Open=false;ResetMenu();if(workbenchDeclared)Game?.LocalPlayer?.Request(S2Action.WorkbenchWindow,target:0);workbenchDeclared=false;Game?.SuppressActionsUntilReleased();}
        void OnDisable(){if(workbenchDeclared)Game?.LocalPlayer?.Request(S2Action.WorkbenchWindow,target:0);workbenchDeclared=false;ResetMenu();if(S2SettingsPanel.IsCapturing)S2SettingsPanel.CancelCapture();Game?.CommunicationOverlay?.CancelCapture();}
        JArray lootItems;
        ulong lootTarget = ulong.MaxValue;
        public void ReceiveLoot(string json)
        {
            if(json==null||json.Length>16000)return;
            try { var value=JObject.Parse(json);lootItems=value["items"] as JArray;lootTarget=(ulong?)value["target_client"]??ulong.MaxValue; }
            catch(Exception){lootItems=null;}
        }
        static readonly string[] BodyNames={"Голова","Грудь","Живот","Левая рука","Правая рука","Левая нога","Правая нога"};
        void Update()
        {
#if !UNITY_SERVER
            var player=Game?.LocalPlayer;TrackProfileOwner(player);TrackConfirmationEpisode(player);if(player==null)return;
            if(player.ArrivalSelectionAllowed.Value&&Game.GetComponent<S3Hud>()?.ReadSection("spawns")==null&&Application.isFocused){if(Input.GetKeyDown(KeyCode.Return))player.Request(S2Action.ChooseArrival,target:0);if(Input.GetKeyDown(KeyCode.Alpha1))player.Request(S2Action.ChooseArrival,target:1);if(Input.GetKeyDown(KeyCode.Alpha2))player.Request(S2Action.ChooseArrival,target:2);}
            if(Game.Presentation?.IsActive!=true&&Application.isFocused&&!KeyCapture&&Input.GetKeyDown(S2Controls.Current.Inventory)&&(!Open||!S2HudNavigation.EditingText)){Open=!Open;ResetMenu();player.Avatar.SetPresentationBlocked(Open||Game.S3Blocking);}
            player.Avatar.SetPresentationBlocked(Open||player.ArrivalSelectionAllowed.Value||Game.S3Blocking||(Game.Presentation?.BlocksInput??false));
            bool workshop=Open&&tab==1&&Application.isFocused;
            if(workshop&&(!workbenchDeclared||Time.unscaledTime>=nextWorkbenchPulse)){player.Request(S2Action.WorkbenchWindow,target:1);workbenchDeclared=true;nextWorkbenchPulse=Time.unscaledTime+.5f;}
            else if(!workshop&&workbenchDeclared){player.Request(S2Action.WorkbenchWindow,target:0);workbenchDeclared=false;}
            if(Game.Communication?.Microphone!=null) Game.Communication.Microphone.GameplayInputAllowed=!Open&&!(Game.Presentation?.BlocksInput??false)&&Application.isFocused&&Cursor.lockState==CursorLockMode.Locked;
            if((!Open||tab!=5)&&Game.GetComponent<S2PresentationController>()?.Preview!=null)Game.GetComponent<S2PresentationController>().Preview.HidePreview();
            if(Open&&!KeyCapture&&Input.GetKeyDown(KeyCode.Escape)){Open=false;ResetMenu();player.Avatar.SetPresentationBlocked(Game.S3Blocking);}
#endif
        }
        void OnGUI()
        {
            var p=Game?.LocalPlayer;TrackProfileOwner(p);TrackConfirmationEpisode(p);if(p==null||Game.S3Blocking)return;
            using(S3LegacyGuiTheme.Apply())DrawLegacyHud(p);
        }
        void DrawLegacyHud(S1Player p)
        {
            if(Game.Presentation?.IsActive!=true)GUI.Label(new Rect(520,20,700,32),"Сытость "+p.Hunger.Value.ToString("F0")+" · Вода "+p.Thirst.Value.ToString("F0")+" · Выносливость "+p.Stamina.Value.ToString("F0")+"/"+p.StaminaMaximum.Value.ToString("F0")+" · Кровь "+p.Blood.Value.ToString("F0")+" мл");
            if(p.ActionEnds.Value>Game.Network.ServerTime.Time)GUI.Label(new Rect(520,52,600,30),"Действие: осталось "+(p.ActionEnds.Value-Game.Network.ServerTime.Time).ToString("F1")+" с · бег, травма или смена действия прерывают");
            if(p.ArrivalSelectionAllowed.Value&&Game.GetComponent<S3SpawnPanel>()?.DrawArrival(p)==true)return;
            if(p.ArrivalSelectionAllowed.Value){
                var entry=new Rect((Screen.width-650)/2,210,650,260);GUI.color=S3LegacyGuiTheme.Back;GUI.DrawTexture(entry,Texture2D.whiteTexture);GUI.color=Color.white;
                GUILayout.BeginArea(entry,GUI.skin.box);GUILayout.Label("Первый вход после перезапуска мира · Enter продолжить · 1/2 лагеря");
                GUILayout.Label("Продолжите на прежнем месте или выберите доступный лагерь. Здоровье, вещи и ограничения сохраняются.");
                if(GUILayout.Button("Продолжить на месте выхода"))p.Request(S2Action.ChooseArrival,target:0);
                if(GUILayout.Button("Войти на заставе"))p.Request(S2Action.ChooseArrival,target:1);
                if(GUILayout.Button("Войти в запасном лагере"))p.Request(S2Action.ChooseArrival,target:2);
                GUILayout.Label(p.Message.Value.ToString());GUILayout.EndArea();return;
            }
            if(!Open){
                if(p.Life.Value!=(int)S2LifeState.Conscious){
                    var status=new Rect((Screen.width-660)/2,320,660,100);
                    GUI.color=S3LegacyGuiTheme.Back;GUI.DrawTexture(status,Texture2D.whiteTexture);GUI.color=Color.white;
                    string text=p.Life.Value==(int)S2LifeState.Unconscious?"Без сознания. Движение и самолечение недоступны.\nНужна помощь другого персонажа. F8 → F4: ожидание помощи или отказ от спасения после 180 с.":"Персонаж погиб.\nF8 → F4: выбор места возрождения после окончания таймера.";
                    GUI.Label(new Rect(status.x+14,status.y+10,status.width-28,status.height-20),text,S3LegacyGuiTheme.Warning);
                }
                return;
            }
            float width=Mathf.Min(1100,Screen.width-40),height=Mathf.Min(740,Screen.height-80);
            float exitWidth=Mathf.Min(240,Screen.width-40);
            float exitHeight=Mathf.Max(32,GUI.skin.button.CalcHeight(new GUIContent("Покинуть мир"),exitWidth));
            if(GUI.Button(new Rect(Screen.width-exitWidth-20,12,exitWidth,exitHeight),"Покинуть мир")){Game.BeginShutdown();if(!Application.isEditor)Application.Quit();return;}
            int previousTab=tab;
            bool priorEnabled=GUI.enabled,capturedThisEvent=KeyCapture;
            if(S2SettingsPanel.IsCapturing)S2SettingsPanel.ProcessCaptureEvent();else if(Game.CommunicationOverlay?.IsCapturing??false)Game.CommunicationOverlay.ProcessCaptureEvent();
            if(capturedThisEvent||KeyCapture)GUI.enabled=false;
            navigation.Begin(ref tab,ref scroll,scrollViewportHeight>0?scrollViewportHeight:height-140,KeyCapture);
            var panel=new Rect((Screen.width-width)/2,60,width,height);
            GUI.color=S3LegacyGuiTheme.Back;GUI.DrawTexture(panel,Texture2D.whiteTexture);GUI.color=Color.white;
            GUILayout.BeginArea(panel,GUI.skin.box);
            GUILayout.Label("Выживание · уровень "+p.Level.Value+" · F1–F8 вкладки · ↑↓ выбор · Enter действие · I / Escape закрыть",S3LegacyGuiTheme.Heading);
            if(p.Life.Value!=(int)S2LifeState.Conscious)GUILayout.Label(p.Life.Value==(int)S2LifeState.Unconscious?"БЕЗ СОЗНАНИЯ · нужна помощь другого персонажа":"ПЕРСОНАЖ ПОГИБ · возрождение на вкладке Персонажи",S3LegacyGuiTheme.Warning);
            GUILayout.Label(navigation.FocusHint,S3LegacyGuiTheme.MutedLabel);
            GUILayout.Label(p.Message.Value.ToString());
            float tabWidth=(width-GUI.skin.box.padding.horizontal)/TabLabels.Length-GUI.skin.button.margin.horizontal;
            float toolbarHeight=TabLabels.Max(label=>GUI.skin.button.CalcHeight(new GUIContent(label),Mathf.Max(1,tabWidth)));
            tab=GUILayout.Toolbar(tab,TabLabels,GUILayout.Height(Mathf.Ceil(toolbarHeight)));
            if(previousTab!=tab)giveUpConfirm=false;
            scroll=GUILayout.BeginScrollView(scroll);
            if(tab==0||tab==1){
                foreach(var item in p.Items){
                    if(item.Parent.Length>0&&item.Parent.ToString()!=Guid.Empty.ToString("D"))continue;
                    bool isSelected=Guid.TryParse(item.Id.ToString(),out var id)&&id==selected;
                    if(S2HudNavigation.ButtonWithKey("item:"+item.Id.ToString(),(isSelected?"▸ ":"")+Name((S1ItemTemplate)item.Template)+" ×"+item.Quantity+" · состояние "+item.Condition.ToString("F0")+"/"+item.Maximum.ToString("F0")+((S1ItemSlot)item.Slot==S1ItemSlot.Hands?" · в руках":"")))selected=id;
                }
                GUILayout.BeginHorizontal();
                if(S2HudNavigation.Button("Взять в руки"))p.Request(S2Action.Hands,selected);
                if(S2HudNavigation.Button("Убрать из рук"))p.Request(S2Action.Hands);
                if(S2HudNavigation.Button("Надеть / закрепить"))p.Request(S2Action.Equip,selected,1);
                if(S2HudNavigation.Button("Снять в рюкзак"))p.Request(S2Action.Equip,selected,0);
                GUILayout.EndHorizontal();
                if(tab==0){
                    GUILayout.Label("Шок "+p.Shock.Value.ToString("F0")+" · боль "+p.Pain.Value.ToString("F0")+" · усталость "+p.Fatigue.Value.ToString("F0")+" · температура "+p.Temperature.Value.ToString("F1")+" °C · мокрая одежда "+p.Wetness.Value.ToString("F0")+"% · кислород "+p.Oxygen.Value.ToString("F0")+" с");
                    string disease="";if((p.Diseases.Value&1)!=0)disease+=" пищевое отравление";if((p.Diseases.Value&2)!=0)disease+=" раневая инфекция";if((p.Diseases.Value&4)!=0)disease+=" переохлаждение";
                    GUILayout.Label(p.Sleeping.Value?"Персонаж спит. Проснитесь или попросите другого игрока разбудить вас.":disease.Length>0?"Болезни:"+disease:"Признаков болезни нет");
                    string[] parts=BodyNames.Select((name,index)=>name+(p.BodyHealth.Count==7?" "+p.BodyHealth[index].ToString("F0")+"/"+S2Vitals.Maximum((S2BodyPart)index)+(p.BodyBleeding[index]>0?" · кровотечение":"")+((p.Fractures.Value&(1<<index))!=0?((p.StabilizedFractures.Value&(1<<index))!=0?" · шина":" · перелом"):""):"")).ToArray();
                    part=(S2BodyPart)S2HudNavigation.SelectionGrid((int)part,parts,4);
                    if(S2HudNavigation.Button("Применить к себе"))p.Request(S2Action.Use,selected,ulong.MaxValue,part);
                    if(S2HudNavigation.Button("Помочь выбранному персонажу"))p.Request(S2Action.Aid,selected,target,part);
                    if(S2HudNavigation.Button("Реанимация · после стабилизации"))p.Request(S2Action.Revive,selected,target,part);
                    if(S2HudNavigation.Button("Услуга медика на посту · свой меднабор"))p.Request(S2Action.StationTreatment,selected,ulong.MaxValue,part);
                    if(S2HudNavigation.Button("Оборудованное лечение выбранного · нужен навык 10/40"))p.Request(S2Action.StationTreatment,selected,target,part);
                    GUILayout.BeginHorizontal();if(S2HudNavigation.Button("Спать на заставе"))p.Request(S2Action.Sleep);if(S2HudNavigation.Button("Проснуться"))p.Request(S2Action.Wake);GUILayout.EndHorizontal();
                }else{
                    GUILayout.Label("Навыки: изготовление "+p.CraftingSkill.Value+" · ремонт "+p.RepairSkill.Value+" · медицина "+p.MedicineSkill.Value);
                    GUILayout.Label("Задания мастерской: "+(p.SurvivalQuest.Value==1?"Изготовить и принести собственный бинт":p.SurvivalQuest.Value==3?"Принести две единицы металла":p.SurvivalQuest.Value==4?"Оба задания выполнены":"Новое задание у оператора"));
                    if(S2HudNavigation.Button("Получить следующее задание у оператора"))p.Request(S2Action.AcceptMission);
                    if(S2HudNavigation.Button("Сдать задание оператору"))p.Request(S2Action.CompleteMission,selected);
                    GUILayout.Label("Материалы у дороги. Изготовление требует верстака; ремонт — набора в руках и металла.");
                    string[] sources={"Собрать ткань","Собрать металл","Найти ремонтный набор","Набрать необработанную воду у резервуара","Собрать пищу у дороги · нужна обработка"};
                    for(ulong i=0;i<(ulong)sources.Length;i++){ulong source=i;if(S2HudNavigation.Button(sources[i]))p.Request(S2Action.Gather,Guid.Empty,source);}
                    if(S2HudNavigation.Button("Сделать бинт из выбранной ткани · 2 ед."))p.Request(S2Action.CraftBandage,selected);
                    if(S2HudNavigation.Button("Отменить изготовление"))p.Request(S2Action.CancelCraft);
                    if(S2HudNavigation.Button("Сделать меднабор · навык 10 · ткань 2 + металл 1"))p.Request(S2Action.CraftMedkit,selected);
                    if(S2HudNavigation.Button("Очистить воду / обработать пищу · 5 с"))p.Request(S2Action.ProcessNutrition,selected);
                    if(S2HudNavigation.Button("Полевой ремонт К-1"))p.Request(S2Action.Repair,selected);
                    GUILayout.Label("Профессиональный ремонт: набор в руках, выбранная вещь и материалы. Навык 10 для простых вещей, 40 для К-1, брони и разрушенных вещей. Стойте у верстака и сохраняйте это окно открытым.");
                    var repairTarget=p.ItemViews.FirstOrDefault(x=>x.Id.ToString()==selected.ToString("D"));
                    if(repairTarget.Id.Length>0){try{var quote=S2RepairCatalog.Variant((S1ItemTemplate)repairTarget.Template);GUILayout.Label("Выбранный ремонт: "+quote.MoneyCost+" ₽ · ткань "+S2RepairCatalog.MaterialCount(quote.ClothCount,p.RepairSkill.Value*p.RepairSkill.Value*50)+" · металл "+S2RepairCatalog.MaterialCount(quote.MetalCount,p.RepairSkill.Value*p.RepairSkill.Value*50)+" · ремонтный набор 1");}catch(InvalidOperationException){GUILayout.Label("Для выбранной вещи нет ремонта на этом столе");}}
                    if(S2HudNavigation.Button("Отремонтировать выбранную вещь на столе"))p.Request(S2Action.ProfessionalRepair,selected);
                }
            }else if(tab==2){
                GUILayout.Label("Торговля, банк, аукцион и задания доступны на вкладке Мир / RP (F8).");
                GUILayout.Label("Частота рации: "+radioFrequencyKhz+" кГц · шаг10кГц");
                radioFrequencyKhz=S2HudNavigation.IntSlider(radioFrequencyKhz/10,3000,8000,"Частота рации")*10;
                if(S2HudNavigation.ButtonWithKey("radio:apply","Рация вкл/выкл · "+radioFrequencyKhz+" кГц"))p.Request(S2Action.Radio,Guid.Empty,(ulong)radioFrequencyKhz);
            }else if(tab==3){
                GUILayout.Label("Действия с другим персонажем требуют близости; имён над головой нет.");
                foreach(var other in FindObjectsByType<S1Player>(FindObjectsSortMode.None).Where(x=>x!=p&&x.IsSpawned&&Vector3.Distance(x.transform.position,p.transform.position)<4))
                    if(S2HudNavigation.ButtonWithKey("player:"+other.InteractionClient.Value,(target==other.InteractionClient.Value?"▸ ":"")+other.Callsign.Value.ToString()+" · "+((S2LifeState)other.Life.Value==S2LifeState.Conscious?"в сознании":(S2LifeState)other.Life.Value==S2LifeState.Unconscious?"без сознания":"мёртв")))target=other.InteractionClient.Value;
                if(S2HudNavigation.Button("Разбудить выбранного спящего"))p.Request(S2Action.Wake,target:target);
                if(S2HudNavigation.Button("Осмотреть вещи выбранного бессознательного"))p.Request(S2Action.LootUnconscious,Guid.Empty,target);
                if(lootItems!=null){var ownedIds=new System.Collections.Generic.HashSet<string>(p.ItemViews.Select(x=>x.Id.ToString()),StringComparer.Ordinal);foreach(JObject row in lootItems) {
                    if(!Guid.TryParse((string)row["id"],out var loot)||ownedIds.Contains(loot.ToString("D")))continue;
                    string name=(string)row["name"];
                    if(Enum.TryParse<S1ItemTemplate>(name,out var template))name=Name(template);
                    if(S2HudNavigation.ButtonWithKey("loot:"+loot.ToString("D"),"Забрать: "+name+" ×"+(int?)row["quantity"]))p.Request(lootTarget==ulong.MaxValue?S2Action.LootCorpse:S2Action.LootUnconscious,loot,lootTarget);
                }}
                if(S2HudNavigation.Button("Осмотреть ближайшее тело"))p.Request(S2Action.LootCorpse);
                if(p.Life.Value==(int)S2LifeState.Unconscious){giveUpConfirm=S2HudNavigation.Toggle(giveUpConfirm,"Подтверждаю отказ от спасения и обычную смерть");if(giveUpConfirm&&S2HudNavigation.Button("Отказаться от спасения после180с")){giveUpConfirm=false;p.Request(S2Action.GiveUp);}}
                if(p.Life.Value==(int)S2LifeState.Dead&&Game.GetComponent<S3SpawnPanel>()?.DrawRespawn(p)!=true){
                    GUILayout.Label("До возрождения: "+Math.Max(0,p.RespawnAt.Value-DateTimeOffset.UtcNow.ToUnixTimeSeconds())+" с. Комплект: базовый, бесплатно.");
                    if(S2HudNavigation.Button("Возродиться на заставе"))p.Request(S2Action.Respawn,Guid.Empty,0);
                    if(S2HudNavigation.Button("Возродиться в запасном лагере"))p.Request(S2Action.Respawn,Guid.Empty,1);
                }
            }else if(tab==4){
                GUILayout.Label("Общение: локальная речь, серверный текст и личные сообщения. Голос включается вручную в панели справа.");
            }else if(tab==7){Game.GetComponent<S3Hud>()?.Draw();
                Game.GetComponent<S3SpawnPanel>()?.DrawPurchases();
            }else if(tab==6){S2SettingsPanel.Draw(p,Game);
            }else{
                HydrateProfile(p);
                GUILayout.BeginHorizontal();GUILayout.BeginVertical(GUILayout.Width(width*.55f));
                GUILayout.Label("Публичный ID: "+p.PublicId.Value.ToString());
                if(!profileLoaded)GUILayout.Label("Полные данные профиля пока недоступны. Сохранение станет доступно после их загрузки.");
                bool profileEnabled=GUI.enabled;GUI.enabled=profileEnabled&&profileLoaded;
                GUILayout.Label("Позывной");GUI.SetNextControlName("S2TextCallsign");callsign=GUILayout.TextField(callsign,24);if(S2HudNavigation.Button("Редактировать позывной"))GUI.FocusControl("S2TextCallsign");
                GUILayout.Label("Биография");GUI.SetNextControlName("S2TextBiography");biography=GUILayout.TextArea(biography,256);if(S2HudNavigation.Button("Редактировать биографию"))GUI.FocusControl("S2TextBiography");
                GUILayout.Label("Вариант лица: "+appearance);appearance=S2HudNavigation.IntSlider(appearance,0,7,"Лицо");
                GUILayout.Label("Оттенок кожи: "+skin);skin=S2HudNavigation.IntSlider(skin,0,7,"Тон кожи");
                GUILayout.Label("Вариант волос: "+hair);hair=S2HudNavigation.IntSlider(hair,0,15,"Причёска");
                GUILayout.Label("Первое оформление бесплатно. Последующие изменения: позывной500 ₽, внешность1000 ₽, раз в7дней у оператора. ID и прогресс сохраняются.");
                profileConfirm=S2HudNavigation.Toggle(profileConfirm,"Подтверждаю выбранные изменения и указанную игровую плату");
                GUI.enabled=profileEnabled&&profileLoaded&&profileConfirm;
                if(S2HudNavigation.Button("Сохранить профиль у оператора")) {TrackProfileOwner(p);if(profileLoaded&&profileConfirm){p.RequestProfile(callsign,biography,appearance,skin,hair);profileConfirm=false;}}
                GUI.enabled=profileEnabled;
                GUILayout.EndVertical();
                var preview=Game.GetComponent<S2PresentationController>()?.Preview;
                if(preview!=null){if(profileLoaded){preview.ShowPreview(appearance,skin,hair);if(preview.Texture!=null)GUILayout.Box(preview.Texture,GUILayout.Width(280),GUILayout.Height(340));}else preview.HidePreview();}
                GUILayout.EndHorizontal();
            }
            GUILayout.EndScrollView();
            if(Event.current.type==EventType.Repaint){scrollViewportHeight=Mathf.Max(32,GUILayoutUtility.GetLastRect().height);navigation.UpdateHudViewport(scrollViewportHeight,ref scroll);}
            GUILayout.EndArea();

            if(Game.CommunicationOverlay!=null){
                var overlay=Game.CommunicationOverlay;
                overlay.NavigationButton=(key,text)=>S2HudNavigation.ButtonWithKey(key,text);
                overlay.NavigationToggle=(key,value,text)=>S2HudNavigation.ButtonWithKey(key,(value?"☑ ":"☐ ")+text)?!value:value;
                overlay.NavigationSelectionGrid=(key,value,labels,columns)=>S2HudNavigation.SelectionGrid(value,labels,columns,key);
                overlay.NavigationTextField=(key,value,max)=>{string control="S2Text"+key;GUI.SetNextControlName(control);string edited=GUILayout.TextField(value,max);if(S2HudNavigation.ButtonWithKey("edit:"+key,key=="ChatRecipient"?"Ввести ID адресата":"Ввести сообщение"))GUI.FocusControl(control);return edited;};
                overlay.NavigationSlider=(key,value,min,max,step)=>S2HudNavigation.FloatSlider(value,min,max,step,key);
                overlay.NavigationScroll=(value,heightValue)=>navigation.ResolveScroll("communication",value,heightValue);
                overlay.NavigationRegion=begin=>S2HudNavigation.SetRegion(begin?"communication":"hud");
                overlay.Visible=Open&&tab==4;if(!overlay.Visible)overlay.CancelCapture();overlay.Draw();
            }
            if(tab!=6&&S2SettingsPanel.IsCapturing)S2SettingsPanel.CancelCapture();
            navigation.End();GUI.enabled=priorEnabled;
        }
        public static string Name(S1ItemTemplate type)
        {
            if(S1InventoryCatalog.IsZoneEquipment(type))return S1InventoryCatalog.ZoneEquipmentName(type);
            if(Zone.ZonePartCatalog.TryGet(type,out var zonePart))return zonePart.Name;
            switch(type){
                case S1ItemTemplate.S9:case S1ItemTemplate.S9Magazine:case S1ItemTemplate.P9:case S1ItemTemplate.P9Magazine:case S1ItemTemplate.Ammo9x19:case S1ItemTemplate.M700:case S1ItemTemplate.M700FixedMagazine:case S1ItemTemplate.Ammo308:return S3WeaponCatalog.Name(type);case S1ItemTemplate.Rifle:return "Карабин К-1";case S1ItemTemplate.Magazine:return "Магазин";case S1ItemTemplate.Ammo:return "Патроны5,45×39";
                case S1ItemTemplate.Torso:return "Куртка";case S1ItemTemplate.Pants:return "Брюки";case S1ItemTemplate.Boots:return "Ботинки";case S1ItemTemplate.Backpack:return "Рюкзак";
                case S1ItemTemplate.Knife:return "Нож";case S1ItemTemplate.Food:return "Еда";case S1ItemTemplate.Water:return "Вода";case S1ItemTemplate.Bandage:return "Бинт";case S1ItemTemplate.Medkit:return "Малый меднабор";
                case S1ItemTemplate.Detector:return "Детектор";case S1ItemTemplate.Battery:return "Батарея";case S1ItemTemplate.ArtifactCase:return "Защитный футляр";case S1ItemTemplate.Artifact:return "Артефакт";
                case S1ItemTemplate.Cloth:return "Ткань";case S1ItemTemplate.Metal:return "Металл";case S1ItemTemplate.RepairKit:return "Ремонтный набор";case S1ItemTemplate.Saline:return "Физиологический раствор";
                case S1ItemTemplate.Sedative:return "Противошоковый препарат";case S1ItemTemplate.Splint:return "Шина";case S1ItemTemplate.Painkiller:return "Обезболивающее";case S1ItemTemplate.Antiseptic:return "Антисептик";
                case S1ItemTemplate.Enterosorbent:return "Средство от пищевого отравления";case S1ItemTemplate.Antibiotic:return "Антибиотик";case S1ItemTemplate.ArmorVest:return "Бронежилет";case S1ItemTemplate.Helmet:return "Шлем";case S1ItemTemplate.Radio:return "Рация";default:return "Предмет";
            }
        }
    }
}
