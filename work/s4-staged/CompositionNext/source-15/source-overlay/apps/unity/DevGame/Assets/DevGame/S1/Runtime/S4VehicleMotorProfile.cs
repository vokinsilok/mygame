using System;
using UnityEngine;

namespace DevGame.S1
{
    [Serializable] public sealed class S4VehicleMotorProfile
    {
        public S4VehicleCategory Category;
        [Min(.01f)] public float CollisionEnvelopeMetres=4, CollisionSkinMetres=.2f;
        [Min(.01f)] public float ForwardMetresPerSecond=35, ReverseMetresPerSecond=8;
        [Min(.01f)] public float PredictionSeconds=.15f, MaximumForceAcceleration=30, PredictionAcceleration=100;
        [Min(.01f)] public float DeadmanSeconds=.35f, MinimumInputIntervalSeconds=.01f, SampleSeconds=.1f, MaximumFixedStepSeconds=.05f;
        public uint MaximumSequenceGap=4096;
        [Min(0)] public float LinearDamping=.08f, AngularDamping=.6f;
        [Header("Наземные: Н·м, градусы")]
        [Min(0)] public float TotalDriveTorque=4500, WheelBrakeTorque=6000, WheelParkTorque=10000, SteeringDegrees=32;
        [Min(0)] public float TwoWheelBalanceTorque=2200, TwoWheelBalanceDamping=350, TwoWheelLeanDegrees=20;
        [Header("Лодка: кг/м³, Н, Н·м, Н/(м/с)")]
        [Min(0)] public float WaterDensity=1000, PropellerNewtons=8000, RudderTorque=2500, WaterDrag=500;
        [Header("Вертолёт: кратность веса, градусы, Н·м")]
        [Min(0)] public float MaximumLiftWeight=2.2f, HelicopterTiltDegrees=25, HelicopterTiltTorque=12000, HelicopterTiltDamping=3000, HelicopterYawTorque=5000, AirBrakeNewtonsPerSpeed=1000;

        // Только исходные параметры для будущего authored prefab, не готовый проверенный транспорт.
        public static S4VehicleMotorProfile Initial(S4VehicleCategory category)
        {
            var profile=new S4VehicleMotorProfile{Category=category};
            switch(category)
            {
                case S4VehicleCategory.Car:break;
                case S4VehicleCategory.OffRoad:profile.TotalDriveTorque=6500;profile.ForwardMetresPerSecond=32;break;
                case S4VehicleCategory.Truck:profile.TotalDriveTorque=18000;profile.CollisionEnvelopeMetres=7;profile.ForwardMetresPerSecond=25;profile.WheelBrakeTorque=16000;profile.WheelParkTorque=22000;break;
                case S4VehicleCategory.Bus:profile.TotalDriveTorque=16000;profile.CollisionEnvelopeMetres=9;profile.ForwardMetresPerSecond=24;profile.WheelBrakeTorque=16000;profile.WheelParkTorque=22000;break;
                case S4VehicleCategory.Motorcycle:profile.TotalDriveTorque=550;profile.CollisionEnvelopeMetres=2.5f;profile.ForwardMetresPerSecond=35;profile.WheelBrakeTorque=1000;profile.WheelParkTorque=1500;break;
                case S4VehicleCategory.Quad:profile.TotalDriveTorque=900;profile.CollisionEnvelopeMetres=2.5f;profile.ForwardMetresPerSecond=22;profile.WheelBrakeTorque=1200;profile.WheelParkTorque=2000;break;
                case S4VehicleCategory.Bicycle:profile.TotalDriveTorque=100;profile.CollisionEnvelopeMetres=2.3f;profile.ForwardMetresPerSecond=9;profile.ReverseMetresPerSecond=2;profile.WheelBrakeTorque=200;profile.WheelParkTorque=300;profile.TwoWheelBalanceTorque=600;profile.TwoWheelBalanceDamping=100;break;
                case S4VehicleCategory.Boat:profile.CollisionEnvelopeMetres=5;profile.ForwardMetresPerSecond=18;profile.ReverseMetresPerSecond=5;profile.AngularDamping=1;break;
                case S4VehicleCategory.Helicopter:profile.CollisionEnvelopeMetres=10;profile.ForwardMetresPerSecond=65;profile.ReverseMetresPerSecond=20;profile.AngularDamping=.5f;break;
                default:throw new ArgumentOutOfRangeException(nameof(category));
            }
            return profile;
        }
        public void Validate()
        {
            if(!Enum.IsDefined(typeof(S4VehicleCategory),Category)||!Positive(CollisionEnvelopeMetres,100)||!Positive(CollisionSkinMetres,5)||!Positive(ForwardMetresPerSecond,150)||!Positive(ReverseMetresPerSecond,50)||
                !Positive(PredictionSeconds,2)||!Positive(MaximumForceAcceleration,500)||!Positive(PredictionAcceleration,2000)||PredictionAcceleration<MaximumForceAcceleration+20||
                !Positive(DeadmanSeconds,2)||!Positive(MinimumInputIntervalSeconds,1)||!Positive(SampleSeconds,5)||!Positive(MaximumFixedStepSeconds,.1f)||PredictionSeconds<MaximumFixedStepSeconds||MaximumSequenceGap==0||
                !Nonnegative(LinearDamping,100)||!Nonnegative(AngularDamping,100)||!Positive(TotalDriveTorque,1000000)||!Positive(WheelBrakeTorque,1000000)||!Positive(WheelParkTorque,1000000)||!Positive(SteeringDegrees,60)||
                !Positive(TwoWheelBalanceTorque,1000000)||!Positive(TwoWheelBalanceDamping,1000000)||!Nonnegative(TwoWheelLeanDegrees,45)||!Positive(WaterDensity,2000)||!Positive(PropellerNewtons,10000000)||!Positive(RudderTorque,10000000)||!Positive(WaterDrag,10000000)||
                !Positive(MaximumLiftWeight,5)||MaximumLiftWeight<1||!Positive(HelicopterTiltDegrees,60)||!Positive(HelicopterTiltTorque,10000000)||!Positive(HelicopterTiltDamping,10000000)||!Positive(HelicopterYawTorque,10000000)||!Nonnegative(AirBrakeNewtonsPerSpeed,1000000))
                throw new InvalidOperationException("S4_MOTOR_PROFILE");
        }
        static bool Positive(float value,float maximum)=>Finite(value)&&value>0&&value<=maximum;
        static bool Nonnegative(float value,float maximum)=>Finite(value)&&value>=0&&value<=maximum;
        static bool Finite(float value)=>!float.IsNaN(value)&&!float.IsInfinity(value);
    }
}
