using System;
using Unity.Netcode;
using UnityEngine;

namespace DevGame.Prototype.Core
{
    public sealed partial class PrototypeAvatar
    {
        // Публично только наличие seat. Character/body/session/права здесь не реплицируются.
        public readonly NetworkVariable<bool> VehicleSeated=new NetworkVariable<bool>(false,NetworkVariableReadPermission.Everyone,NetworkVariableWritePermission.Server);
        public event Action<PrototypeAvatar,string> ServerVehicleSeatInvalidated;
        Transform serverVehicleSeat,serverVehicleEye;
        ulong serverSeatVehicle;
        int serverSeatIndex=-1;
        Guid serverSeatBindingId;
        bool vehicleExitPending;
        double vehicleWalkingAllowedAfter;
        public bool ServerVehicleExitPending=>IsServer&&vehicleExitPending;
        public Vector3 VehicleSeatEyePosition=>serverVehicleEye!=null?serverVehicleEye.position:transform.position;
        public Guid ServerVehicleSeatBindingId=>IsServer?serverSeatBindingId:Guid.Empty;
        public bool ServerHasVehicleSeat(ulong vehicleNetworkId,int index)=>IsServer&&VehicleSeated.Value&&serverSeatVehicle==vehicleNetworkId&&serverSeatIndex==index;
        public void ServerLoseVehicleSeat(string reason)
        {if(!IsServer)throw new InvalidOperationException("PROTO_SERVER_REQUIRED");InvalidateServerVehicleSeat(reason);}

        // Только post-commit Root projection, не RPC и не клиентское подтверждение посадки.
        public void ServerAttachVehicleSeat(ulong vehicleNetworkId,int seatIndex,Transform seat,Transform eye)
        {
            if(!IsServer||!IsSpawned||!HasServerAuthority()||Health.Value<=0||seatIndex<0||seat==null||eye==null||!eye.IsChildOf(seat)||!SeatFinite(seat.position)||!SeatFinite(eye.position))throw new InvalidOperationException("PROTO_VEHICLE_SEAT_BIND");
            if(VehicleSeated.Value&&(serverSeatVehicle!=vehicleNetworkId||serverSeatIndex!=seatIndex))throw new InvalidOperationException("PROTO_VEHICLE_SEAT_ALREADY_BOUND");
            if(!VehicleSeated.Value)serverSeatBindingId=Guid.NewGuid();
            serverSeatVehicle=vehicleNetworkId;serverSeatIndex=seatIndex;serverVehicleSeat=seat;serverVehicleEye=eye;vehicleExitPending=false;
            controller.enabled=false;ResetLocomotion();ServerIsMoving=false;ServerIsSprinting=false;ServerHorizontalSpeed=0;VehicleSeated.Value=true;
            SyncServerVehicleSeat();
        }
        public void SyncServerVehicleSeat()
        {
            if(!IsServer||!VehicleSeated.Value)return;
            if(serverVehicleSeat==null||serverVehicleEye==null||!SeatFinite(serverVehicleSeat.position)){InvalidateServerVehicleSeat("anchor-lost");return;}
            controller.enabled=false;
            Vector3 previous=transform.position;
            transform.SetPositionAndRotation(serverVehicleSeat.position,serverVehicleSeat.rotation);
            Position.Value=transform.position;Yaw.Value=serverVehicleSeat.eulerAngles.y;
            if((previous-transform.position).sqrMagnitude>.000001f)StateChanged?.Invoke(this);
        }
        // Root заранее резервирует и проверяет safe pose/NLR в той же операции Exit.
        // После commit повторяем настоящую capsule/support проверку; false не включает пешую физику.
        public bool TryServerCompleteVehicleExit(ulong vehicleNetworkId,Guid bindingId,Vector3 safePosition,float safeYaw)
        {
            if(!IsServer||!IsSpawned||bindingId==Guid.Empty||bindingId!=serverSeatBindingId||(!VehicleSeated.Value&&!vehicleExitPending)||serverSeatVehicle!=vehicleNetworkId||!SeatFinite(safePosition)||!float.IsFinite(safeYaw)||!StreamingReadyFor(safePosition,controller.radius+.1f))return false;
            Vector3 before=transform.position;Quaternion rotation=transform.rotation;
            controller.enabled=false;ResetLocomotion();transform.SetPositionAndRotation(safePosition,Quaternion.Euler(0,Mathf.Repeat(safeYaw,360),0));
            if(Health.Value>0&&!CapsulePoseRestore.TryEnable(controller,out _))
            {controller.enabled=false;transform.SetPositionAndRotation(before,rotation);Physics.SyncTransforms();return false;}
            serverVehicleSeat=serverVehicleEye=null;serverSeatIndex=-1;serverSeatBindingId=Guid.Empty;vehicleExitPending=false;
            groundedAtSpawn=true;restorePending=false;vehicleWalkingAllowedAfter=Time.realtimeSinceStartupAsDouble+MovementIntentGate.InputLifetimeSeconds;
            Position.Value=transform.position;Yaw.Value=Mathf.Repeat(safeYaw,360);ServerIsMoving=false;ServerIsSprinting=false;ServerHorizontalSpeed=0;
            VehicleSeated.Value=false;
            StateChanged?.Invoke(this);return true;
        }
        void InvalidateServerVehicleSeat(string reason)
        {
            if(!IsServer||(!VehicleSeated.Value&&serverVehicleSeat==null))return;
            controller.enabled=false;ResetLocomotion();serverVehicleSeat=serverVehicleEye=null;serverSeatIndex=-1;vehicleExitPending=true;VehicleSeated.Value=false;
            ServerIsMoving=false;ServerIsSprinting=false;ServerHorizontalSpeed=0;ServerVehicleSeatInvalidated?.Invoke(this,reason);
        }
        void ClearVehicleSeatForRestore()
        {
            InvalidateServerVehicleSeat("restore");vehicleExitPending=false;serverSeatBindingId=Guid.Empty;serverVehicleSeat=serverVehicleEye=null;serverSeatIndex=-1;
        }
        bool AdvanceVehicleSeat(float delta)
        {
            if(!VehicleSeated.Value&&!vehicleExitPending&&Time.realtimeSinceStartupAsDouble>=vehicleWalkingAllowedAfter)return false;
            if(VehicleSeated.Value)
            {
                SyncServerVehicleSeat();if(!VehicleSeated.Value)return true;
            }
            if(vehicleExitPending||VehicleSeated.Value)controller.enabled=false;
            ResetLocomotion();ServerIsMoving=false;ServerIsSprinting=false;ServerHorizontalSpeed=0;
            if(!StreamingReadyFor(transform.position,controller.radius+.1f)){vitals?.Suspend();return true;}
            if(ExtendedLocomotion&&VehicleSeated.Value)
            {
                ServerSwimming=PrototypeWaterVolume.TryFind(transform.position,out serverWater,gameObject.scene.handle);
                ServerHeadSubmerged=PrototypeWaterVolume.TryFind(serverVehicleEye.position,out _,gameObject.scene.handle);
            }
            if(vitals!=null){vitals.Advance(delta,false,false);RefreshVitalsProjection();}
            if(Health.Value<=0)InvalidateServerVehicleSeat("death");
            return true;
        }
        void VehicleSeatNetworkSpawn(){VehicleSeated.OnValueChanged+=VehicleSeatChanged;}
        void VehicleSeatNetworkDespawn()
        {
            if(IsServer)InvalidateServerVehicleSeat("despawn");
            VehicleSeated.OnValueChanged-=VehicleSeatChanged;
#if !UNITY_SERVER
            ClearClientVehicleSeatPresentation();
#endif
        }
        void VehicleSeatChanged(bool before,bool after)
        {
#if !UNITY_SERVER
            if(!after)ClearClientVehicleSeatPresentation();
#endif
        }
        static bool SeatFinite(Vector3 value)=>float.IsFinite(value.x)&&float.IsFinite(value.y)&&float.IsFinite(value.z);

#if !UNITY_SERVER
        Transform clientVehicleSeat,clientVehicleEye;
        ulong clientSeatVehicle;
        int clientSeatIndex=-1;
        float vehicleLookYaw,vehicleLookPitch,vehicleLookYawLimit,vehicleLookPitchMinimum,vehicleLookPitchMaximum;
        public void ClientBindVehicleSeatPresentation(ulong vehicleNetworkId,int seatIndex,Transform seat,Transform eye,float yawLimit,float minimumPitch,float maximumPitch)
        {
            if(!IsClient||!IsSpawned||!VehicleSeated.Value||seat==null||eye==null||!eye.IsChildOf(seat)||!float.IsFinite(yawLimit)||yawLimit<0||yawLimit>180||!float.IsFinite(minimumPitch)||!float.IsFinite(maximumPitch)||minimumPitch>maximumPitch||minimumPitch< -89||maximumPitch>89)return;
            if(clientVehicleSeat==null||clientSeatVehicle!=vehicleNetworkId||clientSeatIndex!=seatIndex)
            {vehicleLookYaw=vehicleLookPitch=0;ClearDiagnosticInput();nativeGate.Disarm();}
            clientSeatVehicle=vehicleNetworkId;clientSeatIndex=seatIndex;clientVehicleSeat=seat;clientVehicleEye=eye;
            vehicleLookYawLimit=yawLimit;vehicleLookPitchMinimum=minimumPitch;vehicleLookPitchMaximum=maximumPitch;
        }
        public void ClientProjectVehicleSeat(ulong vehicleNetworkId)
        {
            if(!IsClient||!VehicleSeated.Value||clientVehicleSeat==null||clientSeatVehicle!=vehicleNetworkId)return;
            if(!IsServer)transform.SetPositionAndRotation(clientVehicleSeat.position,clientVehicleSeat.rotation);
            if(IsOwner&&ownedCamera!=null&&clientVehicleEye!=null)
                ownedCamera.transform.SetPositionAndRotation(clientVehicleEye.position,clientVehicleEye.rotation*Quaternion.Euler(vehicleLookPitch,vehicleLookYaw,0));
        }
        public void ClientUnbindVehicleSeatPresentation(ulong vehicleNetworkId)
        {if(clientVehicleSeat!=null&&clientSeatVehicle==vehicleNetworkId)ClearClientVehicleSeatPresentation();}
        void ClearClientVehicleSeatPresentation()
        {
            if(clientVehicleSeat==null&&clientSeatIndex<0)return;
            clientVehicleSeat=clientVehicleEye=null;clientSeatIndex=-1;vehicleLookYaw=vehicleLookPitch=0;nativeGate.Disarm();ClearDiagnosticInput();
            if(IsOwner&&ownedCamera!=null)
            {ownedCamera.transform.localPosition=new Vector3(0,1.6f,0);localYaw=Yaw.Value;pitch=0;}
        }
        void UpdateVehicleSeatLook()
        {
            nativeGate.Disarm();NativeDiagnostics.source="vehicle-seat";NativeDiagnostics.desired=Vector2.zero;
            if(!presentationBlocked&&presentationChangedFrame!=Time.frameCount&&Application.isFocused&&Input.GetKeyDown(KeyCode.Escape))
            {
                bool unlock=Cursor.lockState==CursorLockMode.Locked;Cursor.lockState=unlock?CursorLockMode.None:CursorLockMode.Locked;Cursor.visible=unlock;
            }
            if(!Application.isFocused||presentationBlocked||Cursor.lockState!=CursorLockMode.Locked)return;
            Vector2 look=new Vector2(Input.GetAxis("Mouse X"),Input.GetAxis("Mouse Y"))*(Input.GetMouseButton(1)?AimMouseSensitivity:bindings.MouseSensitivity);
            look.x+=((Input.GetKey(bindings.LookRight)?1:0)-(Input.GetKey(bindings.LookLeft)?1:0))*bindings.KeyboardLookDegreesPerSecond*Time.deltaTime;
            look.y+=((Input.GetKey(bindings.LookUp)?1:0)-(Input.GetKey(bindings.LookDown)?1:0))*bindings.KeyboardLookDegreesPerSecond*Time.deltaTime;
            vehicleLookYaw=Mathf.Clamp(vehicleLookYaw+look.x,-vehicleLookYawLimit,vehicleLookYawLimit);vehicleLookPitch=Mathf.Clamp(vehicleLookPitch-look.y,vehicleLookPitchMinimum,vehicleLookPitchMaximum);
        }
        void ApplyVehicleSeatKick(float amount)
        {if(IsOwner&&float.IsFinite(amount))vehicleLookPitch=Mathf.Clamp(vehicleLookPitch-Mathf.Clamp(amount,0,8),vehicleLookPitchMinimum,vehicleLookPitchMaximum);}
#endif
    }
}
