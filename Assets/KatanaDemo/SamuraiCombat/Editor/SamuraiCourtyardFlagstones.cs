using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace OCDesign.Samurai.Editor
{
    public static class SamuraiCourtyardFlagstones
    {
        const string Root = "Assets/KatanaDemo/SamuraiCombat/Presentation/Comic/Roads";
        const string MaterialPath = Root + "/Materials/CourtyardFlagstones.mat";
        const string MeshPath = Root + "/Meshes/CourtyardFlagstones.asset";

        static bool Stone(Material m) => m && (m.name.IndexOf("stone",StringComparison.OrdinalIgnoreCase)>=0
            || m.name.IndexOf("slate",StringComparison.OrdinalIgnoreCase)>=0 || m.name=="Basalt");

        static Bounds WorldBounds(Transform t, Bounds local)
        {
            var result=new Bounds(t.TransformPoint(local.center),Vector3.zero);
            for(int i=0;i<8;i++)
            {
                Vector3 sign=new Vector3((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1);
                result.Encapsulate(t.TransformPoint(local.center+Vector3.Scale(sign,local.extents)));
            }
            return result;
        }

        // These markers are the editable architectural parts. Their visible equivalents
        // are baked together with roofs, walls and other unrelated materials.
        static bool IsMarker(string name) => name.Contains("ApproachStep") || name.Contains("PorchStep")
            || name.Contains("PorchLanding") || name.Contains("VestibuleFloor_Slate") || name.Contains("Abutment_")
            || name.Contains("Gallery_01_Floor_Stone") || name=="Lower south entrance graded stone threshold";

        static bool WithinXZ(Vector3 p,Bounds b) => p.x>=b.min.x-.035f && p.x<=b.max.x+.035f
            && p.z>=b.min.z-.035f && p.z<=b.max.z+.035f;

        sealed class Job
        {
            internal MeshFilter filter;
            internal Mesh mesh;
            internal Mesh original;
            internal bool collision;
            internal Material[] materials;
            internal readonly Dictionary<int,int> addedSlots=new Dictionary<int,int>();
        }

        struct Top
        {
            readonly Vector3 a,b,c;
            readonly float inv;
            public Top(Vector3 a,Vector3 b,Vector3 c)
            {
                this.a=a;this.b=b;this.c=c;
                inv=1f/((b.z-c.z)*(a.x-c.x)+(c.x-b.x)*(a.z-c.z));
            }
            public bool Covers(Vector3 p)
            {
                float u=((b.z-c.z)*(p.x-c.x)+(c.x-b.x)*(p.z-c.z))*inv;
                float v=((c.z-a.z)*(p.x-c.x)+(a.x-c.x)*(p.z-c.z))*inv;
                if(u<-.0002f || v<-.0002f || u+v>1.0002f)return false;
                float height=u*a.y+v*b.y+(1-u-v)*c.y;
                return p.y<height+.15f && p.y>height-.55f;
            }
        }

        static Mesh MainWalk(MeshFilter filter,float doorZ)
        {
            var mesh=Object.Instantiate(filter.sharedMesh);
            var verts=mesh.vertices;
            float end=verts.Max(p=>filter.transform.TransformPoint(p).z);
            // Only the last cross-section of the central spur moves to the hall threshold.
            for(int i=0;i<verts.Length;i++)
            {
                var p=filter.transform.TransformPoint(verts[i]);
                if(Mathf.Abs(p.z-end)>.008f || Mathf.Abs(p.x-13f)>1.02f)continue;
                p.z=doorZ;verts[i]=filter.transform.InverseTransformPoint(p);
            }
            mesh.vertices=verts;mesh.RecalculateBounds();
            return mesh;
        }

        static Mesh GardenWalk(MeshFilter filter,MeshCollider mountain,Bounds porch,bool east)
        {
            var old=filter.sharedMesh;
            Vector3 start=filter.transform.TransformPoint(old.vertices[1]);
            float width=east?1f:1.5f;
            Vector3 end=east?new Vector3(porch.min.x+.015f,porch.max.y-.069f,porch.center.z)
                            :new Vector3(porch.center.x,porch.max.y-.085f,porch.max.z-.015f);
            Vector3 turn=east?new Vector3(start.x,0,end.z):new Vector3(end.x,0,start.z);
            var route=new List<Vector3>{start};
            void Leg(Vector3 a,Vector3 b)
            {
                float length=Vector2.Distance(new Vector2(a.x,a.z),new Vector2(b.x,b.z));
                int pieces=Mathf.Max(1,Mathf.FloorToInt(length/(width*.5f+.16f)));
                for(int i=1;i<=pieces;i++)route.Add(Vector3.Lerp(a,b,i/(float)pieces));
            }
            Leg(start,turn);Leg(turn,end);
            float Support(Vector3 p)
            {
                if(!mountain.Raycast(new Ray(p+Vector3.up*(15-p.y),Vector3.down),out var hit,36))
                    throw new InvalidOperationException("Missing ground beneath " + filter.transform.parent.name);
                return hit.point.y;
            }
            for(int i=1;i<route.Count-1;i++)
            {
                var p=route[i];
                var incoming=p-route[i-1];incoming.y=0;incoming.Normalize();
                var outgoing=route[i+1]-p;outgoing.y=0;outgoing.Normalize();
                var normal=Vector3.Cross(Vector3.up,incoming+outgoing).normalized;
                var edge=normal*(width*.5f/Mathf.Max(.707f,Vector3.Dot(normal,Vector3.Cross(Vector3.up,incoming))));
                float y=Mathf.Max(Support(p),Mathf.Max(Support(p-edge),Support(p+edge)))+.073f;
                float dist=Vector2.Distance(new Vector2(p.x,p.z),new Vector2(end.x,end.z));
                if(dist<2.2f)y=Mathf.Max(y,end.y-dist*.24f);
                p.y=y;route[i]=p;
            }
            var local=route.Select(p=>filter.transform.InverseTransformPoint(p)).ToArray();
            float bottom=Mathf.Min(old.bounds.min.y,local.Min(p=>p.y)-.16f);
            return CourtyardRoadMeshBuilder.Ribbon(filter.transform.parent.name,local,width,bottom);
        }

        static Mesh GateLanding(MeshFilter filter,float stairFront)
        {
            var old=filter.sharedMesh;
            var v=old.vertices;
            var a=filter.transform.TransformPoint(v[1]);
            var b=filter.transform.TransformPoint(v[v.Length-5]);
            // A level rectangular turning space links the main entrance to the first descending tread.
            float z=stairFront-.5f;
            var start=new Vector3(a.x,b.y,z);
            var end=new Vector3(b.x+.5f,b.y,z);
            return CourtyardRoadMeshBuilder.Ribbon("East gate turning space",
                new[]{filter.transform.InverseTransformPoint(start),filter.transform.InverseTransformPoint(end)},1f,old.bounds.min.y);
        }

        static Job Surface(MeshFilter filter,Mesh mesh,Material flags,Bounds[] markers,bool road,bool stair,
                           bool collision,List<Top> clearPlanting)
        {
            var rr=filter.GetComponent<MeshRenderer>();
            var mats=rr.sharedMaterials.ToList();
            var world=mesh.vertices.Select(filter.transform.TransformPoint).ToArray();
            var job=new Job{filter=filter,mesh=mesh,original=filter.sharedMesh,collision=collision};
            int slots=mesh.subMeshCount;
            for(int slot=0;slot<slots && slot<mats.Count;slot++)
            {
                // The sandstone tread and dark cheek stones of the main staircase occupy separate slots.
                if((!road && !stair && !Stone(mats[slot])) || (filter.name=="B014_Surface" && slot!=0))continue;
                var ids=mesh.GetTriangles(slot);var keep=new List<int>();var selected=new List<int>();
                for(int i=0;i<ids.Length;i+=3)
                {
                    Vector3 a=world[ids[i]],b=world[ids[i+1]],c=world[ids[i+2]];
                    var normal=Vector3.Cross(b-a,c-a).normalized;
                    var mid=(a+b+c)/3f;
                    bool mark=normal.y>.53f && (road || stair || markers.Any(bb=>WithinXZ(mid,bb) &&
                        (Mathf.Abs(mid.y-bb.max.y)<.055f ||
                         (normal.y<.995f && WithinXZ(a,bb) && WithinXZ(b,bb) && WithinXZ(c,bb) &&
                          Mathf.Abs(Mathf.Max(a.y,Mathf.Max(b.y,c.y))-bb.max.y)<.04f))));
                    var target=mark?selected:keep;
                    target.Add(ids[i]);target.Add(ids[i+1]);target.Add(ids[i+2]);
                    if(mark && clearPlanting!=null && (filter.name!="B108_Surface" || mid.z>8))
                        clearPlanting.Add(new Top(a,b,c));
                }
                if(selected.Count==0)continue;
                if(mesh==job.original){mesh=Object.Instantiate(mesh);job.mesh=mesh;}
                int added=mesh.subMeshCount;
                mesh.subMeshCount=added+1;mesh.SetTriangles(keep,slot,false);mesh.SetTriangles(selected,added,false);
                job.addedSlots.Add(slot,added);mats.Add(flags);
            }
            if(job.addedSlots.Count==0)return null;
            mesh.name=filter.transform.parent.name+" - cut stone "+filter.name;
            job.materials=mats.ToArray();return job;
        }

        static Mesh ClearNewPaving(MeshFilter filter,List<Top> tops)
        {
            var src=filter.sharedMesh;var vertices=src.vertices;
            bool InRoad(Vector3 local)
            {
                var p=filter.transform.TransformPoint(local);
                if(p.x<10 || p.x>30 || p.z< -21 || p.z>12 || p.y>-.2f)return false;
                return tops.Any(t=>t.Covers(p));
            }
            var removed=new bool[vertices.Length];
            if(filter.name.StartsWith("Wildflowers,",StringComparison.Ordinal))
            {
                // Plant vertices are emitted together with a single wind phase per plant.
                var colors=src.colors32;
                int first=0;
                for(int i=1;i<=vertices.Length;i++)
                {
                    if(i<vertices.Length && colors[i].b==colors[first].b &&
                       (vertices[i]-vertices[first]).sqrMagnitude<.9f)continue;
                    if(InRoad(vertices[first]))for(int k=first;k<i;k++)removed[k]=true;
                    first=i;
                }
            }
            else
            {
                foreach(var blade in SamuraiCourtyardMeadowWind.Islands(vertices,src.triangles,false))
                {
                    int root=blade[0];
                    foreach(int i in blade)if(vertices[i].y<vertices[root].y)root=i;
                    if(InRoad(vertices[root]))foreach(int i in blade)removed[i]=true;
                }
            }
            if(!removed.Contains(true))return null;
            var trimmed=Object.Instantiate(src);
            trimmed.name=src.name+" - clear of straightened paths";
            for(int s=0;s<src.subMeshCount;s++)
            {
                var ids=src.GetTriangles(s);var kept=new List<int>(ids.Length);
                for(int i=0;i<ids.Length;i+=3)
                {
                    if(removed[ids[i]])continue;
                    kept.Add(ids[i]);kept.Add(ids[i+1]);kept.Add(ids[i+2]);
                }
                trimmed.SetTriangles(kept,s,false);
            }
            return trimmed;
        }

        [MenuItem("Katana/Level/Finish Courtyard Flagstone Paths")]
        public static string Install()
        {
            var scene=SceneManager.GetActiveScene();
            if(scene.path!=SamuraiBlenderAssemblyImport.ScenePath || EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Open the Blender courtyard in Edit mode.");
            var root=scene.GetRootGameObjects().Single(x=>x.name=="Courtyard dressing");
            var objects=root.GetComponentsInChildren<Transform>();
            var main=objects.Single(t=>t.name=="B108_Surface").GetComponent<MeshFilter>();
            if(main.GetComponent<MeshRenderer>().sharedMaterials.Any(m=>m && AssetDatabase.GetAssetPath(m)==MaterialPath))
                return "Courtyard flagstones already installed.";
            if(AssetDatabase.LoadMainAssetAtPath(MaterialPath) || AssetDatabase.LoadMainAssetAtPath(MeshPath))
                throw new InvalidOperationException("Flagstone assets exist without their scene bindings.");

            var texturePath=Root+"/Materials/CourtyardFlagstones.png";
            var importer=(TextureImporter)AssetImporter.GetAtPath(texturePath);
            importer.sRGBTexture=true;importer.mipmapEnabled=true;
            importer.wrapMode=TextureWrapMode.Repeat;importer.filterMode=FilterMode.Trilinear;
            importer.anisoLevel=8;importer.textureCompression=TextureImporterCompression.CompressedHQ;
            importer.SaveAndReimport();
            var material=new Material(main.GetComponent<MeshRenderer>().sharedMaterial){name="Courtyard flagstones"};
            material.SetTexture("_BaseMap",AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath));
            material.SetTextureScale("_BaseMap",Vector2.one/4.8f);
            material.SetTextureOffset("_BaseMap",new Vector2(.055f,.12f));
            material.SetColor("_BaseColor",new Color(.98f,.97f,.95f));
            material.SetColor("_ShadowColor",new Color(.55f,.63f,.67f));
            material.SetFloat("_TextureStrength",1);material.SetFloat("_PavingStrength",0);
            material.SetFloat("_TempleSurface",0);material.SetFloat("_PaperStrength",.018f);
            material.SetFloat("_CourtyardFlagstones",1);material.EnableKeyword("_COURTYARD_FLAGSTONES");

            Bounds MarkerBounds(Transform t)
            {
                if(t.TryGetComponent<MeshFilter>(out var f))return WorldBounds(t,f.sharedMesh.bounds);
                return t.GetComponent<Collider>().bounds;
            }
            var allMarkers=objects.Where(t=>IsMarker(t.name) && (t.GetComponent<MeshFilter>()||t.GetComponent<Collider>())).ToArray();
            var markers=allMarkers.Select(MarkerBounds).ToArray();
            Bounds Marker(string token)=>MarkerBounds(allMarkers.Single(t=>t.name.Contains(token)));
            var eastPorch=Marker("Residence_26_PorchStepLower");
            var teaSteps=Marker("Pavilion_18_ApproachStepLower");
            float doorZ=objects.Single(t=>t.name=="Surface - Hall_02_Floor_Timber").GetComponent<Collider>().bounds.min.z;
            var mountain=objects.Single(t=>t.name=="Surface - Lower_Sanctuary_Crag").GetComponent<MeshCollider>();
            var treads=objects.Single(t=>t.name.StartsWith("Surface - Eastern_garden_descending_steps",StringComparison.Ordinal)).GetComponent<MeshFilter>();
            float stairFront=WorldBounds(treads.transform,treads.sharedMesh.bounds).min.z;
            var renderers=root.GetComponentsInChildren<MeshRenderer>().Where(r=>r.enabled&&!r.forceRenderingOff).ToArray();
            var jobs=new List<Job>();var top=new List<Top>();
            foreach(var r in renderers)
            {
                if(!r.TryGetComponent<MeshFilter>(out var f) || !f.sharedMesh)continue;
                bool ribbon=r.name.StartsWith("Continuous stone surface",StringComparison.Ordinal);
                bool road=f==main || ribbon || r.name.StartsWith("Bridge gate stone sill",StringComparison.Ordinal);
                bool stair=r.name=="B014_Surface" || f==treads;
                if(!road && !stair && (!r.sharedMaterials.Any(Stone) || !markers.Any(b=>b.Intersects(r.bounds))))continue;
                if(!f.sharedMesh.isReadable)continue;
                var mesh=f.sharedMesh;
                if(f==main)mesh=MainWalk(f,doorZ+.004f);
                if(ribbon)
                {
                    string parent=f.transform.parent.name;
                    if(parent.StartsWith("Eastern residence walk",StringComparison.Ordinal))mesh=GardenWalk(f,mountain,eastPorch,true);
                    else if(parent.StartsWith("Entry maple garden walk",StringComparison.Ordinal))mesh=GardenWalk(f,mountain,teaSteps,false);
                    else if(parent.StartsWith("Eastern gate landing",StringComparison.Ordinal))mesh=GateLanding(f,stairFront);
                }
                var job=Surface(f,mesh,material,markers,road,stair,ribbon,(f==main||ribbon)?top:null);
                if(job!=null)jobs.Add(job);
            }
            if(jobs.Count(j=>j.collision)!=3 || !jobs.Any(j=>j.filter==main))
                throw new InvalidOperationException("Expected the live courtyard network and three exterior paths.");

            var plantEdits=new List<(MeshFilter filter,Mesh mesh)>();
            foreach(var r in renderers.Where(q=>q.bounds.max.x>=10 && q.bounds.min.x<=30 && q.bounds.min.y<0 &&
                (q.name.StartsWith("Wildflowers,",StringComparison.Ordinal) ||
                 q.sharedMaterials.Any(m=>m && m.name=="01 Moss and fern - breeze"))))
            {
                var f=r.GetComponent<MeshFilter>();var trimmed=ClearNewPaving(f,top);
                if(trimmed)plantEdits.Add((f,trimmed));
            }

            AssetDatabase.CreateAsset(material,MaterialPath);
            AssetDatabase.CreateAsset(jobs[0].mesh,MeshPath);
            foreach(var job in jobs.Skip(1))AssetDatabase.AddObjectToAsset(job.mesh,MeshPath);
            foreach(var edit in plantEdits)AssetDatabase.AddObjectToAsset(edit.mesh,MeshPath);
            var groups=objects.SelectMany(t=>t.GetComponents<SamuraiOcclusionGroup>()).ToArray();
            foreach(var job in jobs)
            {
                var r=job.filter.GetComponent<MeshRenderer>();
                foreach(var group in groups.Where(g=>g.surfaces.Any(s=>s.renderer==r && job.addedSlots.ContainsKey(s.materialIndex))))
                {
                    var extra=new List<SamuraiOcclusionGroup.Surface>();
                    Undo.RecordObject(group,"Bind flagstone visibility");
                    for(int i=0;i<group.surfaces.Length;i++)
                    {
                        var s=group.surfaces[i];
                        if(s.renderer!=r || !job.addedSlots.TryGetValue(s.materialIndex,out int newSlot))continue;
                        if(!s.probeMesh)s.probeMesh=job.original;
                        group.surfaces[i]=s;
                        extra.Add(new SamuraiOcclusionGroup.Surface(r,newSlot,job.mesh));
                    }
                    group.surfaces=group.surfaces.Concat(extra).ToArray();EditorUtility.SetDirty(group);
                }
                Undo.RecordObjects(new Object[]{job.filter,r},"Finish courtyard stone");
                job.filter.sharedMesh=job.mesh;r.sharedMaterials=job.materials;
                if(job.collision)
                {
                    var c=job.filter.GetComponent<MeshCollider>();
                    Undo.RecordObject(c,"Align garden path collision");
                    c.sharedMesh=job.mesh;EditorUtility.SetDirty(c);
                }
                EditorUtility.SetDirty(r);EditorUtility.SetDirty(job.filter);
            }
            foreach(var edit in plantEdits)
            {
                Undo.RecordObject(edit.filter,"Edge grass around new paving");
                edit.filter.sharedMesh=edit.mesh;EditorUtility.SetDirty(edit.filter);
            }
            AssetDatabase.SaveAssets();Physics.SyncTransforms();
            EditorSceneManager.MarkSceneDirty(scene);
            if(!EditorSceneManager.SaveScene(scene))throw new InvalidOperationException("Could not save courtyard.");
            return "Saved flagstones on "+string.Join(", ",jobs.Select(j=>j.filter.name))+
                   ". Vegetation patches edged: "+plantEdits.Count;
        }
    }
}
