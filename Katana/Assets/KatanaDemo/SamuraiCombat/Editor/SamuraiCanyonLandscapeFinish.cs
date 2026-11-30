using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Unity.Collections;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace OCDesign.Samurai.Editor
{
    public static class SamuraiCanyonLandscapeFinish
    {
        const string Folder = "Assets/KatanaDemo/SamuraiCombat/Presentation/Comic/Mountains/";
        const string Destination = Folder + "CanyonLandscapeFinish.asset";
        const string Change = "Finish courtyard stone and canyon water";

        static Texture2D Pigment(string name)
        {
            string path = Folder + name + ".png";
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.sRGBTexture = false;
            importer.alphaIsTransparency = false;
            importer.wrapMode = TextureWrapMode.Repeat;
            importer.filterMode = FilterMode.Trilinear;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.mipmapEnabled = true;
            importer.maxTextureSize = 1024;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static T Keep<T>(T asset) where T : Object
        {
            AssetDatabase.AddObjectToAsset(asset, Destination);
            return asset;
        }

        static Color Tone(float r, float g, float b) => new Color(r,g,b,1);

        static Material Stone(Material source, Texture rock, bool garden, bool wet = false)
        {
            bool far = source.name.Contains("distant");
            bool middle = source.name.Contains("middle");
            bool boulder = source.name.Contains("Rock_Strata");
            bool bed = source.name.Contains("Moss on stone");
            var material = new Material(source) { name = wet ? "River stones at the waterline" : source.name + " - mineral finish" };
            material.SetFloat("_NaturalRock",1);
            material.EnableKeyword("_NATURAL_ROCK");
            material.SetTexture("_RockPigment",rock);
            material.SetFloat("_RockFrequency", far ? .024f : middle ? .048f : boulder || bed ? .39f : garden ? .8f : .125f);
            material.SetFloat("_RockFinish",far ? .43f : middle ? .72f : bed ? .74f : 1.14f);
            material.SetFloat("_RockLichen",wet ? .15f : garden ? .75f : .39f);
            if (garden && !bed)
            {
                material.SetColor("_BaseColor", wet ? Tone(.56f,.57f,.51f) :
                    source.name.Contains("sandstone") ? Tone(.66f,.62f,.52f) : Tone(.59f,.60f,.54f));
                material.SetColor("_ShadowColor",Tone(.31f,.38f,.40f));
                material.SetFloat("_Feather",.16f);
                material.SetFloat("_TempleDetailStrength",0);
                if (wet) material.SetFloat("_WetRiverStone",1);
            }
            if (material.HasProperty("_StrataStrength"))
            {
                material.SetFloat("_StrataStrength", far ? .034f : middle ? .063f : .092f);
                material.SetFloat("_ErosionStrength",far ? .03f : .075f);
                material.SetFloat("_SeamStrength",far ? .05f : middle ? .10f : .15f);
            }
            return material;
        }

        // Preserve each boulder's footprint and orientation. Weld the split source faces,
        // soften their ridges and retain some face normal for a chiselled silhouette.
        static Mesh WornStone(Mesh source, int seed)
        {
            var bounds = source.bounds;
            var ext = bounds.extents;
            var points = new List<Vector3>();
            var faces = new List<int>();
            using (var data = UnityEditor.MeshUtility.AcquireReadOnlyMeshData(source))
            using (var vertices = new NativeArray<Vector3>(source.vertexCount,Allocator.Temp))
            using (var indices = new NativeArray<int>((int)source.GetIndexCount(0),Allocator.Temp))
            {
                data[0].GetVertices(vertices);
                data[0].GetIndices(indices,0);
                var remap = new int[vertices.Length];
                for (int i=0; i<vertices.Length; i++)
                {
                    var p = vertices[i]-bounds.center;
                    p = new Vector3(p.x/ext.x,p.y/ext.y,p.z/ext.z);
                    int found = points.FindIndex(q=>(q-p).sqrMagnitude < .007f);
                    if (found<0) { found=points.Count; points.Add(p); }
                    remap[i]=found;
                }
                for (int i=0; i<indices.Length; i+=3)
                {
                    int a=remap[indices[i]], b=remap[indices[i+1]], c=remap[indices[i+2]];
                    if (a!=b && b!=c && a!=c) faces.AddRange(new[]{a,b,c});
                }
            }

            for (int pass=0; pass<2; pass++)
            {
                var around = points.Select(p=>new HashSet<int>()).ToArray();
                var edges = new Dictionary<(int,int),List<int>>();
                void Edge(int a,int b,int other)
                {
                    around[a].Add(b);
                    around[b].Add(a);
                    var key=(Math.Min(a,b),Math.Max(a,b));
                    if (!edges.TryGetValue(key,out var opposite)) edges.Add(key,opposite=new List<int>(2));
                    opposite.Add(other);
                }
                for (int i=0; i<faces.Count; i+=3)
                {
                    int a=faces[i], b=faces[i+1], c=faces[i+2];
                    Edge(a,b,c); Edge(b,c,a); Edge(c,a,b);
                }
                var next = new List<Vector3>(points.Count+edges.Count);
                for (int i=0;i<points.Count;i++)
                {
                    var mean = Vector3.zero;
                    foreach (int j in around[i]) mean+=points[j];
                    next.Add(Vector3.Lerp(points[i],mean/Math.Max(1,around[i].Count),.24f));
                }
                var mid = new Dictionary<(int,int),int>();
                foreach (var edge in edges)
                {
                    var p=(points[edge.Key.Item1]+points[edge.Key.Item2])*.5f;
                    if (edge.Value.Count==2) p=Vector3.Lerp(p,(points[edge.Value[0]]+points[edge.Value[1]])*.5f,.135f);
                    mid.Add(edge.Key,next.Count);
                    next.Add(p);
                }
                int Mid(int a,int b) => mid[(Math.Min(a,b),Math.Max(a,b))];
                var split = new List<int>(faces.Count*4);
                for (int i=0;i<faces.Count;i+=3)
                {
                    int a=faces[i], b=faces[i+1], c=faces[i+2], ab=Mid(a,b), bc=Mid(b,c), ca=Mid(c,a);
                    split.AddRange(new[]{a,ab,ca,ab,b,bc,ca,bc,c,ab,bc,ca});
                }
                points=next;
                faces=split;
            }
            var worn = new Bounds();
            for (int i=0;i<points.Count;i++)
            {
                var p=points[i];
                float cleft=Mathf.PerlinNoise(11.7f+seed*.31f+p.x*1.7f+p.y*.73f,27.2f+p.z*2.1f);
                p*=.92f+.16f*cleft;
                p.x+=.078f*p.y*p.z;
                p.y+=.07f*p.x-.09f*Mathf.Max(0,p.y+.3f)*Mathf.Abs(p.z+.24f);
                points[i]=p;
                if (i==0) worn=new Bounds(p,Vector3.zero); else worn.Encapsulate(p);
            }
            for (int i=0;i<points.Count;i++)
            {
                var p=points[i]-worn.center;
                points[i]=bounds.center+Vector3.Scale(ext,new Vector3(p.x/worn.extents.x,p.y/worn.extents.y,p.z/worn.extents.z));
            }
            var sums=new Vector3[points.Count];
            var triNormals=new Vector3[faces.Count/3];
            for (int i=0;i<faces.Count;i+=3)
            {
                int a=faces[i], b=faces[i+1], c=faces[i+2];
                var n=Vector3.Cross(points[b]-points[a],points[c]-points[a]);
                sums[a]+=n; sums[b]+=n; sums[c]+=n;
                triNormals[i/3]=n.normalized;
            }
            var mesh=new Mesh { name=source.name+" - worn stone" };
            mesh.vertices=faces.Select(i=>points[i]).ToArray();
            mesh.normals=faces.Select((j,i)=>Vector3.Lerp(sums[j].normalized,triNormals[i/3],.29f).normalized).ToArray();
            mesh.triangles=Enumerable.Range(0,faces.Count).ToArray();
            mesh.RecalculateBounds();
            return mesh;
        }

        static float Ramp(float a,float b,float v) => Mathf.SmoothStep(0,1,Mathf.InverseLerp(a,b,v));

        static Mesh CurrentMesh(MeshFilter filter, Vector2[] falls, Vector2[] pools, bool canyon)
        {
            var source=filter.sharedMesh;
            var uv=source.uv;
            var points=source.vertices;
            var profile=new Vector4[points.Length];
            foreach (var row in Enumerable.Range(0,points.Length).GroupBy(i=>Mathf.RoundToInt(uv[i].y*1000)))
            {
                var sorted=row.OrderBy(i=>uv[i].x).ToArray();
                float width=Vector3.Distance(filter.transform.TransformPoint(points[sorted[0]]),filter.transform.TransformPoint(points[sorted[sorted.Length-1]]));
                float v=uv[sorted[0]].y;
                float fall=0, impact=0, pool=0;
                if (canyon)
                {
                    foreach (var section in falls)
                    {
                        fall=Mathf.Max(fall,Ramp(section.x-.85f,section.x+1.7f,v)*(1-Ramp(section.y-.8f,section.y+1.7f,v)));
                        float d=(v-section.y-.55f)/1.75f;
                        impact=Mathf.Max(impact,Mathf.Exp(-d*d));
                    }
                    foreach (var section in pools)
                        pool=Mathf.Max(pool,Ramp(section.x-1.1f,section.x+.85f,v)*(1-Ramp(section.y-.85f,section.y+1.1f,v)));
                }
                foreach (int i in sorted) profile[i]=new Vector4(fall,pool,impact,Mathf.Max(width,1));
            }
            var mesh=Object.Instantiate(source);
            mesh.name=source.name+" - current transition";
            mesh.SetUVs(1,new List<Vector4>(profile));
            return mesh;
        }

        static Material Water(Material source,Texture pigment,int role)
        {
            var material=new Material(source) { name=new[]{"Canyon current","","Breaking whitewater","Drifting spray"}[role] };
            material.EnableKeyword("_PAINTED_CURRENT");
            material.SetFloat("_PaintedCurrent",1);
            material.SetTexture("_FlowPigment",pigment);
            material.SetFloat("_FlowType",role);
            material.SetColor("_BaseColor",Tone(.31f,.56f,.53f));
            material.SetColor("_ShadowColor",Tone(.15f,.34f,.37f));
            material.SetColor("_FoamColor",Tone(.88f,.94f,.88f));
            material.SetFloat("_FlowSpeed",1.45f);
            material.SetFloat("_Opacity",role==2?.73f:role==3?.38f:1);
            material.SetFloat("_DetailNear",45);
            material.SetFloat("_DetailFar",190);
            return material;
        }

        static void Assign(MeshFilter filter,Mesh mesh)
        {
            Undo.RecordObject(filter,Change);
            filter.sharedMesh=mesh;
            PrefabUtility.RecordPrefabInstancePropertyModifications(filter);
        }

        static void DressBanks(Transform river,MeshFilter[] ground,Mesh stone, Material wet)
        {
            var intersect=typeof(HandleUtility).GetMethods(BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic)
                .First(m=>m.Name=="IntersectRayMesh" && m.GetParameters().Length==4);
            var vertices=new List<Vector3>();
            var normals=new List<Vector3>();
            var waterline=new List<Vector3>();
            var triangles=new List<int>();
            var original=stone.vertices;
            var baseNormals=stone.normals;
            var indices=stone.triangles;
            var bounds=stone.bounds;
            var rand=new System.Random(1946);
            float Unit() => (float)rand.NextDouble();
            foreach (var bed in river.GetComponentsInChildren<MeshFilter>().Where(f=>f.name.StartsWith("Pool reach")||f.name=="Channel reach 07"))
            {
                var mesh=bed.sharedMesh;
                var uv=mesh.uv;
                var grid=mesh.vertices;
                var rows=Enumerable.Range(0,uv.Length).GroupBy(i=>uv[i].y).OrderBy(group=>group.Key)
                    .Select(g=>g.OrderBy(i=>uv[i].x).ToArray()).ToArray();
                for (int cluster=0;cluster<4;cluster++)
                {
                    int row=Mathf.Clamp(Mathf.RoundToInt((cluster+.33f)*rows.Length/4),0,rows.Length-1);
                    var band=rows[row];
                    var a=bed.transform.TransformPoint(grid[band[0]]);
                    var b=bed.transform.TransformPoint(grid[band[band.Length-1]]);
                    float shore=(cluster%2==0?.07f:.93f)+(Unit()-.5f)*.09f;
                    var anchor=Vector3.Lerp(a,b,shore);
                    for (int n=0;n<3;n++)
                    {
                        float x=(Unit()-.5f)*1.35f, z=(Unit()-.5f)*1.55f;
                        var water=anchor+new Vector3(x,0,z);
                        var ray=new Ray(water+Vector3.up*1.6f,Vector3.down);
                        float floor=float.NegativeInfinity;
                        foreach (var terrain in ground)
                        {
                            object[] args={ray,terrain.sharedMesh,terrain.transform.localToWorldMatrix,new RaycastHit()};
                            if ((bool)intersect.Invoke(null,args)) floor=Mathf.Max(floor,((RaycastHit)args[3]).point.y);
                        }
                        if (floor<water.y-1.0f || floor>water.y+.5f) continue;
                        float size=(n==0?.74f:.32f)*(.74f+Unit()*.65f);
                        float upper=Mathf.Max(floor+.20f,water.y+size*(.22f+Unit()*.60f));
                        float lower=floor-size*.38f;
                        var center=new Vector3(water.x,(upper+lower)*.5f,water.z);
                        var radius=new Vector3(size,(upper-lower)*.5f,size*(.65f+Unit()*.26f));
                        var scale=new Vector3(radius.x/bounds.extents.x,radius.y/bounds.extents.y,radius.z/bounds.extents.z);
                        var matrix=Matrix4x4.TRS(center,Quaternion.Euler(0,Unit()*360f,0),scale);
                        var local=river.worldToLocalMatrix*matrix;
                        var normalMatrix=local.inverse.transpose;
                        int start=vertices.Count;
                        for (int i=0;i<original.Length;i++)
                        {
                            var p=original[i]-bounds.center;
                            vertices.Add(local.MultiplyPoint3x4(p));
                            normals.Add(normalMatrix.MultiplyVector(baseNormals[i]).normalized);
                            waterline.Add(new Vector3(matrix.MultiplyPoint3x4(p).y-water.y,0,0));
                        }
                        foreach (int i in indices) triangles.Add(start+i);
                    }
                }
            }
            if (vertices.Count==0) return;
            var shoreMesh=new Mesh {name="Water-worn bank stone clusters",indexFormat=vertices.Count>65535?
                UnityEngine.Rendering.IndexFormat.UInt32:UnityEngine.Rendering.IndexFormat.UInt16};
            shoreMesh.SetVertices(vertices);
            shoreMesh.SetNormals(normals);
            shoreMesh.SetUVs(3,waterline);
            shoreMesh.SetTriangles(triangles,0);
            var go=new GameObject("Water-worn stones - 潭边溪石");
            Undo.RegisterCreatedObjectUndo(go,Change);
            go.transform.SetParent(river,false);
            go.layer=river.GetComponentInChildren<MeshRenderer>().gameObject.layer;
            go.AddComponent<MeshFilter>().sharedMesh=Keep(shoreMesh);
            go.AddComponent<MeshRenderer>().sharedMaterial=wet;
        }

        [MenuItem("Katana/Samurai/Environment/Finish canyon stone and water")]
        public static void Apply() => Debug.Log(Install());

        // The stream emerges below the viewing lodge. Fit broken, shallow ledges over
        // the exposed lip of its rock apron to give the spring a weathered opening.
        static void FinishSpringMouth()
        {
            var scene=SceneManager.GetActiveScene();
            if (scene.name!="SamuraiCombatDemo_BlenderAssembly" || EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Open the assembled courtyard in Edit mode.");
            var filters=scene.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<MeshFilter>()).ToArray();
            var foundation=filters.Single(f=>f.name=="B018_Surface");
            var river=filters.Single(f=>f.name=="Falls reach 02").transform.parent;
            const string group="Layered rock at the spring mouth - 山泉出水岩檐";
            if (river.Find(group)) return;
            var hero=filters.Single(f=>f.name=="Island stone - 石庭散石");
            var stone=hero.sharedMesh;
            var parts=new List<CombineInstance>();
            void Plate(float x,float y,float z,float width,float height,float depth,float yaw,float roll)
            {
                var ext=stone.bounds.extents;
                var scale=new Vector3(width/ext.x,height/ext.y,depth/ext.z);
                var pose=Matrix4x4.TRS(new Vector3(x,y,z),Quaternion.Euler(0,yaw,roll),scale);
                parts.Add(new CombineInstance {mesh=stone,transform=river.worldToLocalMatrix*
                    foundation.transform.localToWorldMatrix*pose*Matrix4x4.Translate(-stone.bounds.center)});
            }
            Plate(-11.15f,-3.04f,27.65f,1.48f,.46f,.70f,9,6);
            Plate(-9.73f,-3.11f,27.56f,1.20f,.55f,.91f,-14,-7);
            Plate(-8.50f,-3.28f,27.90f,1.30f,.60f,1.10f,13,9);
            Plate(-7.47f,-3.42f,28.24f,.93f,.80f,.84f,26,-23);
            Plate(-6.98f,-4.17f,28.05f,.59f,1.12f,.65f,-17,20);
            Plate(-7.07f,-3.78f,27.63f,.61f,.43f,.68f,1,-16);
            var mesh=new Mesh {name="Fractured shelves below the lodge"};
            mesh.CombineMeshes(parts.ToArray());
            var go=new GameObject(group);
            Undo.RegisterCreatedObjectUndo(go,Change);
            go.transform.SetParent(river,false);
            go.layer=foundation.gameObject.layer;
            go.AddComponent<MeshFilter>().sharedMesh=Keep(mesh);
            go.AddComponent<MeshRenderer>().sharedMaterial=hero.GetComponent<MeshRenderer>().sharedMaterial;
            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(scene);
        }

        public static string Install()
        {
            var scene=SceneManager.GetActiveScene();
            if (EditorApplication.isPlayingOrWillChangePlaymode || scene.name!="SamuraiCombatDemo_BlenderAssembly")
                throw new InvalidOperationException("Open the assembled courtyard in Edit mode.");
            var renderers=scene.GetRootGameObjects().SelectMany(r=>r.GetComponentsInChildren<MeshRenderer>())
                .Where(r=>r.enabled).ToArray();
            var river=renderers.Single(r=>r.name=="Falls reach 02").transform.parent;
            var hero=renderers.Single(r=>r.name=="Island stone - 石庭散石");
            if (AssetDatabase.LoadMainAssetAtPath(Destination))
            {
                if (!river.Find("Layered rock at the spring mouth - 山泉出水岩檐"))
                {
                    FinishSpringMouth();
                    if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Could not save the spring mouth.");
                }
                return "Landscape finish installed.";
            }
            var rock=Pigment("FracturedRockPigment");
            var flow=Pigment("CanyonFlowPigment");
            var original=hero.sharedMaterial;
            var heroMat=Stone(original,rock,true);
            var stones=new Dictionary<Material,Material> { [original]=heroMat };
            var shapes=new Dictionary<Mesh,Mesh>();
            var water=new Dictionary<int,Material>();
            Vector2[] Intervals(string prefix) => river.GetComponentsInChildren<MeshFilter>().Where(f=>f.name.StartsWith(prefix))
                .Select(f=>f.sharedMesh.uv).Select(uv=>new Vector2(uv.Min(t=>t.y),uv.Max(t=>t.y))).ToArray();
            var falls=Intervals("Falls reach");
            var pools=Intervals("Pool reach");
            Undo.IncrementCurrentGroup();
            int undo=Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName(Change);
            AssetDatabase.CreateAsset(heroMat,Destination);
            int rocks=0, strata=0, streams=0;
            try
            {
                foreach (var r in renderers)
                {
                    bool garden=r==hero || (r.name=="Surface - Warm_sandstone" && r.transform.parent.name.Contains("散石"));
                    bool talus=r.name.StartsWith("Surface - Boulder_");
                    var slots=r.sharedMaterials;
                    bool changed=false;
                    for (int i=0;i<slots.Length;i++)
                    {
                        var src=slots[i];
                        if (!src) continue;
                        bool moss=src.name.Contains("Moss on stone");
                        bool mountain=src.shader.name=="OC Design/Comic Lighting/Stratified Mountain Rock";
                        if (garden || moss || mountain)
                        {
                            if (!stones.TryGetValue(src,out var mat)) stones.Add(src,mat=Keep(Stone(src,rock,garden||moss)));
                            slots[i]=mat;
                            if (mountain && !talus) strata++;
                        }
                        else if (src.shader.name=="OC Design/Comic Lighting/Mountain Flow Water" && (r.transform.parent==river||r.name=="Surface - Ravine_River"))
                        {
                            int role=src.name.StartsWith("Foam")?2:src.name.StartsWith("Mist")?3:0;
                            if (!water.TryGetValue(role,out var mat)) water.Add(role,mat=Keep(Water(src,flow,role)));
                            slots[i]=mat;
                            if (role==0)
                            {
                                var filter=r.GetComponent<MeshFilter>();
                                Assign(filter,Keep(CurrentMesh(filter,falls,pools,r.transform.parent==river)));
                            }
                            streams++;
                        }
                        else continue;
                        changed=true;
                    }
                    if (garden || talus)
                    {
                        var f=r.GetComponent<MeshFilter>();
                        if (!shapes.TryGetValue(f.sharedMesh,out var stone)) shapes.Add(f.sharedMesh,stone=Keep(WornStone(f.sharedMesh,shapes.Count)));
                        Assign(f,stone);
                        foreach (var outline in r.GetComponentsInChildren<MeshRenderer>().Where(o=>o!=r && o.sharedMaterial && o.sharedMaterial.shader.name.EndsWith("/Outline")))
                            Assign(outline.GetComponent<MeshFilter>(),stone);
                        rocks++;
                    }
                    if (!changed) continue;
                    Undo.RecordObject(r,Change);
                    r.sharedMaterials=slots;
                    PrefabUtility.RecordPrefabInstancePropertyModifications(r);
                }
                var ground=renderers.Where(r=>r.name=="Unified mountain surface"||r.name=="B018_Surface")
                    .Select(r=>r.GetComponent<MeshFilter>()).ToArray();
                DressBanks(river,ground,hero.GetComponent<MeshFilter>().sharedMesh,Keep(Stone(original,rock,true,true)));
                FinishSpringMouth();
                AssetDatabase.SaveAssets();
                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Could not save the assembled courtyard.");
                Undo.CollapseUndoOperations(undo);
                SceneView.RepaintAll();
                return $"Saved {rocks} boulders, {strata} mountain material slots and {streams} water renderers.";
            }
            catch
            {
                Undo.RevertAllDownToGroup(undo);
                AssetDatabase.DeleteAsset(Destination);
                throw;
            }
        }
    }
}
