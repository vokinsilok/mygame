from pathlib import Path
p=Path(__file__).resolve().parent/'proposed/apps/unity/DevGame/Assets/DevGame/S1/Runtime/S4VehicleMechanicalPresentation.cs'
s=p.read_text().replace('using System;','using System;\nusing System.Collections.Generic;',1)
insert='''        public bool VisiblePartsReady=>visibleBinding!=null&&string.IsNullOrEmpty(VisiblePartsFailure);
        public bool VisiblePartsProjected{get;private set;}
        public string VisiblePartsFailure{get;private set;}="";
        S4VehicleVisiblePartsCatalog.Binding visibleBinding;
        Material[][] originalMaterials;
        MaterialPropertyBlock[][] originalBlocks;
        bool[] originalForceOff;
        readonly Dictionary<Material,Material> damagedMaterials=new Dictionary<Material,Material>();
        ulong visibleSequence;bool visibleWreck;
        void InitializeVisibleParts()
        {
            try
            {
                visibleBinding=S4VehicleVisiblePartsCatalog.Bind(gameObject);int count=visibleBinding.Renderers.Length;originalMaterials=new Material[count][];originalBlocks=new MaterialPropertyBlock[count][];originalForceOff=new bool[count];
                for(int i=0;i<count;i++){var r=visibleBinding.Renderers[i];originalForceOff[i]=r.forceRenderingOff;originalMaterials[i]=r.sharedMaterials;originalBlocks[i]=new MaterialPropertyBlock[originalMaterials[i].Length];for(int m=0;m<originalBlocks[i].Length;m++){var block=new MaterialPropertyBlock();r.GetPropertyBlock(block,m);originalBlocks[i][m]=block;}}
            }
            catch(Exception){visibleBinding=null;VisiblePartsFailure="S4_VISIBLE_PARTS_CONTENT_MATRIX_FAILED";Debug.LogError(VisiblePartsFailure,this);}
        }
        void ApplyVisibleParts()
        {
            if(!VisiblePartsReady||Replica==null||!Replica.IsClient)return;var state=Replica.Parts.Value;
            if(state.Sequence==0){VisiblePartsProjected=false;foreach(var r in visibleBinding.Renderers)r.forceRenderingOff=true;return;}
            if(!state.Valid()||state.ModelId.ToString()!=visibleBinding.ModelId||state.Layout!=visibleBinding.Layout||state.SlotCount!=visibleBinding.Slots.Length)
            {VisiblePartsProjected=false;if(VisiblePartsFailure.Length==0){VisiblePartsFailure="S4_VISIBLE_PARTS_PROJECTION_LAYOUT_MISMATCH";Debug.LogError(VisiblePartsFailure,this);}return;}
            bool wreck=Replica.Motion.Value.Wreck;if(VisiblePartsProjected&&visibleSequence==state.Sequence&&visibleWreck==wreck)return;
            try
            {
                for(int i=0;i<visibleBinding.Renderers.Length;i++)
                {
                    var r=visibleBinding.Renderers[i];int slot=visibleBinding.RendererSlots[i];uint bit=1u<<slot;bool installed=(state.Installed&bit)!=0,body=visibleBinding.Slots[slot]=="body",destroyed=(state.Destroyed&bit)!=0||body&&wreck,damaged=(state.Damaged&bit)!=0||destroyed;
                    r.forceRenderingOff=originalForceOff[i]||!installed;
                    if(!installed||!damaged){r.sharedMaterials=originalMaterials[i];for(int m=0;m<originalBlocks[i].Length;m++)r.SetPropertyBlock(originalBlocks[i][m],m);continue;}
                    var materials=new Material[originalMaterials[i].Length];
                    for(int m=0;m<materials.Length;m++)
                    {
                        var source=originalMaterials[i][m];if(!damagedMaterials.TryGetValue(source,out var material)){material=new Material(source){shader=S4VehicleVisiblePartsCatalog.RequireDamageShader(),name=source.name+"_CommittedDamage"};material.CopyPropertiesFromMaterial(source);damagedMaterials.Add(source,material);}materials[m]=material;
                    }
                    r.sharedMaterials=materials;
                    for(int m=0;m<materials.Length;m++){var block=new MaterialPropertyBlock();r.GetPropertyBlock(block,m);block.SetFloat("_S4PartDamage",destroyed?1:.28f);block.SetFloat("_S4PartDestroyed",destroyed?1:0);block.SetFloat("_S4PartBody",body?1:0);block.SetFloat("_S4PartSeed",slot*17+.5f);r.SetPropertyBlock(block,m);}
                }
                visibleSequence=state.Sequence;visibleWreck=wreck;VisiblePartsProjected=true;
            }
            catch(Exception){VisiblePartsProjected=false;VisiblePartsFailure="S4_VISIBLE_PARTS_DAMAGE_PRESENTATION_FAILED";Debug.LogError(VisiblePartsFailure,this);}
        }
        void RestoreVisibleParts()
        {
            if(visibleBinding==null||originalMaterials==null)return;
            for(int i=0;i<visibleBinding.Renderers.Length;i++)if(visibleBinding.Renderers[i]!=null){var r=visibleBinding.Renderers[i];r.forceRenderingOff=originalForceOff[i];r.sharedMaterials=originalMaterials[i];for(int m=0;m<originalBlocks[i].Length;m++)r.SetPropertyBlock(originalBlocks[i][m],m);}
            visibleSequence=0;VisiblePartsProjected=false;
        }
        void OnDisable(){RestoreVisibleParts();}
        void OnDestroy(){RestoreVisibleParts();foreach(var material in damagedMaterials.Values)if(material!=null)Destroy(material);damagedMaterials.Clear();}
        void OnGUI(){if(VisiblePartsFailure.Length>0&&Replica!=null&&Replica.IsClient){GUI.color=Color.red;GUI.Label(new Rect(20,70,700,32),"Ошибка содержимого транспорта: "+VisiblePartsFailure);GUI.color=Color.white;}}
'''
s=s.replace('        void Awake(){Initialize();}',insert+'        void Awake(){Initialize();}',1)
s=s.replace('propellerRest=PropellerPivot!=null?PropellerPivot.localRotation:Quaternion.identity;initialized=true;','propellerRest=PropellerPivot!=null?PropellerPivot.localRotation:Quaternion.identity;initialized=true;InitializeVisibleParts();',1)
s=s.replace('if(Replica==null||Body==null||!Replica.IsSpawned)return;Initialize();','if(Replica==null||Body==null||!Replica.IsSpawned)return;Initialize();ApplyVisibleParts();',1)
p.write_text(s)
