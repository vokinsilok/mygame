using UnityEngine;

namespace DevGame.S2.Communication
{
    public sealed class S2VoicePlayback : MonoBehaviour
    {
        readonly float[] ring = new float[3200];
        readonly object sync = new object();
        int head, count;
        uint lastSequence;
        bool hasSequence, radio;
        public float LastReceived { get; private set; }
        AudioSource source;
        AudioClip clip;
        float previousInput, previousOutput;
        public void Initialize(bool radioChannel)
        {
            radio = radioChannel;
            source = gameObject.AddComponent<AudioSource>();
            source.spatialBlend = radio ? 0 : 1;
            source.rolloffMode = AudioRolloffMode.Linear;
            // Дистанция уже проверена и ослаблена сервером.
            source.minDistance = 1000; source.maxDistance = 1001;
            source.dopplerLevel = 0; source.loop = true;
            clip = AudioClip.Create("S2 PCM", 16000, 1, 16000, true, Read);
            source.clip = clip; source.Play();
        }
        public void Push(uint sequence, short[] pcm, Vector3 position, float gain)
        {
            if (hasSequence && unchecked((int)(sequence - lastSequence)) <= 0) return;
            hasSequence = true; lastSequence = sequence; LastReceived = Time.unscaledTime;
            transform.position = position; source.volume = gain;
            lock (sync)
            {
                if (count + pcm.Length > ring.Length) { head = 0; count = 0; }
                for (int i = 0; i < pcm.Length; i++) { ring[(head + count) % ring.Length] = pcm[i] / 32768f; count++; }
            }
        }
        void Read(float[] output)
        {
            lock (sync)
            {
                for (int i = 0; i < output.Length; i++)
                {
                    float value = 0;
                    if (count > 0) { value = ring[head]; head = (head + 1) % ring.Length; count--; }
                    if (radio)
                    {
                        float high = .88f * (previousOutput + value - previousInput);
                        previousInput = value; previousOutput = high;
                        value = Mathf.Clamp(high * 1.8f, -.55f, .55f);
                    }
                    output[i] = value;
                }
            }
        }
        void OnDestroy() { if (source != null) source.Stop(); if (clip != null) Destroy(clip); }
    }
}
