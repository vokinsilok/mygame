using System;
using System.Collections.Generic;
using System.Linq;
using DevGame.Prototype.Core;

namespace DevGame.S1.Server
{
    public sealed partial class S1Dedicated
    {
        bool s4FrameRequested,s4SimulationCutHeld;
        readonly Dictionary<PrototypeAvatar,bool> s4CutAvatars=new Dictionary<PrototypeAvatar,bool>();
        bool S4WorldCaptureRequested=>S4WorldEnabled&&(s4FrameRequested||s4FramePending);
        void RequestS4FrameCut(double now)
        {
            if(!S4WorldEnabled||stopping||s4WorldFailed||s4FrameQuarantined||s4ZoneBridge==null||
                s4FrameRequested||s4FramePending||now<s4NextWorldStep||
                !sessions.Values.Any(s=>S4SimulatedBody(s)&&s.State.Vitals.Life!=S2LifeState.Dead))return;
            s4FrameRequested=true;s4FrameBegan=now;
        }
        void BeginS4SimulationCut()
        {
            if(s4SimulationCutHeld||s4CutAvatars.Count!=0)throw new InvalidOperationException("S4_SIMULATION_CUT_ALREADY_OWNED");
            S4Content.PhysicsSpaces.BeginServerCapture();s4SimulationCutHeld=true;
            foreach(var session in sessions.Values)
            {
                var avatar=session.Player?.Avatar;
                if(avatar==null||s4CutAvatars.ContainsKey(avatar))continue;
                s4CutAvatars.Add(avatar,avatar.ServerCaptureSuspended);avatar.ServerCaptureSuspended=true;
            }
        }
        void EndS4SimulationCut()
        {
            if(!s4SimulationCutHeld)return;
            S4Content.PhysicsSpaces.EndServerCapture();
            foreach(var pair in s4CutAvatars)if(pair.Key!=null)pair.Key.ServerCaptureSuspended=pair.Value;
            s4CutAvatars.Clear();s4SimulationCutHeld=false;
        }
    }
}
