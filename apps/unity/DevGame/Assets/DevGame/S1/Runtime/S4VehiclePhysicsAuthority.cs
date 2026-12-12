using System;
using UnityEngine;

namespace DevGame.S1.Server
{
    // Единственный сетевой payload: ограниченные управляющие намерения, никогда pose/speed/authority.
    [Serializable] public struct S4VehicleControlIntent
    {
        public Guid RuntimeEpoch, ControlGeneration;
        public ulong Sequence;
        public float Throttle, Steer, Brake, Pitch, Roll, Collective;
    }
    // Только результат Root session resolver. Нельзя десериализовать из intent.
    public sealed class S4VehicleDriverIdentity
    {
        public Guid CharacterId, BodyId, SessionId;
        public string Admission;
        public ulong SenderClientId;
        public double LeaseExpiresMonotonicSeconds;
    }
    public sealed class S4VehiclePhysicsFrame
    {
        // Borrowed live references единственного realm, main thread, только чтение мотором.
        public S4VehicleState State;
        // Точный элемент State.Vehicles, полученный Root через runtime UID index; не копия машины.
        public S4Vehicle Vehicle;
        public S3SocietyState Society;
        public S4VehicleSettings Settings;
        public S4VehicleDriverIdentity Driver;
        public ExpeditionState DriverCharacter;
        public long SimulationMilliseconds, UnixSeconds, LastCombatUnixSeconds;
        // Меняется ТОЛЬКО при initial load/гаражной выдаче/явном перемещении, не при каждом commit.
        public long RestoreRevision;
        public bool TransactionPaused;
    }
    public struct S4VehicleWaterSample
    {
        // HasWater=false — известная сухая точка. false из TrySampleWater — данные отсутствуют.
        public bool HasWater;
        public float SurfaceY;
        public Vector3 SurfaceNormal, FlowMetresPerSecond;
    }
    public struct S4VehicleSeatPhysicsPose
    {
        public int SeatIndex;
        public Guid CharacterId, BodyId;
        public S4VehiclePose Pose;
    }
    public sealed class S4VehiclePhysicsSample
    {
        public S4VehicleObservation Observation;
        public S4VehicleSeatPhysicsPose[] Seats;
        public Vector3 LinearVelocityMetresPerSecond, AngularVelocityRadiansPerSecond;
        public Guid ControlGeneration;
        public ulong LastAcceptedSequence;
        public long PhysicsContinuity;
        public bool Powered, ActiveControl;
        public S4VehicleMotorStatus MotorStatus;
        // Наблюдение для authored расхода, не выдуманный расход топлива/урон.
        public float Throttle, Collective;
    }
    public struct S4VehicleCollisionSample
    {
        public Guid ServerId, RuntimeEpoch, VehicleId;
        public long SimulationMilliseconds, RestoreRevision;
        public double FixedTime;
        public ulong ContactSequence;
        public Vector3 ImpulseNewtonSeconds, RelativeVelocityMetresPerSecond;
        public Vector3 ContactPoint, ContactNormal;
        public int ContactCount;
    }
    public enum S4VehicleMotorStatus { Unbound, InvalidEquipment, MissingAuthority, Paused, Stored, AwaitingRestore, StreamingPending, WaterUnavailable, ClockFault, Simulating }

    // Одна цель: связать Unity body с существующими realm/session/world данными Root.
    // Все методы main-thread, bounded, без SQL/HTTP/await, без второго сохраняемого fleet.
    public interface IS4VehiclePhysicsAuthority
    {
        bool TryReadVehicle(Guid vehicleId,out S4VehiclePhysicsFrame frame);
        // senderClientId берётся из RpcParams.Receive.SenderClientId, никогда из payload.
        bool TryResolveInputSender(ulong senderClientId,out S4VehicleDriverIdentity identity);
        bool TrySampleWater(Vector3 point,out S4VehicleWaterSample sample);
        // Только обновление runtime observation/cache. Сохранение — общей мировой транзакцией позже.
        void PublishPhysics(S4VehiclePhysicsSample sample);
        // Root сопоставляет collision с реальными узлами и вызывает существующий ApplyDamage в clone.
        void PublishCollision(S4VehicleCollisionSample sample,Collider actualOtherCollider);
        // Вызывается только после всех motor fences, до принятия intent. Не сетевой payload.
        bool TryAcceptControlCause(Guid vehicleId,S4VehicleControlIntent intent,S4VehicleDriverIdentity sender);
    }
}
