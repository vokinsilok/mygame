#if UNITY_EDITOR
using System;
using System.Collections;
using UnityEngine;

namespace DevGame.S1
{
    // Only the isolated Editor fixture creates this component.
    public sealed class S5MeleePreviewRig87 : MonoBehaviour
    {
        public S5MeleePoseDriver Driver;
        public Action<string, float, bool> Capture;
        public Action<int> Finished;
        float elapsed = -1;
        bool left;
        void LateUpdate() { Driver?.Sample(elapsed, left); }
        IEnumerator Start()
        {
            foreach (var frame in new[] { ("guard", -1f, false), ("right-contact", .165f, false), ("right-return", .38f, false), ("left-contact", .165f, true) })
            {
                elapsed = frame.Item2; left = frame.Item3;
                for (int i = 0; i < 5; i++) yield return null;
                try { Capture(frame.Item1, elapsed, left); }
                catch (Exception error) { Debug.LogException(error); Finished(1); yield break; }
            }
            Finished(0);
        }
    }
}
#endif
