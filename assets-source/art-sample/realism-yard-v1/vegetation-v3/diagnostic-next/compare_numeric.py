import bpy,pathlib,json,math,numpy as np
base=pathlib.Path(__file__).resolve().parents[1];out=base/'diagnostic-next';src=bpy.data.objects['Tree_LOD0'];before=set(bpy.data.objects)
bpy.ops.import_scene.fbx(filepath=str(base.parents[3]/'packages/com.devgame.realism-sample/Content/vegetation/TreePrefab.fbx'))
imp=next(o for o in set(bpy.data.objects)-before if o.type=='MESH')
a=src.data;b=imp.data
def coords(o):return np.asarray([tuple(o.matrix_world@v.co) for v in o.data.vertices])
va=coords(src);vb=coords(imp)
uv1=np.array([tuple(i.uv) for i in a.uv_layers.active.data]);uv2=np.array([tuple(i.uv) for i in b.uv_layers.active.data])
for m in [a,b]:m.calc_loop_triangles()
r=dict(verticesPerIndexMaxWorldErrorMeters=float(np.max(np.abs(va-vb))),polygonIndicesIdentical=all(tuple(x.vertices)==tuple(y.vertices) for x,y in zip(a.polygons,b.polygons)),loopVertexIndicesIdentical=all(x.vertex_index==y.vertex_index for x,y in zip(a.loops,b.loops)),uv0PerCornerMaxAbsoluteError=float(np.max(np.abs(uv1-uv2))),materialIndicesPerPolygonIdentical=all(x.material_index==y.material_index for x,y in zip(a.polygons,b.polygons)),triangleVertexIndicesIdentical=all(tuple(x.vertices)==tuple(y.vertices) for x,y in zip(a.loop_triangles,b.loop_triangles)))
na=np.array([tuple(src.matrix_world.to_3x3()@n.vector) for n in a.corner_normals]);nb=np.array([tuple(imp.matrix_world.to_3x3()@n.vector) for n in b.corner_normals]);dot=np.sum(na*nb,axis=1);r['cornerNormalWorstDot']=float(np.min(dot));r['cornerNormalMeanDot']=float(np.mean(dot))
(out/'NUMERIC.json').write_text(json.dumps(r,indent=2)+'\n');print(json.dumps(r),flush=True)
