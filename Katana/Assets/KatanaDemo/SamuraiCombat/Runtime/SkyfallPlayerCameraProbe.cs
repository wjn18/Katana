#if UNITY_EDITOR
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using OCDesign.Samurai;
using Object=UnityEngine.Object;

[InitializeOnLoad,DefaultExecutionOrder(1800)]
public sealed class SkyfallPlayerCameraProbe : MonoBehaviour
{
    const string Flag="OC.SkyfallPlayerCameraProbe", Arena="Assets/KatanaDemo/Tests/Enemy1.unity", Court="Assets/KatanaDemo/SamuraiCombat/Scenes/SamuraiCombatDemo_BlenderAssembly.unity";
    const string Elite="Assets/KatanaDemo/Characters/Elite1/Prefabs/Elite1_Tripo.prefab";
    static string Folder=>Path.GetFullPath(Path.Combine(Application.dataPath,"../../work/tmp/skyfall-player-camera-20261126"));
    static SkyfallPlayerCameraProbe(){EditorApplication.playModeStateChanged+=Change;}
    public static void Begin(string version){
        SessionState.SetString(Flag+"original",AssetDatabase.GetAssetPath(EditorSceneManager.playModeStartScene));
        SessionState.SetInt(Flag+"stage",0);SessionState.SetBool(Flag+"next",false);SessionState.SetString(Flag,version);
        EditorSceneManager.playModeStartScene=AssetDatabase.LoadAssetAtPath<SceneAsset>(Arena);EditorApplication.EnterPlaymode();
    }
    static void Change(PlayModeStateChange state){
        string v=SessionState.GetString(Flag,"");if(v=="")return;
        if(state==PlayModeStateChange.EnteredPlayMode) EditorApplication.delayCall+=()=>{var o=new GameObject("Skyfall camera check");DontDestroyOnLoad(o);var t=o.AddComponent<SkyfallPlayerCameraProbe>();t.Init(v);};
        if(state==PlayModeStateChange.EnteredEditMode){
            if(SessionState.GetBool(Flag+"next",false)){
                SessionState.SetBool(Flag+"next",false);SessionState.SetInt(Flag+"stage",1);
                EditorSceneManager.playModeStartScene=AssetDatabase.LoadAssetAtPath<SceneAsset>(Court);
                EditorApplication.delayCall+=EditorApplication.EnterPlaymode;return;
            }
            var original=SessionState.GetString(Flag+"original","");EditorSceneManager.playModeStartScene=string.IsNullOrEmpty(original)?null:AssetDatabase.LoadAssetAtPath<SceneAsset>(original);
            File.WriteAllText(Path.Combine(Folder,v+"-end.txt"),SceneManager.GetActiveScene().path+" dirty="+SceneManager.GetActiveScene().isDirty);SessionState.EraseString(Flag);
        }
    }
    static void Require(bool v,string s){if(!v)throw new Exception(s);}
    string version,location;bool loading,live,started,rolled,finished,opened;int stage,frame,oldRate;bool oldBackground;
    Camera cam;SamuraiOrbitCamera orbit; SamuraiCombatCameraFeedback feedback; SamuraiTargetLock targetLock;
    SamuraiCombatant foe,hero;SamuraiTrainingEnemy ai;SamuraiActionDefinition attack;
    Vector3 origin,forward;float sceneDistance,peak;List<string> rows=new List<string>();
    Texture2D pixels;RenderTexture rt;string output;
    void Init(string v){
        version=v;stage=SessionState.GetInt(Flag+"stage",0);oldRate=Time.captureFramerate;oldBackground=Application.runInBackground;Time.captureFramerate=30;Application.runInBackground=true;
        Open();
    }
    void Open(){
        loading=true;live=opened=false;location=stage==0?"arena":"court";string path=stage==0?Arena:Court;
        if(SceneManager.GetActiveScene().path!=path)EditorSceneManager.LoadSceneInPlayMode(path,new LoadSceneParameters(LoadSceneMode.Single));
    }
    void Setup(){
        var scene=SceneManager.GetActiveScene();if(scene.path!=(stage==0?Arena:Court)||scene.rootCount==0)return;
        if(stage==0){var menu=FindFirstObjectByType<SamuraiEnemyTestArena>();if(menu)menu.BeginFight(AssetDatabase.LoadAssetAtPath<GameObject>(Elite).GetComponent<SamuraiTrainingEnemy>());}
        orbit=scene.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<SamuraiOrbitCamera>(true)).Single(c=>c.enabled);
        cam=orbit.GetComponent<Camera>();hero=orbit.target.GetComponent<SamuraiCombatant>();
        foe=scene.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<EliteSkyfallEffects>(true)).Single().GetComponent<SamuraiCombatant>();
        foreach(var a in FindObjectsByType<SamuraiCombatant>(FindObjectsSortMode.None))if(a!=foe&&a!=hero)a.gameObject.SetActive(false);
        ai=foe.GetComponent<SamuraiTrainingEnemy>();hero.GetComponent<SamuraiPlayerInput>().enabled=false;ai.enabled=false;
        if(!foe.gameObject.activeSelf)foe.gameObject.SetActive(true);
        attack=ai.normalAttackActions.Single(a=>a.stateName=="Skyfall");
        ai.Configure(foe,hero,null);ai.waitForPlayerCapture=false;
        targetLock=hero.GetComponent<SamuraiTargetLock>();targetLock.Configure(hero,cam.transform);
        feedback=cam.GetComponent<SamuraiCombatCameraFeedback>();
        forward=stage==0?Vector3.back:Vector3.forward;
        origin=Floor(stage==0?hero.transform.position-forward*6.2f:foe.transform.position+new Vector3(4.3f,0,-4.2f));
        sceneDistance=orbit.distance;
        if(version!="before"){
            foreach(int hz in new[]{15,30,60,120}) foreach(string kind in new[]{"still","roll"})
                Simulate(hz,kind,kind=="still"?1704:956);
            foreach(string kind in new[]{"cancelLock","free","heavy","close","rise","interrupt","relock"})Simulate(60,kind,1539);
            foreach(int hz in new[]{15,60,120})foreach(string kind in new[]{"near","block"})Simulate(hz,kind,1539);
        }
        orbit.distance=sceneDistance;cam.aspect=16f/9f;ResetPair(6.2f,true);
        frame=0;peak=0;rolled=started=false;output=Path.Combine(Folder,version+"-"+location);Directory.CreateDirectory(output);
        rt=new RenderTexture(704,396,24);pixels=new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false);
        rows.Clear();rows.Add(Header);live=true;loading=false;opened=true;
    }
    const string Header="frame,t,phase,lift,px,py,pz,ex,ey,ez,cx,cy,cz,pitch,solvedPitch,fov,footX,footY,hatX,hatY,bossFaceX,bossFaceY,jetY,lock,hp,state";
    static Vector3 Floor(Vector3 p){
        var points=Physics.RaycastAll(p+Vector3.up*2.6f,Vector3.down,5.5f).Where(h=>h.normal.y>.7f&&!h.collider.GetComponentInParent<SamuraiCombatant>()).OrderBy(h=>Mathf.Abs(h.point.y-p.y));
        return points.First().point+Vector3.up*.015f;
    }
    static void Place(SamuraiCombatant a,Vector3 p,Quaternion q){a.Motor.enabled=false;a.transform.SetPositionAndRotation(p,q);a.Motor.enabled=true;a.Movement.CaptureSpawn();a.ResetCombat();a.Animator.Rebind();a.Animator.cullingMode=AnimatorCullingMode.AlwaysAnimate;a.Animator.Update(0);Physics.SyncTransforms();}
    void ResetPair(float separation,bool acquire){
        Place(foe,origin,Quaternion.LookRotation(forward));Place(hero,Floor(origin+forward*separation),Quaternion.LookRotation(-forward));
        targetLock.Configure(hero,cam.transform);orbit.Configure(hero.transform,hero.GetComponent<SamuraiPlayerInput>(),targetLock);
        if(acquire){targetLock.ToggleLock();Require(targetLock.CurrentTarget==foe,location+" lock failed "+origin+" "+hero.transform.position);}
        for(int i=0;i<60;i++){orbit.TickCamera(1f/60);feedback?.SampleNow(1f/60,1f/60);}
    }
    void StartAttack(SamuraiActionDefinition move,int seed){UnityEngine.Random.InitState(seed);Require(foe.Actions.TryStartAttack(move,-1,(hero.transform.position-foe.transform.position).normalized),"start "+location);}
    SamuraiInputFrame PlayerFrame(string kind,bool release){
        var inp=new SamuraiInputFrame{facingWorld=-forward};
        if(kind=="roll"&&foe.IsAttacking){if(foe.StateNormalizedTime>.13f&&!rolled)inp.moveWorld=Vector3.right*.7f;
            if(release&&!rolled){inp.moveWorld=Vector3.right;inp.dodgePressed=true;rolled=true;}}
        return inp;
    }
    void Simulate(int hz,string kind,int seed){
        GameObject wall=null;
        try{
            float dt=1f/hz;bool lockCase=kind!="free";orbit.distance=sceneDistance;
            if(kind=="near")orbit.distance=3.2f;
            ResetPair(kind=="near"||kind=="close"?3.8f:6.2f,lockCase);
            if(kind=="block"){
                wall=GameObject.CreatePrimitive(PrimitiveType.Cube);wall.name="QA camera wall";wall.transform.position=hero.transform.position+forward*3.65f+Vector3.up*2;
                wall.transform.localScale=new Vector3(12,8,.3f);Physics.SyncTransforms();for(int i=0;i<hz;i++)orbit.TickCamera(dt);
            }
            var lines=new List<string>{Header,Row(-1,-dt)};rolled=false;bool aux=false;float top=0;
            StartAttack(kind=="heavy"?foe.Profile.heavy:attack,seed);
            for(int i=0;i<6*hz;i++){
                foe.AdvanceHitStop(dt);hero.AdvanceHitStop(dt);
                float y=foe.transform.position.y-origin.y;top=Mathf.Max(top,y);
                if(!aux&&foe.IsAttacking&&foe.StateNormalizedTime>=.21f){
                    if(kind=="cancelLock"||kind=="relock")targetLock.ClearLock();
                    if(kind=="interrupt")foe.ReceiveDeflect(.5f);
                    if(kind=="rise"){hero.Motor.enabled=false;hero.transform.position+=Vector3.up*.5f;hero.Motor.enabled=true;}
                    aux=true;
                }
                if(kind=="relock"&&aux&&!targetLock.IsLocked&&foe.StateNormalizedTime>=.25f)targetLock.ToggleLock();
                hero.Tick(PlayerFrame(kind,top>3.35f&&y<top-.055f),dt);foe.Tick(foe.IsAttacking?ai.BuildFrame(dt):default,dt);
                hero.Animator.Update(dt);foe.Animator.Update(dt);foe.ApplyAnimationRootMotion(foe.Animator);Physics.SyncTransforms();foe.EvaluateWeaponContacts();
                targetLock.TickLock(dt);orbit.TickCamera(dt);feedback?.SampleNow(dt,dt);
                lines.Add(Row(i,i*dt));if(!foe.IsAttacking&&i>hz*4)break;
            }
            File.WriteAllLines(Path.Combine(Folder,version+"-"+location+"-"+kind+"-"+hz+".csv"),lines);
        }finally{if(wall)Object.DestroyImmediate(wall);}
    }
    void Update(){
        if(finished||string.IsNullOrEmpty(version))return;
        try{
            if(loading){Setup();return;}if(!live)return;
            if(frame==15&&!started){StartAttack(attack,956);started=true;}
            float h=foe.transform.position.y-origin.y;peak=Mathf.Max(peak,h);
            hero.Tick(PlayerFrame("roll",peak>3.35f&&h<peak-.055f),Time.deltaTime);
            foe.Tick(foe.IsAttacking?ai.BuildFrame(Time.deltaTime):default,Time.deltaTime);
        }catch(Exception e){End(e);}
    }
    string Row(int i,float t){
        Vector3 p=hero.transform.position,e=foe.transform.position,c=orbit.UnshakenPosition;
        Vector3 ft=cam.WorldToViewportPoint(hero.transform.position);
        var head=hero.Animator.GetBoneTransform(HumanBodyBones.Head);
        Vector3 hat=cam.WorldToViewportPoint(head.position+Vector3.up*.20f);
        var bossHead=foe.Animator.GetBoneTransform(HumanBodyBones.Head);
        Vector3 face=cam.WorldToViewportPoint(bossHead.position);
        var j=foe.GetComponentsInChildren<MeshRenderer>(true).First(r=>r.name=="Exhaust");float jet=cam.WorldToViewportPoint(j.transform.position).y;
        object[] cols={i,t,foe.IsAttacking?foe.StateNormalizedTime:-1f,orbit.FlightViewLift,p.x,p.y,p.z,e.x,e.y,e.z,c.x,c.y,c.z,Mathf.DeltaAngle(0,cam.transform.eulerAngles.x),Mathf.DeltaAngle(0,orbit.UnshakenRotation.eulerAngles.x),cam.fieldOfView,ft.x,ft.y,hat.x,hat.y,face.x,face.y,jet,targetLock.CurrentTarget==foe?1:0,hero.Health,hero.Actions.StateName};
        return string.Join(",",cols.Select(v=>v is float f?f.ToString("F5",CultureInfo.InvariantCulture):v.ToString()));
    }
    void LateUpdate(){
        if(!live||finished||!opened)return;
        try{
            rows.Add(Row(frame,frame/30f));var prev=cam.targetTexture;var active=RenderTexture.active;
            try{cam.targetTexture=rt;cam.Render();RenderTexture.active=rt;pixels.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);pixels.Apply(false);
                File.WriteAllBytes(Path.Combine(output,frame.ToString("D3")+".jpg"),pixels.EncodeToJPG(91));}
            finally{cam.targetTexture=prev;RenderTexture.active=active;}
            if(++frame<132)return;
            live=false;opened=false;rt.Release();Destroy(rt);Destroy(pixels);File.WriteAllLines(Path.Combine(output,"trace.csv"),rows);
            End(null);
        }catch(Exception e){End(e);}
    }
    void End(Exception e){if(finished)return;finished=true;live=false;Time.captureFramerate=oldRate;Application.runInBackground=oldBackground;
        if(stage==0&&e==null)SessionState.SetBool(Flag+"next",true);
        else File.WriteAllText(Path.Combine(Folder,version+"-result.txt"),e==null?"ok":e.ToString());EditorApplication.ExitPlaymode();}
}
#endif
