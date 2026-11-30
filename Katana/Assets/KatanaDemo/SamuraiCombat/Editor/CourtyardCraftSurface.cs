using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Collections;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace OCDesign.Samurai.Editor
{
    internal static class CourtyardCraftSurface
    {
        internal enum Finish { None, Cedar, Lacquer, Plaster, Paper, Stone, Metal, Ceramic }

        internal static Finish Classify(Material material, string part)
        {
            if (!material || material.shader.name!="OC Design/Comic Lighting/Surface" ||
                material.GetFloat("_TextureStrength")>.01f || material.IsKeywordEnabled("_NATURAL_ROCK") ||
                material.IsKeywordEnabled("_COURTYARD_WIND")) return Finish.None;
            switch (material.name)
            {
                case "Old_honey_timber_CourtyardFinish": case "Deep_gate_timber_CourtyardFinish":
                case "Interior_Timber_CourtyardFinish": case "Bridge_landmark_timber_CourtyardFinish":
                case "Cedar": case "Bridge cedar": case "Aged cedar": case "Hinoki": case "Bamboo":
                    return Finish.Cedar;
                case "Interior_Red": case "Vermilion_lacquer_CourtyardFinish": case "Lacquer": case "Oxide lacquer":
                    return Finish.Lacquer;
                case "Ivory_plaster_CourtyardFinish": case "Interior_Plaster_CourtyardFinish": case "Lime plaster":
                    return Finish.Plaster;
                case "Shoji paper": case "Interior_Paper": case "Warm_lantern_paper":
                    return Finish.Paper;
                case "Linen": return part.Contains("lantern light")?Finish.Paper:Finish.None;
                case "Foundation_slate_CourtyardFinish": case "Interior_Slate_CourtyardFinish":
                case "Warm_sandstone_CourtyardFinish": case "Interior_Stone_CourtyardFinish":
                case "Weathered stone": case "Basalt": case "Stone": case "Stone crest":
                    return Finish.Stone;
                case "Iron": case "Copper": case "Aged bronze": case "Interior_Gold":
                case "Route_key_gold": case "Quiet_ochre": return Finish.Metal;
                case "Ink_blue_roof_CourtyardFinish":
                    return part is "B111_Surface" or "B113_Surface" or "B116_Surface" or "B118_Surface" or "B114_Surface" or "B122_Surface" ? Finish.Metal : Finish.Ceramic;
                case "Glazed tile": case "Tile ridge": case "Tile field": case "JapaneseSetting": case "JapaneseTemple":
                case "Blackened ridge and trim": return Finish.Ceramic;
                case "Cypress bark underlay": case "Cypress shingles": return Finish.Cedar;
                default:return Finish.None;
            }
        }

        // Batches in the architecture contain many differently oriented beams sharing one
        // material and one UV. A UV-only stream lets each cut piece retain its own grain
        // without copying the surface mesh, changing its topology or touching a collider.
        internal static Mesh Projection(Mesh source, Vector3 scale, Finish[] finish)
        {
            var coord=new Vector4[source.vertexCount];
            using var sourceData=UnityEditor.MeshUtility.AcquireReadOnlyMeshData(source);
            var data=sourceData[0];
            using var vertices=new NativeArray<Vector3>(data.vertexCount,Allocator.Temp);
            using var normals=new NativeArray<Vector3>(data.vertexCount,Allocator.Temp);
            data.GetVertices(vertices);
            data.GetNormals(normals);
            var p=new Vector3[data.vertexCount];
            for(int i=0;i<p.Length;i++) p[i]=Vector3.Scale(vertices[i],scale);
            var inv=new Vector3(1/scale.x,1/scale.y,1/scale.z);
            var parents=new int[p.Length];
            for (int slot=0;slot<Math.Min(source.subMeshCount,finish.Length);slot++)
            {
                int length=(int)source.GetIndexCount(slot);
                if (finish[slot]==Finish.None || length==0) continue;
                using var index=new NativeArray<int>(length,Allocator.Temp);
                data.GetIndices(index,slot);
                var weld=new Dictionary<Vector3Int,int>();
                var used=new HashSet<int>();
                foreach(int i in index)
                {
                    if (!used.Add(i)) continue;
                    var key=Vector3Int.RoundToInt(p[i]*8192);
                    if (weld.TryGetValue(key,out int same)) parents[i]=same;
                    else {weld.Add(key,i);parents[i]=i;}
                }
                int Root(int a)
                {
                    while (parents[a]!=a) {parents[a]=parents[parents[a]];a=parents[a];}
                    return a;
                }
                for(int i=0;i<length;i+=3)
                {
                    int a=Root(index[i]);
                    parents[Root(index[i+1])]=a;
                    parents[Root(index[i+2])]=a;
                }
                bool wood=finish[slot]==Finish.Cedar || finish[slot]==Finish.Lacquer;
                foreach (var island in used.GroupBy(Root))
                {
                    var bb=new Bounds(p[island.First()],Vector3.zero);
                    foreach(int i in island) bb.Encapsulate(p[i]);
                    Vector3 mid=bb.center, size=bb.size;
                    Vector3 along=size.y>Mathf.Max(size.x,size.z)?Vector3.up:size.x>=size.z?Vector3.right:Vector3.forward;
                    // Follow pitched and diagonal rails, while keeping broad panel faces rectilinear.
                    if (wood && Mathf.Min(size.x,size.z)<.5f*Mathf.Max(size.x,size.z) && size.y>.08f)
                    {
                        Vector3 primary=along;
                        for (int k=0;k<4;k++)
                        {
                            Vector3 sum=Vector3.zero;
                            foreach(int i in island) {Vector3 d=p[i]-mid;sum+=Vector3.Dot(d,primary)*d;}
                            if(sum.sqrMagnitude<1e-10f) break;
                            primary=sum.normalized;
                        }
                        if (Vector3.Dot(primary,along)>.75f) along=primary;
                    }
                    float seed=Mathf.Repeat(mid.x*.627f+mid.y*.401f+mid.z*.739f+slot*.147f,1f);
                    foreach(int i in island)
                    {
                        var n=Vector3.Scale(normals[i],inv).normalized;
                        var d=p[i]-mid;
                        bool up=Mathf.Abs(n.y)>.87f;
                        if (wood)
                        {
                            Vector3 face=Mathf.Abs(n.y)>=Mathf.Max(Mathf.Abs(n.x),Mathf.Abs(n.z))?Vector3.up:
                                Mathf.Abs(n.x)>Mathf.Abs(n.z)?Vector3.right:Vector3.forward;
                            var across=Vector3.Cross(face,along);
                            if (across.sqrMagnitude<.04f) across=Vector3.Cross(along,
                                Mathf.Abs(along.y)>.8f?Vector3.forward:Vector3.up);
                            var grain=along;
                            if (Mathf.Abs(Vector3.Dot(n,along))>.91f) grain=Vector3.Cross(face,across).normalized;
                            bool boards=up && size.x>=1.12f && size.z>=1.12f && size.y<.46f;
                            coord[i]=new Vector4(Vector3.Dot(d,across.normalized),Vector3.Dot(d,grain),boards?1:0,seed);
                        }
                        else
                        {
                            bool onX=Mathf.Abs(n.x)>Mathf.Abs(n.z);
                            bool blocks=!up && size.y>.52f && Mathf.Max(size.x,size.z)>2.4f;
                            coord[i]=new Vector4(up?d.x:onX?d.z:d.x,up?d.z:d.y,blocks?1:0,seed);
                        }
                    }
                }
            }
            var stream=new Mesh {name=source.name+" - craft coordinates"};
            stream.SetVertexBufferParams(coord.Length,new VertexAttributeDescriptor(VertexAttribute.TexCoord4,VertexAttributeFormat.Float32,4));
            stream.SetVertexBufferData(coord,0,0,coord.Length);
            stream.bounds=source.bounds;
            return stream;
        }
    }
}
