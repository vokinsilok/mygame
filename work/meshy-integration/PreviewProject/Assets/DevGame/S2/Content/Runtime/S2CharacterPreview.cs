using System;
using DevGame.Prototype.Core;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Rendering;

namespace DevGame.S2.Content
{
    /// <summary>Отдельная render-only сцена и RT. Интегратор исключает layer31 из игровых камер.</summary>
    public sealed class S2CharacterPreview : MonoBehaviour
    {
        public const int PreviewLayer=31;
        public GameObject RenderTemplate;
        public bool FrameWholeBody;
        public RenderTexture Texture { get; private set; }
        public string LastDiagnostic => model==null?"pending model=0":model.GetComponent<S2AvatarCosmetics>()?.LastDiagnostic??"pending cosmetics=0";
        public bool LastApplySucceeded => model!=null&&model.GetComponent<S2AvatarCosmetics>()!=null&&model.GetComponent<S2AvatarCosmetics>().LastApplySucceeded;
        Scene scene; GameObject stage,model; Camera previewCamera;
        bool visible, lastWholeBody, equipmentDirty;
        int equipmentFlags;
        Renderer[] clothingRenderers;
        S2EquipmentPresentation equipment;
        int lastAppearance=-1,lastSkin=-1,lastHair=-1;
        public void Configure(GameObject renderTemplate)
        {
            if(RenderTemplate==renderTemplate)return;
            RenderTemplate=renderTemplate;
            equipment?.Clear();clothingRenderers=null;equipmentDirty=true;
            if(model!=null){model.SetActive(false);Destroy(model);model=null;}
        }
        public void ConfigureEquipment(GameObject vest,GameObject helmet,int flags)
        {
            if(equipment==null)equipment=gameObject.AddComponent<S2EquipmentPresentation>();
            if(equipment.VestTemplate!=vest||equipment.HelmetTemplate!=helmet||equipmentFlags!=flags)equipmentDirty=true;
            equipment.Configure(vest,helmet);equipmentFlags=flags;
        }
        public void ShowPreview(int appearance,int skinTone,int hair)
        {
            if(RenderTemplate==null)throw new InvalidOperationException("S2 preview: renderTemplate не назначен");
            EnsureStage();stage.SetActive(true);
            if(model!=null&&lastAppearance==appearance&&lastSkin==skinTone&&lastHair==hair&&lastWholeBody==FrameWholeBody&&!equipmentDirty){visible=true;return;}
            if(model==null)
            {
                model=S2RenderClone.Create(RenderTemplate,stage.transform);model.name="S2 preview geometry only";
                model.transform.localPosition+=new Vector3(0,-.08f,0);
                S2RenderClone.RestoreBindPose(model);S2RenderClone.MakeRestPose(model,stage.transform);
                clothingRenderers=model.GetComponentsInChildren<Renderer>(true);
            }
            bool applied=S2AvatarCosmetics.TryApplyToAvatar(model,appearance,skinTone,hair);
            if(applied){lastAppearance=appearance;lastSkin=skinTone;lastHair=hair;}
            EquippedClothingVisibility.Apply(clothingRenderers,equipmentFlags);
            equipment?.Apply(model,(equipmentFlags&1)!=0,(equipmentFlags&2)!=0);

            foreach(var node in stage.GetComponentsInChildren<Transform>(true))node.gameObject.layer=PreviewLayer;
            Bounds bounds=S2RenderClone.Bounds(model);Vector3 target=bounds.center+Vector3.up*bounds.size.y*.12f;
            Vector3 forward=S2AvatarCosmetics.FaceForward(model);
            previewCamera.transform.position=target+forward*2.65f+Vector3.Cross(Vector3.up,forward)*.34f+Vector3.up*.08f;
            previewCamera.transform.LookAt(target);
            previewCamera.fieldOfView=43;previewCamera.nearClipPlane=.05f;previewCamera.farClipPlane=10;
            if(FrameWholeBody)
            {
                // Рамка всего тела для VIS: старый портретный ракурс остальных
                // сцен остаётся прежним. Вертикальный запас учитывает aspect RT.
                target=bounds.center;
                float tangent=Mathf.Tan(previewCamera.fieldOfView*.5f*Mathf.Deg2Rad);
                float distance=Mathf.Max(bounds.size.y*.56f/tangent,bounds.size.x*.56f/(tangent*Texture.width/Texture.height));
                previewCamera.transform.position=target+forward*distance;
                previewCamera.transform.LookAt(target);
            }
            lastWholeBody=FrameWholeBody;equipmentDirty=false;
            stage.SetActive(true);visible=true;previewCamera.Render();
        }
        void EnsureStage()
        {
            if(stage!=null)return;
            scene=SceneManager.CreateScene("S2 isolated character preview "+GetInstanceID(),new CreateSceneParameters(LocalPhysicsMode.None));
            stage=new GameObject("S2 preview stage — layer31");SceneManager.MoveGameObjectToScene(stage,scene);
            stage.transform.position=new Vector3(17000,17000,17000);
            Texture=new RenderTexture(512,640,24,RenderTextureFormat.ARGB32){name="S2 character preview",antiAliasing=2};Texture.Create();
            var cameraObject=new GameObject("S2 dedicated RT camera");cameraObject.transform.SetParent(stage.transform,false);
            previewCamera=cameraObject.AddComponent<Camera>();previewCamera.enabled=false;previewCamera.targetTexture=Texture;
            previewCamera.cullingMask=1<<PreviewLayer;previewCamera.clearFlags=CameraClearFlags.SolidColor;previewCamera.backgroundColor=new Color(.085f,.10f,.11f,1);
            previewCamera.allowHDR=false;previewCamera.allowMSAA=true;
            AddLight("Preview key",new Vector3(35,-30,0),1.35f,new Color(1,.91f,.81f));
            AddLight("Preview fill",new Vector3(20,145,0),.8f,new Color(.68f,.79f,1));
        }
        void AddLight(string label,Vector3 rotation,float intensity,Color color)
        {
            var lightObject=new GameObject(label);lightObject.transform.SetParent(stage.transform,false);lightObject.transform.localRotation=Quaternion.Euler(rotation);
            var light=lightObject.AddComponent<Light>();light.type=LightType.Directional;light.intensity=intensity;light.color=color;light.cullingMask=1<<PreviewLayer;light.shadows=LightShadows.None;
        }
        public void HidePreview(){visible=false;if(stage!=null)stage.SetActive(false);}
        void LateUpdate(){if(visible&&previewCamera!=null)previewCamera.Render();}
        void OnDisable(){HidePreview();}
        void OnDestroy()
        {
            if(equipment!=null){equipment.Clear();Destroy(equipment);}
            if(stage!=null)Destroy(stage);
            if(Texture!=null){Texture.Release();Destroy(Texture);Texture=null;}
            if(scene.IsValid()&&scene.isLoaded)SceneManager.UnloadSceneAsync(scene);
        }
    }
}
