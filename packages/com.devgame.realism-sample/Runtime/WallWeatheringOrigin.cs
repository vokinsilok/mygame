using UnityEngine;
namespace DevGame.RealismSample {
 public sealed class WallWeatheringOrigin:MonoBehaviour {
  public Renderer[] Targets;
  float previous=float.NaN;MaterialPropertyBlock properties;
  static readonly int BaseHeight=Shader.PropertyToID("_WearBaseY");
  void LateUpdate(){float height=transform.position.y;if(height==previous||Targets==null)return;previous=height;if(properties==null)properties=new MaterialPropertyBlock();foreach(var r in Targets){if(r==null)continue;r.GetPropertyBlock(properties);properties.SetFloat(BaseHeight,height);r.SetPropertyBlock(properties);}}
 }
}
