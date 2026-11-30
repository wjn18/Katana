using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Collections;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace OCDesign.Samurai.Editor
{
    public static class SamuraiCourtyardMeadowWind
    {
        const string Folder = "Assets/KatanaDemo/SamuraiCombat/Presentation/Comic/BlenderAssembly/TreeDetails/";
        const string Bundle = Folder + "CourtyardBranchlets.asset";

        static bool IsLeaf(Material m) => m && (m.name == "Maple_copper" || m.name == "Maple_peach" || m.name == "Maple_brick"
            || m.name == "CourtyardPineTips" || m.name == "CourtyardPineNeedles");
        static bool IsGrass(Material m) => m && (m.name == "01 Moss and fern" || m.name == "02 Meadow sage" || m.name == "03 Dry grass tips");

        static Texture2D Atlas(string name)
        {
            string path = Folder + name + "Branchlets.png";
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.alphaIsTransparency = true;
            imp.mipmapEnabled = true;
            imp.mipMapsPreserveCoverage = true;
            imp.alphaTestReferenceValue = .40f;
            imp.wrapMode = TextureWrapMode.Clamp;
            imp.filterMode = FilterMode.Trilinear;
            imp.anisoLevel = 4;
            imp.textureCompression = TextureImporterCompression.Uncompressed;
            imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static Material WindMaterial(Material source, Texture2D atlas, bool grass)
        {
            var mat = new Material(source) { name = source.name + " - breeze" };
            mat.EnableKeyword("_COURTYARD_WIND");
            mat.SetFloat("_CourtyardWind", 1);
            mat.SetFloat("_WindBend", grass ? .062f : .123f);
            mat.SetFloat("_WindFlutter", grass ? .012f : .024f);
            mat.SetFloat("_PlayerGrassWind", grass ? 1f : 0f);
            if (atlas)
            {
                mat.mainTexture = atlas;
                mat.SetFloat("_TextureStrength", .85f);
                mat.SetFloat("_AlphaClip", 1);
                mat.SetFloat("_Cutoff", .40f);
                mat.SetFloat("_Cull", (float)CullMode.Off);
                mat.EnableKeyword("_ALPHATEST_ON");
                mat.SetOverrideTag("RenderType", "TransparentCutout");
                mat.renderQueue = (int)RenderQueue.AlphaTest;
            }
            return mat;
        }

        // Weld coincident corners on the source crowns to recover each separate foliage pad.
        // For grass, preserve the original index islands so even touching blades bend at their own roots.
        internal static List<int[]> Islands(Vector3[] verts, int[] triangles, bool weld)
        {
            var parent = Enumerable.Range(0, verts.Length).ToArray();
            int Root(int i)
            {
                while (parent[i] != i) { parent[i] = parent[parent[i]]; i = parent[i]; }
                return i;
            }
            var used = triangles.Distinct().ToArray();
            if (weld)
            {
                var lookup = new Dictionary<Vector3Int, int>();
                foreach (int i in used)
                {
                    var key = Vector3Int.RoundToInt(verts[i] * 10000f);
                    if (lookup.TryGetValue(key, out int same)) parent[i] = same;
                    else lookup.Add(key, i);
                }
            }
            for (int i = 0; i < triangles.Length; i += 3)
            {
                int first = Root(triangles[i]);
                parent[Root(triangles[i+1])] = first;
                parent[Root(triangles[i+2])] = first;
            }
            return used.GroupBy(Root).Select(g => g.ToArray()).ToList();
        }

        static Mesh GrassMesh(Mesh src)
        {
            var mesh = Object.Instantiate(src);
            mesh.name = src.name + " - rooted blades";
            var verts = mesh.vertices;
            var weights = new Color32[verts.Length];
            foreach (var blade in Islands(verts, mesh.triangles, false))
            {
                float lo = blade.Min(i => verts[i].y), hi = blade.Max(i => verts[i].y);
                var phase = Mathf.Repeat(blade[0] * .618034f, 1f);
                foreach (int i in blade)
                {
                    float h = Mathf.InverseLerp(lo, hi, verts[i].y);
                    float reach = Mathf.Clamp((hi-lo) / .23f, .32f, 1.4f);
                    weights[i] = new Color(Mathf.Clamp01(h*h*reach), h*h, phase, 1);
                }
            }
            mesh.colors32 = weights;
            ExpandGrassBounds(mesh);
            return mesh;
        }

        internal static void ExpandGrassBounds(Mesh mesh)
        {
            var bounds = mesh.bounds;
            bounds.Expand(2f * (.11f + SamuraiPlayerGrassWind.MaxTipBend));
            mesh.bounds = bounds;
        }

        sealed class BranchMesh
        {
            readonly List<Vector3> v, normals;
            readonly List<Vector2> uv;
            readonly List<Color32> weights;
            readonly List<int>[] tris;
            readonly System.Random random;
            float R(float low, float high) => Mathf.Lerp(low, high, (float)random.NextDouble());

            internal BranchMesh(Mesh src, Mesh probe, bool[] leaves, bool maple, int seed)
            {
                random = new System.Random(seed);
                var points = probe.vertices;
                v = new List<Vector3>(points);
                using (var data = MeshUtility.AcquireReadOnlyMeshData(src))
                using (var ns = new NativeArray<Vector3>(src.vertexCount, Allocator.Temp))
                using (var st = new NativeArray<Vector2>(src.vertexCount, Allocator.Temp))
                {
                    var item = data[0];
                    if (item.HasVertexAttribute(VertexAttribute.Normal)) item.GetNormals(ns);
                    if (item.HasVertexAttribute(VertexAttribute.TexCoord0)) item.GetUVs(0, st);
                    normals = new List<Vector3>(ns.ToArray());
                    uv = new List<Vector2>(st.ToArray());
                }
                weights = Enumerable.Repeat(new Color32(0,0,0,255), points.Length).ToList();
                tris = Enumerable.Range(0, leaves.Length+1).Select(i => new List<int>()).ToArray();
                for (int i=0; i<leaves.Length; i++)
                {
                    int[] old = probe.GetTriangles(i);
                    if (!leaves[i]) { tris[i].AddRange(old); continue; }
                    foreach (int[] pad in Islands(points, old, true))
                    {
                        var bounds = new Bounds(points[pad[0]], Vector3.zero);
                        foreach (int j in pad) bounds.Encapsulate(points[j]);
                        Crown(bounds, i, maple);
                    }
                }
                if (src.name == "Pine_A" || src.name == "Pine_B" || src.name == "Pine_C")
                {
                    // The old pine had a blunt cut above its final tier of branches.
                    var bark = probe.GetTriangles(0).Distinct().ToArray();
                    float peak = bark.Max(i => points[i].y);
                    var cap = bark.Where(i => points[i].y > peak - .06f).ToArray();
                    var tip = cap.Aggregate(Vector3.zero, (sum, i) => sum + points[i]) / cap.Length;
                    float scale = src.bounds.size.y / 6f;
                    foreach (int i in bark)
                    {
                        float h = Mathf.InverseLerp(peak - scale, peak, points[i].y);
                        v[i] = new Vector3(Mathf.Lerp(points[i].x, tip.x, h*.88f), points[i].y,
                            Mathf.Lerp(points[i].z, tip.z, h*.88f));
                    }
                    Crown(new Bounds(tip - Vector3.up*(.18f*scale),
                        new Vector3(1.64f,.72f,1.50f)*scale), 2, false);
                }
            }

            int Vertex(Vector3 p, Vector3 n, Vector2 st, float flex, float flutter, float phase)
            {
                int index = v.Count;
                v.Add(p); normals.Add(n); uv.Add(st);
                weights.Add(new Color(flex, flutter, phase, 1)); return index;
            }

            void Twig(Vector3 start, Vector3 end, float radius, float startFlex, float endFlex, float phase)
            {
                Vector3 dir = (end-start).normalized;
                Vector3 side = Vector3.Cross(dir, Mathf.Abs(dir.y)>.9f ? Vector3.right : Vector3.up).normalized;
                Vector3 other = Vector3.Cross(dir, side);
                int first = v.Count;
                const int around = 5;
                for (int j=0; j<around; j++)
                {
                    float angle = j*Mathf.PI*2/around;
                    Vector3 outward = side*Mathf.Cos(angle) + other*Mathf.Sin(angle);
                    Vertex(start+outward*radius, outward, Vector2.zero, startFlex, 0, phase);
                    Vertex(end+outward*radius*.48f, outward, Vector2.up, endFlex, 0, phase);
                }
                var wood = tris[tris.Length-1];
                for (int j=0; j<around; j++)
                {
                    int a=first+j*2, b=first+(j+1)%around*2;
                    wood.AddRange(new[]{a,b,a+1, b,b+1,a+1});
                }
            }

            void Spray(Vector3 start, Vector3 direction, float length, float width, int slot, float flex, float phase)
            {
                var axis = direction.normalized;
                var side = Vector3.Cross(Vector3.up, axis).normalized;
                if (side.sqrMagnitude<.01f) side=Vector3.right;
                side = Quaternion.AngleAxis(R(-58f,58f),axis)*side;
                var normal = Vector3.Cross(axis,side).normalized;
                if (normal.y<0) normal=-normal;
                normal = (normal+Vector3.up*.8f).normalized;
                int tile = random.Next(4), first=v.Count;
                float twist=R(-19,19);
                for (int row=0; row<3; row++)
                {
                    float h=row*.5f;
                    var cross=Quaternion.AngleAxis(twist*h,axis)*side;
                    var mid=start+axis*(length*h)+Vector3.up*(length*(.13f*Mathf.Sin(h*Mathf.PI)-.10f*h*h));
                    for (int j=0;j<2;j++)
                    {
                        var st=new Vector2((tile%2 + Mathf.Lerp(.004f,.996f,j))*.5f,(tile/2 + Mathf.Lerp(.004f,.996f,h))*.5f);
                        Vertex(mid+cross*((j-.5f)*width*(.48f+.52f*Mathf.Sin(h*2.1f))),normal,st,
                            Mathf.Lerp(flex,Mathf.Min(1,flex+.42f),h),h*h,phase);
                    }
                }
                tris[slot].AddRange(new[]{first,first+2,first+1,first+1,first+2,first+3,
                    first+2,first+4,first+3,first+3,first+4,first+5});
            }

            void Crown(Bounds pad, int slot, bool maple)
            {
                var e=pad.extents;
                float radius=Mathf.Sqrt(e.x*e.z);
                if (radius<.025f) return;
                int arms=Mathf.Clamp(Mathf.RoundToInt(10+radius*4),10,19);
                float offset=R(0,Mathf.PI*2);
                var center=pad.center;
                for (int j=0;j<arms;j++)
                {
                    float a=offset+j*2.39996f+R(-.17f,.17f);
                    var ray=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));
                    var tangent=new Vector3(-ray.z,0,ray.x);
                    float reach=j%4==0?R(.34f,.62f):R(.66f,1.02f);
                    Vector3 spread=new Vector3(ray.x*e.x,0,ray.z*e.z)*reach;
                    var start=center+Vector3.up*(e.y*R(-.70f,-.19f));
                    var knee=start+spread*.51f+tangent*(radius*R(-.13f,.13f))+Vector3.up*(e.y*R(.34f,1.02f));
                    var end=center+spread+Vector3.up*(e.y*(R(-.28f,.45f)+(1-reach)*1.2f));
                    float phase=R(0,1);
                    Twig(start,knee,radius*.014f,0,.24f,phase);
                    Twig(knee,end,radius*.008f,.24f,.56f,phase);
                    for (int pair=0;pair<3;pair++)
                    {
                        float t=.25f+pair*.25f;
                        Vector3 attach=t<.5f?Vector3.Lerp(start,knee,t*2):Vector3.Lerp(knee,end,(t-.5f)*2);
                        foreach (float sign in new[]{-1f,1f})
                        {
                            var outwards=(ray*R(.26f,.66f)+sign*tangent*R(.48f,.85f)+Vector3.up*R(-.43f,.66f)).normalized;
                            float length=radius*R(.36f,.58f)*(1.14f-.20f*t);
                            var fork=attach+outwards*(length*.30f);
                            float flex=t*.57f;
                            Twig(attach,fork,radius*.0048f,flex,flex+.10f,phase);
                            Spray(fork,outwards,length,length*(maple?1.12f:.97f),slot,flex+.10f,phase);
                        }
                    }
                    Spray(end,ray+Vector3.up*R(-.32f,.52f),radius*.42f,radius*.45f,slot,.56f,phase);
                }
            }

            internal Mesh Finish(string name)
            {
                var mesh=new Mesh {name=name, indexFormat=v.Count>65535?IndexFormat.UInt32:IndexFormat.UInt16};
                mesh.SetVertices(v);mesh.SetNormals(normals);mesh.SetUVs(0,uv);mesh.SetColors(weights);
                mesh.subMeshCount=tris.Length;
                for(int i=0;i<tris.Length;i++)mesh.SetTriangles(tris[i],i,false);
                mesh.RecalculateBounds();
                var b=mesh.bounds;b.Expand(.55f);mesh.bounds=b;
                return mesh;
            }
        }

        static int Seed(string value)
        {
            int hash=17;
            unchecked {foreach(char c in value)hash=hash*31+c;}
            return hash & int.MaxValue;
        }

        [MenuItem("Katana/Level/Install Leafy Courtyard Trees And Wind")]
        public static string Install()
        {
            var scene=SceneManager.GetActiveScene();
            if (scene.path!=SamuraiBlenderAssemblyImport.ScenePath || EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Open the Blender courtyard in Edit mode.");
            var dressing=scene.GetRootGameObjects().Single(o=>o.name=="Courtyard dressing");
            var targets=dressing.GetComponentsInChildren<MeshRenderer>()
                .Where(r=>r.enabled && !r.forceRenderingOff && !r.name.EndsWith("根盘与落叶",StringComparison.Ordinal))
                .Where(r=>r.TryGetComponent<MeshFilter>(out var mf) && mf.sharedMesh &&
                    r.sharedMaterials.Take(mf.sharedMesh.subMeshCount).Select((m,i)=>(m,i))
                        .Any(s=>(IsGrass(s.m)||IsLeaf(s.m)) && mf.sharedMesh.GetIndexCount(s.i)>0)).ToArray();
            if(targets.Length==0)return "Courtyard foliage already installed.";
            if(AssetDatabase.LoadMainAssetAtPath(Bundle))throw new InvalidOperationException("Existing courtyard foliage bundle with unconverted plants.");
            var maple=Atlas("Maple");var pine=Atlas("Pine");
            var barkSource=AssetDatabase.LoadAssetAtPath<Material>(SamuraiCourtyardDecorationSetup.Root+"/Materials/Old_honey_timber.mat");
            var twigs=WindMaterial(barkSource,null,false);
            twigs.name="Courtyard living twigs";
            twigs.SetColor("_BaseColor",new Color(.32f,.235f,.15f));
            twigs.SetColor("_ShadowColor",new Color(.15f,.17f,.14f));
            var materials=new Dictionary<Material,Material>();
            var generated=new List<Object>{twigs};
            var jobs=new List<(MeshRenderer renderer,Mesh mesh,Material[] materials)>();
            var cache=new Dictionary<(Mesh,string,int),Mesh>();
            var replacements=new Dictionary<Renderer,Mesh>();
            int trees=0, lawns=0;
            foreach(var renderer in targets)
            {
                var mf=renderer.GetComponent<MeshFilter>();var src=mf.sharedMesh;
                var mats=renderer.sharedMaterials;
                bool grass=mats.Any(IsGrass);
                var leaves=mats.Take(src.subMeshCount).Select(IsLeaf).ToArray();
                bool red=mats.Any(m=>m && m.name.StartsWith("Maple_",StringComparison.Ordinal));
                string mask=grass?"grass":(red?"maple":"pine")+string.Concat(leaves.Select(b=>b?'1':'0'));
                int variant=grass?0:Seed(AnimationUtility.CalculateTransformPath(renderer.transform,dressing.transform))%3;
                var key=(src,mask,variant);
                if(!cache.TryGetValue(key,out var mesh))
                {
                    if(grass)mesh=GrassMesh(src);
                    else
                    {
                        var probe=SamuraiOcclusionProbeMesh.Readable(src);
                        mesh=new BranchMesh(src,probe,leaves,red,Seed(src.name+variant))
                            .Finish(src.name+" - branchlets "+variant);
                    }
                    cache.Add(key,mesh);generated.Add(mesh);
                }
                for(int i=0;i<mats.Length;i++)
                {
                    var original=mats[i];if(!IsLeaf(original)&&!IsGrass(original))continue;
                    if(!materials.TryGetValue(original,out var mat))
                    {
                        var texture=grass?null:original.name.StartsWith("Maple_",StringComparison.Ordinal)?maple:pine;
                        mat=WindMaterial(original,texture,grass);
                        materials.Add(original,mat);generated.Add(mat);
                    }
                    mats[i]=mat;
                }
                if(!grass){trees++;mats=mats.Concat(new[]{twigs}).ToArray();}else lawns++;
                jobs.Add((renderer,mesh,mats));
                replacements[renderer]=SamuraiOcclusionProbeMesh.Readable(src);
                if(grass)continue;
                foreach(var outline in renderer.GetComponentsInChildren<MeshRenderer>())
                {
                    if(outline==renderer||!outline.enabled||!outline.name.StartsWith("Comic ink contour",StringComparison.Ordinal))continue;
                    var hull=outline.GetComponent<MeshFilter>().sharedMesh;
                    if(hull.subMeshCount!=leaves.Length)continue;
                    var hullKey=(hull,mask,0);
                    if(!cache.TryGetValue(hullKey,out var trunkOutline))
                    {
                        trunkOutline=Object.Instantiate(hull);
                        trunkOutline.name=hull.name+" - bark outline";
                        for(int i=0;i<leaves.Length;i++)if(leaves[i])trunkOutline.SetTriangles(Array.Empty<int>(),i,false);
                        cache.Add(hullKey,trunkOutline);generated.Add(trunkOutline);
                    }
                    jobs.Add((outline,trunkOutline,outline.sharedMaterials));
                    replacements[outline]=SamuraiOcclusionProbeMesh.Readable(hull);
                }
            }
            // Keep the compact original meshes for camera queries. The detailed geometry is render-only.
            AssetDatabase.CreateAsset(twigs,Bundle);
            foreach(var asset in generated.Skip(1))AssetDatabase.AddObjectToAsset(asset,Bundle);
            foreach(var group in dressing.GetComponentsInChildren<SamuraiOcclusionGroup>())
            {
                bool changed=false;
                for(int i=0;i<group.surfaces.Length;i++)
                {
                    var s=group.surfaces[i];
                    if(!s.renderer||s.probeMesh||!replacements.TryGetValue(s.renderer,out var probe))continue;
                    if(!changed)Undo.RecordObject(group,"Keep canopy camera probes");
                    s.probeMesh=probe;group.surfaces[i]=s;changed=true;
                }
                // New woody branchlets fade with their parent canopy.
                var anchor=group.surfaces.FirstOrDefault(s=>s.renderer && replacements.ContainsKey(s.renderer)
                    && s.renderer.sharedMaterials.Any(IsLeaf) && group.hideWhenOccluding);
                if(anchor.renderer)
                {
                    if(!changed)Undo.RecordObject(group,"Bind canopy twigs");
                    int twigSlot=anchor.renderer.GetComponent<MeshFilter>().sharedMesh.subMeshCount;
                    group.surfaces=group.surfaces.Concat(new[]{new SamuraiOcclusionGroup.Surface(anchor.renderer,twigSlot,replacements[anchor.renderer])}).ToArray();
                    changed=true;
                }
                if(changed)EditorUtility.SetDirty(group);
            }
            foreach(var job in jobs)
            {
                var mf=job.renderer.GetComponent<MeshFilter>();
                Undo.RecordObjects(new Object[]{mf,job.renderer},"Replace courtyard vegetation");
                mf.sharedMesh=job.mesh;job.renderer.sharedMaterials=job.materials;
                EditorUtility.SetDirty(mf);EditorUtility.SetDirty(job.renderer);
            }
            AssetDatabase.SaveAssets();EditorSceneManager.MarkSceneDirty(scene);
            if(!EditorSceneManager.SaveScene(scene))throw new InvalidOperationException("Could not save courtyard scene.");
            return $"Saved {trees} leafy tree or crown renderers and {lawns} rooted grass meshes.";
        }
    }
}
