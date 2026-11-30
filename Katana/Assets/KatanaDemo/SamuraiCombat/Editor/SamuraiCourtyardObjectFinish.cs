using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object=UnityEngine.Object;
using Finish=OCDesign.Samurai.Editor.CourtyardCraftSurface.Finish;

namespace OCDesign.Samurai.Editor
{
    public static class SamuraiCourtyardObjectFinish
    {
        const string Folder="Assets/KatanaDemo/SamuraiCombat/Presentation/Comic/BlenderAssembly/";
        const string Asset=Folder+"CourtyardObjectFinish.asset";
        const string Change="Finish temple furnishings";
        static T Keep<T>(T obj) where T:Object {AssetDatabase.AddObjectToAsset(obj,Asset);return obj;}

        static Texture2D Import(string filename,bool color)
        {
            string path=Folder+filename;
            var importer=(TextureImporter)AssetImporter.GetAtPath(path);
            importer.sRGBTexture=color;
            importer.mipmapEnabled=true;
            importer.alphaIsTransparency=false;
            importer.npotScale=TextureImporterNPOTScale.None;
            importer.maxTextureSize=color?2048:1024;
            importer.wrapMode=color?TextureWrapMode.Clamp:TextureWrapMode.Repeat;
            importer.filterMode=FilterMode.Trilinear;
            importer.anisoLevel=4;
            importer.textureCompression=TextureImporterCompression.CompressedHQ;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static Color ColorOf(string hex)
        {
            if (!ColorUtility.TryParseHtmlString(hex,out var color)) throw new ArgumentException(hex);
            return color;
        }

        static string Tint(string part,Material src)
        {
            if (part=="B104_Surface" || part=="B105_Surface")
            {
                if(src.name=="Interior_Gold") return "chest bindings";
                if(src.name=="Interior_Red") return "lacquered chest lid";
                if(src.name.StartsWith("Interior_Timber")) return "chestnut boards";
            }
            if (part=="B106_Surface" && src.name=="Aged bronze") return "votive bronze";
            if ((part=="B111_Surface" || part=="B113_Surface" || part=="B116_Surface" || part=="B118_Surface") &&
                src.name=="Route_key_gold") return "door pull bronze";
            if (part.Contains("recessed lantern light")) return "lantern paper";
            return "";
        }
        static Material Profile(Material source,Texture pigment,Finish kind,string tint)
        {
            var m=new Material(source) {name=(tint.Length>0?tint:source.name)+" - "+kind};
            m.SetFloat("_CourtyardCraft",1);
            m.EnableKeyword("_COURTYARD_CRAFT");
            m.SetTexture("_CraftPigment",pigment);
            m.SetFloat("_CraftKind",(float)kind);
            m.SetFloat("_CraftStrength",kind==Finish.Cedar?1.26f:kind==Finish.Metal?1.07f:kind==Finish.Ceramic?.68f:1);
            m.SetFloat("_TempleSurface",0);
            void Palette(string sun,string shade) {m.SetColor("_BaseColor",ColorOf(sun));m.SetColor("_ShadowColor",ColorOf(shade));}
            switch(tint)
            {
                case "chest bindings":Palette("#72654e","#493e37");break;
                case "lacquered chest lid":Palette("#994d3d","#693d35");break;
                case "chestnut boards":Palette("#916746","#674c39");break;
                case "votive bronze":Palette("#bc9762","#94764e");break;
                case "door pull bronze":Palette("#b59159","#796047");break;
                case "lantern paper":Palette("#ffdfa2","#dfbd84");break;
            }
            return Keep(m);
        }

        static Material Illustrated(Shader shader, string name,Texture texture,bool picture)
        {
            var m=new Material(shader){name=name};
            m.SetTexture("_BaseMap",texture);
            m.SetFloat("_TextureStrength",1);
            m.SetColor("_BaseColor",picture?ColorOf("#efe4c9"):Color.white);
            m.SetColor("_ShadowColor",picture?ColorOf("#c9c7b3"):ColorOf("#bdc2c4"));
            m.SetFloat("_ShadowStrength",.78f);
            m.SetFloat("_PaperStrength",picture?.026f:.022f);
            m.SetFloat("_PaperScale",2f);
            m.SetFloat("_Threshold",.12f);
            m.SetFloat("_Feather",.081f);
            return Keep(m);
        }

        [MenuItem("Katana/Samurai/Environment/Finish temple furnishings")]
        public static void Apply() => Debug.Log(Install());

        static int FitObjects(Transform composition,MeshRenderer[] renderers,Material solid,Material print)
        {
            var fades=composition.GetComponentsInChildren<SamuraiOcclusionGroup>();
            var tiledRoof=AssetDatabase.LoadAllAssetsAtPath(Folder+"JapaneseTemple.asset").OfType<Material>().Single(m=>m.name=="Glazed tile");
            int count=0;
            void Attach(MeshRenderer host,int slot,string label,CourtyardFittingMesh fitting)
            {
                if(host.transform.Find(label))return;
                var mesh=Keep(fitting.Build(host.name+" - "+label));
                var child=new GameObject(label){layer=host.gameObject.layer};
                Undo.RegisterCreatedObjectUndo(child,Change);
                child.transform.SetParent(host.transform,false);
                child.AddComponent<MeshFilter>().sharedMesh=mesh;
                var renderer=child.AddComponent<MeshRenderer>();
                renderer.sharedMaterials=fitting.HasPicture?new[]{solid,print}:new[]{label=="柱廊筒瓦与瓦当"?tiledRoof:solid};
                renderer.shadowCastingMode=host.shadowCastingMode;
                renderer.receiveShadows=host.receiveShadows;
                renderer.lightProbeUsage=LightProbeUsage.Off;
                renderer.reflectionProbeUsage=ReflectionProbeUsage.Off;
                var group=fades.FirstOrDefault(g=>g.surfaces.Any(s=>s.renderer==host&&(s.materialIndex==slot||s.materialIndex<0)));
                if(!group) group=fades.FirstOrDefault(g=>g.transform==host.transform && g.surfaces.Any(s=>s.renderer==host));
                if(group)
                {
                    Undo.RecordObject(group,Change);
                    group.surfaces=group.surfaces.Append(new SamuraiOcclusionGroup.Surface(renderer,-1,mesh)).ToArray();
                    EditorUtility.SetDirty(group);
                    PrefabUtility.RecordPrefabInstancePropertyModifications(group);
                }
                count++;
            }
            new CourtyardFittings(renderers,Attach).Build();
            return count;
        }
        static void FitHallFloor(MeshRenderer[] renderers)
        {
            var hall=renderers.Single(r=>r.name=="B042_Surface");
            var slots=hall.sharedMaterials;
            if(slots[3].name=="Dressed hall floor")return;
            var floor=Keep(new Material(slots[3]){name="Dressed hall floor"});
            floor.SetFloat("_PavingStrength",.90f);
            floor.SetFloat("_PavingWobble",.003f);
            slots[3]=floor;
            Undo.RecordObject(hall,Change);
            hall.sharedMaterials=slots;
            PrefabUtility.RecordPrefabInstancePropertyModifications(hall);
        }

        public static string Install()
        {
            var scene=SceneManager.GetActiveScene();
            if(EditorApplication.isPlayingOrWillChangePlaymode || scene.name!="SamuraiCombatDemo_BlenderAssembly")
                throw new InvalidOperationException("Open the assembled courtyard in Edit mode.");
            var composition=scene.GetRootGameObjects().SelectMany(root=>root.GetComponentsInChildren<Transform>())
                .Single(t=>t.name=="00 Scene compositions - 场景组合");
            var renderers=composition.Cast<Transform>().Where(t=>!t.name.StartsWith("06 Terrain"))
                .SelectMany(t=>t.GetComponentsInChildren<MeshRenderer>()).Where(r=>r.enabled).ToArray();
            if (AssetDatabase.LoadMainAssetAtPath(Asset))
            {
                if (!renderers.Any(r=>r.name=="上殿松山三联画屏"))
                    throw new InvalidOperationException("The finish asset exists, but the scene has no fitted screen.");
                if(renderers.Count(r=>r.name=="柱廊筒瓦与瓦当")==4 &&
                    renderers.Count(r=>r.name.StartsWith("大殿纸障子内格"))==7) return "Temple furnishings already installed.";
                var styles=AssetDatabase.LoadAllAssetsAtPath(Asset).OfType<Material>().ToArray();
                var solid=styles.Single(m=>m.name=="Joinery and furnishings");
                var art=styles.Single(m=>m.name=="Pine ridge screen on paper");
                int changed=FitObjects(composition,renderers,solid,art);
                FitHallFloor(renderers);
                AssetDatabase.SaveAssets();
                EditorSceneManager.MarkSceneDirty(scene);
                if(!EditorSceneManager.SaveScene(scene))throw new InvalidOperationException("Could not save the finished courtyard.");
                SceneView.RepaintAll();
                return $"Updated {changed} fitted batches.";
            }
            var pigment=Import("CourtyardCraftPigment.png",false);
            var landscape=Import("RidgePineScreen.png",true);
            var shader=Shader.Find("OC Design/Comic Lighting/Surface");
            var palette=new Texture2D(CourtyardFittingMesh.Swatches.Length,1,TextureFormat.RGB24,false)
                {name="Furnishing swatches",filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Clamp};
            palette.SetPixels(CourtyardFittingMesh.Swatches.Select(ColorOf).ToArray());
            palette.Apply();
            var materials=new Dictionary<(Material,Finish,string),Material>();
            var streams=new Dictionary<(Mesh,Vector3,string),Mesh>();
            int surfaces=0, fittings=0;
            Undo.IncrementCurrentGroup();
            int undo=Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName(Change);
            AssetDatabase.CreateAsset(palette,Asset);
            try
            {
                var solid=Illustrated(shader,"Joinery and furnishings",palette,false);
                var print=Illustrated(shader,"Pine ridge screen on paper",landscape,true);
                foreach(var renderer in renderers)
                {
                    var filter=renderer.GetComponent<MeshFilter>();
                    if (!filter || !filter.sharedMesh || !filter.sharedMesh.HasVertexAttribute(VertexAttribute.Normal)) continue;
                    var mesh=filter.sharedMesh;var slots=renderer.sharedMaterials;
                    var kinds=new Finish[slots.Length];
                    for(int i=0;i<Math.Min(slots.Length,mesh.subMeshCount);i++)
                    {
                        if(mesh.GetIndexCount(i)==0) continue;
                        kinds[i]=CourtyardCraftSurface.Classify(slots[i],renderer.name);
                    }
                    if (kinds.All(k=>k==Finish.None)) continue;
                    if (renderer.additionalVertexStreams)
                        throw new InvalidOperationException(renderer.name+" already has a vertex stream.");
                    Vector3 s=renderer.transform.lossyScale;
                    s=new Vector3(Mathf.Max(.00001f,Mathf.Abs(s.x)),Mathf.Max(.00001f,Mathf.Abs(s.y)),Mathf.Max(.00001f,Mathf.Abs(s.z)));
                    var key=(mesh,s,string.Join(",",kinds.Select(k=>(int)k)));
                    if(!streams.TryGetValue(key,out var stream))
                        streams.Add(key,stream=Keep(CourtyardCraftSurface.Projection(mesh,s,kinds)));
                    for(int i=0;i<kinds.Length;i++)
                    {
                        if(kinds[i]==Finish.None) continue;
                        var id=(slots[i],kinds[i],Tint(renderer.name,slots[i]));
                        if(!materials.TryGetValue(id,out var mat))
                            materials.Add(id,mat=Profile(id.Item1,pigment,id.Item2,id.Item3));
                        slots[i]=mat;
                    }
                    Undo.RecordObject(renderer,Change);
                    renderer.additionalVertexStreams=stream;
                    renderer.sharedMaterials=slots;
                    PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
                    surfaces++;
                }
                fittings=FitObjects(composition,renderers,solid,print);
                FitHallFloor(renderers);
                AssetDatabase.SaveAssets();
                EditorSceneManager.MarkSceneDirty(scene);
                if(!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Could not save the finished courtyard.");
                Undo.CollapseUndoOperations(undo);
                SceneView.RepaintAll();
                return $"Saved {surfaces} finished surface renderers, {fittings} fitted parts, {materials.Count} material profiles.";
            }
            catch
            {
                Undo.RevertAllDownToGroup(undo);
                AssetDatabase.DeleteAsset(Asset);
                throw;
            }
        }
    }
}
