using System;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;
namespace DevGame.Prototype.Core
{
    public sealed partial class PrototypeAvatar
    {
        private bool extendedLocomotion;
        public bool ExtendedLocomotion
        {
            get=>extendedLocomotion;
            set
            {
                if(value==extendedLocomotion)return;
                if(!value&&controller!=null&&IsServer)ResetLocomotion();
                extendedLocomotion=value;
                if(value){if(ServerRunSpeed==WalkSpeed)ServerRunSpeed=S2RunSpeed;if(ServerSprintSpeed==SprintSpeed)ServerSprintSpeed=S2SprintSpeed;}
                else{if(ServerRunSpeed==S2RunSpeed)ServerRunSpeed=WalkSpeed;if(ServerSprintSpeed==S2SprintSpeed)ServerSprintSpeed=SprintSpeed;}
            }
        }
        public float AimMouseSensitivity {get;set;}=1;
        public Func<float,bool> ServerTrySpendStamina {get;set;}
        public bool ServerSwimming {get;private set;}
        public bool ServerHeadSubmerged {get;private set;}
        public bool ServerOnLadder=>serverLadder!=null;
        public readonly NetworkVariable<PrototypeStance> Stance=new NetworkVariable<PrototypeStance>(PrototypeStance.Standing);
        public readonly NetworkVariable<float> Lean=new NetworkVariable<float>();
        public readonly NetworkVariable<bool> ExtendedLocomotionEnabled=new NetworkVariable<bool>();
        public const float S2WalkSpeed=1.5f,S2RunSpeed=3.2f,S2SprintSpeed=5.5f,S2CrouchSpeed=1.2f,S2ProneSpeed=.5f,S2SwimSpeed=1.2f;
        public const float JumpStaminaCost=10,VaultStaminaCost=20;
        public Vector3 ServerEyePosition=>VehicleSeated.Value&&serverVehicleEye!=null?VehicleSeatEyePosition:FootPosition+Vector3.up*EyeHeight(Stance.Value)+(Quaternion.Euler(0,Yaw.Value,0)*Vector3.right)*Lean.Value;
        private PrototypeLocomotionBindings bindings=new PrototypeLocomotionBindings();
        public void ConfigureLocomotionBindings(PrototypeLocomotionBindings value){if(value==null)throw new ArgumentNullException(nameof(value));value.Validate();bindings=value.Copy();}
        public PrototypeLocomotionBindings GetLocomotionBindings()=>bindings.Copy();
        private float originalHeight,originalRadius,originalFootY;
        private Vector3 locomotionVelocity;
        private PrototypeLadderVolume serverLadder;
        private PrototypeWaterVolume serverWater;
        private readonly Collider[] locomotionOverlaps=new Collider[32];
        private readonly RaycastHit[] locomotionHits=new RaycastHit[32];
        private uint lastLocomotionSequence,lastJumpSequence,lastVaultSequence;
        private bool hasLocomotionSequence,requestJump,requestVault,intentWalk;
        private PrototypeStance intentStance;
        private float intentLean,intentVertical;
        private double locomotionReceived,locomotionRefill,locomotionTokens=10,nextJump,nextVault;
        private bool vaulting;
        private int vaultPhase;
        private double vaultExpires;
        private Vector3 vaultRaised,vaultDestination;
        private Vector3 FootPosition=>transform.TransformPoint(controller.center)-Vector3.up*(controller.height*.5f);
        private static float EyeHeight(PrototypeStance stance)=>stance==PrototypeStance.Prone?.45f:stance==PrototypeStance.Crouched?1.05f:1.6f;
        public void ProjectServerHealth(float health,bool danger)
        {
            if(!IsServer)throw new InvalidOperationException("PROTO_SERVER_REQUIRED");if(float.IsNaN(health)||float.IsInfinity(health)||health<0||health>100)throw new ArgumentOutOfRangeException(nameof(health));
            if(health<=0){controller.enabled=false;locomotionVelocity=Vector3.zero;verticalSpeed=0;ServerIsMoving=false;ServerIsSprinting=false;}
            InDanger.Value=danger;if(Health.Value!=health){Health.Value=health;StateChanged?.Invoke(this);}
        }
        private void InitializeLocomotion(){originalHeight=controller.height;originalRadius=controller.radius;originalFootY=controller.center.y-controller.height*.5f;}
        private void ResetLocomotion()
        {
            locomotionVelocity=Vector3.zero;verticalSpeed=0;serverLadder=null;serverWater=null;ServerSwimming=false;ServerHeadSubmerged=false;vaulting=false;requestJump=false;requestVault=false;hasLocomotionSequence=false;intentStance=PrototypeStance.Standing;intentLean=0;intentVertical=0;intentWalk=false;
            if(ExtendedLocomotion){controller.radius=originalRadius;controller.height=originalHeight;controller.center=new Vector3(controller.center.x,originalFootY+originalHeight*.5f,controller.center.z);Stance.Value=PrototypeStance.Standing;Lean.Value=0;}
        }
        [Rpc(SendTo.Server,Delivery=RpcDelivery.Unreliable,InvokePermission=RpcInvokePermission.Owner)]
        private void LocomotionRpc(uint sequence,byte stance,bool walk,float lean,float vertical,uint jump,uint vault,bool armed,RpcParams rpc=default)
        {
            if(!IsServer||!ExtendedLocomotion||rpc.Receive.SenderClientId!=OwnerClientId||!HasServerAuthority()||VehicleSeated.Value||vehicleExitPending||Time.realtimeSinceStartupAsDouble<vehicleWalkingAllowedAfter)return;double now=Time.realtimeSinceStartupAsDouble;
            locomotionTokens=Math.Min(10,locomotionTokens+Math.Max(0,now-locomotionRefill)*40);locomotionRefill=now;if(locomotionTokens<1){RejectedInputCount.Value++;return;}locomotionTokens--;
            if(stance>2||!float.IsFinite(lean)||!float.IsFinite(vertical)||Mathf.Abs(lean)>1||Mathf.Abs(vertical)>1||hasLocomotionSequence&&unchecked((int)(sequence-lastLocomotionSequence))<=0){RejectedInputCount.Value++;return;}
            hasLocomotionSequence=true;lastLocomotionSequence=sequence;locomotionReceived=now;intentStance=(PrototypeStance)stance;intentWalk=walk;intentLean=lean;intentVertical=vertical;
            if(!armed){intentWalk=false;intentLean=0;intentVertical=0;lastJumpSequence=jump;lastVaultSequence=vault;requestJump=false;requestVault=false;return;}
            if(unchecked((int)(jump-lastJumpSequence))>0){lastJumpSequence=jump;requestJump=true;}
            if(unchecked((int)(vault-lastVaultSequence))>0){lastVaultSequence=vault;requestVault=true;}
        }
        private bool Own(Collider collider)=>collider==null||collider.transform==transform||collider.transform.IsChildOf(transform);
        private bool ClearCapsule(Vector3 foot,float height,float radius)
        {
            var scene=gameObject.scene.GetPhysicsScene();Vector3 bottom=foot+Vector3.up*radius,top=foot+Vector3.up*(height-radius);
            int count=scene.OverlapCapsule(bottom,top,Mathf.Max(.05f,radius-controller.skinWidth),locomotionOverlaps,~0,QueryTriggerInteraction.Ignore);
            if(count==locomotionOverlaps.Length)return false;for(int i=0;i<count;i++)if(!Own(locomotionOverlaps[i]))return false;return true;
        }
        private bool TryEnableRestoredPose(out CapsuleRestoreSupport support)
        {
            if(CapsulePoseRestore.TryEnable(controller,out support))return true;
            if(support.Failure!="PROTO_RESTORE_UNSUPPORTED"&&support.Failure!="PROTO_RESTORE_COLLISION")return false;
            // Геометрия могла подняться после сохранения. Допустим только локальный подъём в пределах обычной ступени.
            Vector3 original=transform.position,foot=FootPosition;
            float maximumRise=controller.stepOffset;
            if(maximumRise<=0)return false;
            float probeHeight=maximumRise+controller.radius+controller.skinWidth;
            var physics=gameObject.scene.GetPhysicsScene();
            if(!physics.Raycast(foot+Vector3.up*probeHeight,Vector3.down,out var hit,probeHeight,~0,QueryTriggerInteraction.Ignore)||
                Own(hit.collider)||hit.rigidbody!=null||hit.collider is CharacterController||hit.collider.GetComponentInParent<PrototypeAvatar>()!=null||
                Vector3.Dot(hit.normal,Vector3.up)<Mathf.Cos(controller.slopeLimit*Mathf.Deg2Rad))return false;
            float rise=hit.point.y+controller.skinWidth-foot.y;
            if(!float.IsFinite(rise)||rise<=0||rise>maximumRise)return false;
            Vector3 candidate=original+Vector3.up*rise;
            if(!StreamingReadyFor(candidate,controller.radius+.1f)||!ClearCapsule(foot+Vector3.up*rise,controller.height,controller.radius)||!HasLeaseAuthority())return false;
            // До проверки свободной капсулы поза не меняется; исходная проверка support остаётся обязательной.
            transform.position=candidate;Physics.SyncTransforms();
            if(CapsulePoseRestore.TryEnable(controller,out support))return true;
            transform.position=original;Physics.SyncTransforms();
            return false;
        }
        private bool ClearPath(Vector3 startFoot,Vector3 endFoot)
        {
            Vector3 delta=endFoot-startFoot;if(delta.sqrMagnitude<.000001f)return true;float radius=Mathf.Max(.05f,controller.radius-controller.skinWidth);
            int count=gameObject.scene.GetPhysicsScene().CapsuleCast(startFoot+Vector3.up*controller.radius,startFoot+Vector3.up*(controller.height-controller.radius),radius,delta.normalized,locomotionHits,delta.magnitude,~0,QueryTriggerInteraction.Ignore);
            if(count==locomotionHits.Length)return false;for(int i=0;i<count;i++)if(!Own(locomotionHits[i].collider))return false;return true;
        }
        private void SetPosture(PrototypeStance wanted)
        {
            float height=wanted==PrototypeStance.Prone?.65f:wanted==PrototypeStance.Crouched?1.2f:originalHeight;
            float radius=Mathf.Min(originalRadius,height*.5f-.02f);Vector3 foot=FootPosition;
            if(wanted!=Stance.Value&&!ClearCapsule(foot,height,radius))return;
            if(Mathf.Abs(controller.height-height)>.001f||Mathf.Abs(controller.radius-radius)>.001f){controller.radius=radius;controller.height=height;controller.center=new Vector3(controller.center.x,originalFootY+height*.5f,controller.center.z);}
            Stance.Value=wanted;
        }
        private void UpdateWater()
        {
            Vector3 foot=FootPosition;ServerSwimming=PrototypeWaterVolume.TryFind(foot+Vector3.up*Mathf.Min(.9f,controller.height*.5f),out serverWater,gameObject.scene.handle);
            ServerHeadSubmerged=ServerSwimming&&serverWater.Contains(foot+Vector3.up*(controller.height-.15f));
        }
        private void UpdateLean(float delta,bool fresh)
        {
            bool wallBlocked=false;float desired=ServerMovementAllowed&&fresh&&!ServerSwimming&&!ServerOnLadder&&!vaulting?intentLean*.25f:0;
            if(Mathf.Abs(desired)>.001f){Vector3 head=FootPosition+Vector3.up*EyeHeight(Stance.Value),direction=(Quaternion.Euler(0,Yaw.Value,0)*Vector3.right)*Mathf.Sign(desired);
                int count=gameObject.scene.GetPhysicsScene().SphereCast(head,.12f,direction,locomotionHits,Mathf.Abs(desired),~0,QueryTriggerInteraction.Ignore);
                if(count==locomotionHits.Length){desired=0;wallBlocked=true;}else for(int i=0;i<count;i++)if(!Own(locomotionHits[i].collider)){desired=Mathf.Sign(desired)*Mathf.Min(Mathf.Abs(desired),Mathf.Max(0,locomotionHits[i].distance-.02f));wallBlocked=true;}
            }
            if(wallBlocked&&Mathf.Abs(Lean.Value)>Mathf.Abs(desired))Lean.Value=desired;
            Lean.Value=Mathf.MoveTowards(Lean.Value,desired,delta*.75f);
        }
        private void PrepareExtendedMovement(ref Vector3 horizontal,ref bool sprint,float delta)
        {
            ExtendedLocomotionEnabled.Value=true;double now=Time.realtimeSinceStartupAsDouble;bool fresh=hasLocomotionSequence&&now-locomotionReceived<=MovementIntentGate.InputLifetimeSeconds;
            bool jump=fresh&&requestJump,vault=fresh&&requestVault;requestJump=false;requestVault=false;
            if(!ServerMovementAllowed){horizontal=Vector3.zero;sprint=false;locomotionVelocity=Vector3.zero;serverLadder=null;vaulting=false;intentLean=0;UpdateWater();if(ServerSwimming)verticalSpeed=0;else verticalSpeed=Math.Min(0,verticalSpeed);UpdateLean(delta,false);return;}
            SetPosture(fresh?intentStance:Stance.Value);UpdateWater();if(ServerSwimming&&Stance.Value!=PrototypeStance.Standing)SetPosture(PrototypeStance.Standing);
            float sourceSpeed=sprint?ServerSprintSpeed:ServerRunSpeed;Vector3 direction=horizontal/Mathf.Max(.01f,sourceSpeed);direction=Vector3.ClampMagnitude(direction,1);
            float multiplier=ServerRunSpeed/Mathf.Max(.01f,S2RunSpeed);
            if(vault&&now>=nextVault)
            {
                nextVault=now+.75;
                if(serverLadder!=null){serverLadder=null;}
                else if(PrototypeLadderVolume.TryFind(FootPosition,out var ladder,gameObject.scene.handle)&&Stance.Value!=PrototypeStance.Prone){serverLadder=ladder;vaulting=false;}
                else TryBeginVault(now);
            }
            if(jump&&!vaulting&&!ServerSwimming&&serverLadder==null&&controller.isGrounded&&Stance.Value==PrototypeStance.Standing&&now>=nextJump&&ServerSprintAllowed)
            {nextJump=now+.75;if(ServerTrySpendStamina!=null&&ServerTrySpendStamina(JumpStaminaCost))verticalSpeed=Mathf.Sqrt(2*Mathf.Abs(Physics.gravity.y)*1.0f);}
            if(vaulting){sprint=false;horizontal=Vector3.zero;locomotionVelocity=Vector3.zero;verticalSpeed=0;UpdateLean(delta,fresh);return;}
            if(serverLadder!=null)
            {
                if(!serverLadder.isActiveAndEnabled||ServerSwimming){serverLadder=null;}
                else
                {
                    Vector3 foot=FootPosition;float axis=fresh?(Mathf.Abs(intentVertical)>.01f?intentVertical:Vector3.Dot(direction,Quaternion.Euler(0,Yaw.Value,0)*Vector3.forward)):0;
                    Vector3 line=serverLadder.Closest(foot);Vector3 correction=line-foot;correction.y=0;Vector3 lateral=Vector3.ClampMagnitude(correction*3,1.2f);
                    horizontal=lateral;verticalSpeed=axis*Mathf.Clamp(serverLadder.ClimbSpeed,.2f,1.5f);sprint=false;locomotionVelocity=horizontal;
                    if(axis>0&&foot.y>=serverLadder.Top.y-.05f||axis<0&&foot.y<=serverLadder.Bottom.y+.05f)serverLadder=null;
                    UpdateLean(delta,fresh);return;
                }
            }
            float speed=Stance.Value==PrototypeStance.Prone?S2ProneSpeed:Stance.Value==PrototypeStance.Crouched?S2CrouchSpeed:fresh&&intentWalk?S2WalkSpeed:sprint?ServerSprintSpeed:ServerRunSpeed;
            if(Stance.Value!=PrototypeStance.Standing||fresh&&intentWalk)sprint=false;
            if(ServerSwimming)
            {
                speed=S2SwimSpeed;sprint=false;float vertical=fresh?intentVertical:0;float targetFoot=serverWater.SurfaceY-controller.height*.75f;
                verticalSpeed=Mathf.Clamp((targetFoot-FootPosition.y)*2,-.6f,.6f)+vertical*S2SwimSpeed;verticalSpeed=Mathf.Clamp(verticalSpeed,-S2SwimSpeed,S2SwimSpeed);
            }
            if(ServerSwimming||Stance.Value!=PrototypeStance.Standing||fresh&&intentWalk)speed*=multiplier;
            locomotionVelocity=Vector3.MoveTowards(locomotionVelocity,direction*speed,delta*(direction.sqrMagnitude>.001f?8:12));horizontal=locomotionVelocity;UpdateLean(delta,fresh);
        }
        private void TryBeginVault(double now)
        {
            if(Stance.Value!=PrototypeStance.Standing||!ServerSprintAllowed||!controller.isGrounded&&!ServerSwimming||ServerTrySpendStamina==null)return;
            var physics=gameObject.scene.GetPhysicsScene();Vector3 foot=FootPosition,forward=Quaternion.Euler(0,Yaw.Value,0)*Vector3.forward;
            if(!physics.Raycast(foot+Vector3.up*.35f,forward,out var wall,1.1f,~0,QueryTriggerInteraction.Ignore)||Own(wall.collider))return;
            Vector3 over=wall.point+forward*(controller.radius+.15f);over.y=foot.y+1.45f;
            if(!physics.Raycast(over,Vector3.down,out var top,1.5f,~0,QueryTriggerInteraction.Ignore)||Vector3.Dot(top.normal,Vector3.up)<.7f)return;
            float rise=top.point.y-foot.y;if(rise<.2f||rise>1.2f)return;
            Vector3 destination=new Vector3(over.x,top.point.y+.04f,over.z),raised=new Vector3(foot.x,destination.y+.04f,foot.z);
            if(!StreamingReadyFor(destination,controller.radius+.1f)||!ClearCapsule(destination,controller.height,controller.radius)||!ClearPath(foot,raised)||!ClearPath(raised,new Vector3(destination.x,raised.y,destination.z)))return;
            if(!ServerTrySpendStamina(VaultStaminaCost))return;vaultRaised=raised;vaultDestination=destination;vaultPhase=0;vaultExpires=now+2;vaulting=true;serverLadder=null;
        }
        private CollisionFlags MoveExtended(Vector3 horizontal,float delta)
        {
            Vector3 motion;
            if(vaulting)
            {
                if(Time.realtimeSinceStartupAsDouble>vaultExpires||!ServerMovementAllowed){vaulting=false;return CollisionFlags.None;}
                Vector3 foot=FootPosition;Vector3 target=vaultPhase==0?vaultRaised:vaultPhase==1?new Vector3(vaultDestination.x,vaultRaised.y,vaultDestination.z):vaultDestination;
                Vector3 next=Vector3.MoveTowards(foot,target,delta*2);motion=next-foot;
                if(!StreamingReadyFor(transform.position+motion,controller.radius+.1f)||!ClearPath(foot,next)){vaulting=false;return CollisionFlags.None;}
                var flags=controller.Move(motion);if((FootPosition-target).sqrMagnitude<.0025f){vaultPhase++;if(vaultPhase>2)vaulting=false;}return flags;
            }
            if(!ServerSwimming&&serverLadder==null){if(controller.isGrounded&&verticalSpeed<0)verticalSpeed=-2;verticalSpeed=Mathf.Max(verticalSpeed+Physics.gravity.y*delta,-30);}
            motion=(horizontal+Vector3.up*verticalSpeed)*delta;
            if(!StreamingReadyFor(transform.position+motion,controller.radius+.1f))motion=Vector3.zero;
            return controller.Move(motion);
        }
#if !UNITY_SERVER
        private PrototypeStance localStance;
        private uint jumpSequence,vaultSequence;
        private bool localWalk;
        private float localLean,localVertical;
        private double diagnosticLocomotionUntil;
        private bool diagnosticLocomotionActive,diagnosticWalk,diagnosticJumpHeld,diagnosticVaultHeld;
        private float diagnosticLean,diagnosticVertical;
        private PrototypeStance diagnosticStance;
        public void SetDiagnosticLocomotion(PrototypeStance stance,bool walk,float lean,float vertical,bool jump,bool vault)
        {
            if(!IsOwner||!IsClient||(!Application.isEditor&&!Debug.isDebugBuild)||Environment.GetEnvironmentVariable("DEVGAME_SYNTHETIC_TEST")!="1"||(Array.IndexOf(Environment.GetCommandLineArgs(),"--s2-gameplay-probe")<0&&Array.IndexOf(Environment.GetCommandLineArgs(),"--s3-gameplay-probe")<0))return;
            if(!Enum.IsDefined(typeof(PrototypeStance),stance)||!float.IsFinite(lean)||!float.IsFinite(vertical))return;
            diagnosticLocomotionActive=true;diagnosticLocomotionUntil=Time.realtimeSinceStartupAsDouble+.25;
            diagnosticStance=stance;diagnosticWalk=walk;diagnosticLean=Mathf.Clamp(lean,-1,1);diagnosticVertical=Mathf.Clamp(vertical,-1,1);
            if(jump&&!diagnosticJumpHeld)jumpSequence++;if(vault&&!diagnosticVaultHeld)vaultSequence++;
            diagnosticJumpHeld=jump;diagnosticVaultHeld=vault;
        }
        private void CaptureLocomotionInput(bool ordinary)
        {
            if(diagnosticLocomotionActive&&Time.realtimeSinceStartupAsDouble<=diagnosticLocomotionUntil){localStance=diagnosticStance;localWalk=diagnosticWalk;localLean=diagnosticLean;localVertical=diagnosticVertical;return;}
            diagnosticJumpHeld=false;diagnosticVaultHeld=false;
            localWalk=false;localLean=0;localVertical=0;if(!ordinary)return;
            if(Input.GetKeyDown(bindings.Crouch))localStance=localStance==PrototypeStance.Crouched?PrototypeStance.Standing:PrototypeStance.Crouched;
            if(Input.GetKeyDown(bindings.Prone))localStance=localStance==PrototypeStance.Prone?PrototypeStance.Standing:PrototypeStance.Prone;
            localWalk=Input.GetKey(bindings.Walk);localLean=(Input.GetKey(bindings.LeanRight)?1:0)-(Input.GetKey(bindings.LeanLeft)?1:0);
            localVertical=(Input.GetKey(bindings.JumpAscend)?1:0)-(Input.GetKey(bindings.Walk)?1:0);
            if(Input.GetKeyDown(bindings.JumpAscend))jumpSequence++;if(Input.GetKeyDown(bindings.VaultLadder))vaultSequence++;
        }
        private void SendLocomotionInput(uint sequence,bool armed){if(ExtendedLocomotionEnabled.Value)LocomotionRpc(sequence,(byte)localStance,localWalk,localLean,localVertical,jumpSequence,vaultSequence,armed||(diagnosticLocomotionActive&&Time.realtimeSinceStartupAsDouble<=diagnosticLocomotionUntil));}
        private void ProjectLocomotionCamera()
        {
            if(!ExtendedLocomotionEnabled.Value)return;Vector3 target=new Vector3(Lean.Value,originalFootY+EyeHeight(Stance.Value),0);
            ownedCamera.transform.localPosition=Vector3.Lerp(ownedCamera.transform.localPosition,target,1-Mathf.Exp(-12*Time.deltaTime));
        }
#endif
    }
}
