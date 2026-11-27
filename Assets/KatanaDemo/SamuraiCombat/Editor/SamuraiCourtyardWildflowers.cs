using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Random = System.Random;

namespace OCDesign.Samurai.Editor
{
    public static class SamuraiCourtyardWildflowers
    {
        const string AssetPath = "Assets/KatanaDemo/SamuraiCombat/Presentation/Comic/BlenderAssembly/GardenDetails/CourtyardWildflowers.asset";
        const string GrassMaterial = "01 Moss and fern - breeze";
        const float BladeHeight = 1.23f;
        enum Species { Daisy, Violet, Buttercup, Fern, Foxtail }
        enum Tone { Stem, Leaf, HeartLeaf, Fern, Spike, Cream, Pollen, Violet, Gold }

        static Texture2D MakePalette()
        {
            // Across each swatch runs a fine midrib or petal fold. Along it the colour shifts towards the tip.
            var roots = new[]{"566344","47674E","355D50","49694B","938257","D7BD92","B78439","785780","CF8A31"};
            var ends = new[]{"8A995B","8EA865","809B76","91AC6A","E4D6A3","FFF5DA","FFD574","CBB1DD","FFDC73"};
            const int cell = 32, columns = 4, rows = 3;
            var texture = new Texture2D(columns*cell,rows*cell,TextureFormat.RGB24,true)
            {name="Meadow leaf and petal palette", wrapMode=TextureWrapMode.Clamp, filterMode=FilterMode.Bilinear};
            var pixels = new Color[texture.width*texture.height];
            for (int i=0;i<roots.Length;i++)
            {
                ColorUtility.TryParseHtmlString("#"+roots[i],out var low);
                ColorUtility.TryParseHtmlString("#"+ends[i],out var high);
                for (int y=0;y<cell;y++)
                for (int x=0;x<cell;x++)
                {
                    float u=(x+.5f)/cell*2-1, h=(y+.5f)/cell;
                    float rib=Mathf.Exp(-Mathf.Abs(u)*17);
                    float shade=.945f+.055f*(1-Mathf.Abs(u))+.047f*rib+.020f*u;
                    var c=Color.Lerp(low,high,Mathf.SmoothStep(0,1,h))*shade;
                    c.a=1;
                    pixels[(y+i/columns*cell)*texture.width+x+i%columns*cell]=c;
                }
            }
            texture.SetPixels(pixels);
            texture.Apply(true,false);
            return texture;
        }

        static Material MakeMaterial(Material grass)
        {
            var mat=new Material(grass){name="Meadow flowers, fern and seed heads"};
            mat.SetColor("_BaseColor",new Color(.985f,.99f,.96f));
            mat.SetColor("_ShadowColor",new Color(.64f,.70f,.67f));
            mat.SetFloat("_TextureStrength",1);
            mat.SetFloat("_Cull",(float)CullMode.Off);
            mat.SetFloat("_Feather",.15f);
            mat.SetFloat("_PaperStrength",.012f);
            mat.SetFloat("_WindBend",.069f);
            mat.SetFloat("_WindFlutter",.010f);
            return mat;
        }

        static Vector3 Azimuth(float angle) => new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle));
        static float Range(Random rng,float low,float high) => Mathf.Lerp(low,high,(float)rng.NextDouble());

        sealed class Plants
        {
            readonly List<Vector3> points=new List<Vector3>(), normals=new List<Vector3>();
            readonly List<Vector2> texcoords=new List<Vector2>();
            readonly List<Color32> weights=new List<Color32>();
            readonly List<int> triangles=new List<int>();
            readonly Random rng;
            Vector3 foot;
            float scale,phase;
            public Plants(Random random) { rng=random; }
            float R(float lo,float hi) => Range(rng,lo,hi);

            int Vertex(Vector3 position,Vector3 normal,Tone tone,float u,float h)
            {
                int i=points.Count, swatch=(int)tone;
                points.Add(position); normals.Add(normal.normalized);
                texcoords.Add(new Vector2((swatch%4+.09f+.82f*u)/4, (swatch/4+.09f+.82f*h)/3));
                float height=Mathf.Max(0,(position.y-foot.y)/(.42f*scale));
                weights.Add(new Color(Mathf.Clamp01(height*height),Mathf.Clamp01(height*height*.63f),phase,1));
                return i;
            }

            void Tri(int a,int b,int c) {triangles.Add(a);triangles.Add(b);triangles.Add(c);}
            void Quad(int a,int b,int c,int d) {Tri(a,b,c);Tri(a,c,d);}

            void Stem(Vector3 a,Vector3 b,float r0,float r1,Tone tone=Tone.Stem)
            {
                var axis=(b-a).normalized;
                var side=Vector3.Cross(axis,Mathf.Abs(axis.y)>.9f?Vector3.right:Vector3.up).normalized;
                var other=Vector3.Cross(axis,side);
                int first=points.Count;
                for(int j=0;j<4;j++)
                {
                    var normal=side*Mathf.Cos(j*Mathf.PI*.5f)+other*Mathf.Sin(j*Mathf.PI*.5f);
                    Vertex(a+normal*r0,normal,tone,.5f,.13f);
                    Vertex(b+normal*r1,normal,tone,.5f,.85f);
                }
                for(int j=0;j<4;j++)
                {
                    int i=first+2*j,next=first+2*((j+1)%4);
                    Quad(i,next,next+1,i+1);
                }
            }

            // A folded blade with a raised midrib, widest at 'shoulder'. Width is a half-width.
            void Blade(Vector3 a,Vector3 b,Vector3 side,float width,float arch,float shoulder,Tone tone)
            {
                var span=b-a;
                var normal=Vector3.Cross(side,span).normalized;
                if(normal.y<0)normal=-normal;
                normal=(normal+Vector3.up*.33f).normalized;
                var middle=a+span*shoulder+Vector3.up*arch;
                int baseIndex=Vertex(a,normal,tone,.5f,.01f);
                int left=Vertex(middle-side*width,normal-side*.15f,tone,.03f,shoulder);
                int ridge=Vertex(middle+normal*width*.19f,normal,tone,.5f,shoulder);
                int right=Vertex(middle+side*width,normal+side*.15f,tone,.97f,shoulder);
                int tip=Vertex(b,normal,tone,.5f,.99f);
                Tri(baseIndex,left,ridge);Tri(baseIndex,ridge,right);Tri(left,tip,ridge);Tri(ridge,tip,right);
            }

            void BasalLeaves(int count,float reach,float width,float lift,Tone tone)
            {
                float spin=R(0,6.28f);
                for(int i=0;i<count;i++)
                {
                    var dir=Azimuth(spin+i*2.39996f+R(-.24f,.24f));
                    var length=reach*R(.69f,1.16f)*scale;
                    var tip=foot+dir*length+Vector3.up*lift*scale*R(.52f,1.27f);
                    Blade(foot,tip,Vector3.Cross(Vector3.up,dir),width*scale,length*.22f,.43f,tone);
                }
            }

            // Two cross-sections give the petal a pinched base and a rounded lip.
            void Petal(Vector3 center,Vector3 dir,Vector3 side,Vector3 normal,
                       float length,float width,float cup,Tone tone)
            {
                var a=center+dir*length*.12f;
                var middle=center+dir*length*.52f+normal*cup*.25f;
                var lip=center+dir*length*.85f+normal*cup;
                int root=Vertex(a,normal,tone,.5f,0);
                int l=Vertex(middle-side*width*.73f,normal-side*.22f,tone,.03f,.5f);
                int r=Vertex(middle+side*width*.73f,normal+side*.22f,tone,.97f,.5f);
                int ll=Vertex(lip-side*width*.83f,normal-side*.12f,tone,.06f,.88f);
                int rr=Vertex(lip+side*width*.83f,normal+side*.12f,tone,.94f,.88f);
                int tip=Vertex(center+dir*length+normal*cup*.88f,normal,tone,.5f,1);
                Tri(root,l,r);Quad(l,ll,rr,r);Tri(ll,tip,rr);
            }

            void Bloom(Vector3 center,Vector3 normal,float radius,Species kind)
            {
                var x=Vector3.Cross(normal,Mathf.Abs(normal.y)>.86f?Vector3.forward:Vector3.up).normalized;
                var y=Vector3.Cross(normal,x).normalized;
                if(kind==Species.Violet && y.y<0){x=-x;y=-y;}
                int petals=kind==Species.Daisy?rng.Next(10,14):5;
                float angle=kind==Species.Violet?-Mathf.PI*.5f:R(0,6.28f);
                for(int i=0;i<petals;i++)
                {
                    float a=angle+i*2*Mathf.PI/petals+R(-.045f,.045f);
                    var dir=x*Mathf.Cos(a)+y*Mathf.Sin(a);
                    var side=Vector3.Cross(normal,dir);
                    float length=radius*R(.91f,1.07f);
                    if(kind==Species.Violet && i==0)length*=1.24f;
                    float width=kind==Species.Daisy?.125f:kind==Species.Violet?.39f:.43f;
                    var tone=kind==Species.Daisy?Tone.Cream:kind==Species.Violet?Tone.Violet:Tone.Gold;
                    Petal(center,dir,side,normal,length,length*width,radius*(kind==Species.Buttercup?.38f:.13f),tone);
                }
                float rad=radius*(kind==Species.Violet?.16f:.235f);
                var disc=center+normal*(rad*.11f);
                int peak=Vertex(disc+normal*rad*.62f,normal,Tone.Pollen,.5f,.89f);
                int first=points.Count;
                for(int i=0;i<9;i++)
                {
                    var outwards=x*Mathf.Cos(i*2*Mathf.PI/9)+y*Mathf.Sin(i*2*Mathf.PI/9);
                    Vertex(disc+outwards*rad,(normal+outwards*.44f).normalized,Tone.Pollen,.5f,.2f);
                }
                for(int i=0;i<9;i++)Tri(peak,first+i,first+(i+1)%9);
            }

            void Flowers(Species kind)
            {
                bool low=kind==Species.Violet;
                BasalLeaves(low?6:4,low?.093f:.105f,low?.031f:.018f,low?.081f:.10f,low?Tone.HeartLeaf:Tone.Leaf);
                float spin=R(0,6.28f);
                int shoots=low?rng.Next(2,4):rng.Next(1,3);
                for(int i=0;i<shoots;i++)
                {
                    var direction=Azimuth(spin+i*2.4f);
                    float height=(low?R(.18f,.26f):kind==Species.Daisy?R(.27f,.40f):R(.24f,.33f))*scale;
                    var knee=foot+Vector3.up*height*.50f+direction*height*.10f;
                    var top=foot+Vector3.up*height+direction*height*R(.16f,.35f);
                    Stem(foot,knee,.0038f*scale,.0029f*scale);
                    Stem(knee,top,.0029f*scale,.0022f*scale);
                    if(!low)
                    {
                        var side=Vector3.Cross(Vector3.up,direction);
                        Blade(knee,knee+side*height*.21f+Vector3.up*height*.11f,direction,height*.036f,.008f*scale,.41f,Tone.Leaf);
                    }
                    var facing=(Vector3.up*(low?.48f:1f)+direction*(low?1f:R(.10f,.59f))).normalized;
                    float rad=(low?.040f:kind==Species.Daisy?.046f:.041f)*scale*R(.88f,1.10f);
                    Bloom(top,facing,rad,kind);
                }
            }

            void Fern()
            {
                float spin=R(0,6.28f);
                int fronds=rng.Next(4,6);
                for(int j=0;j<fronds;j++)
                {
                    var dir=Azimuth(spin+j*2.39996f+R(-.20f,.20f));
                    var side=Vector3.Cross(Vector3.up,dir);
                    float length=R(.19f,.31f)*scale,rise=R(.13f,.23f)*scale;
                    Vector3 Curve(float t)=>foot+dir*(length*t)+Vector3.up*(rise*(1.28f*Mathf.Sin(t*1.8f)-.38f*t*t));
                    var prev=foot;
                    for(int i=1;i<=7;i++)
                    {
                        float t=i/8f;
                        Vector3 joint=Curve(t);
                        Stem(prev,joint,.0025f*scale*(1-t*.75f),.0022f*scale*(1-t*.75f),Tone.Fern);
                        float reach=length*(.11f+.25f*Mathf.Sin(t*Mathf.PI))*(1-.62f*t);
                        foreach(int sign in Signs)
                        {
                            var tip=joint+(side*sign+dir*.45f)*reach+Vector3.up*reach*.24f;
                            Blade(joint,tip,dir,reach*.19f,reach*.13f,.37f,Tone.Fern);
                        }
                        prev=joint;
                    }
                    Blade(prev,Curve(1.06f),side,.011f*scale,.01f*scale,.35f,Tone.Fern);
                }
            }

            static readonly int[] Signs={-1,1};

            void Foxtail()
            {
                BasalLeaves(6,.135f,.010f,.17f,Tone.Leaf);
                int spikes=rng.Next(2,4);
                float spin=R(0,6.28f);
                for(int j=0;j<spikes;j++)
                {
                    var dir=Azimuth(spin+j*2.4f);
                    float height=scale*R(.31f,.44f);
                    var knee=foot+Vector3.up*(height*.56f)+dir*.024f*scale;
                    var neck=foot+Vector3.up*height+dir*(height*.26f);
                    Stem(foot,knee,.0036f*scale,.0024f*scale);
                    Stem(knee,neck,.0024f*scale,.0019f*scale);
                    var axis=(Vector3.up+dir*R(.39f,.93f)).normalized;
                    float length=R(.080f,.128f)*scale;
                    var tangent=Vector3.Cross(axis,dir).normalized;
                    var cross=Vector3.Cross(axis,tangent);
                    Stem(neck,neck+axis*length,.0048f*scale,.001f*scale,Tone.Spike);
                    for(int i=0;i<19;i++)
                    {
                        float t=i/19f;
                        var radial=tangent*Mathf.Cos(i*2.39996f)+cross*Mathf.Sin(i*2.39996f);
                        float reach=(.006f+.009f*Mathf.Sin(t*Mathf.PI))*scale;
                        var joint=neck+axis*(t*length);
                        var tip=joint+radial*reach+axis*(.024f*scale);
                        Blade(joint,tip,Vector3.Cross(axis,radial),.0057f*scale,.001f,.44f,Tone.Spike);
                    }
                }
            }

            public void AddPlant(Species species,Vector3 root)
            {
                foot=root; scale=R(.82f,1.20f);phase=R(0,1);
                switch(species)
                {
                    case Species.Fern: Fern(); break;
                    case Species.Foxtail: Foxtail(); break;
                    default: Flowers(species); break;
                }
            }

            public Mesh Bake(string name)
            {
                var mesh=new Mesh{name=name,indexFormat=points.Count>65535?IndexFormat.UInt32:IndexFormat.UInt16};
                mesh.SetVertices(points);mesh.SetNormals(normals);mesh.SetUVs(0,texcoords);mesh.SetColors(weights);
                mesh.SetTriangles(triangles,0);
                SamuraiCourtyardMeadowWind.ExpandGrassBounds(mesh);
                return mesh;
            }
        }

        struct Site
        {
            public Vector3 local,world;
            public Site(Vector3 p,Transform tr){local=p;world=tr.TransformPoint(p);}
        }

        static Vector2Int Cell(Vector3 p,float size) => new Vector2Int(Mathf.FloorToInt(p.x/size),Mathf.FloorToInt(p.z/size));

        static int Seed(string path)
        {
            unchecked
            {
                int result=23;
                foreach(char c in path) result=31*result+c;
                return result & int.MaxValue;
            }
        }

        static Species Choose(Random rng,bool shade)
        {
            float r=(float)rng.NextDouble();
            if(shade)
            {
                if(r<.38f)return Species.Fern;
                if(r<.74f)return Species.Violet;
                if(r<.89f)return Species.Daisy;
                return Species.Foxtail;
            }
            if(r<.29f)return Species.Daisy;
            if(r<.52f)return Species.Buttercup;
            if(r<.72f)return Species.Foxtail;
            if(r<.89f)return Species.Violet;
            return Species.Fern;
        }

        sealed class Spacing
        {
            const float Size=.4f;
            readonly Dictionary<Vector2Int,List<Vector3>> occupied=new Dictionary<Vector2Int,List<Vector3>>();
            public bool Reserve(Vector3 p,float gap)
            {
                var cell=Cell(p,Size);
                for(int z=-1;z<=1;z++)
                for(int x=-1;x<=1;x++)
                {
                    if(!occupied.TryGetValue(cell+new Vector2Int(x,z),out var neighbors))continue;
                    foreach(var q in neighbors)if((p-q).sqrMagnitude<gap*gap)return false;
                }
                if(!occupied.TryGetValue(cell,out var list))occupied[cell]=list=new List<Vector3>();
                list.Add(p);return true;
            }
        }

        static Mesh RaiseGrass(MeshFilter filter,List<Site> sites)
        {
            var mesh=UnityEngine.Object.Instantiate(filter.sharedMesh);
            mesh.name=filter.name+" - taller rooted grass";
            var positions=mesh.vertices;
            var normals=mesh.normals;
            foreach(var blade in SamuraiCourtyardMeadowWind.Islands(positions,mesh.triangles,false))
            {
                float floor=blade.Min(i=>positions[i].y);
                Vector3 baseSum=Vector3.zero;
                int roots=0;
                foreach(int i in blade)
                {
                    var p=positions[i];
                    if(p.y<=floor+.003f){baseSum+=p;roots++;}
                    p.y=floor+(p.y-floor)*BladeHeight;
                    positions[i]=p;
                    var n=normals[i];n.y/=BladeHeight;normals[i]=n.normalized;
                }
                sites.Add(new Site(baseSum/roots,filter.transform));
            }
            mesh.vertices=positions;mesh.normals=normals;mesh.RecalculateBounds();
            SamuraiCourtyardMeadowWind.ExpandGrassBounds(mesh);
            return mesh;
        }

        static Mesh PlantBeds(MeshFilter filter,List<Site> sites,Spacing spacing,Vector3[] trunks,int[] totals)
        {
            var random=new Random(Seed(AnimationUtility.CalculateTransformPath(filter.transform,null)));
            var plants=new Plants(random);
            bool lawn=filter.name.StartsWith("Short meadow grass",StringComparison.Ordinal);
            float cellSize=lawn?3.1f:1.7f;
            var cells=sites.ToLookup(p=>Cell(p.world,cellSize));
            int placed=0;
            foreach(var cell in cells.OrderBy(g=>g.Key.x).ThenBy(g=>g.Key.y))
            {
                // A tiny fringe of grass at a doorway is a poor location for a new flower bed.
                if(cell.Count()<(lawn?14:5))continue;
                if(lawn && random.NextDouble()>.76f)continue;
                var center=cell.ElementAt(random.Next(cell.Count())).world;
                bool shade=filter.name.Contains("garden bed") || trunks.Any(p=>
                    Mathf.Abs(center.y-p.y)<5f && new Vector2(center.x-p.x,center.z-p.z).sqrMagnitude<11f);
                var dominant=Choose(random,shade);
                var companion=Choose(random,shade);
                float radius=lawn?Range(random,.67f,1.30f):Range(random,.34f,.73f);
                int desired=lawn?random.Next(6,14):random.Next(3,8);
                var candidates=new List<Site>();
                for(int dz=-1;dz<=1;dz++)
                for(int dx=-1;dx<=1;dx++)
                {
                    foreach(var candidate in cells[cell.Key+new Vector2Int(dx,dz)])
                    {
                        var d=candidate.world-center;
                        if(Mathf.Abs(d.y)<.34f && d.x*d.x+d.z*d.z<radius*radius)candidates.Add(candidate);
                    }
                }
                int added=0;
                for(int i=0;i<candidates.Count && added<desired;i++)
                {
                    int next=random.Next(i,candidates.Count);
                    var site=candidates[next];candidates[next]=candidates[i];
                    var kind=random.NextDouble()<.80?dominant:companion;
                    float gap=kind==Species.Fern?.34f:kind==Species.Foxtail?.30f:.215f;
                    if(!spacing.Reserve(site.world,gap))continue;
                    plants.AddPlant(kind,site.local);totals[(int)kind]++;added++;placed++;
                }
            }
            return placed>0?plants.Bake(filter.name+" - wildflowers and fronds"):null;
        }

        [MenuItem("Katana/Level/Plant Mixed Courtyard Meadows")]
        public static string Install()
        {
            var scene=SceneManager.GetActiveScene();
            if(EditorApplication.isPlayingOrWillChangePlaymode || scene.path!=SamuraiBlenderAssemblyImport.ScenePath)
                throw new InvalidOperationException("Open the Blender courtyard in Edit mode.");
            var dressing=scene.GetRootGameObjects().Single(o=>o.name=="Courtyard dressing");
            var filters=dressing.GetComponentsInChildren<MeshFilter>().Where(f=>
                f.sharedMesh && f.sharedMesh.name.EndsWith(" - rooted blades",StringComparison.Ordinal)
                && f.TryGetComponent<MeshRenderer>(out var r) && r.enabled
                && r.sharedMaterials.Any(m=>m && m.name==GrassMaterial)).ToArray();
            if(filters.Length==0)return "No unplanted meadows.";
            if(AssetDatabase.LoadMainAssetAtPath(AssetPath))throw new InvalidOperationException("Mixed meadow asset already present.");

            var trunks=dressing.GetComponentsInChildren<Transform>().Where(t=>t.name.StartsWith("03 Trunk",StringComparison.Ordinal))
                .Select(t=>t.position).ToArray();
            var palette=MakePalette();
            var material=MakeMaterial(filters[0].GetComponent<MeshRenderer>().sharedMaterials.First(m=>m.name==GrassMaterial));
            var spacing=new Spacing();
            var totals=new int[5];
            var jobs=new List<(MeshFilter filter,Mesh grass,Mesh plants)>();
            foreach(var filter in filters.OrderBy(f=>f.name,StringComparer.Ordinal))
            {
                var sites=new List<Site>();
                var grass=RaiseGrass(filter,sites);
                var plants=PlantBeds(filter,sites,spacing,trunks,totals);
                jobs.Add((filter,grass,plants));
            }

            var groups=dressing.GetComponentsInChildren<SamuraiOcclusionGroup>();
            AssetDatabase.CreateAsset(material,AssetPath);
            AssetDatabase.AddObjectToAsset(palette,AssetPath);
            material.SetTexture("_BaseMap",palette);
            EditorUtility.SetDirty(material);
            var coveredByGrass=new Mesh{name="Flower visibility follows the grass patch",subMeshCount=1};
            coveredByGrass.SetTriangles(Array.Empty<int>(),0);
            AssetDatabase.AddObjectToAsset(coveredByGrass,AssetPath);
            foreach(var job in jobs)
            {
                AssetDatabase.AddObjectToAsset(job.grass,AssetPath);
                var original=job.filter.GetComponent<MeshRenderer>();
                Undo.RecordObject(job.filter,"Raise grass blades");
                job.filter.sharedMesh=job.grass;EditorUtility.SetDirty(job.filter);
                if(!job.plants)continue;
                AssetDatabase.AddObjectToAsset(job.plants,AssetPath);
                var flowers=new GameObject("Wildflowers, ferns and foxtails - 野花与草穗");
                flowers.layer=original.gameObject.layer;
                flowers.transform.SetParent(job.filter.transform,false);
                flowers.AddComponent<MeshFilter>().sharedMesh=job.plants;
                var r=flowers.AddComponent<MeshRenderer>();r.sharedMaterial=material;
                r.shadowCastingMode=original.shadowCastingMode;r.receiveShadows=original.receiveShadows;
                r.lightProbeUsage=original.lightProbeUsage;r.reflectionProbeUsage=original.reflectionProbeUsage;
                Undo.RegisterCreatedObjectUndo(flowers,"Plant mixed meadow");
                foreach(var group in groups.Where(g=>g.surfaces.Any(s=>s.renderer==original)))
                {
                    Undo.RecordObject(group,"Include wildflowers in meadow visibility");
                    // The original grass already tests this patch for camera occlusion.
                    // An empty probe keeps flower triangles out of the camera's intersection loop.
                    group.surfaces=group.surfaces.Append(new SamuraiOcclusionGroup.Surface(r,0,coveredByGrass)).ToArray();
                    EditorUtility.SetDirty(group);
                }
            }
            AssetDatabase.SaveAssets();EditorSceneManager.MarkSceneDirty(scene);
            if(!EditorSceneManager.SaveScene(scene))throw new InvalidOperationException("Could not save the courtyard.");
            return $"Saved {jobs.Count} taller grass patches. Daisies {totals[0]}, violets {totals[1]}, buttercups {totals[2]}, ferns {totals[3]}, foxtails {totals[4]}.";
        }
    }
}
