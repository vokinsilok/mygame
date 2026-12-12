using System;
using UnityEngine;

namespace DevGame.S2.Communication
{
    public sealed class S2Microphone : MonoBehaviour
    {
        public bool UserEnabled, Vox;
        public KeyCode PushToTalk = KeyCode.V, RadioPushToTalk = KeyCode.B;
        public S2SpeechMode Mode = S2SpeechMode.Normal;
        public string Device = "";
        public float Gain = 1, Threshold = .025f;
        public Action<short[], bool, S2SpeechMode> Frame;
        AudioClip capture;
        string activeDevice;
        int readPosition;
        readonly float[] samples = new float[320];
        readonly short[] pcm = new short[320];
        
        public bool InputAllowed;
        public bool GameplayInputAllowed = true;
        public string Status { get; private set; } = "Микрофон выключен";
        public string[] Devices => UnityEngine.Microphone.devices;
        void Update()
        {
            if (Application.isBatchMode || !InputAllowed || !GameplayInputAllowed || !Application.isFocused) { StopCapture(); return; }
            bool radio = Input.GetKey(RadioPushToTalk), ptt = Input.GetKey(PushToTalk) || radio;
            // Само нажатие PTT — явное разрешение захвата лишь на время удержания.
            if (!(ptt || (UserEnabled && Vox))) { StopCapture(); return; }
            if (capture == null)
            {
                if (Devices.Length == 0) { Status = "Микрофон не найден"; return; }
                activeDevice = string.IsNullOrEmpty(Device) ? Devices[0] : Device;
                try { capture = UnityEngine.Microphone.Start(activeDevice, true, 1, 16000); readPosition = 0; }
                catch (Exception) { Status = "Нет доступа к микрофону"; capture = null; return; }
                if (capture == null || capture.frequency != 16000 || capture.channels != 1) { StopCapture(); Status = "Нужен моно PCM 16 кГц"; return; }
            }
            int position = UnityEngine.Microphone.GetPosition(activeDevice);
            if (position < 0) { StopCapture(); return; }
            int available = (position - readPosition + capture.samples) % capture.samples;
            // После задержки кадра не отправлять накопленную речь: максимум 60 мс.
            if (available > 960) { readPosition = (position - 640 + capture.samples) % capture.samples; available = 640; }
            for (int frame = 0; available >= 320 && frame < 3; frame++, available -= 320)
            {
                if (!capture.GetData(samples, readPosition)) break;
                readPosition = (readPosition + 320) % capture.samples;
                float power = 0;
                for (int i = 0; i < 320; i++) { float value = Mathf.Clamp(samples[i] * Mathf.Clamp(Gain, 0, 4), -1, 1); power += value * value; pcm[i] = (short)(value * 32767); }
                if (ptt || (UserEnabled && Vox && Mathf.Sqrt(power / 320) >= Threshold)) Frame?.Invoke(pcm, radio, Mode);
            }
            Status = radio ? "Передача по радио" : ptt ? "PTT" : "Активация голосом";
        }
        public void StopCapture()
        {
            if (capture != null) { UnityEngine.Microphone.End(activeDevice); Destroy(capture); capture = null; }
            readPosition = 0; Status = "Микрофон выключен";
        }
        void OnDisable() => StopCapture();
        void OnApplicationFocus(bool focused) { if (!focused) StopCapture(); }
    }
}
