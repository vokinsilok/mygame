using System;
using UnityEngine;

namespace DevGame.Prototype.Core
{
    [Serializable]
    public sealed class AvatarRestoreDiagnostics
    {
        public string phase = "not-started";
        public Vector3 snapshot, beforeEnable, afterEnable, firstMove, latest, supportPoint, supportNormal;
        public float supportDrop, verticalSpeed;
        public int snapshotFrame, enabledFrame, firstMoveFrame, physicsSteps, collisionFlags;
        public bool grounded;
    }

    [Serializable]
    public sealed class AvatarNativeDiagnostics
    {
        public bool focused, cursorLocked, armed, rawW, rawA, rawS, rawD, rawSprint;
        public string source = "not-client";
        public Vector2 desired, lastSentMove;
        public uint lastSentSequence;
        public double sampledAt, lastSentAt, lastKeyChangeAt, lastFocusChangeAt;
    }
}
