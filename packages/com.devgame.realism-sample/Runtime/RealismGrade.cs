using UnityEngine;
namespace DevGame.RealismSample {
 [ExecuteAlways,RequireComponent(typeof(Camera))]
 public sealed class RealismGrade:MonoBehaviour {
  public Shader Shader; [Range(.1f,3)]public float Exposure=.85f;
  Material material;
  void OnRenderImage(RenderTexture source,RenderTexture target) {
   if(Shader==null){Graphics.Blit(source,target);return;}
   if(material==null)material=new Material(Shader){hideFlags=HideFlags.HideAndDontSave};
   material.SetFloat("_Exposure",Exposure);Graphics.Blit(source,target,material);
  }
  void OnDisable(){Release(ref material);}
  void Release(ref Material m){if(m==null)return;if(Application.isPlaying)Destroy(m);else DestroyImmediate(m);m=null;}
 }
}
