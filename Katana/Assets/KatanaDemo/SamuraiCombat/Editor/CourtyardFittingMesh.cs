using System.Collections.Generic;
using UnityEngine;

namespace OCDesign.Samurai.Editor
{
    // Small furnishings share one point-filtered swatch texture and one renderer per
    // movable or occluding part. The pattern on a mounted picture uses a second slot.
    internal sealed class CourtyardFittingMesh
    {
        internal enum Ink { Dark, Iron, IronEdge, Bronze, Gold, LightGold, Cedar, CedarLight,
            Red, Clay, Indigo, Flax, Paper, Celadon, Glaze, Tea, Slate, Sage, Coal, Cream }
        internal static readonly string[] Swatches={"#302e30","#39444a","#657071","#876748","#c19c66","#dfc594",
            "#70513e","#a37b58","#954d3c","#b66b4f","#3f5861","#b39d76","#eddfbf","#749388","#afc0a9",
            "#493a2d","#7d837e","#777c61","#373332","#dfceac"};
        readonly List<Vector3> points=new();
        readonly List<Vector2> uvs=new();
        readonly List<int> solid=new(), picture=new();
        readonly Matrix4x4 toHost;
        internal bool HasPicture => picture.Count>0;
        internal CourtyardFittingMesh(Transform host,Matrix4x4 frame) => toHost=host.worldToLocalMatrix*frame;

        void Face(Vector3[] corners,Ink ink,Vector2[] map=null)
        {
            int first=points.Count;
            var swatch=new Vector2(((int)ink+.5f)/Swatches.Length,.5f);
            for(int i=0;i<corners.Length;i++)
            {
                points.Add(toHost.MultiplyPoint3x4(corners[i]));
                uvs.Add(map==null?swatch:map[i]);
            }
            var list=map==null?solid:picture;
            for(int i=1;i<corners.Length-1;i++)
            {
                list.Add(first);
                list.Add(first+i);
                list.Add(first+i+1);
            }
        }

        internal void Box(Vector3 c,Vector3 size,Ink color, Quaternion rotation)
        {
            Vector3 P(float x,float y,float z) => c+rotation*Vector3.Scale(size*.5f,new Vector3(x,y,z));
            var a=P(-1,-1,-1);var b=P(-1,1,-1);var d=P(1,-1,-1);var e=P(1,1,-1);
            var h=P(-1,-1,1);var k=P(-1,1,1);var l=P(1,-1,1);var m=P(1,1,1);
            Face(new[]{a,b,e,d},color); Face(new[]{l,m,k,h},color);
            Face(new[]{b,k,m,e},color); Face(new[]{a,d,l,h},color);
            Face(new[]{a,h,k,b},color); Face(new[]{d,e,m,l},color);
        }
        internal void Box(float x,float y,float z,float w,float h,float d,Ink ink) =>
            Box(new Vector3(x,y,z),new Vector3(w,h,d),ink,Quaternion.identity);

        internal void Beam(Vector3 a,Vector3 b,float width,float depth,Ink ink)
        {
            var axis=b-a;
            Box((a+b)*.5f,new Vector3(width,axis.magnitude,depth),ink,Quaternion.FromToRotation(Vector3.up,axis));
        }

        internal void Rod(Vector3 a,Vector3 b,float ra,float rb,Ink ink,int sides=10)
        {
            var v=(b-a).normalized;
            var right=Vector3.Cross(v,Mathf.Abs(v.y)>.9f?Vector3.forward:Vector3.up).normalized;
            var front=Vector3.Cross(v,right);
            var bottom=new Vector3[sides]; var top=new Vector3[sides];
            for(int i=0;i<sides;i++)
            {
                float angle=2*Mathf.PI*i/sides;
                var radial=Mathf.Cos(angle)*right+Mathf.Sin(angle)*front;
                bottom[i]=a+ra*radial;
                top[i]=b+rb*radial;
            }
            for(int i=0;i<sides;i++)
            {
                int j=(i+1)%sides;
                Face(new[]{bottom[i],bottom[j],top[j],top[i]},ink);
            }
            System.Array.Reverse(bottom);
            Face(bottom,ink);
            Face(top,ink);
        }
        internal void Rod(Vector3 a,Vector3 b,float radius,Ink ink,int sides=9) => Rod(a,b,radius,radius,ink,sides);

        internal void Curve(IReadOnlyList<Vector3> line,float radius,Ink ink,int sides=7)
        {
            // Continuous tubular sweep, with one shared cross-section at each bend.
            var rings=new Vector3[line.Count][];
            Vector3 last=Vector3.zero;
            for(int i=0;i<line.Count;i++)
            {
                var before=i>0?line[i-1]:line[0];
                var after=i+1<line.Count?line[i+1]:line[i];
                var tangent=(after-before).normalized;
                var x=i==0?Vector3.Cross(tangent,Mathf.Abs(tangent.z)>.8f?Vector3.up:Vector3.forward).normalized:
                    Vector3.ProjectOnPlane(last,tangent).normalized;
                var y=Vector3.Cross(tangent,x);
                last=x;
                var ring=new Vector3[sides];
                for(int k=0;k<sides;k++)
                {
                    float angle=k*2*Mathf.PI/sides;
                    ring[k]=line[i]+radius*(Mathf.Cos(angle)*x+Mathf.Sin(angle)*y);
                }
                rings[i]=ring;
            }
            for(int i=1;i<line.Count;i++)
                for(int k=0;k<sides;k++)
                {
                    int j=(k+1)%sides;
                    Face(new[]{rings[i-1][k],rings[i-1][j],rings[i][j],rings[i][k]},ink);
                }
        }

        internal void Ring(Vector3 center,Vector3 a,Vector3 b,float radius,Ink ink,int segments=20)
        {
            var points=new List<Vector3>(segments+1);
            for(int i=0;i<=segments;i++)
            {
                float t=i*2*Mathf.PI/segments;
                points.Add(center+a*Mathf.Cos(t)+b*Mathf.Sin(t));
            }
            Curve(points,radius,ink);
        }

        // Radius and height of successive rings; turning the profile inward makes
        // an open cup with a visible inner wall, a foot ring and a real lip.
        internal void Pot(Vector3 origin,float scale,Ink color,params Vector2[] profile)
        {
            const int count=20;
            Vector3 P(Vector2 point,int i)
            {
                float a=-2*Mathf.PI*i/count;
                return origin+new Vector3(point.x*Mathf.Cos(a),point.y,point.x*Mathf.Sin(a))*scale;
            }
            for(int j=1;j<profile.Length;j++)
                for(int i=0;i<count;i++)
                    Face(new[]{P(profile[j-1],i),P(profile[j-1],i+1),P(profile[j],i+1),P(profile[j],i)},color);
        }
        internal void PaintedPanel(float x0,float x1,float y0,float y1,float z,float u0,float u1,float v0=0,float v1=1)
        {
            Face(new[]{new Vector3(x0,y0,z),new Vector3(x0,y1,z),new Vector3(x1,y1,z),new Vector3(x1,y0,z)},
                Ink.Paper,new[]{new Vector2(u0,v0),new Vector2(u0,v1),new Vector2(u1,v1),new Vector2(u1,v0)});
        }
        internal void Quad(Vector3 a,Vector3 b,Vector3 c,Vector3 d,Ink ink) => Face(new[]{a,b,c,d},ink);
        internal Mesh Build(string label)
        {
            var mesh=new Mesh {name=label,indexFormat=points.Count>65535?UnityEngine.Rendering.IndexFormat.UInt32:UnityEngine.Rendering.IndexFormat.UInt16};
            mesh.SetVertices(points);
            mesh.SetUVs(0,uvs);
            mesh.subMeshCount=HasPicture?2:1;
            mesh.SetTriangles(solid,0);
            if(HasPicture) mesh.SetTriangles(picture,1);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
