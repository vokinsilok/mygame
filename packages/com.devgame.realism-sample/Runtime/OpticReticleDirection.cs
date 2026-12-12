using UnityEngine;
namespace DevGame.RealismSample {
 // Client presentation only: two authored sight sockets avoid the FBX basis
 // conversion and the offset between the stock pivot and the actual bore axis.
 [DisallowMultipleComponent,RequireComponent(typeof(Renderer))]
 public sealed class OpticReticleDirection:MonoBehaviour {
  public Transform SightOrigin,SightForward;
  Renderer surface; MaterialPropertyBlock properties;
  static readonly int Direction=Shader.PropertyToID("_OpticForwardWS");
  void OnEnable(){surface=GetComponent<Renderer>();properties=new MaterialPropertyBlock();}
  void LateUpdate(){if(SightOrigin==null||SightForward==null)return;surface.GetPropertyBlock(properties);properties.SetVector(Direction,(SightForward.position-SightOrigin.position).normalized);surface.SetPropertyBlock(properties);}
 }
}
