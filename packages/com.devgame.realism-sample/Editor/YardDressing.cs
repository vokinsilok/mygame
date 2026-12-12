using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEditor;
namespace DevGame.RealismSample.Editor {
 // Reproducible source of the extra verge growth. No collision or gameplay state.
 static class YardDressing {
  const string Ready="Packages/com.devgame.realism-sample/Ready";
  static float Range(System.Random r,float lo,float hi)=>lo+(float)r.NextDouble()*(hi-lo);
  static float Ground(float x,float z){float edge=Mathf.Clamp01((Mathf.Max(Mathf.Abs(x),Mathf.Abs(z))-16)/16);return edge*(.25f*Mathf.Sin(x*.21f)*Mathf.Cos(z*.16f)+.12f*Mathf.Sin(z*.57f))-.034f;}
  public static void Build(GameObject yard){
   var random=new System.Random(301026);var root=new GameObject("Verge growth and foundation weeds");root.transform.SetParent(yard.transform,false);
   string matPath=Ready+"/Materials/Verge blades.mat";var mat=AssetDatabase.LoadAssetAtPath<Material>(matPath);
   if(mat==null){mat=new Material(Shader.Find("DevGame/RealismSample/GrassBlade"));AssetDatabase.CreateAsset(mat,matPath);}else mat.shader=Shader.Find("DevGame/RealismSample/GrassBlade");
   mat.color=Color.white;EditorUtility.SetDirty(mat);
   var vertices=new List<Vector3>();var colours=new List<Color>();var indices=new List<int>();int tufts=0;
   for(int k=0;k<12000;k++){
    float x=Range(random,-23,23),z=Range(random,-14,23);
    if(x>-10.5f&&x<3.4f&&z>3.6f&&z<14.5f)continue;
    bool verge=Mathf.Min(Mathf.Abs(x-16),Mathf.Abs(x+16),Mathf.Abs(z-20),Mathf.Abs(z+12))<1.5f;
    bool foundation=(Mathf.Abs(x-3.6f)<.65f&&z>4&&z<14.5f)||(Mathf.Abs(z-3.4f)<.5f&&(x< -6.6f||x>1.6f)&&x> -10&&x<4);
    bool lumber=x>6&&x<11&&z>3&&z<6.5f;
    bool outer=Mathf.Abs(x)>17.5f||z>21;
    if(!(verge||foundation||lumber||outer))continue;
    if(x>5.5f&&x<12&&z< -9.5f)continue; // gate and wheel path
    float patch=Mathf.PerlinNoise(x*.63f+54,z*.63f+72);if(patch<.39f)continue;
    float h=Range(random,.09f,.30f)*(outer?1.25f:1);
    bool dry=random.NextDouble()<.38;Color baseColour=dry?new Color(.16f,.13f,.065f):new Color(.055f,.095f,.027f);
    Color tip=dry?new Color(.32f,.27f,.13f):new Color(.18f,.23f,.065f);
    for(int blade=0;blade<6;blade++){
     float a=Range(random,0,Mathf.PI*2),width=Range(random,.004f,.010f),height=h*Range(random,.5f,1.25f),bend=height*Range(random,.12f,.65f);
     Vector3 p=new Vector3(x+Range(random,-.08f,.08f),Ground(x,z),z+Range(random,-.08f,.08f));
     Vector3 side=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a))*width,lean=new Vector3(-Mathf.Sin(a),0,Mathf.Cos(a))*bend;
     Vector3 middle=p+Vector3.up*(height*.55f)+lean*.3f,top=p+Vector3.up*height+lean;int n=vertices.Count;
     vertices.AddRange(new[]{p-side,p+side,middle-side*.5f,middle+side*.5f,top});
     colours.AddRange(new[]{baseColour,baseColour,Color.Lerp(baseColour,tip,.6f),Color.Lerp(baseColour,tip,.6f),tip});
     indices.AddRange(new[]{n,n+2,n+1,n+1,n+2,n+3,n+2,n+4,n+3});
    }tufts++;
   }
   var mesh=new Mesh{name="Verge grass source",indexFormat=IndexFormat.UInt32};mesh.SetVertices(vertices);mesh.SetColors(colours);mesh.SetTriangles(indices,0);mesh.RecalculateNormals();var normals=mesh.normals;for(int n=0;n<normals.Length;n++)normals[n]=Vector3.Lerp(normals[n],Vector3.up,.65f).normalized;mesh.normals=normals;mesh.RecalculateBounds();
   string path=Ready+"/Meshes/Verge grass.asset";var existing=AssetDatabase.LoadAssetAtPath<Mesh>(path);
   if(existing==null)AssetDatabase.CreateAsset(mesh,path);else{EditorUtility.CopySerialized(mesh,existing);UnityEngine.Object.DestroyImmediate(mesh);mesh=existing;}
   var obj=new GameObject("Bent blades in irregular verge patches");obj.transform.SetParent(root.transform,false);obj.AddComponent<MeshFilter>().sharedMesh=mesh;var renderer=obj.AddComponent<MeshRenderer>();renderer.sharedMaterial=mat;renderer.shadowCastingMode=ShadowCastingMode.On;
   Debug.Log("ART_VERGE_GROWTH tufts="+tufts+" triangles="+indices.Count/3);
  }
 }
}
