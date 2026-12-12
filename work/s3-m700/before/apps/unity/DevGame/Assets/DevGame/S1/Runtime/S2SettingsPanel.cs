using System;
using UnityEngine;
namespace DevGame.S1
{
    public static class S2SettingsPanel
    {
        private static S2Controls draft,source;
        private static S2ControlBinding? waiting;
        private static string message="";
        private static bool releaseRequired;
        private static int captureStartedFrame;
        private static KeyCode initiatingKey;private static bool initiatingReleased;
        public static bool IsCapturing=>waiting.HasValue;
        public static void CancelCapture(){waiting=null;releaseRequired=false;message="Назначение отменено.";}
        public static void DiscardEdits(){draft=S2Controls.Current.Copy();source=S2Controls.Current;waiting=null;message="Несохранённые изменения отменены.";}
        // True означает, что локальные настройки успешно сохранены и применены.
        public static bool Draw(S1Player player,S1Game game)
        {
            if(draft==null||!ReferenceEquals(source,S2Controls.Current)){source=S2Controls.Current;draft=source.Copy();waiting=null;message=S2Controls.LastLoadError;}
            bool priorEnabled=GUI.enabled,capturedThisEvent=IsCapturing;ProcessCaptureEvent();
            if(capturedThisEvent||IsCapturing)GUI.enabled=false;
            var label=new GUIStyle(GUI.skin.label){fontSize=draft.FontSize,wordWrap=true};
            var button=new GUIStyle(GUI.skin.button){fontSize=draft.FontSize};
            GUILayout.Label("Управление и вид",label);
            GUILayout.Label("Выберите действие и нажмите новую клавишу. Escape отменяет назначение. Кнопки мыши доступны для огня.",label);
            if(waiting.HasValue)GUILayout.Label((releaseRequired?"Отпустите все клавиши и кнопки мыши. Затем назначьте: ":"Ожидание новой клавиши: ")+S2Controls.Label(waiting.Value)+" · Escape — отмена",label);
            Slider("Чувствительность обзора",ref draft.Movement.MouseSensitivity,.05f,10,label);
            Slider("Чувствительность прицеливания",ref draft.AimSensitivity,.05f,10,label);
            Slider("Обзор стрелками, градусов/с",ref draft.Movement.KeyboardLookDegreesPerSecond,15,180,label);
            GUILayout.Label("Размер текста: "+draft.FontSize,label);draft.FontSize=S2HudNavigation.IntSlider(draft.FontSize,14,26,"settings:font");
            foreach(S2ControlBinding binding in Enum.GetValues(typeof(S2ControlBinding)))
            {
                GUILayout.BeginHorizontal();GUILayout.Label(S2Controls.Label(binding),label,GUILayout.MinWidth(230));
                string key=draft.Get(binding)==KeyCode.None?"Не назначено":draft.Get(binding).ToString();
                if(S2HudNavigation.ButtonWithKey("binding:"+binding,waiting==binding?"Нажмите клавишу…":key,button,GUILayout.Width(175))) {BeginCapture(binding);}
                if(!S2Controls.Essential(binding)&&S2HudNavigation.ButtonWithKey("unbind:"+binding,"Отключить",button,GUILayout.Width(115))){draft.Set(binding,KeyCode.None);waiting=null;}
                GUILayout.EndHorizontal();
            }
            var conflicts=draft.Conflicts();if(conflicts.Length>0)
            {
                GUILayout.Label("Совпадения клавиш: оба действия будут назначены на одну клавишу.",label);
                foreach(string conflict in conflicts)GUILayout.Label("• "+conflict,label);
            }
            if(!string.IsNullOrEmpty(message))GUILayout.Label(message,label);
            bool applied=false;GUILayout.BeginHorizontal();bool enabled=GUI.enabled;GUI.enabled=enabled&&!waiting.HasValue;
            if(S2HudNavigation.Button("Сохранить и применить",button))
            {
                if(draft.Save(out message))
                {
                    S2Controls.SetCurrent(draft);source=S2Controls.Current;draft=source.Copy();source.ApplyTo(player?.Avatar);applied=true;
                }
            }
            if(S2HudNavigation.Button("Исходные настройки",button)){draft=S2Controls.Defaults();message="Подготовлены исходные настройки. Сохраните, чтобы применить.";}
            if(S2HudNavigation.Button("Отменить изменения",button))DiscardEdits();
            GUI.enabled=priorEnabled&&!IsCapturing;GUILayout.EndHorizontal();return applied;
        }
        private static void Slider(string title,ref float value,float min,float max,GUIStyle label)
        {GUILayout.Label(title+": "+value.ToString("F2"),label);value=S2HudNavigation.FloatSlider(value,min,max,title.Contains("градусов")?5:.05f,"settings:"+title);}
        private static void BeginCapture(S2ControlBinding binding)
        {waiting=binding;releaseRequired=true;captureStartedFrame=Time.frameCount;var e=Event.current;initiatingKey=e!=null&&(e.rawType==EventType.KeyDown||e.rawType==EventType.KeyUp)?e.keyCode:KeyCode.None;initiatingReleased=initiatingKey==KeyCode.None||e.rawType==EventType.KeyUp;message="Отпустите клавиши и кнопки мыши перед назначением.";GUI.FocusControl(null);S2HudNavigation.BlockForCapture();}
        public static void ProcessCaptureEvent()
        {
            if(!waiting.HasValue||Event.current==null)return;Event e=Event.current;
            if(e.type==EventType.KeyDown&&e.keyCode==KeyCode.Escape){CancelCapture();e.Use();return;}
            if(releaseRequired)
            {
                if(e.rawType==EventType.KeyUp&&e.keyCode==initiatingKey)initiatingReleased=true;
                bool neutral=initiatingReleased&&!Input.anyKey;for(int i=0;i<7;i++)neutral&=!Input.GetMouseButton(i);
                if(Time.frameCount>captureStartedFrame&&neutral&&e.type!=EventType.KeyDown&&e.type!=EventType.MouseDown)releaseRequired=false;
                if(e.isKey||e.isMouse)e.Use();return;
            }
            if(e.type==EventType.KeyDown)
            {
                if(e.keyCode==KeyCode.None)return;Assign(e.keyCode);e.Use();
            }
            else if(e.type==EventType.MouseDown)
            {
                if(e.button>=0&&e.button<=6)Assign((KeyCode)((int)KeyCode.Mouse0+e.button));e.Use();
            }
        }
        private static void Assign(KeyCode key)
        {
            if(!waiting.HasValue)return;
            if(!S2Controls.Allowed(waiting.Value,key)){message="Для этого действия выберите клавишу клавиатуры. Escape отменяет назначение.";return;}
            draft.Set(waiting.Value,key);message=S2Controls.Label(waiting.Value)+": "+key;waiting=null;
        }
    }
}
