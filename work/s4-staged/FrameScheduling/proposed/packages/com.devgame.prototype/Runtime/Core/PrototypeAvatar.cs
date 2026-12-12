using System;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace DevGame.Prototype.Core
{
    [RequireComponent(typeof(CharacterController), typeof(NetworkObject))]
    public sealed partial class PrototypeAvatar : NetworkBehaviour
    {
        public const float WalkSpeed = 3.5f;
        public const float SprintSpeed = 6;
        public float ServerRunSpeed { get; set; } = WalkSpeed;
        public float ServerSprintSpeed { get; set; } = SprintSpeed;
        public bool ServerMovementAllowed { get; set; } = true;
        // Scoped server snapshot cut: сохраняет gravity/input/motion state без нового шага.
        public bool ServerCaptureSuspended { get; set; }
        public bool ServerIsMoving { get; private set; }
        public float ServerHorizontalSpeed { get; private set; }
        public float WeaponInstability { get; set; } = 1;
        public float WeaponSwayMultiplier { get; set; } = 1;
        public void ApplyWeaponKick(float amount)
        {
#if !UNITY_SERVER
            if(IsOwner&&float.IsFinite(amount)){if(VehicleSeated.Value)ApplyVehicleSeatKick(amount);else pitch=Mathf.Clamp(pitch-Mathf.Clamp(amount,0,8),-85,85);}
#endif
        }
        public bool ServerIsSprinting { get; private set; }
        public bool ServerSprintAllowed { get; set; } = true;
        public const float InteractionDistance = 2.5f;
        public readonly NetworkVariable<Vector3> Position = new NetworkVariable<Vector3>();
        public readonly NetworkVariable<float> Yaw = new NetworkVariable<float>();
        public readonly NetworkVariable<float> Health = new NetworkVariable<float>(100, NetworkVariableReadPermission.Owner);
        public readonly NetworkVariable<bool> InDanger = new NetworkVariable<bool>(false, NetworkVariableReadPermission.Owner);
        public readonly NetworkVariable<bool> Ready = new NetworkVariable<bool>();
        public readonly NetworkVariable<FixedString128Bytes> Status = new NetworkVariable<FixedString128Bytes>(default, NetworkVariableReadPermission.Owner);
        public readonly NetworkVariable<uint> LastAcceptedInputSequence = new NetworkVariable<uint>(0, NetworkVariableReadPermission.Owner);
        public readonly NetworkVariable<uint> RejectedInputCount = new NetworkVariable<uint>(0, NetworkVariableReadPermission.Owner);
        public NetworkList<InventoryEntry> Inventory;
        public event Action<PrototypeAvatar, string, long, bool> ItemIntent;
        public event Action<PrototypeAvatar> StateChanged;
        public event Action<string> RestoreFailed;
        public AvatarRestoreDiagnostics RestoreDiagnostics { get; } = new AvatarRestoreDiagnostics();
        public AvatarNativeDiagnostics NativeDiagnostics { get; } = new AvatarNativeDiagnostics();
        public IPrototypeWorldStreaming Streaming { private get; set; }
        public AuthorityWindow Authority { private get; set; }
        private IPrototypeVitals vitals;
        public void AttachVitalsRuntime(IPrototypeVitals owner)
        {
            if(!IsServer || owner==null || vitals!=null)throw new InvalidOperationException("PROTO_VITALS_BIND");
            vitals=owner;
        }
        public void RefreshVitalsProjection()
        {
            if(!IsServer || vitals==null)throw new InvalidOperationException("PROTO_VITALS_OWNER_REQUIRED");
            if(Health.Value==vitals.CurrentHealth)return;
            Health.Value=vitals.CurrentHealth;StateChanged?.Invoke(this);
        }
        private readonly MovementIntentGate inputGate = new MovementIntentGate();
        private CharacterController controller;
        private double nextAction;
        private float verticalSpeed;
        private bool groundedAtSpawn;
        private bool restorePending;
#if !UNITY_SERVER
        private Camera ownedCamera;
        private bool presentationBlocked;
        private int presentationChangedFrame = -1;
        public bool PresentationBlocked => presentationBlocked;

        public void SetPresentationBlocked(bool blocked)
        {
            if (presentationBlocked != blocked) { presentationBlocked = blocked; presentationChangedFrame = Time.frameCount; ClearDiagnosticInput(); }
            var desired = blocked ? CursorLockMode.None : CursorLockMode.Locked;
            if (Cursor.lockState != desired) Cursor.lockState = desired;
            if (Cursor.visible != blocked) Cursor.visible = blocked;
        }
        // Float rounding can turn a tiny negative angle into exactly360.
        private static float WrapYaw(float value) { float yaw=Mathf.Repeat(value,360); return yaw>=360 ? 0 : yaw; }
        private float localYaw;
        private float pitch;
        private uint inputSequence;
        private double nextInput;
        private readonly NativeInputGate nativeGate = new NativeInputGate();
        private const double DiagnosticInputMaximumSeconds = 5;
        private double diagnosticExpires;
        private int previousRawKeys;
        private bool diagnosticInput;
        private bool diagnosticRaw;
        private Vector2 diagnosticMove;
        private float diagnosticYaw;
        private bool diagnosticSprint;
#endif

        private void Awake()
        {
            controller = GetComponent<CharacterController>();
            InitializeLocomotion();
            controller.enabled = false;
            Inventory = new NetworkList<InventoryEntry>(null, NetworkVariableReadPermission.Owner);
        }

        public override void OnNetworkSpawn()
        {
            if (IsServer) Position.Value = transform.position;
            else transform.SetPositionAndRotation(Position.Value, Quaternion.Euler(0, Yaw.Value, 0));
#if !UNITY_SERVER
            if (IsOwner && IsClient)
            {
                // При повторном входе сервер может сохранить тело и его защиту от повторов.
                inputSequence = LastAcceptedInputSequence.Value;
                nextInput = 0;
                ClearDiagnosticInput();
                localYaw = Yaw.Value;
                var cameraObject = new GameObject("PrototypeOwnedCamera");
                cameraObject.transform.SetParent(transform, false);
                cameraObject.transform.localPosition = new Vector3(0, 1.6f, 0);
                ownedCamera = cameraObject.AddComponent<Camera>();
                ownedCamera.nearClipPlane = 0.1f;
                ownedCamera.farClipPlane = 1800;
                cameraObject.AddComponent<AudioListener>();
                foreach (Renderer visual in GetComponentsInChildren<Renderer>()) visual.enabled = false;
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
#endif
            VehicleSeatNetworkSpawn();
        }

        public override void OnNetworkDespawn()
        {
            VehicleSeatNetworkDespawn();
            controller.enabled = false;
            vitals?.Suspend();
            vitals=null;
#if !UNITY_SERVER
            ClearDiagnosticInput();
            if (ownedCamera != null) Destroy(ownedCamera.gameObject);
            if (IsOwner) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
#endif
        }

        public void InitializeServerBeforeSpawn(NetworkManager server,Vector3 position,float yaw,float health)
        {
            if(server==null||!server.IsServer||IsSpawned)throw new InvalidOperationException("PROTO_PRESPAWN_SERVER_REQUIRED");
            if(float.IsNaN(position.x)||float.IsInfinity(position.x)||float.IsNaN(position.y)||float.IsInfinity(position.y)||float.IsNaN(position.z)||float.IsInfinity(position.z)||float.IsNaN(yaw)||float.IsInfinity(yaw)||float.IsNaN(health)||float.IsInfinity(health)||health<0||health>100)throw new ArgumentException("PROTO_PRESPAWN_STATE");
            controller.enabled=false;transform.SetPositionAndRotation(position,Quaternion.Euler(0,yaw,0));
            Position.Value=position;Yaw.Value=yaw;Health.Value=health;Ready.Value=false;
            groundedAtSpawn=false;restorePending=true;
            RestoreDiagnostics.phase="snapshot-applied";RestoreDiagnostics.snapshot=position;RestoreDiagnostics.snapshotFrame=Time.frameCount;RestoreDiagnostics.physicsSteps=0;
        }

        public void SetServerState(Vector3 position, float health)
        {
            if (!IsServer) throw new InvalidOperationException("PROTO_SERVER_REQUIRED");
            ClearVehicleSeatForRestore();
            controller.enabled = false;
            ResetLocomotion();
            transform.position = position;
            Position.Value = position;
            if(vitals==null)Health.Value=health;else RefreshVitalsProjection();
            groundedAtSpawn = false;
            restorePending = true;
            Ready.Value = false;
            RestoreDiagnostics.phase = "snapshot-applied";
            RestoreDiagnostics.snapshot = position;
            RestoreDiagnostics.snapshotFrame = Time.frameCount;
            RestoreDiagnostics.physicsSteps = 0;
        }

        public void SetHealth(float health, bool danger)
        {
            if (!HasServerAuthority()) return;
            if(vitals!=null)throw new InvalidOperationException("PROTO_LEGACY_HEALTH_WRITER_DISABLED");
            InDanger.Value = danger;
            float bounded = Mathf.Clamp(health, 0, 100);
            if (Mathf.Approximately(Health.Value, bounded)) return;
            Health.Value = bounded;
            StateChanged?.Invoke(this);
        }

        [Rpc(SendTo.Server, Delivery = RpcDelivery.Unreliable, InvokePermission = RpcInvokePermission.Owner)]
        private void MoveRpc(uint sequence, float x, float z, float yaw, bool sprint, RpcParams rpc = default)
        {
            if (!IsServer || rpc.Receive.SenderClientId != OwnerClientId || !HasServerAuthority() || VehicleSeated.Value || vehicleExitPending || Time.realtimeSinceStartupAsDouble < vehicleWalkingAllowedAfter) return;
            if (inputGate.TryAccept(new MovementIntent(sequence, x, z, yaw, sprint), Time.realtimeSinceStartupAsDouble))
                LastAcceptedInputSequence.Value = sequence;
            else RejectedInputCount.Value++;
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void ItemRpc(FixedString64Bytes itemId, long version, bool drop, RpcParams rpc = default)
        {
            double now = Time.realtimeSinceStartupAsDouble;
            if (!IsServer || rpc.Receive.SenderClientId != OwnerClientId || !HasServerAuthority() || Health.Value <= 0 || now < nextAction) return;
            nextAction = now + 0.25;
            if (version <= 0 || !Guid.TryParse(itemId.ToString(), out _)) return;
            ItemIntent?.Invoke(this, itemId.ToString(), version, drop);
        }

        public void RequestItem(string id, long version, bool drop)
        {
            if (IsOwner && IsClient && Guid.TryParse(id, out _) && version > 0) ItemRpc(new FixedString64Bytes(id), version, drop);
        }

        public bool StreamingReadyFor(Vector3 position, float radius) => Streaming != null && Streaming.IsCollisionReady(position, radius);

        public bool HasServerAuthority() => IsServer && Ready.Value && !restorePending && HasLeaseAuthority();

        private bool HasLeaseAuthority()
        {
            if (IsServer && Authority != null && Authority.IsActive(Time.realtimeSinceStartupAsDouble)) return true;
            InvalidateServerVehicleSeat("lease");
            Ready.Value = false;
            controller.enabled = false;
            return false;
        }

        public void DetachServerBody()
        {
            if (!IsServer) throw new InvalidOperationException("PROTO_SERVER_REQUIRED");
            InvalidateServerVehicleSeat("disconnect");
            // Lease больше не даёт управление, но живое оставленное тело остаётся целью мировой физики.
            restorePending=false;Ready.Value=false;locomotionVelocity=Vector3.zero;verticalSpeed=0;
            serverLadder=null;vaulting=false;ServerIsMoving=false;ServerIsSprinting=false;
            controller.enabled=Health.Value>0&&!vehicleExitPending;
        }

        public void StopServerSimulation()
        {
            if (!IsServer) throw new InvalidOperationException("PROTO_SERVER_REQUIRED");
            InvalidateServerVehicleSeat("simulation-stop");
            restorePending = false;
            Ready.Value = false;
            controller.enabled = false;
            ResetLocomotion();
        }

        private void CompleteRestore()
        {
            restorePending = false;
            Ready.Value = true;
            Status.Value = new FixedString128Bytes("Готово");
        }

#if !UNITY_SERVER
        public void SetDiagnosticInput(Vector2 movement, float yaw, bool sprint)
        {
            if (!IsOwner || !IsClient || (!Application.isEditor && !Debug.isDebugBuild)) return;
            nativeGate.Disarm();
            diagnosticExpires = Time.realtimeSinceStartupAsDouble + DiagnosticInputMaximumSeconds;
            diagnosticInput = true;
            diagnosticRaw = false;
            diagnosticMove = movement;
            diagnosticYaw = WrapYaw(yaw);
            diagnosticSprint = sprint;
        }

        public void ClearDiagnosticInput()
        {
            nativeGate.Disarm();
            diagnosticExpires = 0;
            diagnosticInput = false;
            diagnosticRaw = false;
        }

        public void SendDiagnosticRawIntent(uint sequence, Vector2 movement, float yaw, bool sprint)
        {
            if (!IsOwner || !IsClient || (!Application.isEditor && !Debug.isDebugBuild)) return;
            nativeGate.Disarm();
            diagnosticExpires = Time.realtimeSinceStartupAsDouble + DiagnosticInputMaximumSeconds;
            diagnosticRaw = true;
            inputSequence = sequence;
            MoveRpc(sequence, movement.x, movement.y, yaw, sprint);
        }
#endif

        private void FixedUpdate()
        {
            if (!IsSpawned || !IsServer || ServerCaptureSuspended) return;
            ServerHorizontalSpeed = 0;
            if ((!Ready.Value && !restorePending) || !HasLeaseAuthority() || Streaming == null)
            { vitals?.Suspend();return; }
            if (Health.Value <= 0)
            {
                InvalidateServerVehicleSeat("death");
                // Сохранённое мёртвое тело доступно для respawn RPC, но не оставляет невидимую стоячую капсулу.
                controller.enabled = false; ServerIsMoving = false; ServerIsSprinting = false;
                if (restorePending) CompleteRestore();
                return;
            }
            if (AdvanceVehicleSeat(Time.fixedDeltaTime)) return;
            float delta = Time.fixedDeltaTime;
            Vector3 horizontal = Vector3.zero;
            bool sprintRequested=false;
            if (inputGate.TryRead(Time.realtimeSinceStartupAsDouble, out MovementIntent intent))
            {
                Yaw.Value = intent.Yaw;
                sprintRequested=intent.Sprint && ServerSprintAllowed;
                horizontal = Quaternion.Euler(0, intent.Yaw, 0) * new Vector3(intent.X, 0, intent.Z) *
                    (sprintRequested ? ServerSprintSpeed : ServerRunSpeed);
            }
            if (!ServerMovementAllowed) { horizontal = Vector3.zero; sprintRequested = false; }
            ServerIsMoving = horizontal.sqrMagnitude > .0001f; ServerIsSprinting = ServerIsMoving && sprintRequested;
            // Новый порядок физиологии действует только с owner; legacy сохраняет прежний early return.
            if (vitals != null && !Streaming.IsCollisionReady(transform.position, controller.radius + 0.1f)) return;
            Vector3 next = transform.position + horizontal * delta;
            if (!Streaming.IsCollisionReady(next, controller.radius + 0.1f))
            {
                if (vitals == null) return;
                horizontal = Vector3.zero;
                sprintRequested = false;
            }
            if (!groundedAtSpawn)
            {
                RestoreDiagnostics.beforeEnable = transform.position;
                if (!HasLeaseAuthority()) return;
                if (!TryEnableRestoredPose(out CapsuleRestoreSupport support))
                {
                    RestoreDiagnostics.phase = support.Failure;
                    restorePending = false;
                    Ready.Value = false;
                    RestoreFailed?.Invoke(support.Failure);
                    return;
                }
                RestoreDiagnostics.supportPoint = support.Point;
                RestoreDiagnostics.supportNormal = support.Normal;
                RestoreDiagnostics.supportDrop = support.Drop;
                RestoreDiagnostics.afterEnable = transform.position;
                RestoreDiagnostics.enabledFrame = Time.frameCount;
                RestoreDiagnostics.phase = "enabled";
                groundedAtSpawn = true;
            }
            if(ExtendedLocomotion)
            {
                PrepareExtendedMovement(ref horizontal,ref sprintRequested,delta);
                ServerIsMoving=horizontal.sqrMagnitude>.0001f||vaulting||ServerOnLadder&&Mathf.Abs(verticalSpeed)>.01f;
                ServerIsSprinting=ServerIsMoving&&sprintRequested;
            }
            else ExtendedLocomotionEnabled.Value=false;
            if(vitals!=null && !restorePending)
            {
                bool sprint=vitals.Advance(delta,horizontal.sqrMagnitude>0,sprintRequested);
                if(sprintRequested && !sprint)horizontal*=ServerRunSpeed/Mathf.Max(.01f, ServerSprintSpeed);
            }
            if (Health.Value <= 0)
            {
                if (restorePending) { RestoreDiagnostics.phase = "restored-no-motion"; CompleteRestore(); }
                return;
            }
            if(!ExtendedLocomotion)
            {
                if (controller.isGrounded && verticalSpeed < 0) verticalSpeed = -2;
                verticalSpeed = Mathf.Max(verticalSpeed + Physics.gravity.y * delta, -30);
            }
            Vector3 previous = transform.position;
            if (!HasLeaseAuthority()) return;
            CollisionFlags flags = ExtendedLocomotion?MoveExtended(horizontal,delta):controller.Move((horizontal + Vector3.up * verticalSpeed) * delta);
            var travelledStep = transform.position - previous; travelledStep.y = 0;
            ServerHorizontalSpeed = travelledStep.magnitude / Mathf.Max(.001f, delta);
            if(ExtendedLocomotion)UpdateWater();
            if (RestoreDiagnostics.physicsSteps++ == 0)
            {
                RestoreDiagnostics.firstMove = transform.position;
                RestoreDiagnostics.firstMoveFrame = Time.frameCount;
            }
            RestoreDiagnostics.phase = "simulating";
            RestoreDiagnostics.latest = transform.position;
            RestoreDiagnostics.verticalSpeed = verticalSpeed;
            RestoreDiagnostics.collisionFlags = (int)flags;
            RestoreDiagnostics.grounded = controller.isGrounded;
            if (restorePending) CompleteRestore();
            transform.rotation = Quaternion.Euler(0, Yaw.Value, 0);
            Position.Value = transform.position;
            if ((previous - transform.position).sqrMagnitude > 0.000001f) StateChanged?.Invoke(this);
        }

        private void Update()
        {
            if (!IsSpawned) return;
            if (!IsServer && !VehicleSeated.Value)
            {
                transform.position = Vector3.Lerp(transform.position, Position.Value, 1 - Mathf.Exp(-18 * Time.deltaTime));
                transform.rotation = Quaternion.Euler(0, Yaw.Value, 0);
            }
#if !UNITY_SERVER
            if (!IsOwner || !IsClient || ownedCamera == null) return;
            double now = Time.realtimeSinceStartupAsDouble;
            if ((diagnosticInput || diagnosticRaw) && now >= diagnosticExpires) ClearDiagnosticInput();
            CaptureNativeDiagnostics(now);
            if (VehicleSeated.Value) { UpdateVehicleSeatLook(); return; }
            if (diagnosticRaw) { NativeDiagnostics.source = "raw-diagnostic"; return; }
            if (!presentationBlocked && presentationChangedFrame != Time.frameCount && Application.isFocused && Input.GetKeyDown(KeyCode.Escape))
            {
                bool unlock = Cursor.lockState == CursorLockMode.Locked;
                Cursor.lockState = unlock ? CursorLockMode.None : CursorLockMode.Locked;
                Cursor.visible = unlock;
            }
            float x = 0;
            float z = 0;
            bool sprint = false;
            bool ordinary = nativeGate.CanRead(NativeDiagnostics.focused,
                !presentationBlocked && Cursor.lockState == CursorLockMode.Locked, previousRawKeys != 0);
            NativeDiagnostics.source = "gated";
            if (diagnosticInput)
            {
                x = diagnosticMove.x;
                z = diagnosticMove.y;
                localYaw = diagnosticYaw;
                sprint = diagnosticSprint;
                NativeDiagnostics.source = "diagnostic";
            }
            else if (ordinary)
            {
                sprint = NativeDiagnostics.rawSprint;
                NativeDiagnostics.source = "native";
                Vector2 look = new Vector2(Input.GetAxis("Mouse X"), Input.GetAxis("Mouse Y")) * (Input.GetMouseButton(1) ? AimMouseSensitivity : bindings.MouseSensitivity);
                look.x+=((Input.GetKey(bindings.LookRight)?1:0)-(Input.GetKey(bindings.LookLeft)?1:0))*bindings.KeyboardLookDegreesPerSecond*Time.deltaTime;
                look.y+=((Input.GetKey(bindings.LookUp)?1:0)-(Input.GetKey(bindings.LookDown)?1:0))*bindings.KeyboardLookDegreesPerSecond*Time.deltaTime;
                localYaw = WrapYaw(localYaw + look.x);
                pitch = Mathf.Clamp(pitch - look.y, -85, 85);
                x = (Input.GetKey(bindings.Right) ? 1 : 0) - (Input.GetKey(bindings.Left) ? 1 : 0);
                z = (Input.GetKey(bindings.Forward) ? 1 : 0) - (Input.GetKey(bindings.Backward) ? 1 : 0);
            }
            CaptureLocomotionInput(ordinary&&!diagnosticInput);
            ProjectLocomotionCamera();
            float tremor=(.1f+Mathf.Clamp(WeaponInstability-1,0,3))*Mathf.Clamp(WeaponSwayMultiplier,.85f,1);
            ownedCamera.transform.rotation = Quaternion.Euler(pitch+Mathf.Cos(Time.unscaledTime*7.1f)*.14f*tremor, localYaw+Mathf.Sin(Time.unscaledTime*5.7f)*.12f*tremor, 0);
            NativeDiagnostics.armed = nativeGate.Armed;
            NativeDiagnostics.desired = new Vector2(x, z);
            if (now < nextInput) return;
            nextInput = now + 0.05;
            Vector2 move = Vector2.ClampMagnitude(new Vector2(x, z), 1);
            Vector3 wanted = transform.position + Quaternion.Euler(0, localYaw, 0) * new Vector3(move.x, 0, move.y) * SprintSpeed * 0.05f;
            if (Streaming == null || !Streaming.IsCollisionReady(wanted, controller.radius + 0.1f)) move = Vector2.zero;
            NativeDiagnostics.lastSentSequence = unchecked(++inputSequence);
            NativeDiagnostics.lastSentMove = move;
            NativeDiagnostics.lastSentAt = now;
            MoveRpc(inputSequence, move.x, move.y, localYaw, sprint);
            SendLocomotionInput(inputSequence,ordinary&&!diagnosticInput);
#endif
        }
#if !UNITY_SERVER
        private void OnApplicationFocus(bool focused) { if (!focused) nativeGate.Disarm(); }
        private void OnApplicationPause(bool paused) { if (paused) nativeGate.Disarm(); }

        private void CaptureNativeDiagnostics(double now)
        {
            bool focused = Application.isFocused;
            if (focused != NativeDiagnostics.focused) NativeDiagnostics.lastFocusChangeAt = now;
            NativeDiagnostics.focused = focused;
            NativeDiagnostics.armed = nativeGate.Armed;
            NativeDiagnostics.cursorLocked = Cursor.lockState == CursorLockMode.Locked;
            NativeDiagnostics.rawW = Input.GetKey(bindings.Forward);
            NativeDiagnostics.rawA = Input.GetKey(bindings.Left);
            NativeDiagnostics.rawS = Input.GetKey(bindings.Backward);
            NativeDiagnostics.rawD = Input.GetKey(bindings.Right);
            NativeDiagnostics.rawSprint = Input.GetKey(bindings.Sprint);
            int keys = (NativeDiagnostics.rawW ? 1 : 0) | (NativeDiagnostics.rawA ? 2 : 0) |
                (NativeDiagnostics.rawS ? 4 : 0) | (NativeDiagnostics.rawD ? 8 : 0) |
                (NativeDiagnostics.rawSprint ? 16 : 0);
            if(Input.GetKey(bindings.Walk)||Input.GetKey(bindings.JumpAscend)||Input.GetKey(bindings.Crouch)||Input.GetKey(bindings.Prone)||Input.GetKey(bindings.VaultLadder)||Input.GetKey(bindings.LeanLeft)||Input.GetKey(bindings.LeanRight)||Input.GetKey(bindings.LookLeft)||Input.GetKey(bindings.LookRight)||Input.GetKey(bindings.LookUp)||Input.GetKey(bindings.LookDown))keys|=32;
            if (keys != previousRawKeys) NativeDiagnostics.lastKeyChangeAt = now;
            previousRawKeys = keys;
            NativeDiagnostics.sampledAt = now;
        }
#endif
    }
}
