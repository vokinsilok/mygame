from pathlib import Path
import hashlib,json,difflib
R=Path('/Users/vokinsilok/DevGame');D=R/'work/s5-completion/long-weapon-obstruction';D.mkdir(exist_ok=False)
base='apps/unity/DevGame/Assets/DevGame/S1/'
geometry='''using System;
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
'''
presentation='''using System;
using UnityEngine;
using UnityEngine.SceneManagement;
namespace DevGame.S1
{
    // Только владелец видит этот pivot. Все решения о выстреле принимает сервер по своей physics scene.
    [DefaultExecutionOrder(600)]
    public sealed class S5LongWeaponPresentation:MonoBehaviour
    {
        S1Player actor;Camera view;float lowered;
        public bool Obstructed{get;private set;}
        public void Configure(S1Player owner,Camera camera){actor=owner;view=camera;}
        void LateUpdate()
        {
            if(actor==null||view==null||!actor.IsOwner||!actor.IsSpawned)return;
            var type=(S1ItemTemplate)actor.WeaponTemplate.Value;bool blocked=false;
            if(S3WeaponCatalog.IsFirearm(type))
            {
                try
                {
                    var muzzle=S5WeaponGeometry.Muzzle(view.transform.position,actor.Avatar.Yaw.Value,
                        view.transform.forward,actor.WeaponAiming.Value,S3WeaponCatalog.Profile(type));
                    blocked=S5WeaponGeometry.Blocked(actor.gameObject.scene.GetPhysicsScene(),view.transform.position,muzzle,actor.transform);
                }
                catch(InvalidOperationException){blocked=true;}
            }
            Obstructed=blocked;
            // Когда путь чист, barrel немедленно возвращён в canonical firing pose; возврат отдачи камеры здесь не выполняется.
            lowered=blocked?Mathf.MoveTowards(lowered,1,Time.unscaledDeltaTime*10):0;
            transform.localPosition=new Vector3(0,-.09f,-.22f)*lowered;
            transform.localRotation=Quaternion.Euler(28*lowered,0,0);
        }
        void OnDisable(){lowered=0;Obstructed=false;transform.localPosition=Vector3.zero;transform.localRotation=Quaternion.identity;}
    }
}
'''
changes={base+'Runtime/S5WeaponGeometry.cs':geometry,base+'Runtime/S5LongWeaponPresentation.cs':presentation}
p=base+'Server/S1Dedicated.cs';s=(R/p).read_text();a='''                    Vector3 shoulder = player.Avatar.ServerEyePosition - Vector3.up * .205f;
                    if (S4PhysicsQuery.Linecast(S4ActorPhysics(s),shoulder,Muzzle(player,aim),out _,Physics.DefaultRaycastLayers)) {''';b='''                    if (S5WeaponGeometry.Blocked(S4ActorPhysics(s),player.Avatar.ServerEyePosition,Muzzle(player,aim),player.transform)) {''';assert s.count(a)==1;s=s.replace(a,b)
a='''            if(profile.Weapon==S1ItemTemplate.Rifle){Vector3 right=Quaternion.Euler(0,player.Avatar.Yaw.Value,0)*Vector3.right;return player.Avatar.ServerEyePosition-Vector3.up*.205f+right*.22f+aim.normalized*1.37f;}
            bool ads=player.WeaponAiming.Value;
            Vector3 offset=new Vector3(ads?profile.AdsX:profile.HipX,ads?profile.AdsY:profile.HipY,ads?profile.AdsZ:profile.HipZ);
            return player.Avatar.ServerEyePosition+Quaternion.LookRotation(aim.normalized,Vector3.up)*offset;''';b='''            return S5WeaponGeometry.Muzzle(player.Avatar.ServerEyePosition,player.Avatar.Yaw.Value,aim,player.WeaponAiming.Value,profile);''';assert s.count(a)==1;s=s.replace(a,b);changes[p]=s
p=base+'Runtime/S1Game.cs';s=(R/p).read_text();assert s.count('        GameObject mountedGun;')==1;s=s.replace('        GameObject mountedGun;','        GameObject mountedGun, mountedWeaponPivot;')
a='''            if(mountedGun!=null)Destroy(mountedGun);mountedGun=null;gunFeedback=null;MountedMuzzle=null;gunMounted=false;MountedWeaponTemplate=type;''';b='''            if(mountedWeaponPivot!=null)Destroy(mountedWeaponPivot);else if(mountedGun!=null)Destroy(mountedGun);
            mountedWeaponPivot=null;mountedGun=null;gunFeedback=null;MountedMuzzle=null;gunMounted=false;MountedWeaponTemplate=type;''';assert s.count(a)==1;s=s.replace(a,b)
a='''            camera.cullingMask&=~(1<<31);mountedGun=Instantiate(prefab,camera.transform,false);''';b='''            camera.cullingMask&=~(1<<31);
            mountedWeaponPivot=new GameObject("Упор оружия");mountedWeaponPivot.transform.SetParent(camera.transform,false);
            mountedWeaponPivot.AddComponent<S5LongWeaponPresentation>().Configure(local,camera);
            mountedGun=Instantiate(prefab,mountedWeaponPivot.transform,false);''';assert s.count(a)==1;s=s.replace(a,b);changes[p]=s
rows=[];patch=[]
for p,new in changes.items():
 old=(R/p).read_text() if (R/p).exists() else '';H=lambda s:hashlib.sha256(s.encode()).hexdigest()
 for part,txt in [('before',old),('proposed',new)]:
  q=D/part/p;q.parent.mkdir(parents=True,exist_ok=True);q.write_text(txt)
 rows.append({'path':p,'new':not (R/p).exists(),'beforeSha256':H(old) if old else None,'proposedSha256':H(new)})
 patch+=difflib.unified_diff(old.splitlines(True),new.splitlines(True),fromfile='a/'+p,tofile='b/'+p)
(D/'long-weapon-obstruction.patch').write_text(''.join(patch));(D/'manifest.json').write_text(json.dumps({'status':'STAGED_NOT_ACTIVE_NOT_COMPILED','files':rows,'scope':'existing K1/M700 barrel capsule including initial overlap; ignores own hierarchy, triggers ignored, same authoritative space and 512 result budget; local independent pivot lowers/pulls model; canonical muzzle formula retained','requires':['actual isolated Unity physics positive/negative controls','actual scene/material/bone compatibility and gameplay near wall','blocked fire no ammo/shot, clear path actual muzzle','owner physics scene/room isolation'],'newSaveRPCNVSchema':False},indent=2)+'\n');print({'staged':len(rows),'productChanged':False})
