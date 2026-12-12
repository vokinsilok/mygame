using System;
using UnityEngine;
namespace DevGame.Prototype.Core
{
    public enum PrototypeStance:byte { Standing,Crouched,Prone }
    [Serializable]
    public sealed class PrototypeLocomotionBindings
    {
        public KeyCode Forward=KeyCode.W,Backward=KeyCode.S,Left=KeyCode.A,Right=KeyCode.D,Sprint=KeyCode.LeftShift,Walk=KeyCode.LeftControl;
        public KeyCode Crouch=KeyCode.C,Prone=KeyCode.Z,JumpAscend=KeyCode.Space,VaultLadder=KeyCode.F,LeanLeft=KeyCode.Comma,LeanRight=KeyCode.Period;
        public KeyCode LookLeft=KeyCode.LeftArrow,LookRight=KeyCode.RightArrow,LookUp=KeyCode.UpArrow,LookDown=KeyCode.DownArrow;
        public float MouseSensitivity=2,KeyboardLookDegreesPerSecond=90;
        public PrototypeLocomotionBindings Copy()=>(PrototypeLocomotionBindings)MemberwiseClone();
        public void Validate()
        {
            foreach(var key in new[]{Forward,Backward,Left,Right,Sprint,Walk,Crouch,Prone,JumpAscend,VaultLadder,LeanLeft,LeanRight,LookLeft,LookRight,LookUp,LookDown})if(!Enum.IsDefined(typeof(KeyCode),key))throw new ArgumentException("PROTO_BINDING_KEY");
            if(float.IsNaN(MouseSensitivity)||float.IsInfinity(MouseSensitivity)||MouseSensitivity<.05f||MouseSensitivity>10||float.IsNaN(KeyboardLookDegreesPerSecond)||float.IsInfinity(KeyboardLookDegreesPerSecond)||KeyboardLookDegreesPerSecond<15||KeyboardLookDegreesPerSecond>180)throw new ArgumentException("PROTO_BINDING_LOOK");
        }
    }
}
