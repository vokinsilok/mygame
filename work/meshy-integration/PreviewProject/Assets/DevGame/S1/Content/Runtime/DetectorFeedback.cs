using UnityEngine;

namespace DevGame.S1.Content
{
    /// <summary>Оригинальный короткий сигнал; частоту/право обнаружения определяет gameplay.</summary>
    [DisallowMultipleComponent]
    public sealed class DetectorFeedback : MonoBehaviour
    {
        public AudioClip PingClip;
        AudioSource audioSource;

        public void PlayPing()
        {
            if (PingClip == null) return;
            if (audioSource == null)
            {
                audioSource = gameObject.AddComponent<AudioSource>();
                audioSource.playOnAwake = false; audioSource.spatialBlend = 0; audioSource.volume = .28f;
            }
            audioSource.PlayOneShot(PingClip);
        }
    }
}
