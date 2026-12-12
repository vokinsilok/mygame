using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DevGame.S2.Content
{
    /// <summary>Восемь форм лица, восемь оттенков кожи и шестнадцать индексов причёски.</summary>
    public sealed class S2AvatarCosmetics : MonoBehaviour
    {
        static readonly Color[] Skin = { new Color(1,.94f,.87f),new Color(.93f,.81f,.69f),new Color(.85f,.69f,.54f),new Color(.76f,.57f,.41f),new Color(.66f,.46f,.32f),new Color(.55f,.35f,.23f),new Color(.43f,.26f,.17f),new Color(.32f,.18f,.12f) };
        static readonly Vector3[] Face = { new Vector3(1,1,1),new Vector3(.91f,1.04f,.98f),new Vector3(1.10f,.96f,1),new Vector3(.96f,1.08f,1.04f),new Vector3(1.06f,1.03f,.91f),new Vector3(.94f,.95f,1.12f),new Vector3(1.13f,1.05f,1.06f),new Vector3(1.02f,.91f,.96f) };
        readonly Dictionary<SkinnedMeshRenderer,Mesh> originals = new Dictionary<SkinnedMeshRenderer,Mesh>();
        readonly List<Mesh> ownedMeshes=new List<Mesh>();
        GameObject hairRoot,headRoot; Material hairMaterial,skinMaterial,eyeMaterial,pupilMaterial,lipMaterial;
        int previousAppearance=-1,previousSkin=-1,previousHair=-1;
        bool hairCovered;
        TexturedAvatarHead texturedHead;
        bool previousTextured, hasFaceForward;
        Vector3 faceForwardLocal;
        public string LastDiagnostic { get; private set; } = "pending";
        public bool LastApplySucceeded { get; private set; }
        long previousSignature;
        public void SetHairCovered(bool covered) { hairCovered=covered; if(texturedHead!=null)texturedHead.SetHairCovered(covered); if(hairRoot!=null)hairRoot.SetActive(!covered); }
        static bool IsSkin(string name) => name.StartsWith("MI_fac_20_00_a",StringComparison.Ordinal) || name.StartsWith("MI_han_01_a_01",StringComparison.Ordinal);
        static bool IsFace(string name) => name.StartsWith("MI_fac_20_00_a",StringComparison.Ordinal);
        static bool IsHeadgear(string name) => name.StartsWith("MI_hea_sta_17_b_04",StringComparison.Ordinal) || name.StartsWith("MI_fac_20_00_mas_01_a_02",StringComparison.Ordinal);
        public static bool TryExplicitBodyForward(GameObject root,Vector3 up,out Vector3 forward)
        {
            forward=Vector3.zero;
            if(root==null)return false;
            // Неанимируемая bind-проекция builder; не направление носка в ходе.
            foreach(var marker in root.GetComponentsInChildren<Transform>(true))
            {
                if(marker.name!="MeshyBodyForward"||marker.GetComponentInParent<Camera>(true)!=null)continue;
                Vector3 direction=Vector3.ProjectOnPlane(marker.forward,up);
                float magnitude=direction.sqrMagnitude;
                if(!float.IsFinite(magnitude)||magnitude<=.0001f)continue;
                forward=direction.normalized;return true;
            }
            return false;
        }
        public static Vector3 FaceForward(GameObject visualRoot)
        {
            if(TryExplicitBodyForward(visualRoot,Vector3.up,out var explicitForward))return explicitForward;
            var cosmetics=visualRoot.GetComponent<S2AvatarCosmetics>();
            if(cosmetics!=null&&cosmetics.hasFaceForward)
            {
                Vector3 cached=Vector3.ProjectOnPlane(visualRoot.transform.TransformDirection(cosmetics.faceForwardLocal),Vector3.up);
                if(cached.sqrMagnitude>.0001f)return cached.normalized;
            }
            var head=S2RenderClone.FindBone(visualRoot.transform,"jnt_head");
            if(head!=null)foreach(var renderer in visualRoot.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var mesh=renderer.sharedMesh;if(mesh==null||!mesh.isReadable)continue;
                var vertices=mesh.vertices;var materials=renderer.sharedMaterials;var unique=new HashSet<int>();
                for(int slot=0;slot<Mathf.Min(materials.Length,mesh.subMeshCount);slot++)
                    if(materials[slot]!=null&&IsFace(materials[slot].name))foreach(int index in mesh.GetTriangles(slot))unique.Add(index);
                if(unique.Count==0)continue;
                Vector3 centre=Vector3.zero;foreach(int index in unique)centre+=renderer.transform.TransformPoint(vertices[index]);centre/=unique.Count;
                Vector3 direction=Vector3.ProjectOnPlane(centre-head.position,Vector3.up);
                if(direction.sqrMagnitude>.0001f)return direction.normalized;
            }
            return visualRoot.transform.forward;
        }
        public static void ApplyToAvatar(GameObject visualRoot,int appearance,int skinTone,int hair)
            => TryApplyToAvatar(visualRoot,appearance,skinTone,hair);
        public static bool TryApplyToAvatar(GameObject visualRoot,int appearance,int skinTone,int hair)
        {
            if(visualRoot == null)return false;
            var state=visualRoot.GetComponent<S2AvatarCosmetics>();
            if(state==null)state=visualRoot.AddComponent<S2AvatarCosmetics>();
            return state.Apply(Mathf.Clamp(appearance,0,7),Mathf.Clamp(skinTone,0,7),Mathf.Clamp(hair,0,15));
        }
        bool Apply(int appearance,int skinTone,int hair)
        {
            var renderers=GetComponentsInChildren<SkinnedMeshRenderer>(true);
            int readable=0,faceSlots=0,maskSlots=0,helmetSlots=0,maskRemoved=0,helmetRemoved=0;long signature=17;
            foreach(var renderer in renderers)
            {
                var source=originals.TryGetValue(renderer,out var original)?original:renderer.sharedMesh;
                if(source==null)continue;
                unchecked { signature=signature*31+renderer.GetInstanceID();signature=signature*31+source.GetInstanceID(); }
                if(source.isReadable)readable++;
                foreach(var material in renderer.sharedMaterials)if(material!=null)
                {
                    if(IsFace(material.name))faceSlots++;
                    if(material.name.StartsWith("MI_fac_20_00_mas_01_a_02",StringComparison.Ordinal))maskSlots++;
                    if(material.name.StartsWith("MI_hea_sta_17_b_04",StringComparison.Ordinal))helmetSlots++;
                }
            }
            var headBone=S2RenderClone.FindBone(transform,"jnt_head");
            bool head=headBone!=null;
            if(renderers.Length==0||readable!=renderers.Length||faceSlots==0||!head)
            {
                LastApplySucceeded=false;
                LastDiagnostic=$"pending renderers={renderers.Length} readable={readable} faceSlots={faceSlots} maskSlots={maskSlots} helmetSlots={helmetSlots} head={(head?1:0)} maskRemoved=0 helmetRemoved=0 hairCap=0";
                return false;
            }
            var headPrefab=Resources.Load<GameObject>(TexturedAvatarHead.ResourcePath);
            var headVisual=headPrefab!=null?headPrefab.GetComponent<TexturedAvatarHead>():null;
            bool useTextured=headVisual!=null&&headVisual.IsReady;
            if(LastApplySucceeded&&previousAppearance==appearance&&previousSkin==skinTone&&previousHair==hair&&previousSignature==signature&&previousTextured==useTextured)return true;
            foreach(var pair in originals) if(pair.Key!=null)pair.Key.sharedMesh=pair.Value;
            // Сохранить направление до удаления semantic face из исходного mesh.
            Vector3 forward=FaceForward(gameObject);
            faceForwardLocal=transform.InverseTransformDirection(forward);hasFaceForward=true;
            foreach(var mesh in ownedMeshes)if(mesh!=null)Destroy(mesh);ownedMeshes.Clear();
            if(hairRoot!=null){hairRoot.SetActive(false);Destroy(hairRoot);}hairRoot=null;
            if(headRoot!=null){headRoot.SetActive(false);Destroy(headRoot);}headRoot=null;
            texturedHead=null;
            int headThreadsRemoved=0;
            foreach(var renderer in renderers)
            {
                if(!originals.TryGetValue(renderer,out var source)){source=renderer.sharedMesh;originals.Add(renderer,source);}
                if(source==null)continue;
                var materials=renderer.sharedMaterials;
                for(int slot=0;slot<materials.Length;slot++)
                {
                    string name=materials[slot]==null?"":materials[slot].name;
                    if(!IsSkin(name))continue;
                    var block=new MaterialPropertyBlock();renderer.GetPropertyBlock(block,slot);
                    Color color=Skin[skinTone];block.SetColor("_BaseColor",color);block.SetColor("_Color",color);renderer.SetPropertyBlock(block,slot);
                }
                if(!source.isReadable){Debug.LogWarning("S2 cosmetics: исходный mesh не readable, face/headgear не изменены",this);continue;}
                var mesh=Instantiate(source);mesh.name=source.name+" S2 cosmetic instance";ownedMeshes.Add(mesh);
                var vertices=mesh.vertices;var selected=new HashSet<int>();
                for(int slot=0;slot<Mathf.Min(materials.Length,mesh.subMeshCount);slot++)
                {
                    string name=materials[slot]==null?"":materials[slot].name;
                    if(IsHeadgear(name))
                    {
                        int triangles=source.GetTriangles(slot).Length/3;
                        if(name.StartsWith("MI_hea_sta_17_b_04",StringComparison.Ordinal))helmetRemoved+=triangles;else maskRemoved+=triangles;
                        mesh.SetTriangles(Array.Empty<int>(),slot,false);
                    }
                    if(IsFace(name))
                    {
                        if(useTextured)mesh.SetTriangles(Array.Empty<int>(),slot,false);
                        else foreach(int index in source.GetTriangles(slot))selected.Add(index);
                    }
                }
                if(selected.Count>0)
                {
                    Matrix4x4 toLocal=transform.worldToLocalMatrix*renderer.transform.localToWorldMatrix;
                    Matrix4x4 fromLocal=toLocal.inverse;var bounds=new Bounds();bool first=true;
                    foreach(int index in selected){var v=toLocal.MultiplyPoint3x4(vertices[index]);if(first){bounds=new Bounds(v,Vector3.zero);first=false;}else bounds.Encapsulate(v);}
                    foreach(int index in selected)
                    {
                        Vector3 v=toLocal.MultiplyPoint3x4(vertices[index]);Vector3 delta=v-bounds.center;
                        // Усиление ширины нижней половины даёт разные челюсти, без изменения skeleton/avatar.
                        float lower=1-Mathf.InverseLerp(bounds.min.y,bounds.max.y,v.y);
                        Vector3 scale=Face[appearance];scale.x=Mathf.Lerp(scale.x,1+(scale.x-1)*1.7f,lower);
                        vertices[index]=fromLocal.MultiplyPoint3x4(bounds.center+Vector3.Scale(delta,scale));
                    }
                    mesh.vertices=vertices;mesh.RecalculateNormals();mesh.RecalculateBounds();
                }
                if(useTextured)headThreadsRemoved+=RemoveLegacyHeadThreads(source,mesh,renderer,headBone);
                mesh.RecalculateBounds();renderer.sharedMesh=mesh;
            }
            if(useTextured)
            {
                var bone=S2RenderClone.FindBone(transform,"jnt_head");
                headRoot=Instantiate(headPrefab,bone,false);headRoot.name="S3 textured human head";
                foreach(var node in headRoot.GetComponentsInChildren<Transform>(true))node.gameObject.layer=gameObject.layer;
                headRoot.transform.localPosition=Vector3.zero;
                headRoot.transform.rotation=Quaternion.LookRotation(forward,transform.up);
                Vector3 scale=bone.lossyScale;
                headRoot.transform.localScale=Vector3.Scale(Face[appearance],new Vector3(1/Mathf.Max(.0001f,Mathf.Abs(scale.x)),1/Mathf.Max(.0001f,Mathf.Abs(scale.y)),1/Mathf.Max(.0001f,Mathf.Abs(scale.z))));
                Color tint=Skin[skinTone];tint=new Color(tint.r/Skin[0].r,tint.g/Skin[0].g,tint.b/Skin[0].b,1);
                texturedHead=headRoot.GetComponent<TexturedAvatarHead>();texturedHead.Configure(tint,hair,hairCovered);
            }
            else
            {
                BuildHead(appearance,skinTone);BuildHair(hair);
                if(hairRoot!=null)hairRoot.SetActive(!hairCovered);
            }
            LastApplySucceeded=useTextured?texturedHead!=null&&texturedHead.IsReady:hairRoot!=null&&headRoot!=null;
            LastDiagnostic=$"{(LastApplySucceeded?"applied":"pending")} renderers={renderers.Length} readable={readable} faceSlots={faceSlots} maskSlots={maskSlots} helmetSlots={helmetSlots} head=1 maskRemoved={maskRemoved} helmetRemoved={helmetRemoved} hairCap={(hairRoot!=null?1:0)} ownHead={(headRoot!=null?1:0)} texturedHead={(texturedHead!=null?1:0)} headThreadsRemoved={headThreadsRemoved}";
            if(LastApplySucceeded){previousAppearance=appearance;previousSkin=skinTone;previousHair=hair;previousSignature=signature;previousTextured=useTextured;}
            return LastApplySucceeded;
        }
        // У исходной маски швы вынесены в общий MI_thr_ submesh одежды.
        // Удаляем только швы, привязанные к голове; швы куртки/перчаток остаются.
        public static int RemoveLegacyHeadThreads(Mesh source,Mesh target,SkinnedMeshRenderer renderer,Transform head)
        {
            if(source==null||target==null||renderer==null||head==null||!source.isReadable)return 0;
            var weights=source.boneWeights;if(weights.Length!=source.vertexCount)return 0;
            var indices=new HashSet<int>();var bones=renderer.bones;
            for(int i=0;i<bones.Length;i++)if(bones[i]!=null&&(bones[i]==head||bones[i].IsChildOf(head)))indices.Add(i);
            if(indices.Count==0)return 0;
            float HeadWeight(int index)
            {
                var weight=weights[index];
                return (indices.Contains(weight.boneIndex0)?weight.weight0:0)+(indices.Contains(weight.boneIndex1)?weight.weight1:0)
                    +(indices.Contains(weight.boneIndex2)?weight.weight2:0)+(indices.Contains(weight.boneIndex3)?weight.weight3:0);
            }
            int removed=0;var materials=renderer.sharedMaterials;
            for(int slot=0;slot<Mathf.Min(materials.Length,source.subMeshCount);slot++)
            {
                if(materials[slot]==null||!materials[slot].name.StartsWith("MI_thr_",StringComparison.Ordinal))continue;
                var triangles=source.GetTriangles(slot);var kept=new List<int>(triangles.Length);
                for(int i=0;i<triangles.Length;i+=3)
                {
                    float weight=(HeadWeight(triangles[i])+HeadWeight(triangles[i+1])+HeadWeight(triangles[i+2]))/3;
                    if(weight>=.5f){removed++;continue;}
                    kept.Add(triangles[i]);kept.Add(triangles[i+1]);kept.Add(triangles[i+2]);
                }
                target.SetTriangles(kept,slot,false);
            }
            return removed;
        }
        // Собственная процедурная голова: исходный masked submesh содержит сам череп,
        // а semantic face — только нижний участок/шею. Удаление маски требует замены головы.
        Material Matte(ref Material material,string label,Color color)
        {
            if(material==null)material=new Material(Shader.Find("Universal Render Pipeline/Lit")??Shader.Find("Standard")){name=label};
            material.color=color;
            if(material.HasProperty("_Metallic"))material.SetFloat("_Metallic",0);
            if(material.HasProperty("_Smoothness"))material.SetFloat("_Smoothness",.12f);
            if(material.HasProperty("_Glossiness"))material.SetFloat("_Glossiness",.12f);
            return material;
        }
        void BuildHead(int appearance,int skinTone)
        {
            var head=S2RenderClone.FindBone(transform,"jnt_head");if(head==null)return;
            Vector3 forward=FaceForward(gameObject),up=transform.up;
            headRoot=new GameObject("S2 own procedural human head");headRoot.layer=gameObject.layer;
            headRoot.transform.SetParent(head,false);headRoot.transform.position=head.position;
            headRoot.transform.rotation=Quaternion.LookRotation(forward,up);
            Vector3 scale=head.lossyScale;
            headRoot.transform.localScale=new Vector3(1/Mathf.Max(.0001f,Mathf.Abs(scale.x)),1/Mathf.Max(.0001f,Mathf.Abs(scale.y)),1/Mathf.Max(.0001f,Mathf.Abs(scale.z)));
            Color skin=Skin[skinTone]*new Color(.77f,.69f,.63f,1);skin.a=1;
            var flesh=Matte(ref skinMaterial,"S2 own head skin",skin);
            var white=Matte(ref eyeMaterial,"S2 own eye sclera",new Color(.78f,.77f,.70f));
            var pupil=Matte(ref pupilMaterial,"S2 own eye iris",new Color(.055f,.075f,.065f));
            var lips=Matte(ref lipMaterial,"S2 own lips",Color.Lerp(skin,new Color(.24f,.095f,.075f),.4f));
            var brows=Matte(ref hairMaterial,"S2 own hair material",new Color(.075f,.048f,.029f));
            Vector3 form=Face[appearance];float width=form.x, length=form.y,depth=form.z;
            Part("Head",new Vector3(0,.103f,0),new Vector3(.080f*width,.119f*length,.085f*depth),flesh,32,24,true);
            Part("Neck bridge",new Vector3(0,-.018f,-.009f),new Vector3(.047f,.073f,.046f),flesh);
            for(int side=-1;side<=1;side+=2)
            {
                float x=side*.031f*width;
                Part("Ear",new Vector3(side*.080f*width,.100f,-.002f),new Vector3(.014f,.027f,.017f),flesh);
                Part("Ear inner",new Vector3(side*.088f*width,.101f,.009f),new Vector3(.005f,.015f,.005f),lips);
                Part("Eye socket",new Vector3(x,.124f*length,.072f*depth),new Vector3(.024f,.014f,.012f),flesh);
                Part("Eye",new Vector3(x,.124f*length,.080f*depth),new Vector3(.017f,.0075f,.007f),white);
                Part("Iris",new Vector3(x,.124f*length,.0865f*depth),new Vector3(.0055f,.0058f,.002f),pupil);
                Part("Brow",new Vector3(x,.143f*length,.079f*depth),new Vector3(.023f,.0035f,.004f),brows);
                Part("Cheek",new Vector3(side*.043f*width,.080f*length,.065f*depth),new Vector3(.028f,.026f,.020f),flesh);
            }
            Part("Nose bridge",new Vector3(0,.108f*length,.084f*depth),new Vector3(.010f,.025f,.017f),flesh);
            Part("Nose tip",new Vector3(0,.089f*length,.099f*depth),new Vector3(.014f,.010f,.013f),flesh);
            Part("Mouth",new Vector3(0,.054f*length,.078f*depth),new Vector3(.025f,.0035f,.005f),lips);
            Part("Lower lip",new Vector3(0,.049f*length,.079f*depth),new Vector3(.021f,.0035f,.005f),flesh);
            Part("Chin",new Vector3(0,.025f*length,.057f*depth),new Vector3(.033f,.020f,.026f),flesh);
        }
        void Part(string label,Vector3 centre,Vector3 radius,Material material,int columns=20,int rows=12,bool jaw=false)
        {
            var vertices=new Vector3[(columns+1)*(rows+1)];var normals=new Vector3[vertices.Length];var indices=new List<int>();
            for(int row=0;row<=rows;row++)for(int col=0;col<=columns;col++)
            {
                float polar=Mathf.PI*row/rows,angle=2*Mathf.PI*col/columns;
                Vector3 direction=new Vector3(Mathf.Sin(polar)*Mathf.Cos(angle),Mathf.Cos(polar),Mathf.Sin(polar)*Mathf.Sin(angle));
                Vector3 point=Vector3.Scale(direction,radius);
                if(jaw&&direction.y<-.25f)point.x*=Mathf.Lerp(.72f,1,(direction.y+1)/.75f);
                int index=row*(columns+1)+col;vertices[index]=centre+point;
                normals[index]=new Vector3(direction.x/radius.x,direction.y/radius.y,direction.z/radius.z).normalized;
                if(row<rows&&col<columns){int next=index+columns+1;indices.Add(index);indices.Add(index+1);indices.Add(next);indices.Add(index+1);indices.Add(next+1);indices.Add(next);}
            }
            var mesh=new Mesh{name="S2 own head "+label};mesh.vertices=vertices;mesh.normals=normals;mesh.SetTriangles(indices,0);mesh.RecalculateBounds();ownedMeshes.Add(mesh);
            var item=new GameObject(label);item.layer=gameObject.layer;item.transform.SetParent(headRoot.transform,false);
            item.AddComponent<MeshFilter>().sharedMesh=mesh;item.AddComponent<MeshRenderer>().sharedMaterial=material;
        }
        void BuildHair(int variant)
        {
            var head=S2RenderClone.FindBone(transform,"jnt_head");if(head==null)return;
            hairRoot=new GameObject("S2 procedural hair "+variant);hairRoot.layer=gameObject.layer;hairRoot.transform.SetParent(head,false);
            hairRoot.transform.position=head.position+transform.up*.105f;
            hairRoot.transform.rotation=headRoot!=null?headRoot.transform.rotation:transform.rotation;
            Vector3 scale=head.lossyScale;hairRoot.transform.localScale=new Vector3(1/Mathf.Max(.0001f,Mathf.Abs(scale.x)),1/Mathf.Max(.0001f,Mathf.Abs(scale.y)),1/Mathf.Max(.0001f,Mathf.Abs(scale.z)));
            int style=variant%8;float height=new[]{.006f,.014f,.028f,.045f,.065f,.030f,.048f,.022f}[style]+(variant>=8?.012f:0);
            const int segments=32,rows=9;var vertices=new Vector3[(segments+1)*(rows+1)];var triangles=new List<int>();
            for(int row=0;row<=rows;row++)for(int col=0;col<=segments;col++)
            {
                float angle=col*Mathf.PI*2/segments;float edge=1.4f-.27f*Mathf.Sin(angle);
                if(variant>=8)edge+=.10f*Mathf.Cos(angle-.8f);
                if(style==3)edge+=.16f*Mathf.Sin(angle);if(style==6)edge+=.22f*Mathf.Cos(angle*3);
                float polar=.015f+(edge-.015f)*row/rows;
                float crest=style==4?Mathf.Pow(Mathf.Abs(Mathf.Cos(angle)),8)*.035f:0;
                float texture=Mathf.Sin(angle*16+row*.8f)*((style==2||style==6)?.003f:.0015f);
                vertices[row*(segments+1)+col]=new Vector3(Mathf.Sin(polar)*Mathf.Cos(angle)*(.084f+texture),Mathf.Cos(polar)*(.118f+height+crest),Mathf.Sin(polar)*Mathf.Sin(angle)*(.094f+texture));
                if(row<rows&&col<segments){int a=row*(segments+1)+col,b=a+segments+1;triangles.Add(a);triangles.Add(a+1);triangles.Add(b);triangles.Add(a+1);triangles.Add(b+1);triangles.Add(b);}
            }
            var mesh=new Mesh{name="S2 own hair cap style "+style};mesh.vertices=vertices;mesh.SetTriangles(triangles,0);mesh.RecalculateNormals();mesh.RecalculateBounds();ownedMeshes.Add(mesh);
            hairRoot.AddComponent<MeshFilter>().sharedMesh=mesh;var renderer=hairRoot.AddComponent<MeshRenderer>();
            if(hairMaterial==null)hairMaterial=new Material(Shader.Find("Universal Render Pipeline/Lit")??Shader.Find("Standard")){name="S2 own hair material"};
            if(hairMaterial.HasProperty("_Metallic"))hairMaterial.SetFloat("_Metallic",0);
            hairMaterial.color=variant<8?new Color(.075f,.048f,.029f):new Color(.29f,.22f,.12f);
            if(hairMaterial.HasProperty("_Smoothness"))hairMaterial.SetFloat("_Smoothness",.12f);
            if(hairMaterial.HasProperty("_Glossiness"))hairMaterial.SetFloat("_Glossiness",.12f);
            renderer.sharedMaterial=hairMaterial;renderer.shadowCastingMode=ShadowCastingMode.On;
        }
        void OnDestroy()
        {
            foreach(var pair in originals)if(pair.Key!=null)pair.Key.sharedMesh=pair.Value;
            foreach(var mesh in ownedMeshes)if(mesh!=null)Destroy(mesh);
            if(hairRoot!=null)Destroy(hairRoot);if(headRoot!=null)Destroy(headRoot);
            foreach(var material in new[]{hairMaterial,skinMaterial,eyeMaterial,pupilMaterial,lipMaterial})if(material!=null)Destroy(material);
        }
    }
}
