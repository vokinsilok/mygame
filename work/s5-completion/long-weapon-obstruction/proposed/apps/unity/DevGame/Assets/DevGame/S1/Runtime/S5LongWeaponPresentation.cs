using System;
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
