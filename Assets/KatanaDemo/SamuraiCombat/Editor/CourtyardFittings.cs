using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Ink=OCDesign.Samurai.Editor.CourtyardFittingMesh.Ink;

namespace OCDesign.Samurai.Editor
{
    internal sealed class CourtyardFittings
    {
        readonly MeshRenderer[] scene;
        readonly Action<MeshRenderer,int,string,CourtyardFittingMesh> save;
        internal CourtyardFittings(MeshRenderer[] scene, Action<MeshRenderer,int,string,CourtyardFittingMesh> save)
            => (this.scene,this.save)=(scene,save);
        MeshRenderer Host(int n) => scene.Single(r=>r.name==$"B{n:000}_Surface");
        static Vector3 P(float x,float y,float z) => new Vector3(x,y,z);
        static Vector2 V(float r,float h) => new Vector2(r,h);
        static Matrix4x4 At(Vector3 at,float yaw=0) => Matrix4x4.TRS(at,Quaternion.Euler(0,yaw,0),Vector3.one);
        static Bounds Slot(MeshRenderer r,int slot)
        {
            var mesh=r.GetComponent<MeshFilter>().sharedMesh;
            var p=mesh.vertices;
            var indices=mesh.GetIndices(slot);
            var bounds=new Bounds(r.transform.TransformPoint(p[indices[0]]),Vector3.zero);
            foreach(int i in indices) bounds.Encapsulate(r.transform.TransformPoint(p[i]));
            return bounds;
        }
        // Joined render batches keep the original fittings as separate connected
        // solids. Locate those solids even when bevels and UV splits separate vertices.
        static IEnumerable<Vector3[]> Solids(MeshRenderer r,int slot)
        {
            var mesh=r.GetComponent<MeshFilter>().sharedMesh;
            var vertices=mesh.vertices;
            var index=mesh.GetIndices(slot);
            var link=new Dictionary<Vector3Int,int>();
            var roots=new int[vertices.Length];
            foreach(int i in index.Distinct())
            {
                var key=Vector3Int.RoundToInt(vertices[i]*8192);
                if(!link.TryGetValue(key,out int other)) {other=i;link.Add(key,i);}
                roots[i]=other;
            }
            int Root(int i)
            {
                while(i!=roots[i]) {roots[i]=roots[roots[i]];i=roots[i];}
                return i;
            }
            for(int i=0;i<index.Length;i+=3)
            {
                int a=Root(index[i]);
                roots[Root(index[i+1])]=a;roots[Root(index[i+2])]=a;
            }
            return index.Distinct().GroupBy(Root).Select(group=>group.Select(i=>r.transform.TransformPoint(vertices[i])).Distinct().ToArray());
        }
        static Bounds Bound(Vector3[] points)
        {
            var b=new Bounds(points[0],Vector3.zero);
            foreach(var p in points)b.Encapsulate(p);
            return b;
        }
        void Part(MeshRenderer host,int slot,string label,Matrix4x4 frame,Action<CourtyardFittingMesh> draw)
        {
            var piece=new CourtyardFittingMesh(host.transform,frame);
            draw(piece);
            save(host,slot,label,piece);
        }
        internal void Build()
        {
            Chest(104,-90); Chest(105,0);
            Shrine();
            KeyDisplay();
            GatePair(111,113,true); GatePair(116,118,false);
            Lanterns();
            HangingLamps();
            foreach(int id in new[]{92,94,96,98}) Room(id);
            TeaPavilion();
            GreatHallAltar();
            LowerHallScreens();
            PaintedHall();
            Shutters();
            Storehouse();
            CoveredWalkRoofs();
            Bridge();
        }

        static void Pin(CourtyardFittingMesh p,float x,float y,float z,float radius)
            => p.Rod(P(x,y,z+.006f),P(x,y,z-.006f),radius,radius*.77f,Ink.Gold,10);

        void Chest(int id,float yaw)
        {
            var r=Host(id);
            var b=Slot(r,0);
            var frame=At(P(b.center.x,Slot(r,3).min.y,b.center.z),yaw);
            Part(r,1,"弧面箱箍与包角",frame,p=>
            {
                var section=new[]{V(-.428f,.661f),V(-.428f,.768f),V(-.317f,.895f),
                    V(-.111f,.979f),V(.111f,.979f),V(.317f,.895f),V(.428f,.768f),V(.428f,.661f)};
                foreach(float x in new[]{-.43f,.43f})
                {
                    for(int i=1;i<section.Length;i++)
                    {
                        Vector2 a=section[i-1],d=section[i];
                        var first=P(x,a.y,a.x);var last=P(x,d.y,d.x);
                        var rotation=Quaternion.LookRotation(last-first,Vector3.up);
                        if(Mathf.Abs(a.x-d.x)<.0001f) rotation=Quaternion.Euler(i==1?-90:90,0,0);
                        p.Box((first+last)*.5f,P(.096f,.013f,Vector3.Distance(first,last)+.003f),Ink.Iron,rotation);
                    }
                    foreach(float s in new[]{-1f,1f})
                    {
                        p.Rod(P(x,s<0?.736f:.733f,s*.427f),P(x,.734f,s*.44f),.018f,Ink.Gold,10);
                        p.Rod(P(x,.883f,s*.318f),P(x,.896f,s*.331f),.016f,Ink.Gold,10);
                    }
                    p.Rod(P(x,.978f,0),P(x,.993f,0),.019f,Ink.Gold,10);
                    foreach(float y in new[]{.19f,.47f,.609f}) Pin(p,x,y,-.432f,.016f);
                }
                foreach(float side in new[]{-1f,1f})
                {
                    float x=side*.653f;
                    p.Box(x,.40f,0,.019f,.115f,.34f,Ink.Iron);
                    var loop=new List<Vector3>();
                    for(int i=0;i<=14;i++)
                    {
                        float a=Mathf.PI*i/14;
                        loop.Add(P(x+side*(.018f+.036f*Mathf.Sin(a)),.403f-.09f*Mathf.Sin(a),.125f*Mathf.Cos(a)));
                    }
                    p.Curve(loop,.015f,Ink.Bronze);
                    foreach(float z in new[]{-.129f,.129f})
                        p.Rod(P(x,.405f,z),P(x+side*.033f,.405f,z),.027f,Ink.Gold);
                }
            });
            Part(r,2,"锁鼻与铜扣",frame,p=>
            {
                p.Box(0,.627f,-.485f,.145f,.177f,.016f,Ink.Bronze);
                p.Rod(P(-.089f,.735f,-.495f),P(.089f,.735f,-.495f),.022f,Ink.IronEdge);
                p.Box(0,.686f,-.508f,.052f,.098f,.021f,Ink.Gold);
                p.Ring(P(0,.60f,-.525f),P(.043f,0,0),P(0,.061f,-.013f),.012f,Ink.LightGold);
                p.Rod(P(0,.601f,-.493f),P(0,.601f,-.502f),.018f,Ink.Dark);
                p.Box(0,.582f,-.501f,.013f,.028f,.005f,Ink.Dark);
                Pin(p,-.055f,.68f,-.498f,.010f);Pin(p,.055f,.68f,-.498f,.010f);
            });
        }

        static void LampRibs(CourtyardFittingMesh p, Vector3 center,float width,float height)
        {
            foreach(float x in new[]{-.5f,.5f})
                foreach(float z in new[]{-.5f,.5f})
                    p.Box(center+P(x*width,0,z*width),P(.012f,height,.012f),Ink.Cedar,Quaternion.identity);
            foreach(float y in new[]{-.31f,.31f})
            {
                p.Box(center+P(0,y*height,0),P(width+.013f,.009f,width+.013f),Ink.Flax,Quaternion.identity);
            }
        }

        void Shrine()
        {
            var r=Host(106);var b=Slot(r,0);
            var frame=At(P(b.center.x,b.min.y,b.center.z),-90);
            var roofHeight=HeightSampler(r,4,frame);
            Part(r,4,"神龛瓦肋、注连绳与纸垂",frame,p=>
            {
                foreach(float x in new[]{-.52f,-.37f,-.22f,-.07f,.08f,.23f,.38f,.53f})
                {
                    foreach(float z in new[]{-1f,1f})
                    {
                        var spine=new List<Vector3>();
                        for(int i=0;i<=18;i++)
                        {
                            float d=Mathf.Lerp(.046f,.541f,i/18f)*z;
                            float y=roofHeight(x,d);
                            if(y>1.65f) spine.Add(P(x,y+.005f,d));
                        }
                        if(spine.Count>1) p.Curve(spine,.013f,Ink.IronEdge);
                    }
                }
                for(int strand=0;strand<2;strand++)
                {
                    var rope=new List<Vector3>();
                    for(int i=0;i<=65;i++)
                    {
                        float t=i/65f,phase=t*27*Mathf.PI+strand*Mathf.PI;
                        rope.Add(P(Mathf.Lerp(-.53f,.53f,t),1.69f-.144f*4*t*(1-t)+.011f*Mathf.Cos(phase),
                            -.452f+.012f*Mathf.Sin(phase)));
                    }
                    p.Curve(rope,.014f,strand==0?Ink.Flax:Ink.LightGold,6);
                }
                foreach(float x in new[]{-.34f,-.115f,.115f,.34f})
                {
                    float h=1.69f-.144f*(1-Mathf.Pow(x/.53f,2));
                    for(int j=0;j<3;j++)
                    {
                        float dx=x+(j%2)*.024f;
                        p.Quad(P(dx-.020f,h-j*.043f,-.455f-j*.007f),P(dx+.022f,h-j*.043f,-.455f-j*.007f),
                            P(dx+.044f,h-(j+1)*.043f,-.462f-j*.007f),P(dx-.002f,h-(j+1)*.043f,-.462f-j*.007f),j==1?Ink.Cream:Ink.Paper);
                    }
                }
                p.Ring(P(0,1.221f,-.286f),P(.221f,0,0),P(0,.221f,0),.012f,Ink.Bronze,30);
                p.Ring(P(0,1.208f,-.286f),P(.076f,0,0),P(0,.107f,0),.013f,Ink.Gold);
                p.Rod(P(0,1.23f,-.279f),P(0,1.23f,-.297f),.042f,Ink.LightGold,16);
            });
            Part(Host(107),0,"神龛双纸灯灯骨",frame,p=>
            {
                foreach(float x in new[]{-.55f,.55f}) LampRibs(p,P(x,1.45f,-.35f),.139f,.207f);
            });
        }

        void KeyDisplay()
        {
            var r=Host(120);var b=Slot(r,0);
            var frame=At(P(b.center.x,b.min.y,b.center.z));
            Part(r,1,"钥匙台围牙与铜护角",frame,p=>
            {
                foreach(float x in new[]{-.237f,.237f})
                    foreach(float z in new[]{-.216f,.216f})
                    {
                        p.Box(x,.181f,z,.115f,.059f,.115f,Ink.Bronze);
                        p.Box(x,.636f,z,.114f,.034f,.114f,Ink.Gold);
                    }
                foreach(float z in new[]{-.245f,.245f})
                {
                    p.Box(0,.706f,z,.54f,.070f,.027f,Ink.CedarLight);
                    p.Box(0,.686f,z,.38f,.024f,.034f,Ink.Cedar);
                }
                p.Box(0,.883f,-.05f,.36f,.008f,.282f,Ink.Indigo);
                foreach(float x in new[]{-.164f,.164f})
                    p.Box(x,.888f,-.05f,.005f,.003f,.257f,Ink.Flax);
                foreach(float z in new[]{-.177f,.077f}) p.Box(0,.888f,z,.328f,.003f,.005f,Ink.Flax);
            });
            var lamp=Host(121);var lantern=Slot(lamp,0);
            Part(lamp,0,"钥匙台纸灯护格",At(lantern.center),p=>LampRibs(p,Vector3.zero,lantern.size.x+.002f,lantern.size.y));
        }

        void GatePair(int left,int right,bool bridge)
        {
            var a=Host(left);var b=Host(right);
            foreach(var r in new[]{a,b})
            {
                var socket=Solids(r,2).Select(Bound).Single(bb=>bb.size.y>.20f && bb.size.z>.14f && bb.size.z<.20f);
                var frame=At(P(socket.min.x+.004f,socket.center.y,socket.center.z),-90);
                Part(r,2,"门扇铺首与扣环",frame,p=>
                {
                    float width=bridge?.155f:.138f;
                    p.Rod(P(0,0,.016f),P(0,0,-.011f),width*.95f,width,Ink.Iron,8);
                    foreach(float s in new[]{-1f,1f})
                        Pin(p,s*width*.82f,0,-.015f,.013f);
                    float face=-socket.size.x;
                    p.Rod(P(-width*.43f,.044f,face+.013f),P(width*.43f,.044f,face+.013f),.022f,Ink.Bronze,12);
                });
            }
            if (!bridge)
            {
                var plate=Host(119);var bb=Slot(plate,0);
                Part(plate,0,"锁牌匙孔",At(P(bb.max.x+.003f,bb.center.y,bb.center.z),-90),p=>
                {
                    p.Rod(P(0,.015f,0),P(0,.015f,-.005f),.024f,Ink.Dark,14);
                    p.Box(0,-.014f,-.004f,.019f,.049f,.006f,Ink.Dark);
                    foreach(float yy in new[]{-.088f,.088f}) Pin(p,0,yy,-.002f,.009f);
                });
            }
        }

        void Lanterns()
        {
            foreach(var r in scene.Where(t=>t.name.EndsWith("pierced stone firebox")))
            {
                Part(r,0,"石灯笼月窗与托线",r.transform.localToWorldMatrix,p=>
                {
                    for(int face=0;face<4;face++)
                    {
                        var turn=Quaternion.Euler(0,90*face,0);
                        Vector3 M(float x,float y,float z) => turn*P(x,y,z);
                        // The carved opening is .32 x .36 m. The small pattern sits
                        // behind the chiselled sill, allowing light through its center.
                        if (face%2==0)
                        {
                            p.Ring(M(0,0,-.352f),M(.142f,0,0),M(0,.147f,0),.013f,Ink.Bronze);
                            foreach(float x in new[]{-.153f,.153f})
                                p.Rod(M(x,-.171f,-.35f),M(x,.17f,-.35f),.011f,Ink.Iron);
                        }
                        else
                        {
                            foreach(float x in new[]{-.07f,.07f})
                                p.Rod(M(x,-.178f,-.352f),M(x,.178f,-.352f),.012f,Ink.Bronze);
                            p.Rod(M(-.16f,-.048f,-.35f),M(.16f,-.048f,-.35f),.009f,Ink.Iron);
                        }
                        p.Beam(M(-.39f,-.263f,-.413f),M(.39f,-.263f,-.413f),.016f,.017f,Ink.Slate);
                    }
                });
            }
        }

        void HangingLamps()
        {
            foreach(var r in scene.Where(g=>g.name.StartsWith("B")&&g.name.EndsWith("_Surface")&&
                g.name!="B107_Surface" && g.name!="B121_Surface"))
            {
                var mats=r.sharedMaterials;
                for(int slot=0;slot<mats.Length;slot++)
                {
                    if(!mats[slot]||!mats[slot].name.EndsWith(" - Paper"))continue;
                    var lamps=Solids(r,slot).Select(points=>(points,b:Bound(points))).Where(l=>
                        l.b.size.x>.13f && l.b.size.z>.13f && l.b.size.x<.70f && l.b.size.z<.70f &&
                        l.b.size.y>.22f && l.b.size.y<.86f && l.b.size.y>Mathf.Max(l.b.size.x,l.b.size.z)*.89f).ToArray();
                    if(lamps.Length==0)continue;
                    Part(r,slot,"檐下灯笼竹篾 "+slot,Matrix4x4.identity,p=>
                    {
                        foreach(var lamp in lamps)
                        {
                            var bb=lamp.b;
                            var rim=lamp.points.Select(q=>new Vector2(q.x-bb.center.x,q.z-bb.center.z))
                                .Where(q=>q.sqrMagnitude>.0009f).Distinct().OrderBy(q=>Mathf.Atan2(q.y,q.x)).ToList();
                            // Several samples at a bevel can lie along the same radial line.
                            var outline=rim.GroupBy(q=>Mathf.RoundToInt(Mathf.Atan2(q.y,q.x)*140))
                                .Select(g=>g.OrderByDescending(q=>q.sqrMagnitude).First()).ToArray();
                            if(outline.Length<3)continue;
                            bool round=outline.Length>6;
                            int ribs=round?5:2;
                            for(int j=1;j<=ribs;j++)
                            {
                                float y=Mathf.Lerp(bb.min.y,bb.max.y,j/(float)(ribs+1));
                                var line=outline.Select(q=>P(bb.center.x+q.x*1.009f,y,bb.center.z+q.y*1.009f)).ToList();
                                line.Add(line[0]);p.Curve(line,round?.006f:.008f,round?Ink.Flax:Ink.Cedar,5);
                            }
                            if(!round)
                                foreach(var q in outline) p.Rod(P(bb.center.x+q.x,bb.min.y,bb.center.z+q.y),
                                    P(bb.center.x+q.x,bb.max.y,bb.center.z+q.y),.010f,Ink.Cedar,6);
                        }
                    });
                }
            }
        }

        static void Book(CourtyardFittingMesh p,Vector3 c,float w,float d,float h,Ink cover)
        {
            p.Box(c+P(0,h*.5f,0),P(w-.013f,h-.011f,d-.013f),Ink.Cream,Quaternion.identity);
            foreach(float y in new[]{.004f,h-.004f})
                p.Box(c+P(0,y,0),P(w,.008f,d),cover,Quaternion.identity);
            for(int i=0;i<3;i++) p.Box(c+P(-w*.36f,h+.002f,d*(i-1)*.23f),P(w*.10f,.005f,.009f),Ink.Flax,Quaternion.identity);
        }
        static void Scroll(CourtyardFittingMesh p,Vector3 c,float length,float radius)
        {
            p.Rod(c-P(length*.5f,0,0),c+P(length*.5f,0,0),radius,Ink.Paper,12);
            p.Rod(c-P(.024f,0,0),c+P(.024f,0,0),radius+.004f,Ink.Indigo,12);
            foreach(float s in new[]{-1f,1f})
                p.Rod(c+P(s*length*.5f,0,0),c+P(s*(length*.5f+.021f),0,0),radius*.54f,Ink.Cedar);
        }
        static void Jar(CourtyardFittingMesh p,Vector3 c,float s,Ink glaze)
        {
            p.Pot(c,s,glaze,V(.069f,0),V(.079f,.012f),V(.095f,.065f),V(.102f,.13f),
                V(.088f,.174f),V(.050f,.194f),V(.046f,.215f),V(.052f,.222f),V(.043f,.222f),V(.039f,.20f));
            p.Rod(c+P(0,s*.217f,0),c+P(0,s*.236f,0),.046f*s,Ink.Cedar);
        }

        void Room(int id)
        {
            var shell=Host(id);var windows=Host(id+1);var b=Slot(shell,0);
            var center=P(b.center.x,b.center.y+.16f,b.center.z);
            var frame=At(center,id<96?-90:90);
            for(int i=3;i<=5;i++)
            {
                var bb=Slot(windows,i);
                Vector3 normal=bb.size.x<bb.size.z?P(Mathf.Sign(center.x-bb.center.x),0,0):P(0,0,Mathf.Sign(center.z-bb.center.z));
                float thickness=Mathf.Min(bb.size.x,bb.size.z);
                float width=Mathf.Max(bb.size.x,bb.size.z)-.045f,height=bb.size.y-.035f;
                var face=Matrix4x4.TRS(bb.center+normal*(thickness*.5f+.014f),Quaternion.LookRotation(-normal),Vector3.one);
                Part(windows,i,"内窗木格 "+(i-2),face,p=>
                {
                    int lights=width>1.75f?6:5;
                    for(int k=1;k<lights;k++)
                        p.Box(width*((float)k/lights-.5f),0,0,.020f,height,.020f,Ink.Cedar);
                    foreach(float h in new[]{-.295f,-.115f,.19f})
                        p.Box(0,h*height,-.005f,width,.020f,.021f,Ink.Cedar);
                    p.Box(0,-height*.46f,-.006f,width,.043f,.024f,Ink.CedarLight);
                });
            }
            Part(shell,1,"壁架陈设",frame,p=>
            {
                // Coordinates follow the three existing shelves, including their thin tops.
                const float z=2.06f, top=1.495f, middle=.895f;
                if (id==98)
                {
                    Book(p,P(1.34f,top,z),.41f,.277f,.055f,Ink.Indigo);
                    Book(p,P(1.32f,top+.055f,z),.368f,.25f,.046f,Ink.Red);
                    Book(p,P(1.35f,top+.101f,z),.32f,.227f,.042f,Ink.Sage);
                    Scroll(p,P(1.94f,top+.042f,z),.33f,.042f);
                    Scroll(p,P(1.57f,middle+.053f,z-.05f),.51f,.053f);
                    Scroll(p,P(1.58f,middle+.046f,z+.055f),.45f,.046f);
                }
                else if(id==94)
                {
                    Jar(p,P(1.3f,top,z),1.08f,Ink.Sage); Jar(p,P(1.59f,top,z),.78f,Ink.Celadon);
                    p.Box(1.83f,middle+.093f,z,.46f,.184f,.28f,Ink.Indigo);
                    foreach(float xx in new[]{1.69f,1.98f}) p.Box(xx,middle+.095f,z,.027f,.19f,.285f,Ink.Flax);
                }
                else if(id==96)
                {
                    p.Box(1.53f,top+.096f,z,.56f,.192f,.287f,Ink.Iron);
                    p.Box(1.53f,top+.19f,z,.575f,.031f,.297f,Ink.Red);
                    foreach(float xx in new[]{1.32f,1.74f})
                        p.Box(xx,top+.073f,z-.146f,.041f,.146f,.016f,Ink.Bronze);
                    Scroll(p,P(1.71f,middle+.049f,z),.49f,.049f);
                }
                else
                {
                    Jar(p,P(1.57f,top,z),.86f,Ink.Celadon);
                    Book(p,P(1.94f,middle,z),.39f,.24f,.065f,Ink.Sage);
                }
            });
            if (id==98)
            {
                // West-facing print on the solid return beside the back window.
                var print=frame*At(P(-1.78f,1.65f,2.202f));
                Part(shell,9,"书房挂轴",print,p=>
                {
                    p.Box(0,0,0,.706f,1.245f,.019f,Ink.Indigo);
                    p.Box(0,.025f,-.011f,.64f,.978f,.012f,Ink.Flax);
                    p.PaintedPanel(-.294f,.294f,-.425f,.486f,-.020f,.02f,.315f);
                    foreach(float yy in new[]{-.622f,.622f})
                        p.Rod(P(-.39f,yy,0),P(.39f,yy,0),.020f,Ink.Cedar,10);
                    p.Curve(new[]{P(-.335f,.627f,.006f),P(0,.787f,.056f),P(.335f,.627f,.006f)},.006f,Ink.Flax);
                });
            }
        }

        static void Cup(CourtyardFittingMesh p,Vector3 c,float s)
        {
            p.Pot(c,s,Ink.Celadon,V(.047f,0),V(.051f,.011f),V(.058f,.018f),
                V(.082f,.066f),V(.082f,.080f),V(.076f,.081f),V(.071f,.059f),V(.044f,.035f));
            p.Rod(c+P(0,.051f*s,0),c+P(0,.052f*s,0),.065f*s,Ink.Tea,18);
        }
        void TeaPavilion()
        {
            var r=Host(6);var top=Slot(r,0);
            var frame=At(P(top.center.x,top.max.y+.760f,top.center.z-.35f));
            Part(r,2,"茶案上的侧把壶与茶盏",frame,p=>
            {
                p.Box(0,.014f,0,.83f,.027f,.49f,Ink.Red);
                p.Box(0,.033f,0,.802f,.013f,.464f,Ink.Dark);
                var c=P(.13f,.040f,.041f);
                p.Pot(c,1,Ink.Celadon,V(.068f,0),V(.078f,.011f),V(.111f,.04f),V(.129f,.099f),
                    V(.123f,.157f),V(.088f,.193f),V(.071f,.206f));
                p.Rod(c+P(0,.20f,0),c+P(0,.214f,0),.077f,.088f,Ink.Glaze,20);
                p.Rod(c+P(0,.214f,0),c+P(0,.229f,0),.088f,.021f,Ink.Celadon,20);
                p.Rod(c+P(0,.224f,0),c+P(0,.251f,0),.015f,.023f,Ink.Bronze);
                p.Rod(c+P(-.086f,.07f,0),c+P(-.164f,.132f,0),.054f,.031f,Ink.Celadon,14);
                p.Rod(c+P(-.164f,.132f,0),c+P(-.202f,.182f,0),.031f,.024f,Ink.Glaze,14);
                p.Rod(c+P(-.201f,.18f,0),c+P(-.203f,.183f,0),.017f,Ink.Tea,12);
                p.Rod(c+P(.061f,.104f,.06f),c+P(.202f,.155f,.154f),.037f,.029f,Ink.CedarLight,12);
                Cup(p,P(-.20f,.04f,-.088f),1);Cup(p,P(-.20f,.04f,.099f),.89f);
            });
        }
        void GreatHallAltar()
        {
            var r=Host(42);
            var frame=At(P(13,-1.51f,21.68f));
            Part(r,6,"大殿供案与香炉",frame,p=>
            {
                p.Box(0,.008f,0,1.30f,.014f,.55f,Ink.Indigo);
                p.Box(0,.019f,0,.63f,.012f,.34f,Ink.Bronze);
                p.Pot(P(0,.025f,0),1.65f,Ink.Iron,V(.064f,0),V(.065f,.02f),V(.093f,.036f),
                    V(.110f,.077f),V(.121f,.109f),V(.125f,.122f),V(.112f,.124f),V(.105f,.10f));
                p.Rod(P(0,.188f,0),P(0,.190f,0),.176f,Ink.Flax,20);
                for(int i=-1;i<=1;i++) p.Rod(P(i*.033f,.19f,0),P(i*.067f,.50f,i*.012f),.0065f,Ink.CedarLight,6);
                foreach(float x in new[]{-1.25f,1.25f})
                {
                    p.Pot(P(x,0,0),1,Ink.Bronze,V(.106f,0),V(.11f,.018f),V(.053f,.047f),V(.031f,.16f),V(.084f,.188f));
                    p.Rod(P(x,.183f,0),P(x,.389f,0),.038f,Ink.Paper,14);
                    p.Rod(P(x,.387f,0),P(x,.413f,0),.005f,Ink.Coal,6);
                }
                foreach(float yy in new[]{-.225f,-.71f})
                {
                    p.Box(0,yy,-.337f,3.54f,.055f,.032f,Ink.Cedar);
                    p.Box(0,yy+.025f,-.357f,3.49f,.010f,.010f,Ink.Bronze);
                }
                foreach(float xx in new[]{-1.67f,-.62f,.62f,1.67f})
                {
                    p.Box(xx,-.466f,-.338f,.062f,.46f,.029f,Ink.Cedar);
                    Pin(p,xx,-.27f,-.353f,.013f);Pin(p,xx,-.659f,-.353f,.013f);
                }
                p.Ring(P(0,-.46f,-.349f),P(.136f,0,0),P(0,.136f,0),.014f,Ink.Bronze,24);
                for(int i=0;i<3;i++)
                {
                    float a=i*2*Mathf.PI/3;
                    var stem=P(Mathf.Sin(a),Mathf.Cos(a),0);
                    p.Beam(P(0,-.46f,-.353f)+stem*.019f,P(0,-.46f,-.353f)+stem*.093f,.023f,.014f,Ink.Gold);
                }
            });
        }
        void PaintedHall()
        {
            var r=Host(20);var wall=Slot(r,11);
            // Mount between the two middle shoji bays.
            var face=At(P(wall.center.x,wall.center.y,wall.min.z-.047f));
            Part(r,11,"上殿松山三联画屏",face,p=>
            {
                const float width=2.64f, height=1.142f;
                for(int i=0;i<3;i++)
                {
                    float a=-width*.5f+i*width/3,b=a+width/3;
                    p.Box((a+b)*.5f,0,0,b-a-.009f,height+.11f,.046f,Ink.Cedar);
                    p.Box((a+b)*.5f,0,-.022f,b-a-.033f,height+.064f,.012f,Ink.Flax);
                    p.PaintedPanel(a+.026f,b-.026f,-height*.5f,height*.5f,-.030f,i/3f,(i+1)/3f);
                }
            });
        }
        void LowerHallScreens()
        {
            var r=Host(41);
            for(int slot=21;slot<=27;slot++)
            {
                var pane=Slot(r,slot);
                bool onX=pane.size.x<pane.size.z;
                Vector3 n=onX?P(Mathf.Sign(13-pane.center.x),0,0):P(0,0,Mathf.Sign(17-pane.center.z));
                float width=Mathf.Max(pane.size.x,pane.size.z)-.044f,height=pane.size.y-.04f;
                int lights=Mathf.Max(3,Mathf.RoundToInt(width/.43f));
                var face=Matrix4x4.TRS(pane.center+n*(Mathf.Min(pane.extents.x,pane.extents.z)+.013f),Quaternion.LookRotation(-n),Vector3.one);
                Part(r,slot,"大殿纸障子内格 "+slot,face,p=>
                {
                    for(int i=1;i<lights;i++)
                        p.Box(width*(i/(float)lights-.5f),0,0,.025f,height,.020f,Ink.Cedar);
                    foreach(float h in new[]{-.33f,-.17f,.16f})
                        p.Box(0,height*h,-.007f,width,.024f,.022f,Ink.Cedar);
                });
            }
        }
        static Func<float,float,float> HeightSampler(MeshRenderer r,int slot,Matrix4x4 frame)
        {
            var roof=r.GetComponent<MeshFilter>().sharedMesh;
            var transform=frame.inverse*r.transform.localToWorldMatrix;
            var points=roof.vertices.Select(transform.MultiplyPoint3x4).ToArray();
            var indices=roof.GetIndices(slot);
            return (x,z)=>
            {
                float height=float.NegativeInfinity;
                for(int i=0;i<indices.Length;i+=3)
                {
                    var a=points[indices[i]];var ab=points[indices[i+1]]-a;var ac=points[indices[i+2]]-a;
                    float det=ab.x*ac.z-ac.x*ab.z;
                    if(Mathf.Abs(det)<1e-7f)continue;
                    float u=((x-a.x)*ac.z-(z-a.z)*ac.x)/det, v=(ab.x*(z-a.z)-ab.z*(x-a.x))/det;
                    if(u>=-.0001f && v>=-.0001f && u+v<=1.0001f)height=Mathf.Max(height,a.y+u*ab.y+v*ac.y);
                }
                return height;
            };
        }
        void CoveredWalkRoofs()
        {
            for(int id=100;id<=103;id++)
            {
                var r=Host(id);var roof=Slot(r,5);var frame=At(roof.center);
                var top=HeightSampler(r,5,frame);
                float span=roof.extents.x-.018f;
                float length=roof.size.z;
                int rows=Mathf.RoundToInt(length/.37f);
                Part(r,5,"柱廊筒瓦与瓦当",frame,p=>
                {
                    for(int row=0;row<rows;row++)
                    {
                        float z=(row+.5f)*length/rows-roof.extents.z;
                        foreach(float sign in new[]{-1f,1f})
                        {
                            var run=new List<Vector3>();
                            for(int i=0;i<12;i++)
                            {
                                float x=sign*Mathf.Lerp(.045f,span,i/11f);
                                float y=top(x,z);
                                if(!float.IsNegativeInfinity(y))run.Add(P(x,y+.003f,z));
                            }
                            if(run.Count<2)continue;
                            p.Curve(run,.040f,Ink.Iron,7);
                            var eave=run[run.Count-1];
                            p.Rod(eave-P(.04f*sign,0,0),eave+P(.024f*sign,-.003f,0),.043f,.049f,Ink.Iron,10);
                            if(row>=rows-1)continue;
                            foreach(float frac in new[]{.43f,.75f})
                            {
                                float x=sign*(span*frac+.021f*(row%2));
                                float near=z+.039f,far=z+length/rows-.039f;
                                float h=top(x,near),k=top(x,far);
                                if(float.IsNegativeInfinity(h)||float.IsNegativeInfinity(k))continue;
                                p.Beam(P(x,h+.005f,near),P(x,k+.005f,far),.015f,.015f,Ink.Iron);
                            }
                        }
                    }
                });
            }
        }
        void Shutters()
        {
            var r=Host(20);
            var panels=Solids(r,0).Select(Bound).Where(b=>Mathf.Abs(b.size.y-1.1f)<.01f &&
                Mathf.Min(b.size.x,b.size.z)>.21f && Mathf.Min(b.size.x,b.size.z)<.26f &&
                Mathf.Max(b.size.x,b.size.z)>1.45f && Mathf.Max(b.size.x,b.size.z)<1.7f).ToArray();
            Part(r,0,"上殿板窗榫条",Matrix4x4.identity,p=>
            {
                foreach(var b in panels)
                {
                    bool onX=b.size.x<b.size.z;
                    float width=Mathf.Max(b.size.x,b.size.z);
                    foreach(float sign in new[]{-1f,1f})
                    {
                        if(!onX && Mathf.Abs(b.center.x+25.4f)<.08f && b.center.y<4 && b.center.z>22 && sign<0)continue;
                        Vector3 n=(onX?Vector3.right:Vector3.forward)*sign;
                        var rot=Quaternion.LookRotation(-n);
                        Vector3 anchor=b.center+n*(Mathf.Min(b.extents.x,b.extents.z)+.006f);
                        void Trim(float x,float y,float z,float w,float h,float d,Ink ink)
                            => p.Box(anchor+rot*P(x,y,z),P(w,h,d),ink,rot);
                        for(int i=1;i<6;i++)Trim(width*(i/6f-.5f),0,0,.021f,1.066f,.019f,Ink.Cedar);
                        foreach(float y in new[]{-.365f,.365f})
                        {
                            Trim(0,y,-.008f,width-.035f,.057f,.028f,Ink.CedarLight);
                            foreach(float x in new[]{-.40f,.40f})
                            {
                                var pin=anchor+rot*P(x*width,y,-.024f);
                                p.Rod(pin,pin+n*.008f,.013f,Ink.Bronze,8);
                            }
                        }
                    }
                }
            });
        }
        void Storehouse()
        {
            var r=Host(4);
            foreach(int slot in new[]{7,8})
            {
                var b=Slot(r,slot);
                var front=P(b.max.x+.006f,b.center.y,b.center.z);
                Part(r,slot,"仓门铁搭与木穿带 "+slot,At(front,-90),p=>
                {
                    float w=b.size.z;
                    foreach(float y in new[]{-.77f,.77f})
                    {
                        p.Box(0,y,0,w-.045f,.100f,.028f,Ink.Cedar);
                        float side=slot==7?-1:1;
                        p.Box(side*w*.34f,y,-.021f,w*.24f,.056f,.019f,Ink.Iron);
                        Pin(p,side*w*.40f,y,-.032f,.015f);Pin(p,side*w*.27f,y,-.032f,.011f);
                    }
                    foreach(float x in new[]{-.23f,0,.23f})p.Box(x,0,0,.017f,2.20f,.014f,Ink.Cedar);
                });
            }
        }
        void Bridge()
        {
            var r=Host(46);
            Part(r,0,"桥栏榫钉与柱箍",Matrix4x4.identity,p=>
            {
                foreach(var cap in scene.Where(g=>g.name=="Giboshi bridge post cap"))
                {
                    Vector3 c=cap.bounds.center;
                    float inside=c.z< -1.8f?1:-1;
                    foreach(float y in new[]{-.185f,-.60f})
                    {
                        var center=c+P(0,y,.102f*inside);
                        p.Box(center,P(.092f,.068f,.021f),Ink.Bronze,Quaternion.identity);
                        p.Rod(center,center+P(0,0,inside*.020f),.020f,.015f,Ink.LightGold,9);
                    }
                }
            });
        }
    }
}
