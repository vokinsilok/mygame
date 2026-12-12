using System;
// Only field binding for the real S4WorldResourceContent(Guid,string) constructor.
// No engine, physics, domain rules or content signature algorithm is stubbed.
using Newtonsoft.Json;
namespace UnityEngine
{
    public struct Vector3{public float x,y,z;public Vector3(float x,float y,float z){this.x=x;this.y=y;this.z=z;}}
    public sealed class TextAsset{public string text;}
    public static class JsonUtility{public static T FromJson<T>(string value)=>JsonConvert.DeserializeObject<T>(value);}
}
namespace DevGame.S1
{
    public sealed class S4WorldBootstrap{public bool Initialized;public System.Guid WorldId;public UnityEngine.TextAsset OriginalManifest;
        public static bool TryRoom(string space, out Guid room)
        { room = Guid.Empty; return space != null && space.StartsWith("bunker:", StringComparison.Ordinal) && Guid.TryParseExact(space.Substring(7), "N", out room) && room != Guid.Empty; }
}
}
