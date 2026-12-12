using UnityEngine;

namespace DevGame.V01.Vitals.Verification
{
    /// <summary>Только изолированная build-сцена: удерживает shared assembly в client/dedicated без игровых зависимостей.</summary>
    public sealed class VitalsBuildProbe : MonoBehaviour
    {
        private void Awake()
        {
            var config=new VitalsConfiguration("build-probe-not-balance",100,100,100,100,0,0,1,1,0,0);
            var engine=new VitalsEngine(config);
            var state=engine.AdvanceTo(engine.Damage(engine.Create(),1,1),1000,0);
            Debug.Log("V01_VITALS_BUILD_PROBE health="+state.Health);
        }
    }
}
