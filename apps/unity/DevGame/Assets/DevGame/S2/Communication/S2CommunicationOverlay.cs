using System;
using UnityEngine;

namespace DevGame.S2.Communication
{
    // Root вызывает Draw из собственного OnGUI и управляет курсором/блокировкой gameplay input.
    public sealed class S2CommunicationOverlay : MonoBehaviour
    {
        public S2Communication Communication;
        public bool Visible;
        string text = "", recipient = "", sendError = "";
        int channel;
        int historyGeneration;
        Vector2 scroll,contentScroll;
        public Func<string,string,bool> NavigationButton;
        public Func<string,bool,string,bool> NavigationToggle;
        public Func<string,int,string[],int,int> NavigationSelectionGrid;
        public Func<string,string,int,string> NavigationTextField;
        public Func<string,float,float,float,float,float> NavigationSlider;
        public Func<Vector2,float,Vector2> NavigationScroll;
        public Action<bool> NavigationRegion;
        public bool IsCapturing=>waitingVoiceKey||waitingRadioKey;
        public void CancelCapture(){waitingVoiceKey=waitingRadioKey=false;releaseRequired=false;}
        bool Button(string key,string label)=>NavigationButton!=null?NavigationButton(key,label):GUILayout.Button(label);
        bool Toggle(string key,bool value,string label)=>NavigationToggle!=null?NavigationToggle(key,value,label):GUILayout.Toggle(value,label);
        int Choices(string key,int value,string[] labels,int columns)=>NavigationSelectionGrid!=null?NavigationSelectionGrid(key,value,labels,columns):GUILayout.SelectionGrid(value,labels,columns);
        string Field(string key,string value,int max)=>NavigationTextField!=null?NavigationTextField(key,value,max):GUILayout.TextField(value,max);
        float Slider(string key,float value,float min,float max,float step)=>NavigationSlider!=null?NavigationSlider(key,value,min,max,step):GUILayout.HorizontalSlider(value,min,max);
        bool waitingVoiceKey, waitingRadioKey,releaseRequired;
        int captureStartedFrame;
        KeyCode initiatingKey;bool initiatingReleased;
        readonly string[] names = { "Рядом", "Сервер", "Личное", "Отряд", "Группировка", "Анонимно", "От формирования" };
        public void Toggle() => Visible = !Visible;
        public void Draw()
        {
            if (!Visible || Communication == null) return;
            if (historyGeneration != Communication.ClientHistoryGeneration)
            { historyGeneration = Communication.ClientHistoryGeneration; text = recipient = sendError = ""; }
            bool priorEnabled=GUI.enabled,capturedThisEvent=IsCapturing;ProcessCaptureEvent();if(capturedThisEvent||IsCapturing)GUI.enabled=false;NavigationRegion?.Invoke(true);
            float height=Mathf.Min(Screen.height-90,680);
            if(NavigationScroll!=null)contentScroll=NavigationScroll(contentScroll,height-50);
            GUILayout.BeginArea(new Rect(20,60,600,height),GUI.skin.box);
            contentScroll=GUILayout.BeginScrollView(contentScroll);
            GUILayout.Label("Общение");
            scroll = GUILayout.BeginScrollView(scroll, GUILayout.Height(200));
            foreach (var message in Communication.History)
            {
                GUILayout.Label(message.Callsign + ": " + message.Text, PlainLabel());
                if (!string.IsNullOrEmpty(message.AnonymousReference))
                {
                    GUILayout.Label("Номер анонимного сообщения", PlainLabel());
                    Field("ChatReference:" + message.AnonymousReference, message.AnonymousReference, 32);
                }
            }
            GUILayout.EndScrollView();
            channel = Choices("chat:channel",channel,names,3);
            if (channel == 2) { GUILayout.Label("Публичный ID адресата"); recipient = Field("ChatRecipient",recipient,96); }
            GUI.SetNextControlName("ChatMessage"); text = Field("ChatMessage",text,500);
            bool enter = Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.Return && GUI.GetNameOfFocusedControl() == "ChatMessage";
            if (enter) Event.current.Use();
            if (Button("chat:send","Отправить") || enter)
            {
                if (Communication.SendText((S2TextChannel)channel, text, recipient)) { text = ""; sendError = ""; }
                else sendError = "Не отправлено. Проверьте текст, адресата, членство и соединение.";
            }
            if (sendError.Length > 0) GUILayout.Label(sendError, PlainLabel());
            var mic = Communication.Microphone;
            if (mic != null)
            {
                mic.UserEnabled = Toggle("mic:enabled",mic.UserEnabled, "Разрешить микрофон для активации голосом");
                mic.Vox = Toggle("mic:vox",mic.Vox, "Активация голосом (только рядом)");
                var devices = mic.Devices;
                for (int i = 0; i < devices.Length; i++) if (Button("mic:device:"+devices[i],(mic.Device == devices[i] ? "✓ " : "") + devices[i])) { mic.StopCapture(); mic.Device = devices[i]; }
                GUILayout.Label("Усиление " + mic.Gain.ToString("F1")); mic.Gain = Slider("mic:gain",mic.Gain,0,4,.1f);
                GUILayout.Label("Порог голоса"); mic.Threshold = Slider("mic:threshold",mic.Threshold,.005f,.2f,.005f);
                mic.Mode = (S2SpeechMode)Choices("mic:mode",(int)mic.Mode,new[]{"Шёпот","Речь","Крик"},3);
                GUILayout.Label("Громкость рации"); Communication.RadioVolume = Slider("radio:volume",Communication.RadioVolume,0,1,.05f);
                if (Button("mic:ptt","PTT: "+mic.PushToTalk)) BeginCapture(false);
                if (Button("radio:ptt","Радио PTT: "+mic.RadioPushToTalk)) BeginCapture(true);
                if(IsCapturing)GUILayout.Label(releaseRequired?"Отпустите все клавиши и кнопки мыши. Затем нажмите новую клавишу. Escape — отмена.":"Нажмите новую клавишу PTT. Escape — отмена.");
                GUILayout.Label(mic.Status);
            }
            GUILayout.EndScrollView();GUILayout.EndArea();NavigationRegion?.Invoke(false);GUI.enabled=priorEnabled&&!IsCapturing;
        }
        void BeginCapture(bool radio)
        {waitingVoiceKey=!radio;waitingRadioKey=radio;releaseRequired=true;captureStartedFrame=Time.frameCount;var e=Event.current;initiatingKey=e!=null&&(e.rawType==EventType.KeyDown||e.rawType==EventType.KeyUp)?e.keyCode:KeyCode.None;initiatingReleased=initiatingKey==KeyCode.None||e.rawType==EventType.KeyUp;GUI.FocusControl(null);GUI.enabled=false;}
        public void ProcessCaptureEvent()
        {
            if(!IsCapturing||Event.current==null)return;
            var e=Event.current;if(e.keyCode==KeyCode.Escape){CancelCapture();e.Use();return;}
            if(releaseRequired)
            {
                if(e.rawType==EventType.KeyUp&&e.keyCode==initiatingKey)initiatingReleased=true;
                bool neutral=initiatingReleased&&!Input.anyKey;for(int i=0;i<7;i++)neutral&=!Input.GetMouseButton(i);
                if(Time.frameCount>captureStartedFrame&&neutral&&e.type!=EventType.KeyDown&&e.type!=EventType.MouseDown)releaseRequired=false;
                if(e.isKey||e.isMouse)e.Use();return;
            }
            if(e.type!=EventType.KeyDown){if(e.isMouse)e.Use();return;}
            if(e.keyCode==KeyCode.None||!Enum.IsDefined(typeof(KeyCode),e.keyCode))return;
            var mic=Communication?.Microphone;if(mic==null){CancelCapture();return;}
            if(waitingVoiceKey)mic.PushToTalk=e.keyCode;else mic.RadioPushToTalk=e.keyCode;CancelCapture();e.Use();
        }
        static GUIStyle PlainLabel() { var style = new GUIStyle(GUI.skin.label); style.richText = false; style.wordWrap = true; return style; }
    }
}
