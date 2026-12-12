var type=typeof(DevGame.VisualSlice.EditorTools.OwnerKolyaRigValidation);
var model=DevGame.VisualSlice.EditorTools.OwnerKolyaRigValidation.Model;
var importer=(UnityEditor.ModelImporter)UnityEditor.AssetImporter.GetAtPath(model);
var animator=UnityEngine.Object.FindFirstObjectByType<UnityEngine.Animator>();
var skin=animator.GetComponentInChildren<UnityEngine.SkinnedMeshRenderer>();
var transforms=animator.GetComponentsInChildren<UnityEngine.Transform>().ToDictionary(t=>t.name,t=>t);
var mapped=importer.humanDescription.human;
if(mapped.Any(h=>!transforms.ContainsKey(h.boneName))||mapped.Select(h=>h.boneName).Distinct().Count()!=mapped.Length)throw new System.Exception("RIG_MAP_MISSING_OR_DUPLICATE");
var fingers=mapped.Where(h=>new[]{" Index "," Middle "," Ring "," Little "}.Any(h.humanName.Contains)).ToArray();
if(fingers.Length!=24||fingers.Any(h=>h.boneName.EndsWith("meta")))throw new System.Exception("RIG_FINGER_SEMANTICS_FAILED");
foreach(var h in fingers){string expected=h.humanName.EndsWith("Proximal")?"01":h.humanName.EndsWith("Intermediate")?"02":"03";if(!h.boneName.EndsWith("_"+expected))throw new System.Exception("RIG_PHALANX_INDEX_FAILED");}
var original=UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.GameObject>(DevGame.VisualSlice.EditorTools.OwnerKolyaBuilder.ModelPath);
var sourceBones=original.GetComponentsInChildren<UnityEngine.Transform>().ToDictionary(t=>t.name,t=>t);
var mesh=new UnityEngine.Mesh();skin.BakeMesh(mesh);var points=mesh.vertices.Select(skin.transform.TransformPoint).ToArray();UnityEngine.Object.DestroyImmediate(mesh);
var mapping=mapped.Select(h=>new{h.humanName,h.boneName,parent=transforms[h.boneName].parent.name,sourceParent=sourceBones[h.boneName].parent.name,position=transforms[h.boneName].position.ToString("F6")}).ToArray();
var result=new{version=UnityEngine.Application.unityVersion,avatarValid=animator.avatar.isValid,avatarHuman=animator.avatar.isHuman,bones=mapped.Length,fingerEntries=fingers.Length,mapping,height=points.Max(p=>p.y)-points.Min(p=>p.y),soleY=points.Min(p=>p.y),skinBones=skin.bones.Length,vertices=skin.sharedMesh.vertexCount,triangles=skin.sharedMesh.triangles.Length/3,skinWeights=importer.skinWeights.ToString(),importer.maxBonesPerVertex,importer.minBoneWeight,quality=UnityEngine.QualitySettings.skinWeights.ToString(),animatorEnabled=animator.enabled,clipAssets=UnityEditor.AssetDatabase.LoadAllAssetsAtPath(model).OfType<UnityEngine.AnimationClip>().Count(),play=UnityEditor.EditorApplication.isPlaying,dirty=UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene().isDirty};
System.IO.File.WriteAllText(DevGame.VisualSlice.EditorTools.OwnerKolyaRigValidation.Output+"/validation.json",Newtonsoft.Json.JsonConvert.SerializeObject(result,Newtonsoft.Json.Formatting.Indented));return result;
