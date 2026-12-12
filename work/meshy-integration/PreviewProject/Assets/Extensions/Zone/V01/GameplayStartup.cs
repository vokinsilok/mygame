using DevGame.V01.Gameplay;
using UnityEngine;
namespace DevGame.Zone.V01
{
    public sealed class GameplayStartup:MonoBehaviour
    {
#if UNITY_SERVER
        void Start()
        {
            string path=GameplayNetworkGame.Arg("--gameplay-server-config");if(string.IsNullOrEmpty(path))return;
            var world=GetComponent<ZoneGameplayWorld>();var game=GetComponent<GameplayNetworkGame>();
            gameObject.AddComponent<DevGame.V01.Gameplay.Server.GameplayServerBoot>().Begin(game,path,world.mapId,world.mapRevision,world.mapSha256);
        }
#endif
    }
}
