using UnityEngine;
namespace DevGame.V01.QA.GameplayTransport
{
    public sealed class WalletSdkBuildMarker : MonoBehaviour
    {
        private void Awake()
        {
#if UNITY_SERVER
            Debug.Log("WALLET_SDK_SERVER_BUILD "+typeof(DevGame.V01.GameplayTransport.ServerWalletTransport).FullName);
#else
            Debug.Log("WALLET_SDK_CLIENT_BUILD");
#endif
        }
    }
}
