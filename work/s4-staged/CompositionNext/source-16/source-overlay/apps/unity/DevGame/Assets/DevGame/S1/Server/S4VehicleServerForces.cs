using System;
using System.Linq;
using UnityEngine;

namespace DevGame.S1.Server
{
    public sealed partial class S4VehicleServerMotor
    {
        // Реальные WheelCollider suspension/tire forces Unity, не кинематический расчёт позиции.
        void SimulateGround(S4VehicleControlIntent controls,bool powered)
        {
            float forward=Vector3.Dot(body.linearVelocity,transform.forward);
            int driven=wheels.Count(x=>x.Driven&&x.Collider.enabled);
            float throttle=powered?LimitedThrottle(controls.Throttle,forward):0;
            float steer=controls.Steer*profile.SteeringDegrees/(1+Mathf.Abs(forward)/profile.ForwardMetresPerSecond);
            foreach(var wheel in wheels)
            {
                if(!wheel.Collider.enabled)continue;
                wheel.Collider.motorTorque=wheel.Driven&&driven>0?throttle*profile.TotalDriveTorque/driven:0;
                wheel.Collider.steerAngle=wheel.Steering?steer:0;
                wheel.Collider.brakeTorque=powered?controls.Brake*profile.WheelBrakeTorque:profile.WheelParkTorque;
            }
            if(powered&&(profile.Category==S4VehicleCategory.Motorcycle||profile.Category==S4VehicleCategory.Bicycle)&&wheels.Any(x=>x.Collider.enabled&&x.Collider.isGrounded)&&Vector3.Dot(transform.up,Vector3.up)>.25f)
            {
                Vector3 forwardAxis=transform.forward;
                Vector3 levelUp=Vector3.ProjectOnPlane(Vector3.up,forwardAxis).normalized;
                if(levelUp.sqrMagnitude>.5f)
                {
                    float lean=-controls.Steer*profile.TwoWheelLeanDegrees*Mathf.Clamp01(Mathf.Abs(forward)/profile.ForwardMetresPerSecond);
                    Vector3 wantedUp=Quaternion.AngleAxis(lean,forwardAxis)*levelUp;
                    float error=Vector3.Dot(Vector3.Cross(transform.up,wantedUp),forwardAxis);
                    float rate=Vector3.Dot(body.angularVelocity,forwardAxis);
                    Torque(forwardAxis*(error*profile.TwoWheelBalanceTorque-rate*profile.TwoWheelBalanceDamping));
                }
            }
        }
        float LimitedThrottle(float requested,float forward)
        {
            float limit=requested>=0?profile.ForwardMetresPerSecond:profile.ReverseMetresPerSecond;
            float speed=requested>=0?forward:-forward;
            return requested*Mathf.Clamp01((limit-speed)/Mathf.Max(1,limit*.15f));
        }

        bool ReadWater()
        {
            if(waterSamples.Length!=buoyancy.Length)return false;
            for(int i=0;i<buoyancy.Length;i++)
                if(!authority.TrySampleWater(buoyancy[i].Point.position,out waterSamples[i])||!ValidWater(waterSamples[i]))return false;
            return authority.TrySampleWater(propeller.position,out propellerWater)&&ValidWater(propellerWater);
        }
        static bool ValidWater(S4VehicleWaterSample sample)
        {
            if(!Finite(sample.SurfaceY)||!Finite(sample.FlowMetresPerSecond)||!Finite(sample.SurfaceNormal))return false;
            return !sample.HasWater||sample.SurfaceNormal.sqrMagnitude>=.99f&&sample.SurfaceNormal.sqrMagnitude<=1.01f&&sample.SurfaceNormal.y>.1f;
        }
        void SimulateBoat(S4VehicleControlIntent controls,bool powered)
        {
            float share=1f/(buoyancy.Length+1);
            for(int i=0;i<buoyancy.Length;i++)
            {
                var sample=waterSamples[i];if(!sample.HasWater)continue;
                var point=buoyancy[i];float immersion=Mathf.Clamp01((sample.SurfaceY-point.Point.position.y)/point.FullSubmersionMetres);
                if(immersion<=0)continue;
                Vector3 displacement=-Physics.gravity*(profile.WaterDensity*point.CubicMetres*immersion);
                Vector3 relative=body.GetPointVelocity(point.Point.position)-sample.FlowMetresPerSecond;
                Vector3 resistance=-relative*(profile.WaterDrag*immersion/buoyancy.Length);
                ForceAt(displacement+resistance,point.Point.position,share);
            }
            if(!powered||!propellerWater.HasWater||propeller.position.y>=propellerWater.SurfaceY)return;
            Vector3 relativeFlow=body.GetPointVelocity(propeller.position)-propellerWater.FlowMetresPerSecond;
            float forward=Vector3.Dot(relativeFlow,transform.forward);
            float throttle=LimitedThrottle(controls.Throttle,forward);
            ForceAt(propeller.forward*(throttle*profile.PropellerNewtons),propeller.position,share);
            float rudderFlow=Mathf.Clamp01(Mathf.Abs(forward)/3+.25f*Mathf.Abs(throttle));
            // Задний ход меняет направление действия руля, даже если скорость ещё почти 0.
            float direction=Mathf.Abs(forward)>.2f?Mathf.Sign(forward):Mathf.Sign(throttle);
            Torque(Vector3.up*(controls.Steer*profile.RudderTorque*rudderFlow*direction));
        }
        void SimulateHelicopter(S4VehicleControlIntent controls,bool powered)
        {
            Vector3 velocity=body.linearVelocity;
            Vector3 overspeed=velocity-Vector3.ClampMagnitude(velocity,profile.ForwardMetresPerSecond);
            Vector3 airBrake=-overspeed*(body.mass*2)-velocity*(controls.Brake*profile.AirBrakeNewtonsPerSpeed);
            ForceAt(airBrake,body.worldCenterOfMass,.2f);
            if(!powered)return;
            Vector3 lift=transform.up*(body.mass*Physics.gravity.magnitude*profile.MaximumLiftWeight*controls.Collective);
            ForceAt(lift,rotorHub.position,.8f);
            // Упрощённый PD-контроль наклона через физический torque; transform не поворачивается кодом.
            Quaternion target=Quaternion.Euler(controls.Pitch*profile.HelicopterTiltDegrees,body.rotation.eulerAngles.y,-controls.Roll*profile.HelicopterTiltDegrees);
            Vector3 desiredUp=target*Vector3.up;
            Vector3 tiltError=Vector3.Cross(transform.up,desiredUp);
            Vector3 tiltRate=body.angularVelocity-Vector3.up*Vector3.Dot(body.angularVelocity,Vector3.up);
            Torque(tiltError*profile.HelicopterTiltTorque-tiltRate*profile.HelicopterTiltDamping+Vector3.up*(controls.Steer*profile.HelicopterYawTorque));
        }
        void ForceAt(Vector3 newtons,Vector3 point,float budget)
        {
            if(!Finite(newtons)||!Finite(point)||!Finite(budget)||budget<=0||budget>1)throw new InvalidOperationException("S4_MOTOR_FORCE");
            Vector3 force=Vector3.ClampMagnitude(newtons,body.mass*profile.MaximumForceAcceleration*budget);
            body.AddForceAtPosition(force,point,ForceMode.Force);
        }
        void Torque(Vector3 newtonMetres)
        {
            if(!Finite(newtonMetres))throw new InvalidOperationException("S4_MOTOR_TORQUE");
            body.AddTorque(Vector3.ClampMagnitude(newtonMetres,body.mass*profile.MaximumForceAcceleration*profile.CollisionEnvelopeMetres),ForceMode.Force);
        }
    }
}
