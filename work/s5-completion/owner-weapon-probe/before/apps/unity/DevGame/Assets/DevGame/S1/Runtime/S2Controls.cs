using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using DevGame.Prototype.Core;
using UnityEngine;
namespace DevGame.S1
{
    public enum S2ControlBinding
    {
        Forward,Backward,Left,Right,Sprint,Walk,Crouch,Prone,JumpAscend,VaultLadder,LeanLeft,LeanRight,
        LookLeft,LookRight,LookUp,LookDown,Fire,Interact,Detector,Reload,LoadRound,Inventory,UseHands,Capture,OperateBolt,Aim
    }
    [Serializable]
    public sealed class S2Controls
    {
        public const int CurrentVersion=1;
        public int Version=CurrentVersion;
        public PrototypeLocomotionBindings Movement=new PrototypeLocomotionBindings();
        // Абсолютная чувствительность прицеливания в тех же единицах, что MouseSensitivity.
        public float AimSensitivity=1;
        public int FontSize=17;
        public KeyCode Fire=KeyCode.Mouse0,Interact=KeyCode.E,Detector=KeyCode.Q,Reload=KeyCode.R,LoadRound=KeyCode.T,Inventory=KeyCode.I,UseHands=KeyCode.U,Capture=KeyCode.F12,OperateBolt=KeyCode.J,Aim=KeyCode.Mouse1;
        private static S2Controls current;
        public static S2Controls Current=>current??Load();
        public static string LastLoadError {get;private set;}="";
        public static string SettingsPath=>Path.Combine(Application.persistentDataPath,"S2-controls.json");
        public static S2Controls Defaults()=>new S2Controls();
        public S2Controls Copy(){var copy=(S2Controls)MemberwiseClone();copy.Movement=Movement?.Copy();return copy;}
        public static S2Controls Load()
        {
            LastLoadError="";
            try
            {
                if(!File.Exists(SettingsPath))return current=Defaults();
                byte[] bytes;using(var reader=new BinaryReader(File.OpenRead(SettingsPath)))bytes=reader.ReadBytes(16385);
                if(bytes.Length<=0||bytes.Length>16384)throw new InvalidDataException("S2_CONTROLS_LENGTH");
                var value=Defaults();JsonUtility.FromJsonOverwrite(new UTF8Encoding(false,true).GetString(bytes),value);value.Validate();return current=value;
            }
            catch(Exception e)when(e is IOException||e is UnauthorizedAccessException||e is ArgumentException||e is NotSupportedException)
            {LastLoadError="Не удалось прочитать настройки; используются исходные. Файл сохранён без изменений.";return current=Defaults();}
        }
        public bool Save(out string message)
        {
            string temporary=null;
            try
            {
                Validate();string json=JsonUtility.ToJson(this,true);if(Encoding.UTF8.GetByteCount(json)>16384)throw new InvalidDataException("S2_CONTROLS_LENGTH");
                string path=SettingsPath;Directory.CreateDirectory(Path.GetDirectoryName(path));temporary=path+".tmp-"+Guid.NewGuid().ToString("N");File.WriteAllText(temporary,json,new UTF8Encoding(false));
                if(File.Exists(path))File.Replace(temporary,path,null);else File.Move(temporary,path);temporary=null;message="Настройки сохранены на этом компьютере.";return true;
            }
            catch(Exception e)when(e is IOException||e is UnauthorizedAccessException||e is ArgumentException||e is NotSupportedException)
            {message="Настройки не сохранены: проверьте назначенные клавиши и доступность папки приложения.";return false;}
            finally{if(temporary!=null)try{File.Delete(temporary);}catch(IOException){}catch(UnauthorizedAccessException){}}
        }
        public static void SetCurrent(S2Controls value){if(value==null)throw new ArgumentNullException(nameof(value));value.Validate();current=value.Copy();}
        public void ApplyTo(PrototypeAvatar avatar){Validate();if(avatar!=null){avatar.ConfigureLocomotionBindings(Movement);avatar.AimMouseSensitivity=AimSensitivity;}}
        public void Validate()
        {
            if(Version!=CurrentVersion||Movement==null||!float.IsFinite(AimSensitivity)||AimSensitivity<.05f||AimSensitivity>10||FontSize<14||FontSize>26)throw new ArgumentException("S2_CONTROLS_RANGE");
            Movement.Validate();foreach(S2ControlBinding binding in Enum.GetValues(typeof(S2ControlBinding)))if(!Allowed(binding,Get(binding)))throw new ArgumentException("S2_CONTROLS_KEY");
        }
        public static bool Essential(S2ControlBinding binding)=>binding!=S2ControlBinding.Capture&&binding!=S2ControlBinding.LookLeft&&binding!=S2ControlBinding.LookRight&&binding!=S2ControlBinding.LookUp&&binding!=S2ControlBinding.LookDown;
        public static bool Allowed(S2ControlBinding binding,KeyCode key)
        {
            if(!Enum.IsDefined(typeof(S2ControlBinding),binding)||!Enum.IsDefined(typeof(KeyCode),key)||key==KeyCode.Escape||key==KeyCode.None&&Essential(binding))return false;
            if(key>=KeyCode.Mouse0&&key<=KeyCode.Mouse6)return binding==S2ControlBinding.Fire||binding==S2ControlBinding.Aim;
            return key<KeyCode.JoystickButton0; // Этот экран переназначает клавиатуру/мышь, не чужой ввод контроллера.
        }
        public KeyCode Get(S2ControlBinding binding)
        {
            switch(binding)
            {
                case S2ControlBinding.Forward:return Movement.Forward;case S2ControlBinding.Backward:return Movement.Backward;case S2ControlBinding.Left:return Movement.Left;case S2ControlBinding.Right:return Movement.Right;case S2ControlBinding.Sprint:return Movement.Sprint;case S2ControlBinding.Walk:return Movement.Walk;case S2ControlBinding.Crouch:return Movement.Crouch;case S2ControlBinding.Prone:return Movement.Prone;case S2ControlBinding.JumpAscend:return Movement.JumpAscend;case S2ControlBinding.VaultLadder:return Movement.VaultLadder;case S2ControlBinding.LeanLeft:return Movement.LeanLeft;case S2ControlBinding.LeanRight:return Movement.LeanRight;
                case S2ControlBinding.LookLeft:return Movement.LookLeft;case S2ControlBinding.LookRight:return Movement.LookRight;case S2ControlBinding.LookUp:return Movement.LookUp;case S2ControlBinding.LookDown:return Movement.LookDown;
                case S2ControlBinding.OperateBolt:return OperateBolt;case S2ControlBinding.Aim:return Aim;case S2ControlBinding.Fire:return Fire;case S2ControlBinding.Interact:return Interact;case S2ControlBinding.Detector:return Detector;case S2ControlBinding.Reload:return Reload;case S2ControlBinding.LoadRound:return LoadRound;case S2ControlBinding.Inventory:return Inventory;case S2ControlBinding.UseHands:return UseHands;case S2ControlBinding.Capture:return Capture;default:throw new ArgumentOutOfRangeException(nameof(binding));
            }
        }
        public void Set(S2ControlBinding binding,KeyCode key)
        {
            if(!Allowed(binding,key))throw new ArgumentException("S2_CONTROLS_KEY");
            switch(binding)
            {
                case S2ControlBinding.Forward:Movement.Forward=key;break;case S2ControlBinding.Backward:Movement.Backward=key;break;case S2ControlBinding.Left:Movement.Left=key;break;case S2ControlBinding.Right:Movement.Right=key;break;case S2ControlBinding.Sprint:Movement.Sprint=key;break;case S2ControlBinding.Walk:Movement.Walk=key;break;case S2ControlBinding.Crouch:Movement.Crouch=key;break;case S2ControlBinding.Prone:Movement.Prone=key;break;case S2ControlBinding.JumpAscend:Movement.JumpAscend=key;break;case S2ControlBinding.VaultLadder:Movement.VaultLadder=key;break;case S2ControlBinding.LeanLeft:Movement.LeanLeft=key;break;case S2ControlBinding.LeanRight:Movement.LeanRight=key;break;
                case S2ControlBinding.LookLeft:Movement.LookLeft=key;break;case S2ControlBinding.LookRight:Movement.LookRight=key;break;case S2ControlBinding.LookUp:Movement.LookUp=key;break;case S2ControlBinding.LookDown:Movement.LookDown=key;break;
                case S2ControlBinding.OperateBolt:OperateBolt=key;break;case S2ControlBinding.Aim:Aim=key;break;case S2ControlBinding.Fire:Fire=key;break;case S2ControlBinding.Interact:Interact=key;break;case S2ControlBinding.Detector:Detector=key;break;case S2ControlBinding.Reload:Reload=key;break;case S2ControlBinding.LoadRound:LoadRound=key;break;case S2ControlBinding.Inventory:Inventory=key;break;case S2ControlBinding.UseHands:UseHands=key;break;case S2ControlBinding.Capture:Capture=key;break;
            }
        }
        public static string Label(S2ControlBinding binding)
        {
            switch(binding){case S2ControlBinding.Forward:return "Вперёд";case S2ControlBinding.Backward:return "Назад";case S2ControlBinding.Left:return "Влево";case S2ControlBinding.Right:return "Вправо";case S2ControlBinding.Sprint:return "Спринт";case S2ControlBinding.Walk:return "Шагом / погрузиться";case S2ControlBinding.Crouch:return "Присесть";case S2ControlBinding.Prone:return "Лечь";case S2ControlBinding.JumpAscend:return "Прыжок / всплыть";case S2ControlBinding.VaultLadder:return "Перелезть / лестница";case S2ControlBinding.LeanLeft:return "Наклон влево";case S2ControlBinding.LeanRight:return "Наклон вправо";case S2ControlBinding.LookLeft:return "Повернуть взгляд влево";case S2ControlBinding.LookRight:return "Повернуть взгляд вправо";case S2ControlBinding.LookUp:return "Посмотреть вверх";case S2ControlBinding.LookDown:return "Посмотреть вниз";case S2ControlBinding.OperateBolt:return "Открыть / закрыть затвор M700";case S2ControlBinding.Aim:return "Прицелиться";case S2ControlBinding.Fire:return "Огонь";case S2ControlBinding.Interact:return "Взаимодействие";case S2ControlBinding.Detector:return "Детектор";case S2ControlBinding.Reload:return "Перезарядить / снарядить M700";case S2ControlBinding.LoadRound:return "Снарядить патрон";case S2ControlBinding.Inventory:return "Инвентарь / меню";case S2ControlBinding.UseHands:return "Применить вещь в руках";case S2ControlBinding.Capture:return "Снимок экрана";default:return binding.ToString();}
        }
        public string[] Conflicts()
        {
            return Enum.GetValues(typeof(S2ControlBinding)).Cast<S2ControlBinding>().Where(b=>Get(b)!=KeyCode.None).GroupBy(b=>Get(b)).Where(g=>g.Count()>1).Select(g=>g.Key+": "+string.Join(", ",g.Select(Label))).ToArray();
        }
    }
}
