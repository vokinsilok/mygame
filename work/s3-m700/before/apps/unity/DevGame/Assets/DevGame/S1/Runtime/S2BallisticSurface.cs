using UnityEngine;
namespace DevGame.S1
{
    public enum S2SurfaceKind:byte {Wood,Metal,Stone,Glass}
    public sealed class S2BallisticSurface:MonoBehaviour
    {
        public S2SurfaceKind Kind;
        public float ThicknessMetres=.1f;
        public float ResistancePerMetre=>Kind==S2SurfaceKind.Metal?200:Kind==S2SurfaceKind.Stone?300:Kind==S2SurfaceKind.Glass?10:50;
        public float RicochetCosine=>Kind==S2SurfaceKind.Metal?.25f:Kind==S2SurfaceKind.Stone?.2f:0;
        private void OnValidate(){if(!float.IsFinite(ThicknessMetres))ThicknessMetres=.1f;ThicknessMetres=Mathf.Clamp(ThicknessMetres,.001f,2);}
    }
}
