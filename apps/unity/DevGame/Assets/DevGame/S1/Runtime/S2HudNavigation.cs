using System;
using System.Collections.Generic;
using UnityEngine;
namespace DevGame.S1
{
    // Локальный IMGUI-фокус существующих кнопок; не посылает игровые intents самостоятельно.
    public sealed class S2HudNavigation
    {
        sealed class Entry{public string Key,Label,Region;public Rect Rect;}
        const int MaximumEntries=512;
        static S2HudNavigation active;
        readonly List<Entry> previous=new List<Entry>(),drawing=new List<Entry>();
        readonly Dictionary<string,int> occurrences=new Dictionary<string,int>();
        string focused,activate;
        bool enterHeld,captureBlocked,revealFocus;
        string viewportFocus;
        Rect viewportFocusRect;
        float viewportHeight;
        string region="hud";
        int priorTab=-1;
        public static bool EditingText {get;private set;}
        public void Reset(){focused=null;activate=null;viewportFocus=null;viewportHeight=0;enterHeld=false;previous.Clear();EditingText=false;}
        public string FocusHint=>EditingText?"Ввод текста · Tab — следующее поле · F1–F8 — вернуть фокус меню":"Фокус: "+(previous.Find(x=>x.Key==focused)?.Label??"↑↓ выберите действие");
        public void Begin(ref int tab,ref Vector2 scroll,float viewportHeight,bool keyCapture=false)
        {
            active=this;region="hud";captureBlocked=keyCapture||S2SettingsPanel.IsCapturing;drawing.Clear();occurrences.Clear();activate=null;Event e=Event.current;
            if(priorTab!=tab){focused=null;previous.Clear();priorTab=tab;}
            if(e==null)return;
            if(e.rawType==EventType.KeyUp&&(e.keyCode==KeyCode.Return||e.keyCode==KeyCode.KeypadEnter))enterHeld=false;
            if(captureBlocked)return;
            if(e.type!=EventType.KeyDown)return;
            if(e.keyCode>=KeyCode.F1&&e.keyCode<=KeyCode.F8)
            {int next=(int)e.keyCode-(int)KeyCode.F1;if(tab!=next){tab=next;priorTab=tab;previous.Clear();focused=null;scroll=Vector2.zero;}GUI.FocusControl(null);EditingText=false;e.Use();return;}
            string nativeFocus=GUI.GetNameOfFocusedControl();if(nativeFocus.StartsWith("S2Nav:",StringComparison.Ordinal))focused=nativeFocus.Substring(6);
            if(TextFocused())return;
            if(nativeFocus.StartsWith("S2Value:",StringComparison.Ordinal)&&(e.keyCode==KeyCode.Return||e.keyCode==KeyCode.KeypadEnter)){e.Use();return;}
            if(e.keyCode==KeyCode.UpArrow||e.keyCode==KeyCode.DownArrow)
            {
                if(previous.Count>0){int index=previous.FindIndex(x=>x.Key==focused);index=index<0?(e.keyCode==KeyCode.UpArrow?previous.Count-1:0):(index+(e.keyCode==KeyCode.UpArrow?-1:1)+previous.Count)%previous.Count;focused=previous[index].Key;revealFocus=true;if(previous[index].Region=="hud"){EnsureVisible(previous[index].Rect,ref scroll,viewportHeight);revealFocus=false;}GUI.FocusControl(null);}e.Use();
            }
            else if(e.keyCode==KeyCode.Return||e.keyCode==KeyCode.KeypadEnter)
            {if(!enterHeld)activate=focused;enterHeld=true;e.Use();}
        }
        public void End()
        {
            EditingText=TextFocused();if(Event.current!=null&&Event.current.type==EventType.Repaint){previous.Clear();previous.AddRange(drawing);if(focused==null&&previous.Count>0)focused=previous[0].Key;}
            activate=null;active=null;
        }
        static bool TextFocused()=>GUI.GetNameOfFocusedControl().StartsWith("S2Text",StringComparison.Ordinal);
        static void EnsureVisible(Rect rect,ref Vector2 scroll,float height){if(rect.yMin<scroll.y)scroll.y=Mathf.Max(0,rect.yMin-8);else if(rect.yMax>scroll.y+height)scroll.y=Mathf.Max(0,rect.yMax-height+8);}
        public void UpdateHudViewport(float height,ref Vector2 scroll)
        {
            // Смена размера текста меняет текущую геометрию уже после обработки
            // клавиши. Используем нарисованные bounds, не прошлую карту фокуса.
            if(Event.current==null||Event.current.type!=EventType.Repaint)return;
            var entry=drawing.Find(x=>x.Key==focused&&x.Region=="hud");
            if(entry!=null&&(viewportFocus!=entry.Key||viewportFocusRect!=entry.Rect||!Mathf.Approximately(viewportHeight,height)))
                EnsureVisible(entry.Rect,ref scroll,height);
            viewportFocus=entry?.Key;viewportFocusRect=entry?.Rect??default;viewportHeight=height;
        }
        public static bool Button(string text,params GUILayoutOption[] options)=>DrawButton(text,text,GUI.skin.button,options);
        public static bool Button(string text,GUIStyle style,params GUILayoutOption[] options)=>DrawButton(text,text,style,options);
        public static bool ButtonWithKey(string key,string text,params GUILayoutOption[] options)=>DrawButton(key,text,GUI.skin.button,options);
        public static bool ButtonWithKey(string key,string text,GUIStyle style,params GUILayoutOption[] options)=>DrawButton(key,text,style,options);
        static bool DrawButton(string key,string text,GUIStyle style,GUILayoutOption[] options)
        {
            if(active==null)return GUILayout.Button(text,style,options);
            key=active.region+":"+key;active.occurrences.TryGetValue(key,out int occurrence);active.occurrences[key]=occurrence+1;key=key+"#"+occurrence;
            bool enabled=GUI.enabled&&!active.captureBlocked&&!S2SettingsPanel.IsCapturing;
            bool focus=key==active.focused;var shownStyle=style;
            if(focus){shownStyle=new GUIStyle(style);shownStyle.normal=style.onNormal;shownStyle.fontStyle=FontStyle.Bold;}
            GUI.SetNextControlName("S2Nav:"+key);
            bool clicked=GUILayout.Button((focus?"▶ ":"")+text,shownStyle,options)&&enabled;Rect rect=GUILayoutUtility.GetLastRect();
            if(enabled&&active.drawing.Count<MaximumEntries)active.drawing.Add(new Entry{Key=key,Label=text,Region=active.region,Rect=rect});
            bool keyboard=enabled&&active.activate==key;if(keyboard)active.activate=null;
            if(clicked||keyboard){active.focused=key;GUI.FocusControl(null);EditingText=false;}return clicked||keyboard;
        }
        public static void BlockForCapture(){if(active!=null){active.captureBlocked=true;active.activate=null;}GUI.enabled=false;}
        public static void SetRegion(string value){if(active!=null)active.region=value;}
        public Vector2 ResolveScroll(string regionName,Vector2 scroll,float viewportHeight)
        {var entry=previous.Find(x=>x.Key==focused&&x.Region==regionName);if(revealFocus&&entry!=null){EnsureVisible(entry.Rect,ref scroll,viewportHeight);revealFocus=false;}return scroll;}
        public static bool Toggle(bool value,string text)
        {return ButtonWithKey("toggle:"+text,(value?"☑ ":"☐ ")+text)?!value:value;}
        public static int SelectionGrid(int selected,string[] labels,int columns,string prefix="part")
        {
            for(int i=0;i<labels.Length;i++){if(i%columns==0)GUILayout.BeginHorizontal();if(ButtonWithKey(prefix+":"+i,(selected==i?"● ":"")+labels[i]))selected=i;if(i%columns==columns-1||i==labels.Length-1)GUILayout.EndHorizontal();}return selected;
        }
        public static int IntSlider(int value,int min,int max,string key)
        {
            GUI.SetNextControlName("S2Value:"+key);int next=Mathf.RoundToInt(GUILayout.HorizontalSlider(value,min,max));GUILayout.BeginHorizontal();if(ButtonWithKey(key+":minus","−",GUILayout.Width(64)))next=Mathf.Max(min,next-1);if(ButtonWithKey(key+":plus","+",GUILayout.Width(64)))next=Mathf.Min(max,next+1);GUILayout.EndHorizontal();return next;
        }
        public static float FloatSlider(float value,float min,float max,float step,string key)
        {
            GUI.SetNextControlName("S2Value:"+key);float next=GUILayout.HorizontalSlider(value,min,max);GUILayout.BeginHorizontal();if(ButtonWithKey(key+":minus","−",GUILayout.Width(64)))next=Mathf.Max(min,next-step);if(ButtonWithKey(key+":plus","+",GUILayout.Width(64)))next=Mathf.Min(max,next+step);GUILayout.EndHorizontal();return next;
        }
    }
}
