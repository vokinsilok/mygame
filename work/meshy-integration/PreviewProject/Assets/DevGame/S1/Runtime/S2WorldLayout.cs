using UnityEngine;
namespace DevGame.S1
{
    // География активного среза, общая для серверных проверок и представления.
    public static class S2WorldLayout
    {
        public static readonly Vector3[] Traders={new Vector3(0,.05f,6.7f),new Vector3(0,.05f,386)};
        public static readonly Vector3[] Workbenches={new Vector3(-4,.03f,8),new Vector3(-4,.03f,388)};
        public static Vector3 Nearest(Vector3 position,Vector3[] points){var best=points[0];float distance=(position-best).sqrMagnitude;foreach(var point in points)if((position-point).sqrMagnitude<distance){best=point;distance=(position-point).sqrMagnitude;}return best;}
        public static float TraderDistance(Vector3 position)=>Vector3.Distance(position,Nearest(position,Traders));
        public static float WorkbenchDistance(Vector3 position)=>Vector3.Distance(position,Nearest(position,Workbenches));
    }
}
