using System;
using DevGame.Prototype.Core;
using UnityEngine;
namespace DevGame.V01.Gameplay
{
    public sealed class GameplayEntry:MonoBehaviour
    {
        public MonoBehaviour worldProvider;
        public IPrototypeWorldStreaming World {get;private set;}
        public IPrototypeWorldLayout Layout {get;private set;}
        public WorldTargets Targets {get;private set;}
        public bool Stopping {get;private set;}
        private void Awake()
        {
            World=worldProvider as IPrototypeWorldStreaming;Layout=worldProvider as IPrototypeWorldLayout;
            if(World==null||Layout==null)throw new InvalidOperationException("GAMEPLAY_WORLD_PROVIDER_REQUIRED");
            Targets=new WorldTargets(World,transform,2);
        }
        public void BeginShutdown(){if(Stopping)return;Stopping=true;Targets.Dispose();World.BeginShutdown();}
        private void OnDestroy(){if(Targets!=null&&!Stopping)BeginShutdown();}
    }
}
