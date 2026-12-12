using System;
using UnityEngine;
namespace DevGame.S1
{
    public static class S5WeaponGeometry
    {
        public const float BarrelRadius=.035f;
        public static Vector3 Muzzle(Vector3 eye,float yaw,Vector3 aim,bool ads,S3WeaponProfile profile)
        {
            if(profile==null||!float.IsFinite(aim.sqrMagnitude)||aim.sqrMagnitude<.9f||aim.sqrMagnitude>1.1f)
                throw new InvalidOperationException("S5_WEAPON_AIM_INVALID");
            if(profile.Weapon==S1ItemTemplate.Rifle)
                return eye-Vector3.up*.205f+(Quaternion.Euler(0,yaw,0)*Vector3.right)*.22f+aim.normalized*1.37f;
            Vector3 offset=new Vector3(ads?profile.AdsX:profile.HipX,ads?profile.AdsY:profile.HipY,ads?profile.AdsZ:profile.HipZ);
            return eye+Quaternion.LookRotation(aim.normalized,Vector3.up)*offset;
        }
        // Включает начальное перекрытие: ray/sphere sweep не обнаруживает все случаи старта внутри стены.
        public static bool Blocked(PhysicsScene scene,Vector3 eye,Vector3 muzzle,Transform owner)
        {
            if(!scene.IsValid()||owner==null||!float.IsFinite(eye.sqrMagnitude)||!float.IsFinite(muzzle.sqrMagnitude))return true;
            var colliders=S4PhysicsQuery.OverlapCapsule(scene,eye-Vector3.up*.205f,muzzle,BarrelRadius,Physics.DefaultRaycastLayers);
            foreach(var collider in colliders)
                if(collider!=null&&!collider.transform.IsChildOf(owner))return true;
            return false;
        }
    }
}
