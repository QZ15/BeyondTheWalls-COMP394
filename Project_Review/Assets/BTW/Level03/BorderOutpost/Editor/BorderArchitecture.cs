using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

internal static partial class BorderOutpostBuilder
{
    static Material stone, plaster, pale, tile, darkTile, oak, iron, olive, brass, glow, red;
    const string Mats="Assets/BTW/Art/Materials/SourceKit/";
    static T Asset<T>(string path) where T:Object
    {
        var asset=AssetDatabase.LoadAssetAtPath<T>(path);
        if(!asset) throw new FileNotFoundException(path);
        return asset;
    }

    static T Keep<T>(T value,string path) where T:Object
    {
        var old=AssetDatabase.LoadAssetAtPath<T>(path);
        if(old)
        {
            EditorUtility.CopySerialized(value,old);
            EditorUtility.SetDirty(old);
            Object.DestroyImmediate(value);
            return old;
        }
        AssetDatabase.CreateAsset(value,path);
        return value;
    }

    static Material Lit(string name,string source,Color tint,float smooth=.24f,float emission=0)
    {
        var m=source!=null ? new Material(Asset<Material>(Mats+source+".mat")) :
            new Material(Shader.Find("Universal Render Pipeline/Lit"));
        m.name=name;
        m.SetColor("_BaseColor",tint);
        m.SetTextureScale("_BaseMap",Vector2.one);
        m.SetTextureScale("_BumpMap",Vector2.one);
        m.SetFloat("_Smoothness",smooth);
        m.enableInstancing=true;
        if (emission>0)
        {
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor",tint*emission);
        }
        return Keep(m,Home+"/Materials/"+name+".mat");
    }
    static void Materials()
    {
        stone=Lit("Fortification fieldstone","V4_SCAN_old_stone_wall_Wet",new Color(.8f,.79f,.73f),.23f);
        plaster=Lit("Old barracks plaster","V4_SCAN_rough_plaster_broken__1.15_1.12_1.04",new Color(.85f,.79f,.68f));
        pale=Lit("Pale armoury plaster","V4_SCAN_rough_plaster_broken__1.05_0.93_0.79",new Color(.69f,.71f,.69f));
        tile=Lit("Kiln fired roof tiles","V4_SCAN_clay_roof_tiles",new Color(.65f,.52f,.43f));
        darkTile=Lit("Soot darkened tiles","V4_SCAN_clay_roof_tiles",new Color(.44f,.48f,.49f));
        oak=Lit("Weathered dark timber","MAT_06_WetWood_Shared",new Color(.60f,.48f,.37f));
        iron=Lit("Oxidized iron","MAT_07_RustedIron_Shared",new Color(.33f,.34f,.32f),.35f);
        olive=Lit("Painted equipment steel","MAT_11_ChippedOliveSteel_Shared",new Color(.51f,.53f,.37f),.32f);
        brass=Lit("Hardware and edge marks",null,new Color(.65f,.49f,.25f),.32f);
        glow=Lit("Lantern glass",null,new Color(1,.59f,.22f),.28f,3.8f);
        red=Lit("Red alarm paint",null,new Color(.47f,.085f,.056f),.24f,.22f);
    }

    // Small metric mesh authoring helper. All faces have explicit winding and metre-based UVs.
    // One renderer per major structural module; the footprint still has a simple separate collider.
    sealed class Model
    {
        readonly List<Vector3> vertices=new();
        readonly List<Vector2> uv=new();
        readonly List<Vector3> normal=new();
        readonly List<Material> materials=new();
        readonly List<List<int>> faces=new();

        public void Face(Material m,float u,params Vector3[] p)
        {
            int id=materials.IndexOf(m);
            if(id<0){id=materials.Count;materials.Add(m);faces.Add(new List<int>());}
            int offset=vertices.Count;
            Vector3 x=(p[1]-p[0]).normalized;
            Vector3 n=Vector3.Cross(p[1]-p[0],p[2]-p[0]).normalized;
            Vector3 y=Vector3.Cross(n,x);
            foreach(var pt in p)
            {
                vertices.Add(pt); normal.Add(n);
                Vector3 d=pt-p[0];
                uv.Add(new Vector2(Vector3.Dot(x,d)*u,Vector3.Dot(y,d)*u));
            }
            for(int i=1;i<p.Length-1;i++)
            { faces[id].Add(offset);faces[id].Add(offset+i);faces[id].Add(offset+i+1); }
        }
        public void Prism(Vector3 center,Vector3 size,Material m,float uv=.55f)
        {
            var a=center-size*.5f;var b=center+size*.5f;
            Vector3 sw=new(a.x,a.y,a.z),nw=new(a.x,a.y,b.z),ne=new(b.x,a.y,b.z),se=new(b.x,a.y,a.z);
            Vector3 dy=Vector3.up*size.y;
            Face(m,uv,sw,nw,nw+dy,sw+dy);   // west
            Face(m,uv,nw,ne,ne+dy,nw+dy);   // north
            Face(m,uv,ne,se,se+dy,ne+dy);   // east
            Face(m,uv,se,sw,sw+dy,se+dy);   // south
            Face(m,uv,sw+dy,nw+dy,ne+dy,se+dy);
            Face(m,uv,se,ne,nw,sw);
        }
        public void Roof(float x,float z,float eaves,float rise,bool north,Material cover,Material wall)
        {
            Vector3 sw=new(-x,eaves,-z),nw=new(-x,eaves,z),ne=new(x,eaves,z),se=new(x,eaves,-z);
            if(north)
            {
                Vector3 rs=new(0,eaves+rise,-z),rn=new(0,eaves+rise,z);
                Face(cover,.72f,sw,nw,rn,rs); Face(cover,.72f,rs,rn,ne,se);
                Face(wall,.63f,nw,ne,rn); Face(wall,.63f,se,sw,rs);
                Prism(new Vector3(0,eaves+rise-.018f,0),new Vector3(.19f,.15f,z*2+.12f),cover);
                Prism(new Vector3(-x,eaves-.07f,0),new Vector3(.12f,.16f,z*2),oak);
                Prism(new Vector3(x,eaves-.07f,0),new Vector3(.12f,.16f,z*2),oak);
            }
            else
            {
                Vector3 rw=new(-x,eaves+rise,0),re=new(x,eaves+rise,0);
                Face(cover,.72f,sw,rw,re,se); Face(cover,.72f,rw,nw,ne,re);
                Face(wall,.63f,sw,nw,rw); Face(wall,.63f,ne,se,re);
                Prism(new Vector3(0,eaves+rise-.018f,0),new Vector3(x*2+.12f,.15f,.19f),cover);
                Prism(new Vector3(0,eaves-.07f,-z),new Vector3(x*2,.16f,.12f),oak);
                Prism(new Vector3(0,eaves-.07f,z),new Vector3(x*2,.16f,.12f),oak);
            }
        }
        public Transform Place(string name,Transform parent,Vector3 point,Quaternion rotation=default)
        {
            var t=Group(name,parent);
            t.SetPositionAndRotation(point,rotation==default?Quaternion.identity:rotation);
            var mesh=new Mesh{name=name};
            mesh.SetVertices(vertices);mesh.SetUVs(0,uv);mesh.SetNormals(normal);
            mesh.subMeshCount=faces.Count;
            for(int i=0;i<faces.Count;i++) mesh.SetTriangles(faces[i],i);
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            t.gameObject.AddComponent<MeshFilter>().sharedMesh=Keep(mesh,Home+"/Geometry/"+Slug(name)+".asset");
            var mr=t.gameObject.AddComponent<MeshRenderer>();
            mr.sharedMaterials=materials.ToArray();
            // Static geometry is eligible for Unity's static batching; moving gate leaves opt out.
            t.gameObject.isStatic=!name.EndsWith("moving leaf",StringComparison.Ordinal);
            return t;
        }
    }
    static string Slug(string name)=>string.Concat(name.Select(c=>char.IsLetterOrDigit(c)||c==' '||c=='-'?c:'_'));
    static BoxCollider Solid(Transform t,Vector3 center,Vector3 size)
    {
        var c=t.gameObject.AddComponent<BoxCollider>();c.size=size;c.center=center;return c;
    }

    static Transform Wall(string name,Transform group,Vector3 a,Vector3 b,float h,float thickness,bool coping=true)
    {
        var edge=b-a;float length=edge.magnitude+.11f;
        var m=new Model();
        m.Prism(new Vector3(0,h*.5f,0),new Vector3(length,h,thickness),stone);
        if(coping)
        {
            m.Prism(new Vector3(0,.21f,0),new Vector3(length+.02f,.42f,thickness+.22f),stone);
            m.Prism(new Vector3(0,h-.38f,0),new Vector3(length+.08f,.17f,thickness+.13f),stone);
            m.Prism(new Vector3(0,h+.065f,0),new Vector3(length+.12f,.19f,thickness+.27f),stone);
        }
        var t=m.Place(name,group,(a+b)*.5f,Quaternion.Euler(0,-Mathf.Atan2(edge.z,edge.x)*Mathf.Rad2Deg,0));
        Solid(t,new Vector3(0,h*.5f,0),new Vector3(length,h+.12f,thickness));
        return t;
    }

    static void Shell((string name,int l,int t,int r,int b,float h,int face) a,Transform group,int variant)
    {
        float w=(a.r-a.l)*S,d=(a.b-a.t)*S,h=a.h;
        var m=new Model();
        m.Prism(new Vector3(0,h*.5f,0),new Vector3(w,h,d),variant%3==0?pale:plaster,.56f);
        m.Prism(new Vector3(0,.33f,0),new Vector3(w+.13f,.66f,d+.13f),stone);
        m.Prism(new Vector3(0,.70f,0),new Vector3(w+.20f,.12f,d+.20f),stone);
        m.Prism(new Vector3(0,h-.14f,0),new Vector3(w+.20f,.18f,d+.20f),oak);
        m.Roof(w*.5f+.24f,d*.5f+.25f,h+.055f,Mathf.Clamp(Mathf.Min(w,d)*.24f,.68f,1.85f),d>w,
            variant%3==0?darkTile:tile,variant%3==0?pale:plaster);
        float faceLength=a.face%2==0?w:d;
        float half=a.face%2==0?d*.5f:w*.5f;
        // Face arrangement in the local facade frame: a closed service door, deep lintels and recessed shutters.
        Vector3 On(float x,float y,float z)
        {
            return a.face switch {
                0=>new Vector3(x,y,-half-z),1=>new Vector3(half+z,y,x),
                2=>new Vector3(-x,y,half+z),_=>new Vector3(-half-z,y,-x)};
        }
        Vector3 Size(float x,float y,float z)=>a.face%2==0?new Vector3(x,y,z):new Vector3(z,y,x);
        void Trim(float x,float y,float z,float dx,float dy,float dz,Material mat) =>
            m.Prism(On(x,y,z),Size(dx,dy,dz),mat,.8f);
        float dx=-faceLength*.28f;
        Trim(dx,1.075f,.105f,1.17f,2.15f,.17f,oak);
        Trim(dx+.01f,1.07f,.22f,.92f,2.07f,.11f,variant%3==2?olive:oak);
        for(int j=0;j<5;j++) Trim(dx-.37f+j*.183f,1.07f,.282f,.022f,1.98f,.006f,iron);
        Trim(dx,2.26f,.15f,1.45f,.26f,.36f,stone);
        Trim(dx,.085f,.25f,1.47f,.17f,.54f,stone);
        Trim(dx+.35f,1.04f,.30f,.10f,.07f,.047f,brass);
        int windows=Mathf.Clamp(Mathf.FloorToInt(faceLength/3.1f),1,4);
        for(int n=0;n<windows;n++)
        {
            float x=faceLength*(.03f+.37f*(n+.5f)/windows);
            float y=h>4.15f?2.86f:2.24f;
            Trim(x,y,.095f,.99f,.89f,.14f,oak);
            Trim(x,y,.178f,.78f,.69f,.041f,iron);
            for(int k=-2;k<=2;k++) Trim(x+k*.136f,y,.21f,.027f,.69f,.04f,oak);
            Trim(x,y-.49f,.13f,1.22f,.14f,.34f,stone);
            Trim(x,y+.48f,.12f,1.15f,.16f,.29f,stone);
        }
        for(int n=0;n<Mathf.FloorToInt(faceLength/2.1f);n++)
            Trim(-faceLength*.46f+n*2.1f,h-.18f,.10f,.15f,.23f,.31f,oak);
        var root=m.Place(a.name,group,P((a.l+a.r)*.5f,(a.t+a.b)*.5f));
        Solid(root,new Vector3(0,h*.5f,0),new Vector3(w,h,d));
    }

    static void Wedge(string name,Transform group,Vector3[] p,float h)
    {
        var origin=p[0]; var m=new Model();
        var q=p.Select(x=>x-origin).ToArray();
        if(Vector3.Cross(q[1]-q[0],q[2]-q[0]).y<0) Array.Reverse(q);
        m.Face(darkTile,.52f,q.Select(v=>v+Vector3.up*h).ToArray());
        m.Face(stone,.55f,q.Reverse().ToArray());
        for(int i=0;i<q.Length;i++)
        {
            var a=q[i];var b=q[(i+1)%q.Length];
            m.Face(stone,.55f,a,b,b+Vector3.up*h,a+Vector3.up*h);
        }
        var obj=m.Place(name,group,origin);
        var collision=obj.gameObject.AddComponent<MeshCollider>();
        collision.sharedMesh=obj.GetComponent<MeshFilter>().sharedMesh;
        collision.convex=true;
    }

    static Transform Tower(string name,Transform group,Vector3 point,float s,bool control)
    {
        var m=new Model();
        float platform=control?4.15f:3.92f;
        if (control)
        {
            m.Prism(new Vector3(.30f,1.69f,.06f),new Vector3(3.43f,3.38f,3.65f),pale);
            m.Prism(new Vector3(.30f,.30f,.06f),new Vector3(3.55f,.60f,3.78f),stone);
            m.Prism(new Vector3(-.95f,1.05f,-1.79f),new Vector3(1.08f,2.1f,.11f),olive);
        }
        else
        {
            m.Prism(new Vector3(0,(platform-.52f)*.5f,0),new Vector3(s-.34f,platform-.52f,s-.34f),stone);
            m.Prism(new Vector3(0,.26f,0),new Vector3(s+.19f,.52f,s+.19f),stone);
            m.Prism(new Vector3(0,1.65f,-s*.5f+.14f),new Vector3(.64f,.29f,.11f),iron);
        }
        m.Prism(new Vector3(0,platform-.17f,0),new Vector3(s+.55f,.32f,s+.55f),stone);
        m.Prism(new Vector3(0,platform+.025f,0),new Vector3(s+.43f,.13f,s+.43f),oak);
        float edge=s*.5f-.08f;
        foreach(int i in new[]{-1,1}) foreach(int j in new[]{-1,1})
            m.Prism(new Vector3(i*edge,platform+.99f,j*edge),new Vector3(.19f,2.02f,.19f),oak);
        foreach(int i in new[]{-1,1})
        {
            m.Prism(new Vector3(i*edge,platform+.31f,0),new Vector3(.10f,.48f,s-.08f),oak);
            m.Prism(new Vector3(0,platform+.31f,i*edge),new Vector3(s-.08f,.48f,.10f),oak);
            m.Prism(new Vector3(i*edge,platform+.91f,0),new Vector3(.12f,.12f,s+.04f),oak);
            m.Prism(new Vector3(0,platform+.91f,i*edge),new Vector3(s+.04f,.12f,.12f),oak);
            for(int k=-2;k<=2;k++)
            {
                m.Prism(new Vector3(i*edge,platform+.73f,k*s*.17f),new Vector3(.066f,.36f,.066f),iron);
                m.Prism(new Vector3(k*s*.17f,platform+.73f,i*edge),new Vector3(.066f,.36f,.066f),iron);
            }
        }
        m.Prism(new Vector3(0,platform+1.97f,0),new Vector3(s+.27f,.18f,s+.27f),oak);
        m.Roof(s*.5f+.32f,s*.5f+.30f,platform+2.09f,.80f,true,darkTile,oak);
        var t=m.Place(name,group,point);
        if(control) Solid(t,new Vector3(.30f,1.82f,.06f),new Vector3(3.43f,3.64f,3.65f));
        else Solid(t,new Vector3(0,platform*.5f,0),new Vector3(s-.29f,platform,s-.29f));
        return t;
    }

    static void Jamb(string name,Transform parent,Vector3 p,float height,float width)
    {
        var m=new Model();
        m.Prism(new Vector3(0,height*.5f,0),new Vector3(width,height,width),stone);
        m.Prism(new Vector3(0,.26f,0),new Vector3(width+.26f,.52f,width+.21f),stone);
        m.Prism(new Vector3(0,height,0),new Vector3(width+.30f,.24f,width+.28f),stone);
        var t=m.Place(name,parent,p);
        Solid(t,new Vector3(0,height*.5f,0),new Vector3(width,height,width));
    }

    static Transform Leaf(string name,Transform root,float x,float span,float height)
    {
        var m=new Model();
        m.Prism(new Vector3(0,height*.5f,0),new Vector3(span,height,.19f),oak,.74f);
        for(int i=0;i<10;i++)
            m.Prism(new Vector3((i-4.5f)*span/10,height*.50f,-.107f),new Vector3(.023f,height,.021f),iron);
        foreach(float y in new[]{.23f,height*.53f,height-.16f})
        {
            m.Prism(new Vector3(0,y,0),new Vector3(span+.026f,.16f,.29f),iron);
            for(int i=0;i<5;i++)
                m.Prism(new Vector3((i-2)*span*.21f,y,-.16f),new Vector3(.079f,.079f,.039f),brass);
        }
        foreach(float a in new[]{-1f,1f})
            m.Prism(new Vector3(a*(span*.5f-.065f),height*.5f,0),new Vector3(.14f,height,.28f),iron);
        var t=m.Place(name,root,root.position+Vector3.right*x);
        Solid(t,new Vector3(0,height*.5f,0),new Vector3(span,height,.29f));
        return t;
    }

    static GameObject Prop(string prefix,Transform parent,Vector3 at,float yaw,float scale=1,bool collision=false)
    {
        var prefab=Asset<GameObject>(prefix+".prefab");
        var g=(GameObject)PrefabUtility.InstantiatePrefab(prefab,parent);
        g.transform.SetPositionAndRotation(at,Quaternion.Euler(0,yaw,0));g.transform.localScale*=scale;
        foreach(var c in g.GetComponentsInChildren<Collider>(true)) c.enabled=false;
        foreach(var l in g.GetComponentsInChildren<Light>(true)) l.enabled=false;
        var rs=g.GetComponentsInChildren<Renderer>();
        if(rs.Length==0) throw new InvalidOperationException("No visible mesh in "+prefix);
        if(collision)
        {
            // A single bounds collider is preferable to high-poly kit mesh collisions.
            var bounds=rs[0].bounds;
            foreach(var r in rs.Skip(1)) bounds.Encapsulate(r.bounds);
            var proxy=Group(g.name+" cover",parent);
            proxy.position=bounds.center;
            var size=bounds.size;
            Solid(proxy,Vector3.zero,new Vector3(Mathf.Max(.14f,size.x-.04f),Mathf.Max(.15f,size.y),Mathf.Max(.14f,size.z-.04f)));
        }
        return g;
    }
}
