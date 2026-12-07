using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

// Offline art builder. All output is serialized; the scene has no generator dependency.
public static class CAutumnVillageBuilder
{
    private const string Root = "Assets/Prefab/AutumnVillage";
    private const string ScenePath = "Assets/Scenes/AutumnRabbitVillage.unity";
    private static readonly int[] Levels = { 1, 4, 8, 12, 16, 20 };
    private static readonly string[] Districts = { "Bluebell", "Sage", "Marigold", "Persimmon" };
    private static readonly int[] Liveries = { 9, 11, 10, 8 };
    // Eight columns of hand-picked swatches. Wall, paving and foliage families share warm highlights.
    private static readonly string[] Swatches = {
        "F9E4BD","E9C99E","CFAD85","A17659","725447","41545A","7599A0","ACC4BF",
        "C76341","547EA5","D89E35","85994E","EEE7CB","B98160","A95439","876958",
        "687A69","66734B","90934D","A9A35C","D19C37","EDA63E","CA6B33","AF5130",
        "F29029","D76527","FFA640","759741","567734","A2B34A","61646A","424849",
        "B5A17D","D6B898","C7A88D","D9C1A4","FFEDAB","AC825C","E58351","6F8797",
        "526C8B","789FB2","D25540","F8F1DB","B2AE62","D2BA57","F6CB61","AD7446",
        "879054","727E4D","96945E","AA995E","B7A260","CDB37A","989883","807C74",
        "673F32","DC8052","978058","D4C298","BDA66C","B85B31","919B63","B9AE87"
    };
    private static Material paint;
    private static Material landscapePaint;
    private static readonly Dictionary<string, Mesh> Meshes = new Dictionary<string, Mesh>();
    private static readonly Dictionary<string, GameObject> Buildings = new Dictionary<string, GameObject>();

    private static Vector3 V(float x, float y, float z) => new Vector3(x,y,z);
    private static Vector3 Polar(float r, float a) => Quaternion.Euler(0,a,0) * V(0,0,r);
    private static GameObject Group(string name, Transform parent = null)
    {
        GameObject group = new GameObject(name);
        group.transform.SetParent(parent, false);
        return group;
    }

    private sealed class CBrush
    {
        private readonly List<Vector3> positions = new List<Vector3>();
        private readonly List<Vector2> uvs = new List<Vector2>();
        private readonly List<int> triangles = new List<int>();
        public Matrix4x4 frame = Matrix4x4.identity;

        public void Pose(Vector3 p, float yaw = 0)
        {
            frame = Matrix4x4.TRS(p,Quaternion.Euler(0,yaw,0),Vector3.one);
        }

        private void Face(int color, Vector3 a, Vector3 b, Vector3 c, Vector3? d = null)
        {
            int start = positions.Count;
            float x = color % 8;
            float y = color / 8;
            positions.Add(frame.MultiplyPoint3x4(a));
            positions.Add(frame.MultiplyPoint3x4(b));
            positions.Add(frame.MultiplyPoint3x4(c));
            uvs.Add(new Vector2(x+.12f,y+.12f)/8);
            uvs.Add(new Vector2(x+.12f,y+.88f)/8);
            uvs.Add(new Vector2(x+.88f,y+.88f)/8);
            triangles.AddRange(new[]{start,start+1,start+2});

            if (d.HasValue)
            {
                positions.Add(frame.MultiplyPoint3x4(d.Value));
                uvs.Add(new Vector2(x+.88f,y+.12f)/8);
                triangles.AddRange(new[]{start,start+2,start+3});
            }
        }

        public void Quad(int color, Vector3 a, Vector3 b, Vector3 c, Vector3 d) => Face(color,a,b,c,d);

        public void Box(float x,float y,float z,float w,float h,float depth,int color)
        {
            float l=x-w/2, r=x+w/2, f=z-depth/2, k=z+depth/2, t=y+h;
            Vector3 a=V(l,y,f), b=V(l,t,f), c=V(r,t,f), d=V(r,y,f);
            Vector3 e=V(l,y,k), g=V(l,t,k), j=V(r,t,k), m=V(r,y,k);
            Face(color,a,b,c,d); Face(color,m,j,g,e); Face(color,e,g,b,a);
            Face(color,d,c,j,m); Face(color,b,g,j,c); Face(color,e,a,d,m);
        }

        // Varying ring radii make tapered, faceted sculptures and foliage.
        public void Lathe(Vector3 centre, float w,float d,float h,float[] radii,int sides,int color,float twist=0)
        {
            for (int k=0;k<radii.Length-1;k++)
            {
                for (int i=0;i<sides;i++)
                {
                    Vector3 a=RingPoint(centre,w,d,h,radii,sides,k,i,twist);
                    Vector3 b=RingPoint(centre,w,d,h,radii,sides,k,i+1,twist);
                    Vector3 c=RingPoint(centre,w,d,h,radii,sides,k+1,i+1,twist);
                    Vector3 e=RingPoint(centre,w,d,h,radii,sides,k+1,i,twist);

                    if (radii[k]==0)
                    {
                        Face(color,a,c,e);
                    }
                    else if (radii[k+1]==0)
                    {
                        Face(color,a,b,c);
                    }
                    else
                    {
                        Face(color,a,b,c,e);
                    }
                }
            }
        }

        private Vector3 RingPoint(Vector3 p,float w,float d,float h,float[] radii,int sides,int k,int i,float twist)
        {
            float a=(i*360f/sides+k*twist)*Mathf.Deg2Rad;
            return p+V(w*radii[k]*Mathf.Sin(a),h*k/(radii.Length-1),d*radii[k]*Mathf.Cos(a));
        }

        public void Band(float ri,float ro,float y,float start,float end,int steps,int color)
        {
            for (int i=0;i<steps;i++)
            {
                float a=Mathf.Lerp(start,end,(float)i/steps);
                float b=Mathf.Lerp(start,end,(i+1f)/steps);
                Vector3 lift=Vector3.up*y;
                Face(color,Polar(ri,a)+lift,Polar(ro,a)+lift,Polar(ro,b)+lift,Polar(ri,b)+lift);
            }
        }

        public void Gable(float w,float depth,float y,float rise,int tile)
        {
            float x=w/2, z=depth/2;
            Vector3 a=V(-x,y,-z), b=V(-x,y,z), c=V(x,y,z), d=V(x,y,-z), e=V(0,y+rise,-z), f=V(0,y+rise,z);
            Face(tile,a,b,f,e); Face(tile,e,f,c,d); Face(1,a,e,d); Face(1,c,f,b);
            Box(0,y+rise-.015f,0,.10f,.07f,depth+.04f,13);

            for (int i=1;i<4;i++)
            {
                float t=i/4f;
                Box(-x*t,y+rise*(1-t),0,.034f,.018f,depth,tile==16?17:14);
                Box(x*t,y+rise*(1-t),0,.034f,.018f,depth,tile==16?17:14);
            }
        }

        public Mesh Finish(string name)
        {
            Mesh mesh=new Mesh {name=name, indexFormat=positions.Count>65535 ? IndexFormat.UInt32 : IndexFormat.UInt16};
            mesh.SetVertices(positions);
            mesh.SetUVs(0,uvs);
            mesh.SetTriangles(triangles,0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }

    private static T Persist<T>(T value,string path) where T : UnityEngine.Object
    {
        value.name=Path.GetFileNameWithoutExtension(path);
        T existing=AssetDatabase.LoadAssetAtPath<T>(path);

        if (existing)
        {
            if (existing is Mesh target && value is Mesh source)
            {
                target.Clear();
                target.indexFormat=source.indexFormat;
                target.vertices=source.vertices;
                target.normals=source.normals;
                target.uv=source.uv;
                target.triangles=source.triangles;
                target.bounds=source.bounds;
            }
            else
            {
                EditorUtility.CopySerialized(value,existing);
            }

            existing.name=value.name;
            UnityEngine.Object.DestroyImmediate(value);
            EditorUtility.SetDirty(existing);
            return existing;
        }

        AssetDatabase.CreateAsset(value,path);
        return value;
    }

    private static void Palette()
    {
        int size=256;
        Texture2D atlas=new Texture2D(size,size,TextureFormat.RGB24,true);
        Color[] pixels=new Color[size*size];

        for (int y=0;y<size;y++)
        {
            for (int x=0;x<size;x++)
            {
                ColorUtility.TryParseHtmlString("#"+Swatches[x/32+y/32*8],out Color c);
                float wash=.96f+.05f*Mathf.PerlinNoise(x*.23f,y*.12f)+.025f*(y%32)/31;
                pixels[x+y*size]=new Color(c.r*wash,c.g*wash,c.b*wash,1);
            }
        }

        atlas.SetPixels(pixels);
        atlas.Apply();
        atlas=Persist(atlas,Root+"/Art/HarvestSwatches.asset");
        Material mat=new Material(Shader.Find("SimpleURPToonLitExample(With Outline)"));
        mat.SetTexture("_BaseMap",atlas);
        mat.SetFloat("_OutlineWidth",0);
        mat.SetColor("_ShadowMapColor",new Color(.49f,.55f,.64f));
        mat.SetFloat("_CelShadeMidPoint",.16f);
        mat.SetFloat("_CelShadeSoftness",.78f);
        paint=Persist(mat,Root+"/Art/HarvestPaint.mat");
        Material scenery=new Material(Shader.Find("Universal Render Pipeline/Simple Lit"));
        scenery.SetTexture("_BaseMap",atlas);
        scenery.SetColor("_SpecColor",Color.black);
        landscapePaint=Persist(scenery,Root+"/Art/LandscapePaint.mat");
    }

    private static void Part(Transform parent,string name,string key,Action<CBrush> draw,float y=0,Material surface=null)
    {
        if (!Meshes.TryGetValue(key,out Mesh mesh))
        {
            CBrush brush=new CBrush();
            draw(brush);
            mesh=Persist(brush.Finish(key),Root+"/Art/"+key+".asset");
            Meshes.Add(key,mesh);
        }

        GameObject part=Group(name,parent);
        part.transform.localPosition=Vector3.up*y;
        part.AddComponent<MeshFilter>().sharedMesh=mesh;
        part.AddComponent<MeshRenderer>().sharedMaterial=surface ? surface : paint;
    }

    private static void Floor(CBrush b,float w,float d,bool entry,int color)
    {
        const float h=.85f;
        b.Box(0,0,0,w,h,d,0);
        b.Box(0,0,0,w+.07f,.10f,d+.07f,2);
        b.Box(0,h-.07f,0,w+.095f,.07f,d+.095f,1);

        for (int wall=0;wall<4;wall++)
        {
            float span=wall%2==0?w:d;
            float front=(wall%2==0?d:w)*-.5f;
            b.Pose(Vector3.zero,90*wall);

            for (int col=-1;col<=1;col++)
            {
                float x=col*span*.31f;
                bool door=entry && wall%2==0 && col==0;
                float sill=door?.02f:.22f;
                b.Box(x,sill-.035f,front-.02f,.47f,door?.72f:.48f,.06f,3);
                b.Box(x,sill,front-.063f,.38f,door?.68f:.40f,.04f,door?4:6);
                b.Box(x,sill+.19f,front-.09f,.38f,.035f,.018f,1);
                b.Box(x,sill,front-.09f,.028f,.39f,.018f,1);
                b.Box(x,sill-.035f,front-.085f,.52f,.06f,.12f,1);
            }

            b.Box(-span/2+.06f,.1f,front,.11f,.70f,.09f,1);

            if (entry && wall%2==0)
            {
                for (int stripe=0;stripe<7;stripe++)
                {
                    float x=(stripe-3)*.22f;
                    b.Quad(stripe%2==0?color:12,V(x-.11f,.64f,front-.54f),V(x-.11f,.79f,front),V(x+.11f,.79f,front),V(x+.11f,.64f,front-.54f));
                    b.Box(x,.57f,front-.53f,.219f,.07f,.04f,stripe%2==0?color:12);
                }

                b.Box(0,0,front-.18f,.80f,.08f,.40f,32);
            }
        }

        b.Pose(Vector3.zero);
    }

    private static void Planter(CBrush b,float x,float y,float z,float w)
    {
        b.Box(x,y,z,w,.16f,.29f,13);
        b.Lathe(V(x,y+.09f,z),w*.47f,.19f,.30f,new[]{.7f,1f,.6f,0},7,11);
        b.Box(x-w*.24f,y+.34f,z,.10f,.07f,.09f,46);
        b.Box(x+w*.22f,y+.31f,z,.09f,.08f,.10f,38);
    }

    private static void Roof(CBrush b,string role,int color,float w,float d,bool terrace)
    {
        b.Box(0,0,0,w+.16f,.13f,d+.16f,12);

        if (role.StartsWith("Home") && !terrace)
        {
            b.Gable(w+.20f,d+.24f,.13f,.56f,color);
            b.Box(w*.24f,.35f,d*.26f,.26f,.56f,.26f,3);
            b.Box(w*.24f,.87f,d*.26f,.32f,.08f,.32f,2);
            return;
        }

        b.Box(0,.13f,0,w,.08f,d,15);

        for (int wall=0;wall<4;wall++)
        {
            b.Pose(Vector3.zero,90*wall);
            b.Box(0,.19f,-(wall%2==0?d:w)*.49f,wall%2==0?w:d,.13f,.10f,1);
        }

        b.Pose(Vector3.zero);

        if (role=="Hall")
        {
            b.Box(0,.21f,0,w*.78f,.91f,d*.70f,color);
            b.Box(0,1.09f,0,w*.83f,.08f,d*.77f,12);
            b.Box(0,1.17f,0,w*.70f,.045f,d*.62f,color);

            for (int face=0;face<2;face++)
            {
                b.Pose(Vector3.zero,face*180);
                float z=-d*.36f-.02f;
                b.Lathe(V(0,.38f,z),.24f,.075f,.33f,new[]{0,.84f,1f,.7f,0},9,43);
                b.Lathe(V(-.095f,.62f,z),.068f,.05f,.30f,new[]{0,1f,.82f,0},7,43);
                b.Lathe(V(.095f,.62f,z),.068f,.05f,.30f,new[]{0,1f,.82f,0},7,43);
            }

            b.Pose(Vector3.zero);
            b.Box(-w*.23f,1.15f,0,.046f,.82f,.046f,4);
            b.Box(-w*.23f+.24f,1.62f,0,.47f,.27f,.038f,color);
        }
        else if (role=="Lab")
        {
            b.Box(0,.26f,0,w*.76f,.15f,d*.72f,5);

            for (int row=0;row<3;row++)
            {
                for (int col=0;col<4;col++)
                {
                    b.Box((col-1.5f)*w*.18f,.41f,(row-1)*d*.22f,w*.17f,.055f,d*.20f,40);
                }
            }

            b.Lathe(V(w*.4f,.22f,d*.39f),.16f,.16f,.42f,new[]{1f,1f,.08f},8,7);
        }
        else if (role=="Clinic")
        {
            b.Box(0,.24f,0,1.54f,.45f,.92f,12);
            b.Box(0,.70f,0,.24f,.035f,.74f,42);
            b.Box(0,.705f,0,.78f,.037f,.25f,42);

            for (int face=0;face<2;face++)
            {
                b.Pose(Vector3.zero,face*180);
                b.Box(0,.27f,-.47f,.12f,.38f,.04f,42);
                b.Box(0,.40f,-.48f,.42f,.12f,.04f,42);
            }
        }
        else
        {
            b.Box(.38f,.21f,.22f,.85f,.36f,.85f,1);
            b.Box(.38f,.57f,.22f,.94f,.07f,.93f,color);
            Planter(b,-.48f,.24f,-.48f,.74f);
        }

        b.Pose(Vector3.zero);
    }

    private static void GardenProp(Transform parent,string name,Vector3 p,float yaw,float scale,int swatch)
    {
        string path="Assets/Model/Extra/StylizedGardenProps/"+name+".fbx";
        GameObject instance=(GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(path),parent);
        instance.transform.localPosition=p;
        instance.transform.localRotation=Quaternion.Euler(0,yaw,0);
        instance.transform.localScale=Vector3.one*scale;
        string materialPath=Root+"/Art/"+name+".mat";
        Material mat=AssetDatabase.LoadAssetAtPath<Material>(materialPath);

        if (!mat)
        {
            mat=new Material(paint);
            mat.SetTextureScale("_BaseMap",new Vector2(.065f,.065f));
            mat.SetTextureOffset("_BaseMap",new Vector2(swatch%8+.18f,swatch/8+.18f)/8);
            mat=Persist(mat,materialPath);
        }

        foreach (Renderer renderer in instance.GetComponentsInChildren<Renderer>())
        {
            renderer.sharedMaterial=mat;
            PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
        }

        PrefabUtility.RecordPrefabInstancePropertyModifications(instance.transform);
    }

    private static string BuildingKey(string role,int stage,int accent)
    {
        string district=role=="Hall"?"_"+Districts[Array.IndexOf(Liveries,accent)]:"";
        return role+district+"_L"+Levels[stage].ToString("00");
    }

    private static void Building(string role,int stage,int accent)
    {
        string key=BuildingKey(role,stage,accent);
        GameObject root=Group(key);
        bool hall=role=="Hall";
        float w=hall?2.65f:2.12f;
        float d=hall?2.50f:1.96f;
        int[] storeys=hall?new[]{1,2,4,6,9,12}:role.StartsWith("Home")?new[]{1,1,2,2,3,5}:new[]{1,1,2,3,4,6};
        int floors=storeys[stage];
        string widthKey=hall?"Wide":"Small";
        Part(root.transform,"Stone doorstep",widthKey+"_Base",b=>b.Box(0,0,0,w+.26f,.14f,d+.30f,32));
        Part(root.transform,"Shopfront and awnings",widthKey+"_Entry_"+accent,b=>Floor(b,w,d,true,accent),.14f);

        for (int i=1;i<floors;i++)
        {
            Part(root.transform,"Storey "+(i+1),widthKey+"_Storey",b=>Floor(b,w,d,false,0),.14f+.85f*i);
        }

        bool terrace=role.StartsWith("Home") && stage>=(role=="HomeClay"?4:5);
        Part(root.transform,"Roof and signage",role+"_Roof_"+accent+(terrace?"_Garden":""),b=>Roof(b,role,accent,w,d,terrace),.14f+.85f*floors);
        Part(root.transform,"Window boxes",widthKey+"_Boxes",b=>
        {
            Planter(b,-w*.32f,.12f,-d*.5f-.14f,.54f);
            Planter(b,w*.32f,.12f,d*.5f+.14f,.54f);
        });

        if (stage>=3)
        {
            Part(root.transform,"Balcony planters",widthKey+"_Balconies",b=>
            {
                for (int side=0;side<2;side++)
                {
                    b.Pose(Vector3.zero,side*180);
                    b.Box(0,0,-d*.5f-.12f,w*.82f,.08f,.38f,1);
                    Planter(b,w*.19f,.08f,-d*.5f-.22f,.72f);
                    b.Box(-w*.19f,.13f,-d*.5f-.24f,.69f,.15f,.065f,16);
                }
            },.14f+.85f*(floors-1));
        }

        if (role=="HomeClay")
        {
            GardenProp(root.transform,"Crate_Vegetables_01",V(w*.45f,.05f,-d*.62f),14,.70f,37);
        }

        string dir=Root+"/Buildings/Level"+Levels[stage].ToString("00");
        Buildings[key]=PrefabUtility.SaveAsPrefabAsset(root,dir+"/"+key+".prefab");
        UnityEngine.Object.DestroyImmediate(root);
    }

    private static void Place(Transform district,string role,int stage,int color,float r,float angle)
    {
        GameObject prefab=Buildings[BuildingKey(role,stage,color)];
        GameObject house=(GameObject)PrefabUtility.InstantiatePrefab(prefab,district);
        house.transform.localPosition=Polar(r,angle)+Vector3.up*.13f;
        house.transform.localRotation=Quaternion.Euler(0,angle,0);
        PrefabUtility.RecordPrefabInstancePropertyModifications(house.transform);
    }

    private static void District(Transform parent,int q,int stage)
    {
        Transform district=Group(Districts[q],parent).transform;
        int accent=Liveries[q];
        float start=q*90f;
        Place(district,"Hall",stage,accent,10.7f,start+43);
        Place(district,"Lab",stage,40,10.7f,start+76);
        Place(district,"HomeClay",stage,14,10.7f,start+12);
        Place(district,"Clinic",stage,42,10.7f,start+61);
        Place(district,"HomeSlate",stage,16,10.7f,start+27);
        int[] middleCount={0,2,3,5,5,5};
        float[] middleAngles={46,16,74,31,60};

        for (int i=0;i<middleCount[stage];i++)
        {
            Place(district,i%2==0?"HomeClay":"HomeSlate",stage,i%2==0?14:16,14.75f,start+middleAngles[i]);
        }

        int[] outerCount={0,0,0,1,4,7};
        float[] outerAngles={45,20,69,33,57,10,80};

        for (int i=0;i<outerCount[stage];i++)
        {
            string role=i==3?"Clinic":i%2==0?"HomeSlate":"HomeClay";
            Place(district,role,stage,role=="Clinic"?42:role=="HomeSlate"?16:14,18.55f,start+outerAngles[i]);
        }
    }

    private static float Next(System.Random random,float low,float high) => Mathf.Lerp(low,high,(float)random.NextDouble());

    private static void Streets(CBrush b)
    {
        b.Band(0,8.64f,.04f,0,360,108,32);
        b.Band(0,8.52f,.052f,0,360,108,35);
        b.Band(3.2f,7.60f,.059f,0,360,108,34);

        for (int row=0;row<6;row++)
        {
            float inner=2.65f+row*.82f;
            int count=26+row*7;

            for (int i=0;i<count;i++)
            {
                float a=(i+row*.5f)*360/count;
                b.Band(inner+.015f,inner+.80f,.068f,a+.12f,a+360f/count-.12f,3,(i+row)%5==0?35:34);
            }
        }

        for (int i=0;i<88;i++)
        {
            b.Band(7.58f,8.45f,.071f,i*360/88f+.12f,(i+1)*360/88f-.12f,2,i%4==0?33:35);
        }

        foreach (float r in new[]{12.65f,16.64f,20.72f})
        {
            b.Band(r-.53f,r+.53f,.054f,0,360,144,1);
            b.Band(r-.41f,r+.41f,.063f,0,360,144,34);

            for (int i=0;i<112;i++)
            {
                float a=i*360/112f;
                b.Band(r-.39f,r+.39f,.07f,a,a+.11f,1,33);
            }
        }

        for (int q=0;q<4;q++)
        {
            b.Pose(Vector3.zero,q*90);
            b.Box(0,0,28.8f,2.85f,.076f,40.4f,1);
            b.Box(0,.076f,28.8f,2.54f,.018f,40.4f,34);

            for (int i=0;i<44;i++)
            {
                b.Box(0,.094f,8.85f+i*.92f,2.5f,.011f,.025f,33);
            }

            foreach (float cross in new[]{8.77f,21.40f})
            {
                for (int n=-3;n<=3;n++)
                {
                    b.Box(n*.32f,.106f,cross,.19f,.009f,.56f,12);
                }
            }
        }

        b.Pose(Vector3.zero);
    }

    private static void Fence(CBrush b)
    {
        for (int i=0;i<96;i++)
        {
            float a=i*360/96f, mid=a+360/192f;

            if (Mathf.Abs(Mathf.DeltaAngle(mid,Mathf.Round(mid/90f)*90f))<4)
            {
                continue;
            }

            b.Pose(Polar(21.55f,a),a);
            b.Box(0,.02f,0,.25f,.72f,.30f,2);
            b.Box(0,.72f,0,.30f,.08f,.34f,1);
            b.Pose(Polar(21.55f,mid),mid);
            b.Box(0,.15f,0,1.43f,.15f,.15f,37);
            b.Box(0,.46f,0,1.43f,.17f,.17f,13);
        }

        b.Pose(Vector3.zero);
    }

    private static void Carrot(CBrush b)
    {
        b.Band(0,2.66f,.10f,0,360,60,32);
        b.Band(0,2.48f,.22f,0,360,60,1);
        b.Band(0,2.22f,.24f,0,360,60,18);
        b.Lathe(V(0,.20f,0),1.04f,.98f,3.80f,new[]{.08f,.28f,.47f,.64f,.80f,.94f,1f,.92f,0},11,24);
        b.Box(-.10f,2.70f,-.88f,.39f,.046f,.035f,25);
        b.Box(.16f,2.02f,-.71f,.27f,.044f,.035f,25);
        System.Random random=new System.Random(842);

        for (int i=0;i<8;i++)
        {
            float a=i*45+12;
            b.frame=Matrix4x4.TRS(V(0,3.79f,0),Quaternion.Euler(0,a,0)*Quaternion.Euler(24+i%3*12,0,0),Vector3.one);
            b.Lathe(Vector3.zero,.32f,.14f,1.68f+i%3*.23f,new[]{.14f,.65f,1f,.83f,.47f,0},7,new[]{27,29,28}[i%3]);
        }

        b.Pose(Vector3.zero);

        for (int i=0;i<34;i++)
        {
            Vector3 point=Polar(Next(random,1.12f,2.13f),i*137.5f)+Vector3.up*.24f;
            b.Lathe(point,.19f,.16f,.27f,new[]{.6f,1f,0},7,i%3==0?46:11);
        }
    }

    private static void Lanterns(CBrush b)
    {
        for (int i=0;i<8;i++)
        {
            b.Pose(Polar(6.75f,22.5f+i*45),i*45);
            b.Lathe(Vector3.zero,.16f,.16f,.20f,new[]{1f,1f,.6f},8,31);
            b.Box(0,.16f,0,.10f,1.34f,.10f,31);
            b.Box(0,1.48f,0,.32f,.08f,.32f,4);
            b.Box(0,1.56f,0,.24f,.29f,.24f,36);
            b.Lathe(V(0,1.85f,0),.24f,.24f,.17f,new[]{1f,.8f,0},4,4);
        }
    }

    private static void Meadow(Transform parent)
    {
        Texture2D ground=new Texture2D(512,512,TextureFormat.RGB24,true);
        Color[] pixels=new Color[512*512];
        Color shade=new Color(.51f,.53f,.34f), sun=new Color(.73f,.70f,.45f);

        for (int y=0;y<512;y++)
        {
            for (int x=0;x<512;x++)
            {
                float wash=.48f*Mathf.PerlinNoise(x*.025f,y*.025f)+.32f*Mathf.PerlinNoise(x*.072f,y*.077f)+.2f*Mathf.PerlinNoise(x*.28f,y*.22f);
                pixels[y*512+x]=Color.Lerp(shade,sun,Mathf.SmoothStep(0,1,(wash-.23f)*2));
            }
        }

        ground.SetPixels(pixels);
        ground.Apply();
        ground=Persist(ground,Root+"/Art/MeadowWash.asset");
        Material mat=new Material(landscapePaint);
        mat.SetTexture("_BaseMap",ground);
        mat=Persist(mat,Root+"/Art/Meadow.mat");
        Mesh plane=new Mesh {name="Meadow"};
        plane.vertices=new[]{V(-65,0,-65),V(-65,0,65),V(65,0,65),V(65,0,-65)};
        plane.uv=new[]{Vector2.zero,Vector2.up,Vector2.one,Vector2.right};
        plane.triangles=new[]{0,1,2,0,2,3};
        plane.RecalculateNormals();
        GameObject grass=Group("Ochre meadow",parent);
        grass.AddComponent<MeshFilter>().sharedMesh=Persist(plane,Root+"/Art/MeadowPlane.asset");
        grass.AddComponent<MeshRenderer>().sharedMaterial=mat;
    }

    private static void Tree(CBrush b,int variety)
    {
        System.Random random=new System.Random(46+variety);
        b.Lathe(Vector3.zero,.16f,.17f,1.65f,new[]{1f,.8f,.47f,.17f},7,4);
        int[] leaves=variety==0?new[]{22,23,57}:variety==1?new[]{20,21,46}:new[]{18,19,44};

        for (int i=0;i<10;i++)
        {
            float ring=i<7?.78f:.30f;
            Vector3 pos=Polar(ring,Next(random,-12,12)+i*137.5f);
            float y=i<7?Next(random,1.05f,1.44f):1.91f;
            b.frame=Matrix4x4.TRS(V(0,.55f,0),Quaternion.FromToRotation(Vector3.up,pos+Vector3.up*(y-.48f)),Vector3.one);
            b.Lathe(Vector3.zero,.075f,.08f,1.2f,new[]{1f,.8f,.45f},5,4);
            b.Pose(Vector3.zero);
            b.Lathe(pos+Vector3.up*y,Next(random,.45f,.79f),Next(random,.49f,.82f),Next(random,.82f,1.23f),new[]{.45f,1f,.91f,.55f,0},7,leaves[i%3],5);
        }
    }

    private static void Landscape(Transform parent)
    {
        System.Random random=new System.Random(1204);

        for (int i=0;i<260;i++)
        {
            float x=Next(random,-44,44), z=Next(random,-43,45);
            float r=Mathf.Sqrt(x*x+z*z);

            if (r<23.4f || (Mathf.Min(Mathf.Abs(x),Mathf.Abs(z))<2.3f && r<28))
            {
                continue;
            }

            int variety=random.Next(3);
            Part(parent,"Autumn grove","Grove"+variety,b=>Tree(b,variety),0,landscapePaint);
            Transform tree=parent.GetChild(parent.childCount-1);
            tree.localPosition=V(x,0,z);
            tree.localScale=Vector3.one*Next(random,.57f,1.40f);
            tree.localRotation=Quaternion.Euler(0,Next(random,0,360),0);
        }

        Part(parent,"Wildflowers and fallen leaves","MeadowScatter",b=>
        {
            for (int i=0;i<1950;i++)
            {
                Vector3 p=V(Next(random,-40,40),.012f,Next(random,-39,40));
                float r=p.magnitude;

                if (r<8.7f || (r<25 && Mathf.Min(Mathf.Abs(p.x),Mathf.Abs(p.z))<1.48f) || (r<22 && new[]{12.65f,16.64f,20.72f}.Any(lane=>Mathf.Abs(r-lane)<.55f)))
                {
                    continue;
                }

                for (int j=0;j<3;j++)
                {
                    Vector3 stem=p+V(Next(random,-.23f,.23f),0,Next(random,-.23f,.23f));
                    b.Pose(stem,Next(random,0,360));
                    float size=Next(random,.045f,.13f);
                    b.Quad(i%4==0?46:i%3==0?20:19,V(-size,0,0),V(0,.07f,size*.48f),V(size,.02f,0),V(0,.012f,-size*.47f));
                }
            }
        });

        Part(parent,"Granite outcrops","Outcrops",b=>
        {
            for (int i=0;i<65;i++)
            {
                float a=Next(random,0,360), r=Next(random,23.7f,43);
                Vector3 p=Polar(r,a);
                b.Pose(p,a);

                for (int k=0;k<3;k++)
                {
                    float s=Next(random,.24f,.81f);
                    b.Lathe(V(k*.58f,0,k*.16f),s,s*.78f,s*1.37f,new[]{.86f,1f,.68f,0},7,k%2==0?55:54,7);
                }
            }
        });
    }

    private static void Lighting()
    {
        RenderSettings.skybox=null;
        RenderSettings.ambientMode=AmbientMode.Trilight;
        RenderSettings.ambientSkyColor=new Color(.66f,.73f,.82f);
        RenderSettings.ambientEquatorColor=new Color(.56f,.53f,.44f);
        RenderSettings.ambientGroundColor=new Color(.36f,.32f,.27f);
        GameObject sun=Group("Harvest afternoon sun");
        Light light=sun.AddComponent<Light>();
        light.type=LightType.Directional;
        light.color=new Color(1,.95f,.86f);
        light.intensity=1.13f;
        light.shadows=LightShadows.Soft;
        light.shadowStrength=.72f;
        sun.transform.rotation=Quaternion.Euler(43,-38,0);
        RenderSettings.sun=light;
        GameObject rig=Group("Village overview");
        Camera camera=rig.AddComponent<Camera>();
        camera.tag="MainCamera";
        camera.clearFlags=CameraClearFlags.SolidColor;
        camera.backgroundColor=new Color(.63f,.61f,.43f);
        camera.orthographic=true;
        camera.orthographicSize=16.65f;
        camera.nearClipPlane=.3f;
        camera.farClipPlane=120;
        rig.transform.rotation=Quaternion.Euler(38,0,0);
        rig.transform.position=V(0,1.55f,0)-rig.transform.forward*35;
        rig.AddComponent<AudioListener>();
        UniversalAdditionalCameraData cameraData=camera.GetUniversalAdditionalCameraData();
        cameraData.renderPostProcessing=true;
        cameraData.antialiasing=AntialiasingMode.FastApproximateAntialiasing;
        VolumeProfile profile=ScriptableObject.CreateInstance<VolumeProfile>();
        string path=Root+"/Art/HarvestAfternoon.asset";
        VolumeProfile saved=AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);

        if (!saved)
        {
            AssetDatabase.CreateAsset(profile,path);
            Tonemapping tone=profile.Add<Tonemapping>();
            tone.mode.Override(TonemappingMode.Neutral);
            AssetDatabase.AddObjectToAsset(tone,profile);
            ColorAdjustments grade=profile.Add<ColorAdjustments>();
            grade.contrast.Override(5f);
            grade.saturation.Override(4f);
            AssetDatabase.AddObjectToAsset(grade,profile);
            Bloom bloom=profile.Add<Bloom>();
            bloom.intensity.Override(.08f);
            bloom.threshold.Override(1.05f);
            AssetDatabase.AddObjectToAsset(bloom,profile);
            EditorUtility.SetDirty(profile);
            saved=profile;
        }
        else
        {
            UnityEngine.Object.DestroyImmediate(profile);
        }

        Volume volume=Group("Harvest afternoon grade").AddComponent<Volume>();
        volume.isGlobal=true;
        volume.priority=2;
        volume.sharedProfile=saved;
    }

    public static string Build()
    {
        if (SceneManager.GetSceneByPath(ScenePath).isLoaded)
        {
            throw new InvalidOperationException("Close the autumn scene before rebuilding it.");
        }

        Meshes.Clear();
        Buildings.Clear();
        Directory.CreateDirectory(Root+"/Art");

        foreach (int level in Levels)
        {
            Directory.CreateDirectory(Root+"/Buildings/Level"+level.ToString("00"));
        }

        AssetDatabase.Refresh();
        Scene previous=SceneManager.GetActiveScene();
        Scene scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Additive);
        SceneManager.SetActiveScene(scene);

        try
        {
            Palette();

            for (int stage=0;stage<Levels.Length;stage++)
            {
                foreach (int accent in Liveries)
                {
                    Building("Hall",stage,accent);
                }

                Building("HomeClay",stage,14);
                Building("HomeSlate",stage,16);
                Building("Clinic",stage,42);
                Building("Lab",stage,40);
            }

            Transform grounds=Group("Village grounds").transform;
            Meadow(grounds);
            Part(grounds,"Ring lanes and four avenues","Streets",Streets,0,landscapePaint);
            Part(grounds,"Orchard fence and gateways","Perimeter",Fence);
            Part(grounds,"Giant carrot garden","HarvestCarrot",Carrot,0,landscapePaint);
            Part(grounds,"Plaza lanterns","PlazaLanterns",Lanterns);

            for (int q=0;q<4;q++)
            {
                float a=q*90+45;
                Part(grounds,"Roadside flower beds","AvenueBeds",b=>
                {
                    for (int side=-1;side<=1;side+=2)
                    {
                        foreach (float distance in new[]{13.55f,17.65f,19.75f})
                        {
                            b.Pose(V(side*1.92f,0,distance));
                            b.Box(0,0,0,.65f,.16f,1.12f,32);

                            for (int plant=0;plant<5;plant++)
                            {
                                Vector3 p=V((plant%2-.5f)*.25f,.15f,(plant-2)*.19f);
                                b.Lathe(p,.18f,.22f,.30f,new[]{.6f,1f,.5f,0},7,11);
                                b.Lathe(p+Vector3.up*.19f,.095f,.09f,.12f,new[]{.3f,1f,0},6,plant%2==0?46:38);
                            }
                        }
                    }
                });
                grounds.GetChild(grounds.childCount-1).localRotation=Quaternion.Euler(0,q*90,0);
                GardenProp(grounds,"Bench_Garden_01",Polar(4.25f,a)+Vector3.up*.09f,a,.85f,37);
                GardenProp(grounds,"Pumpkin_01",Polar(2.0f,a)+Vector3.up*.24f,a,1.25f,24);
            }

            Landscape(Group("Autumn woodland",grounds).transform);
            Transform milestones=Group("Village milestones").transform;

            for (int stage=0;stage<Levels.Length;stage++)
            {
                GameObject layout=Group("Level "+Levels[stage].ToString("00"),milestones);

                for (int q=0;q<4;q++)
                {
                    District(layout.transform,q,stage);
                }

                layout.SetActive(stage==3);
            }

            Lighting();
            AssetDatabase.SaveAssets();

            if (!EditorSceneManager.SaveScene(scene,ScenePath))
            {
                throw new IOException("Could not save "+ScenePath);
            }
        }
        finally
        {
            SceneManager.SetActiveScene(previous);
            EditorSceneManager.CloseScene(scene,true);
        }

        return Buildings.Count+" reusable buildings, six milestones in "+ScenePath;
    }
}

