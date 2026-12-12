#if UNITY_EDITOR
using System;
using System.Collections;
using DevGame.Prototype.Core;
using DevGame.V01.Runtime.Vitals;
using DevGame.V01.Verification.VitalsRuntime;
using NUnit.Framework;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace DevGame.V01.Runtime.PlayTests
{
    public sealed class RuntimeNetworkTests
    {
        [UnityTest] public IEnumerator DedicatedAuthorityDamageSuspendDespawnAndRestore()
        {
            var ground=GameObject.CreatePrimitive(PrimitiveType.Cube);ground.transform.position=new Vector3(0,-.5f,0);ground.transform.localScale=new Vector3(20,1,20);
            var managerObject=new GameObject("Isolated test server");var manager=managerObject.AddComponent<NetworkManager>();
            var transport=managerObject.AddComponent<UnityTransport>();transport.SetConnectionData("127.0.0.1",19871,"127.0.0.1");
            manager.NetworkConfig=new NetworkConfig {NetworkTransport=transport,EnableSceneManagement=false};
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/DevGame/V01/Verification/VitalsRuntime/RuntimeAvatar.prefab");
            manager.AddNetworkPrefab(prefab);Assert.That(manager.StartServer(),Is.True);Assert.That(manager.IsClient,Is.False);
            GameObject first=null,second=null;
            try
            {
                first=Spawn(manager,prefab,RuntimeHarness.FreshTestCapture(),out var authority);var avatar=first.GetComponent<PrototypeAvatar>();var adapter=first.GetComponent<NetworkVitalsAdapter>();
                for(int i=0;i<10 && !avatar.Ready.Value;i++)yield return new WaitForFixedUpdate();
                Assert.That(avatar.Ready.Value,Is.True);adapter.ApplyServerDamage(20,ServerDeathCause.Environment,null,1,10000);adapter.BeginServerTreatment(1,500,10,true,false,true);
                Assert.Throws<InvalidOperationException>(()=>avatar.SetHealth(100,false));
                yield return new WaitForFixedUpdate();var captured=adapter.CaptureServer();Assert.That(captured.Snapshot.Health,Is.LessThan(80));
                int authorityDeathEvents=0;adapter.ServerDied+=_=>authorityDeathEvents++;
                authority.Revoke();yield return new WaitForFixedUpdate();long stopped=adapter.CaptureServer().Snapshot.TimeMs;
                yield return new WaitForFixedUpdate();Assert.That(adapter.CaptureServer().Snapshot.TimeMs,Is.EqualTo(stopped));
                Assert.Throws<InvalidOperationException>(()=>adapter.ApplyServerDamage(1,ServerDeathCause.Environment,null));
                Assert.That(authorityDeathEvents,Is.Zero);
                VitalsRuntimeCapture despawned=null;adapter.ServerDespawned+=c=>despawned=c;
                first.GetComponent<NetworkObject>().Despawn();yield return null;Assert.That(despawned,Is.Not.Null);
                second=Spawn(manager,prefab,despawned,out _);var restored=second.GetComponent<NetworkVitalsAdapter>();var restoredAvatar=second.GetComponent<PrototypeAvatar>();
                for(int i=0;i<10 && !restoredAvatar.Ready.Value;i++)yield return new WaitForFixedUpdate();
                Assert.That(restoredAvatar.Ready.Value,Is.True);Assert.That(restored.CaptureServer().Snapshot.LastSequence,Is.EqualTo(despawned.Snapshot.LastSequence));
                Assert.That(restored.CurrentHealth,Is.LessThanOrEqualTo((float)despawned.Snapshot.Health));Assert.That(restored.CaptureServer().Snapshot.Bleeding.Length,Is.EqualTo(1));
                Assert.That(restored.CaptureServer().Snapshot.Treatment.OperationId,Is.EqualTo(1));
                int deathEvents=0;ServerDeath terminal=null;restored.ServerDied+=value=>{deathEvents++;terminal=value;};
                restored.CancelServerTreatment(1);restored.ApplyServerDamage(100,ServerDeathCause.Environment,null);
                Assert.Throws<InvalidOperationException>(()=>restored.ApplyServerDamage(0,ServerDeathCause.Environment,null));
                var frozen=restored.CaptureServer();
                for(int i=0;i<3;i++)Assert.That(restored.Advance(.02f,true,true),Is.False);
                Assert.That(restored.CaptureServer().Snapshot.TimeMs,Is.EqualTo(frozen.Snapshot.TimeMs));
                Assert.That(deathEvents,Is.EqualTo(1));Assert.That(terminal.Cause,Is.EqualTo(ServerDeathCause.Environment));
                Assert.That(terminal.Source,Is.Null);Assert.That(terminal.DeathId,Is.Not.EqualTo(Guid.Empty));
                var mutable=terminal.Capture();mutable.Snapshot.Health=100;
                Assert.That(terminal.Capture().Snapshot.Health,Is.Zero);
                Assert.That(restored.DeathTransitions,Is.EqualTo(1));Assert.That(restoredAvatar.Health.Value,Is.Zero);
            }
            finally
            {
                manager.Shutdown();if(first!=null)UnityEngine.Object.Destroy(first);if(second!=null)UnityEngine.Object.Destroy(second);
                UnityEngine.Object.Destroy(managerObject);UnityEngine.Object.Destroy(ground);
            }
            yield return null;
        }
        private sealed class BoundaryStreaming : IPrototypeWorldStreaming
        {
            public bool CurrentReady=true;
            public bool IsCollisionReady(Vector3 position,float radius)=>CurrentReady && position.x<1;
            public void SetTargets(System.Collections.Generic.IReadOnlyList<Transform> targets){}
            public void BeginShutdown(){}
            public bool IsShutdownComplete=>true;
        }
        [UnityTest] public IEnumerator RejectedNextPoseCannotPauseReadyCharacterPhysiology()
        {
            var ground=GameObject.CreatePrimitive(PrimitiveType.Cube);ground.transform.position=new Vector3(0,-.5f,0);ground.transform.localScale=new Vector3(20,1,20);
            var managerObject=new GameObject("Boundary test server");var manager=managerObject.AddComponent<NetworkManager>();
            var transport=managerObject.AddComponent<UnityTransport>();transport.SetConnectionData("127.0.0.1",19872,"127.0.0.1");
            manager.NetworkConfig=new NetworkConfig {NetworkTransport=transport,EnableSceneManagement=false};
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/DevGame/V01/Verification/VitalsRuntime/RuntimeAvatar.prefab");
            manager.AddNetworkPrefab(prefab);Assert.That(manager.StartServer(),Is.True);GameObject go=null;
            try
            {
                var initial=RuntimeHarness.FreshTestCapture();initial.Snapshot.Stamina=1;
                go=Spawn(manager,prefab,initial,out _);var avatar=go.GetComponent<PrototypeAvatar>();var adapter=go.GetComponent<NetworkVitalsAdapter>();
                for(int i=0;i<10 && !avatar.Ready.Value;i++)yield return new WaitForFixedUpdate();
                var streaming=new BoundaryStreaming();avatar.Streaming=streaming;
                avatar.SetServerState(new Vector3(.95f,.05f,0),adapter.CurrentHealth);
                for(int i=0;i<10 && !avatar.Ready.Value;i++)yield return new WaitForFixedUpdate();
                Assert.That(avatar.Ready.Value,Is.True);adapter.ApplyServerDamage(20,ServerDeathCause.Environment,null,1,10000);adapter.BeginServerTreatment(1,60,10,true,false,true);
                var before=adapter.CaptureServer().Snapshot;
                // Подаём реальный validated server intent, обходя лишь клиентский streaming prefilter.
                var gate=(MovementIntentGate)typeof(PrototypeAvatar).GetField("inputGate",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).GetValue(avatar);
                Assert.That(gate.TryAccept(new MovementIntent(1,1,0,0,true),Time.realtimeSinceStartupAsDouble),Is.True);
                for(int i=0;i<8;i++)yield return new WaitForFixedUpdate();
                var after=adapter.CaptureServer().Snapshot;
                TestContext.WriteLine($"VITALS_BOUNDARY_OBSERVATION time={before.TimeMs}->{after.TimeMs}; health={before.Health}->{after.Health}; hunger={before.Hunger}->{after.Hunger}; stamina={before.Stamina}->{after.Stamina}; treatment={after.Treatment.Phase}; position={avatar.Position.Value}");
                Assert.That(after.TimeMs,Is.GreaterThan(before.TimeMs),"ready current + blocked next must tick physiology");
                Assert.That(after.Health,Is.LessThan(before.Health));Assert.That(after.Hunger,Is.GreaterThan(before.Hunger));
                Assert.That(after.Stamina,Is.GreaterThan(before.Stamina),"rejected sprint must not drain stamina");
                Assert.That(after.Treatment.Phase,Is.EqualTo(DevGame.V01.Vitals.TreatmentPhase.AwaitingCommit));
                Assert.That(avatar.Position.Value.x,Is.EqualTo(.95f).Within(.00001f));Assert.That(avatar.Position.Value.z,Is.EqualTo(0).Within(.00001f));
                streaming.CurrentReady=false;long stopped=after.TimeMs;
                for(int i=0;i<4;i++)yield return new WaitForFixedUpdate();
                Assert.That(adapter.CaptureServer().Snapshot.TimeMs,Is.EqualTo(stopped),"unready current is a distinct server pause");
                TestContext.WriteLine($"VITALS_CURRENT_UNREADY_OBSERVATION time={stopped}->{adapter.CaptureServer().Snapshot.TimeMs}");
                streaming.CurrentReady=true;yield return new WaitForFixedUpdate();yield return new WaitForFixedUpdate();
                Assert.That(adapter.CaptureServer().Snapshot.TimeMs,Is.GreaterThan(stopped));
            }
            finally {manager.Shutdown();if(go!=null)UnityEngine.Object.Destroy(go);UnityEngine.Object.Destroy(managerObject);UnityEngine.Object.Destroy(ground);}
            yield return null;
        }
        [UnityTest] public IEnumerator LegacyBlockedRestoreRemainsPending()=>LegacyBoundary(true);
        [UnityTest] public IEnumerator LegacyBlockedFallingPoseDoesNotRunPhysics()=>LegacyBoundary(false);
        private static IEnumerator LegacyBoundary(bool pendingRestore)
        {
            var ground=GameObject.CreatePrimitive(PrimitiveType.Cube);ground.transform.position=new Vector3(0,-.5f,0);ground.transform.localScale=new Vector3(20,1,20);
            var managerObject=new GameObject("Legacy boundary server");var manager=managerObject.AddComponent<NetworkManager>();
            var transport=managerObject.AddComponent<UnityTransport>();transport.SetConnectionData("127.0.0.1",19873,"127.0.0.1");
            manager.NetworkConfig=new NetworkConfig {NetworkTransport=transport,EnableSceneManagement=false};
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/DevGame/PrototypeIntegration/Prefabs/PrototypeAvatar.prefab");
            Assert.That(prefab.GetComponent<NetworkVitalsAdapter>(),Is.Null);
            manager.AddNetworkPrefab(prefab);Assert.That(manager.StartServer(),Is.True);GameObject go=null;
            try
            {
                go=UnityEngine.Object.Instantiate(prefab);go.transform.position=new Vector3(.95f,1,0);
                var avatar=go.GetComponent<PrototypeAvatar>();avatar.Streaming=new BoundaryStreaming();avatar.Authority=new AuthorityWindow(Time.realtimeSinceStartupAsDouble+30);
                go.GetComponent<NetworkObject>().Spawn();avatar.SetServerState(go.transform.position,100);
                if(!pendingRestore)
                {
                    for(int i=0;i<10 && !avatar.Ready.Value;i++)yield return new WaitForFixedUpdate();
                    Assert.That(avatar.Ready.Value,Is.True);Assert.That(go.transform.position.y,Is.LessThan(1));
                }
                var before=go.transform.position;int steps=avatar.RestoreDiagnostics.physicsSteps;string phase=avatar.RestoreDiagnostics.phase;
                var gate=(MovementIntentGate)typeof(PrototypeAvatar).GetField("inputGate",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).GetValue(avatar);
                Assert.That(gate.TryAccept(new MovementIntent(1,1,0,0,true),Time.realtimeSinceStartupAsDouble),Is.True);
                for(int i=0;i<3;i++)yield return new WaitForFixedUpdate();
                TestContext.WriteLine($"LEGACY_BOUNDARY_OBSERVATION pending={pendingRestore}; position={before}->{go.transform.position}; physics={steps}->{avatar.RestoreDiagnostics.physicsSteps}; phase={phase}->{avatar.RestoreDiagnostics.phase}; ready={avatar.Ready.Value}");
                Assert.That(avatar.RestoreDiagnostics.physicsSteps,Is.EqualTo(steps),"LEGACY_BLOCKED_PHYSICS_UNCHANGED");
                Assert.That(go.transform.position,Is.EqualTo(before),"LEGACY_BLOCKED_POSITION_UNCHANGED");
                Assert.That(avatar.RestoreDiagnostics.phase,Is.EqualTo(phase),"LEGACY_BLOCKED_RESTORE_PHASE_UNCHANGED");
                Assert.That(avatar.Ready.Value,Is.EqualTo(!pendingRestore));
                if(pendingRestore)Assert.That(go.GetComponent<CharacterController>().enabled,Is.False);
            }
            finally {manager.Shutdown();if(go!=null)UnityEngine.Object.Destroy(go);UnityEngine.Object.Destroy(managerObject);UnityEngine.Object.Destroy(ground);}
            yield return null;
        }
        private static GameObject Spawn(NetworkManager manager,GameObject prefab,VitalsRuntimeCapture capture,out AuthorityWindow authority)
        {
            var go=UnityEngine.Object.Instantiate(prefab);go.transform.position=new Vector3(0,.05f,0);
            var avatar=go.GetComponent<PrototypeAvatar>();avatar.Streaming=new RuntimeHarness.FlatStreaming();authority=new AuthorityWindow(Time.realtimeSinceStartupAsDouble+30);avatar.Authority=authority;
            go.GetComponent<NetworkVitalsAdapter>().ConfigureServer(manager,RuntimeHarness.TestConfiguration(),capture);
            go.GetComponent<NetworkObject>().Spawn();avatar.SetServerState(go.transform.position,0);return go;
        }
    }
}

#endif
