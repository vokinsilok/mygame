using DevGame.V01.Presentation;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
namespace DevGame.V01.PresentationTests
{
    public sealed class ForwardR7Tests
    {
        [TestCase(0f)] [TestCase(4f)]
        public void StopPlansReachableSoleTargetBeforeSolving(float slope)
        {
            var profile=AssetDatabase.LoadAssetAtPath<CharacterPresentationProfile>("Assets/DevGame/V01/CharacterNetworkSlice/R5/MaleR5.asset");
            var floor=GameObject.CreatePrimitive(PrimitiveType.Cube);var actor=new GameObject("R7 target regression");
            try
            {
                floor.layer=8;floor.transform.position=new Vector3(30,2.5f,60);floor.transform.localScale=new Vector3(300,1,300);floor.transform.rotation=Quaternion.Euler(slope,65,0);
                Vector3 normal=floor.transform.up,point=floor.transform.position+normal*.5f;actor.transform.SetPositionAndRotation(new Vector3(30,3.08f,60),Quaternion.Euler(0,65,0));
                var mount=new GameObject("Mount");mount.transform.SetParent(actor.transform,false);mount.transform.localPosition=profile.mountOffset;
                var model=Object.Instantiate(profile.modelPrefab,mount.transform,false);Physics.SyncTransforms();
                using(var driver=new ForwardPoseDriver(model.GetComponentInChildren<Animator>(),profile.forwardPose))
                {
                    var input=new ForwardPoseInput();input.Step(actor.transform.position,actor.transform.forward,1/60f,true);int warm=0;float prior=0;
                    do
                    {
                        prior=driver.Frame.Phase;Vector3 p=actor.transform.position+actor.transform.forward*4.75f/60f;p.y=point.y-(normal.x*(p.x-point.x)+normal.z*(p.z-point.z))/normal.y+.08f;actor.transform.position=p;
                        input.Step(p,actor.transform.forward,1/60f,true);driver.Evaluate(input.RawSpeed,input.Speed,input.Displacement,1/60f);warm++;
                    }while(warm<180||!(prior<=.7f&&driver.Frame.Phase>=.7f)&&warm<300);
                    Vector3 root=actor.transform.position;
                    for(int n=0;n<120;n++)
                    {
                        input.Step(root,actor.transform.forward,1/60f,true);driver.Evaluate(input.RawSpeed,input.Speed,input.Displacement,1/60f);
                        Assert.That(actor.transform.position,Is.EqualTo(root));Assert.That(driver.MaximumRequestedCorrection,Is.LessThanOrEqualTo(.12001f),"n="+n);Assert.That(driver.MaximumAppliedCorrection,Is.LessThanOrEqualTo(.12001f));Assert.That(driver.MaximumReachError,Is.LessThanOrEqualTo(.005f),"n="+n);
                        for(int side=0;side<2;side++){Assert.That(driver.SolePlaneDistance(side),Is.GreaterThanOrEqualTo(-.008f));if(n>=3&&driver.IsLocked(side))Assert.That(Vector3.ProjectOnPlane(driver.Contact(side)-driver.WorldLock(side),normal).magnitude,Is.LessThanOrEqualTo(.002f));}
                    }
                    Assert.That(driver.IsLocked(0)&&driver.IsLocked(1),Is.True);Assert.That(driver.Transition,Is.EqualTo("NaturalIdle"));
                }
            }
            finally{Object.DestroyImmediate(actor);Object.DestroyImmediate(floor);}
        }
    }
}
