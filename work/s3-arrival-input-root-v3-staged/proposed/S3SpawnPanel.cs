using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace DevGame.S1
{
    // Представление готовых серверных вариантов. Здесь нет выдачи вещей или проверки прав/геометрии.
    public sealed class S3SpawnPanel : MonoBehaviour
    {
        public S1Game Game;
        string selectedPoint="",selectedKit="";
        int pointPage,kitPage,offerPage;
        Vector2 arrivalScroll;
        readonly S2HudNavigation arrivalNavigation=new S2HudNavigation();
        int arrivalNavigationTab;
        bool arrivalEnterArmed,arrivalEnterMustSeeKeyUp;
        S1Player arrivalOwner;
        GUIStyle heading,body,small,choice;
        const int PageSize=8,MaximumRows=256;

        public bool DrawArrival(S1Player player)
        {
            if(player==null||!player.ArrivalSelectionAllowed.Value){ResetArrivalNavigation();return false;}
            var hud=Hud();var section=Section(hud);if(section==null){ResetArrivalNavigation();return false;}Styles();
            if(arrivalOwner!=player){ResetArrivalNavigation();arrivalOwner=player;GUI.FocusControl(null);}
            float width=Mathf.Min(760,Mathf.Max(180,Screen.width-32));
            float height=Mathf.Min(650,Mathf.Max(180,Screen.height-48));
            var bounds=new Rect((Screen.width-width)/2,Mathf.Max(16,(Screen.height-height)/2),width,height);
            bool keyCapture=!Application.isFocused||S2SettingsPanel.IsCapturing||(Game.CommunicationOverlay?.IsCapturing??false);
            PrepareArrivalEnter(keyCapture||Game.S3Blocking);
            arrivalNavigation.Begin(ref arrivalNavigationTab,ref arrivalScroll,height-20,keyCapture);
            try
            {
                GUILayout.BeginArea(bounds,GUI.skin.box);
                arrivalScroll=GUILayout.BeginScrollView(arrivalScroll);
                GUILayout.Label("Вход после перезапуска мира",heading);
                GUILayout.Label(arrivalEnterMustSeeKeyUp?"После возврата в окно: нажмите и отпустите Enter, затем подтвердите снова.":"↑↓ — выбор · Enter — действие · "+arrivalNavigation.FocusHint,small);
                GUILayout.Label("Продолжите на прежнем месте или выберите доступную точку входа. Здоровье, вещи и действующие ограничения сохраняются.",body);
                var points=Rows(section,"points");var kits=Rows(section,"kits");
                Normalize(points,ref selectedPoint);Normalize(kits,ref selectedKit);
                bool allowed=Flag(section,"arrivalAllowed")&&!Flag(section,"dead")&&!hud.BlocksControl&&selectedKit.Length>0;
                if(Button("arrival-continue","Продолжить на месте выхода",allowed))Select(hud,"continue");
                DrawChoices("Точка входа",points,ref selectedPoint,ref pointPage,"arrival-point");
                DrawChoices("Комплект для следующего нового тела",kits,ref selectedKit,ref kitPage,"arrival-kit");
                GUILayout.Label("Комплект выдаётся только с новым телом. Вход не восстанавливает вещи.",small);
                if(Button("arrival-enter","Войти в выбранной точке",allowed&&selectedPoint.Length>0))Select(hud,selectedPoint);
                if(!Flag(section,"arrivalAllowed"))GUILayout.Label("Дождитесь обновления сведений о входе.",small);
                Message(hud);GUILayout.EndScrollView();GUILayout.EndArea();return true;
            }
            finally{arrivalNavigation.End();}
        }
        static bool ArrivalEnterUp()
        {
            var keyboard=UnityEngine.InputSystem.Keyboard.current;
            return keyboard!=null&&!keyboard.enterKey.isPressed&&!keyboard.numpadEnterKey.isPressed;
        }
        void PrepareArrivalEnter(bool blocked)
        {
            var e=Event.current;bool enter=e!=null&&(e.keyCode==KeyCode.Return||e.keyCode==KeyCode.KeypadEnter);
            if(!Application.isFocused){arrivalEnterMustSeeKeyUp=true;arrivalEnterArmed=false;}
            // После потери фокуса device-neutral не доказывает release: нужен настоящий KeyUp в этом окне.
            if(Application.isFocused&&enter&&e.rawType==EventType.KeyUp&&ArrivalEnterUp())arrivalEnterMustSeeKeyUp=false;
            if(blocked||arrivalEnterMustSeeKeyUp)arrivalEnterArmed=false;
            else if(ArrivalEnterUp()&&e!=null&&(e.type==EventType.Layout||e.type==EventType.Repaint||enter&&e.rawType==EventType.KeyUp))arrivalEnterArmed=true;
            // Capture получает свои клавиши; блокируется только Enter arrival, мышь и стрелки остаются штатными.
            if(!blocked&&!arrivalEnterArmed&&enter&&e.type==EventType.KeyDown)e.Use();
        }
        void ResetArrivalNavigation()
        {
            if(ReferenceEquals(arrivalOwner,null))return;
            if(!Application.isFocused)arrivalEnterMustSeeKeyUp=true;
            arrivalEnterArmed=false;arrivalNavigation.Reset();arrivalOwner=null;
        }
        void Update()
        {
            var player=Game?.LocalPlayer;
            if(player==null||player!=arrivalOwner||!player.ArrivalSelectionAllowed.Value||!Application.isFocused||Game.S3Blocking)ResetArrivalNavigation();
        }
        void OnApplicationFocus(bool focused)
        {
            if(focused||ReferenceEquals(arrivalOwner,null))return;
            arrivalEnterMustSeeKeyUp=true;arrivalEnterArmed=false;ResetArrivalNavigation();
        }
        void OnDisable(){ResetArrivalNavigation();}

        public bool DrawRespawn(S1Player player)
        {
            if(player==null||player.Life.Value!=(int)S2LifeState.Dead)return false;
            var hud=Hud();var section=Section(hud);if(section==null)return false;Styles();
            GUILayout.Space(8);GUILayout.Label("Новое тело",heading);
            long deadline=Number(section,"respawnAt",player.RespawnAt.Value);
            long remaining=Math.Max(0,deadline-DateTimeOffset.UtcNow.ToUnixTimeSeconds());
            GUILayout.Label(remaining>0?"До возрождения: "+Duration(remaining)+".":"Задержка возрождения завершена.",body);
            GUILayout.Label("Доступ точки и комплекта сервер проверит повторно. Если выбранная точка небезопасна, сервер проверит разрешённые стартовые точки.",small);
            var points=Rows(section,"points");var kits=Rows(section,"kits");
            Normalize(points,ref selectedPoint);Normalize(kits,ref selectedKit);
            DrawChoices("Точка появления",points,ref selectedPoint,ref pointPage,"respawn-point");
            DrawChoices("Комплект нового тела",kits,ref selectedKit,ref kitPage,"respawn-kit");
            bool allowed=Flag(section,"dead")&&Flag(section,"canRespawn")&&remaining==0&&!hud.BlocksControl&&selectedPoint.Length>0&&selectedKit.Length>0;
            if(Button("respawn-confirm","Возродиться с выбранным комплектом",allowed))Select(hud,selectedPoint);
            if(remaining==0&&!Flag(section,"canRespawn"))GUILayout.Label("Ожидаем разрешения сервера на возрождение.",small);
            Message(hud);return true;
        }

        public void DrawPurchases()
        {
            Styles();GUILayout.Space(10);GUILayout.Label("Точки появления и снабжение",heading);
            var hud=Hud();var section=Section(hud);
            if(section==null){GUILayout.Label("Сведения о снабжении ещё загружаются.",body);return;}
            GUILayout.Label("Личное право действует по календарю. Продление добавляет срок к более позднему из текущего окончания и настоящего времени. Покупка комплекта открывает его для нового тела.",small);
            var offers=Rows(section,"offers");
            if(offers.Count==0)GUILayout.Label("Подготовленных предложений сейчас нет.",body);
            PageControls("Предложения",offers.Count,ref offerPage,"offers");
            foreach(var offer in offers.Skip(offerPage*PageSize).Take(PageSize))
            {
                string kind=Text(offer,"kind"),id=Text(offer,"id");bool group=Flag(offer,"group");
                bool known=kind=="Point"||kind=="Kit";decimal price=Price(offer,"price");
                GUILayout.BeginVertical(GUI.skin.box);
                GUILayout.Label((kind=="Kit"?"Комплект: ":"Точка: ")+Name(offer,kind=="Kit"?"Снабжение":"Место появления"),body);
                string tariff=price>=0?price.ToString("0.##",CultureInfo.GetCultureInfo("ru-RU"))+" ₽":"цена уточняется сервером";
                long duration=Number(offer,"duration",0);
                GUILayout.Label("Тариф: "+tariff+" · "+(group?"казна объединения":"личные средства")+" · "+(group&&duration==0?"до отзыва источника права":duration>0?"срок "+Duration(duration):"срок уточняется сервером"),small);
                string reason=Text(offer,"reason",400);
                if(reason.Length>0)GUILayout.Label(reason,small);
                else if(!Flag(offer,"available"))GUILayout.Label("Текущие требования не выполнены.",small);
                bool available=known&&id.Length>0&&price>=0&&Flag(offer,"available")&&!hud.BlocksControl;
                if(Button("offer:"+kind+":"+id+":"+group,group?"Купить точку для объединения":"Купить или продлить право",available))
                    hud.Request("spawn-purchase",new JObject{["kind"]=kind,["id"]=id,["group"]=group});
                GUILayout.EndVertical();
            }
            Message(hud);
        }

        void DrawChoices(string title,List<JToken> rows,ref string selected,ref int page,string key)
        {
            GUILayout.Space(7);GUILayout.Label(title,heading);
            if(rows.Count==0){GUILayout.Label("Доступные варианты ещё не получены.",small);return;}
            PageControls("Варианты",rows.Count,ref page,key);
            foreach(var row in rows.Skip(page*PageSize).Take(PageSize))
            {
                string id=Text(row,"id");string label=(id==selected?"● ":"○ ")+Name(row,"Доступный вариант")+" · "+Right(row);
                if(Button(key+":"+id,label,id.Length>0))selected=id;
            }
            GUILayout.Label("Сроки показаны по местному времени устройства.",small);
        }
        void PageControls(string title,int count,ref int page,string key)
        {
            int pages=Math.Max(1,(count+PageSize-1)/PageSize);page=Mathf.Clamp(page,0,pages-1);if(pages==1)return;
            GUILayout.BeginHorizontal();if(Button(key+":previous","←",page>0))page--;
            GUILayout.Label(title+": "+(page+1)+" / "+pages,small);
            if(Button(key+":next","→",page+1<pages))page++;GUILayout.EndHorizontal();
        }
        void Select(S3Hud hud,string point)
        {hud.Request("spawn-select",new JObject{["point"]=point,["kit"]=selectedKit});}
        S3Hud Hud()=>Game==null?null:Game.GetComponent<S3Hud>();
        static JObject Section(S3Hud hud)
        {return hud==null?null:hud.ReadSection("spawns") as JObject;}
        static List<JToken> Rows(JToken parent,string key)
        {return (parent?[key] as JArray)?.Where(r=>r is JObject).Take(MaximumRows).ToList()??new List<JToken>();}
        static void Normalize(List<JToken> rows,ref string selected)
        {
            string current=selected;if(rows.Any(r=>Text(r,"id")==current&&current.Length>0))return;
            selected=Text(rows.FirstOrDefault(r=>Flag(r,"base"))??rows.FirstOrDefault(),"id");
        }
        static string Right(JToken row)
        {
            if(Flag(row,"base"))return "бесплатно";
            long expires=Number(row,"expires",0);
            if(Flag(row,"group"))return expires>0?"право объединения до "+Date(expires):"право объединения до отзыва";
            return expires>0?"до "+Date(expires):"постоянное право";
        }
        static string Name(JToken row,string fallback)
        {string name=Text(row,"name",160);return string.IsNullOrWhiteSpace(name)?fallback:name;}
        static string Date(long unix)
        {
            try{return DateTimeOffset.FromUnixTimeSeconds(unix).ToLocalTime().ToString("dd.MM.yyyy HH:mm",CultureInfo.GetCultureInfo("ru-RU"));}
            catch(ArgumentOutOfRangeException){return "неизвестной даты";}
        }
        static string Duration(long seconds)
        {
            if(seconds<=0)return "0 с";if(seconds%86400==0)return seconds/86400+" сут.";
            if(seconds%3600==0)return seconds/3600+" ч";if(seconds%60==0)return seconds/60+" мин";
            if(seconds>=60)return seconds/60+" мин "+seconds%60+" с";return seconds+" с";
        }
        static string Text(JToken row,string key,int maximum=100)
        {
            var value=row?[key];if(value==null||value.Type!=JTokenType.String)return "";
            string text=(string)value??"";return text.Length<=maximum?text:text.Substring(0,maximum);
        }
        static bool Flag(JToken row,string key)
        {return row?[key]?.Type==JTokenType.Boolean&&(bool)row[key];}
        static long Number(JToken row,string key,long fallback)
        {var value=row?[key];long result;return value!=null&&long.TryParse(value.ToString(),NumberStyles.Integer,CultureInfo.InvariantCulture,out result)?result:fallback;}
        static decimal Price(JToken row,string key)
        {var value=row?[key];decimal result;return value!=null&&decimal.TryParse(value.ToString(),NumberStyles.Number,CultureInfo.InvariantCulture,out result)?result:-1;}
        void Message(S3Hud hud)
        {if(hud!=null&&!string.IsNullOrWhiteSpace(hud.LastMessage))GUILayout.Label(hud.LastMessage,body);}
        bool Button(string key,string text,bool enabled)
        {
            bool previous=GUI.enabled;GUI.enabled=previous&&enabled;
            bool clicked=S2HudNavigation.ButtonWithKey("spawn:"+key,text,choice);GUI.enabled=previous;return clicked;
        }
        void Styles()
        {
            int size=Mathf.Clamp(S2Controls.Current.FontSize,12,24);if(body!=null&&body.fontSize==size)return;
            body=new GUIStyle(GUI.skin.label){fontSize=size,wordWrap=true,richText=false};
            heading=new GUIStyle(body){fontSize=size+2,fontStyle=FontStyle.Bold};small=new GUIStyle(body){fontSize=Mathf.Max(12,size-2)};
            choice=new GUIStyle(GUI.skin.button){fontSize=size,wordWrap=true,richText=false};
        }
    }
}
