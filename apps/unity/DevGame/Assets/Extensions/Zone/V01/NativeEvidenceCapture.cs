using System.Collections;
using System.IO;
using DevGame.V01.Gameplay;
using DevGame.Prototype.Core;
using UnityEngine;
namespace DevGame.Zone.V01
{
    public sealed class NativeEvidenceCapture:MonoBehaviour
    {
#if !UNITY_SERVER
        IEnumerator Start()
        {
            if(GameplayNetworkGame.Arg("--capture")!="1")yield break;
            var game=GetComponent<GameplayNetworkGame>();double until=Time.realtimeSinceStartupAsDouble+60;
            while(Time.realtimeSinceStartupAsDouble<until)
            {
                var avatar=game.Manager?.LocalClient?.PlayerObject?.GetComponent<PrototypeAvatar>();
                if(avatar!=null&&avatar.Ready.Value&&game.entry.World.IsCollisionReady(avatar.transform.position,.5f))
                {
                    yield return new WaitForEndOfFrame();
                    string path=game.Output+".png";ScreenCapture.CaptureScreenshot(path);
                    yield return null;game.Report("NATIVE_CAPTURE_REQUESTED");yield break;
                }
                yield return null;
            }
            game.Report("NATIVE_CAPTURE_TIMEOUT");
        }
#endif
    }
}
