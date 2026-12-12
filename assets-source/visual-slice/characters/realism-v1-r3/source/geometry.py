"""Ограниченные геометрические операции авторского бюста r3."""
import bpy,bmesh,math
from mathutils import Vector

def make_mesh(name,vertices,faces,material=None,uv_faces=None):
    me=bpy.data.meshes.new(name);me.from_pydata(vertices,[],faces);me.update()
    ob=bpy.data.objects.new(name,me);bpy.context.collection.objects.link(ob)
    if material:me.materials.append(material)
    uv=me.uv_layers.new(name='UVMap')
    for p in me.polygons:
        p.use_smooth=True
        for k,li in enumerate(p.loop_indices):
            co=me.vertices[me.loops[li].vertex_index].co
            uv.data[li].uv=uv_faces[p.index][k] if uv_faces else (co.x*3,co.z*3)
    bm=bmesh.new();bm.from_mesh(me);bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces));bm.to_mesh(me);bm.free()
    return ob

def material(name,color,roughness=.7,metallic=0):
    m=bpy.data.materials.new(name);m.use_nodes=True;p=m.node_tree.nodes.get('Principled BSDF');p.inputs['Base Color'].default_value=(*color,1);p.inputs['Roughness'].default_value=roughness;p.inputs['Metallic'].default_value=metallic;p.inputs['Specular IOR Level'].default_value=.25;return m

def apply_modifier(ob,modifier):
    bpy.context.view_layer.objects.active=ob;ob.select_set(True);bpy.ops.object.modifier_apply(modifier=modifier.name);ob.select_set(False)

def curve_mesh(name,points,radius,mat,sides=5):
    verts=[]
    for i,p in enumerate(points):
        tangent=(Vector(points[min(i+1,len(points)-1)])-Vector(points[max(0,i-1)])).normalized()
        axis=tangent.cross(Vector((0,1,0)))
        if axis.length<.001:axis=tangent.cross(Vector((1,0,0)))
        axis.normalize();other=tangent.cross(axis).normalized()
        taper=min(1,(len(points)-i)/2) if 'Brow' in name else 1
        for j in range(sides):verts.append(Vector(p)+radius*taper*(math.cos(j*2*math.pi/sides)*axis+math.sin(j*2*math.pi/sides)*other))
    faces=[]
    for i in range(len(points)-1):
        for j in range(sides):faces.append((i*sides+j,i*sides+(j+1)%sides,(i+1)*sides+(j+1)%sides,(i+1)*sides+j))
    return make_mesh(name,verts,faces,mat)

def sew(name,points,mat,radius=.00035):
    return curve_mesh(name,points,radius,mat,4)

def patch(name,front,x0,z0,width,height,mat,flap=False):
    verts=[];n=6;m=5
    for j in range(m+1):
        t=j/m;z=z0+(t-.5)*height
        for i in range(n+1):
            u=i/n;x=x0+(u-.5)*width
            if flap and j==0:z=z0-height*.5+.006*abs(u-.5)*2
            hit=front(x,z);y=hit-.004-(.0015*math.sin(u*math.pi)*math.sin(t*math.pi))
            verts.append((x,y,z))
    faces=[(j*(n+1)+i,j*(n+1)+i+1,(j+1)*(n+1)+i+1,(j+1)*(n+1)+i) for j in range(m) for i in range(n)]
    ob=make_mesh(name,verts,faces,mat);solid=ob.modifiers.new('FoldedFabricThickness','SOLIDIFY');solid.thickness=.0015;solid.offset=0;apply_modifier(ob,solid)
    return ob
