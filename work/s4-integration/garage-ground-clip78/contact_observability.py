"""Add bounded per-object soil contact detail without changing any guard/count."""
def add_contact_observability(text):
    def sub(a,b):
        nonlocal text
        assert text.count(a)==1,(a[:100],text.count(a));text=text.replace(a,b)
    sub('public string MeshPath, MeshGuid; public int Index; public ulong GoFileId;',
        'public string MeshPath, MeshGuid, SourceName; public int Index; public ulong GoFileId;')
    sub('MeshPath=null;MeshGuid=null;Index=-1;GoFileId=0;',
        'MeshPath=null;MeshGuid=null;SourceName=null;Index=-1;GoFileId=0;')
    sub('Bounds footprint, ulong goFileId=0)', 'Bounds footprint, ulong goFileId=0,string sourceName=null)')
    sub('MeshGuid=guid,GoFileId=goFileId}', 'MeshGuid=guid,GoFileId=goFileId,SourceName=sourceName}')
    sub('float closest=float.PositiveInfinity; var examples=new JArray();',
        'float closest=float.PositiveInfinity; var examples=new JArray();var objects=new Dictionary<string,JObject>(StringComparer.Ordinal);')
    sub('if(examples.Count<8)examples.Add(', '''string objectKey=b.MeshGuid+":"+b.GoFileId;
                    if(!objects.TryGetValue(objectKey,out var contact)) {
                        contact=new JObject{["meshPath"]=b.MeshPath,["meshGuid"]=b.MeshGuid,["goFileId"]=b.GoFileId,["sourceName"]=b.SourceName,["allowlistedGround"]=b.Ground,
                            ["coplanar"]=0,["near"]=0,["crossing"]=0,["pairAreaNotUnion"]=0d,["minDifference"]=lo,["maxDifference"]=hi,["samples"]=new JArray()};objects.Add(objectKey,contact);
                    }
                    string counter=kind=="coplanar"?"coplanar":kind=="crossing"?"crossing":"near";
                    contact[counter]=(int)contact[counter]+1;contact["pairAreaNotUnion"]=(double)contact["pairAreaNotUnion"]+overlap;
                    contact["minDifference"]=Mathf.Min((float)contact["minDifference"],lo);contact["maxDifference"]=Mathf.Max((float)contact["maxDifference"],hi);
                    if(((JArray)contact["samples"]).Count<3)((JArray)contact["samples"]).Add(new JObject{["kind"]=kind,["fillTriangle"]=a.Index,["visualTriangle"]=b.Index,["area"]=overlap,["lo"]=lo,["hi"]=hi});
                    if(examples.Count<8)examples.Add(''')
    sub('["examples"]=examples,["requiresReview"]=coplanar',
        '["examples"]=examples,["contactObjects"]=new JArray(objects.OrderBy(p=>p.Key,StringComparer.Ordinal).Select(p=>p.Value)),["requiresReview"]=coplanar')
    sub('GlobalObjectId.GetGlobalObjectIdSlow(f.gameObject).targetObjectId));}',
        'GlobalObjectId.GetGlobalObjectIdSlow(f.gameObject).targetObjectId,f.gameObject.name));}')
    return text
