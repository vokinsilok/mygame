using System;
using System.Collections.Generic;
using DevGame.Prototype.Core;
using UnityEngine;
namespace DevGame.V01.Gameplay
{
    /// <summary>Pending restore и spawned actor занимают один slot; существующий streaming budget не расширяется.</summary>
    public sealed class WorldTargets:IDisposable
    {
        private readonly IPrototypeWorldStreaming world;private readonly Transform parent;private readonly int limit;
        private readonly Dictionary<Guid,Transform> targets=new Dictionary<Guid,Transform>();private readonly HashSet<Guid> pending=new HashSet<Guid>();
        private bool disposed;
        public int Count=>targets.Count;
        public WorldTargets(IPrototypeWorldStreaming world,Transform parent,int limit=2)
        {this.world=world??throw new ArgumentNullException(nameof(world));this.parent=parent;if(limit<1||limit>2)throw new ArgumentOutOfRangeException(nameof(limit));this.limit=limit;}
        public Transform Reserve(Guid id,Vector3 position)
        {
            if(disposed||targets.ContainsKey(id)||targets.Count>=limit)throw new InvalidOperationException("WORLD_TARGET_CAPACITY");
            if(!float.IsFinite(position.x)||!float.IsFinite(position.y)||!float.IsFinite(position.z))throw new ArgumentException("WORLD_TARGET_POSITION");
            var anchor=new GameObject("Pending restore anchor").transform;anchor.SetParent(parent,false);anchor.position=position;
            targets.Add(id,anchor);pending.Add(id);Refresh();return anchor;
        }
        public void Commit(Guid id,Transform actor)
        {
            if(disposed||actor==null||!pending.Remove(id))throw new InvalidOperationException("WORLD_TARGET_COMMIT");
            var anchor=targets[id];targets[id]=actor;Refresh();UnityEngine.Object.Destroy(anchor.gameObject);
        }
        public void Release(Guid id)
        {
            if(!targets.TryGetValue(id,out var target))return;targets.Remove(id);
            if(pending.Remove(id)&&target!=null)UnityEngine.Object.Destroy(target.gameObject);if(!disposed)Refresh();
        }
        private void Refresh(){world.SetTargets(new List<Transform>(targets.Values));}
        public void Dispose(){if(disposed)return;foreach(var id in new List<Guid>(targets.Keys))Release(id);disposed=true;}
    }
}
