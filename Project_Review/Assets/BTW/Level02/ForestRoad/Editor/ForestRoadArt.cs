using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

internal static partial class ForestRoadBuilder
{
    const string Support = "Assets/BeyondTheWalls/Art/SupportPack";
    const string Reference = "Assets/BeyondTheWalls/Art/ReferenceExpansionPack";
    const string Nature = "Assets/TerrainDemoScene_HDRP/Prefabs";
    const string ThirdParty = "Assets/BTW/Prefabs/ThirdParty/PolyHaven";
    const string Source = "Assets/BTW/Prefabs/SourceKit";
    static System.Random vegetation;

    static Material LocalLit(string name, Material source, Color tint)
    {
        var material = source ? new Material(source) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
        material.name=name;
        material.SetColor("_BaseColor", tint);
        material.enableInstancing=true;
        return Persist(material,Home+"/Materials/"+name+".mat");
    }

    static Material ConvertMaterial(Material original, bool needle)
    {
        string GetKey(string[] supported) => supported.FirstOrDefault(key=>original.GetTexturePropertyNames().Contains(key) && original.GetTexture(key));
        string colorKey = GetKey(new[]{"_BaseColorMap","_MainTex","Texture2D_589E2359"});
        string normalKey = GetKey(new[]{"_BumpMap","_NormalMap","Texture2D_D8D2DDB3"});
        var material = new Material(Shader.Find("Universal Render Pipeline/Lit"))
        {
            name="Forest "+original.name, enableInstancing=true
        };
        if (colorKey != null) material.SetTexture("_BaseMap",original.GetTexture(colorKey));
        if (normalKey != null)
        {
            material.SetTexture("_BumpMap",original.GetTexture(normalKey));
            material.SetFloat("_BumpScale",needle ? .45f : .85f);
            material.EnableKeyword("_NORMALMAP");
        }
        material.SetColor("_BaseColor",needle ? new Color(.94f,.96f,.78f) :
            original.name.Contains("Bark") ? new Color(.77f,.72f,.64f) : new Color(.71f,.72f,.65f));
        material.SetFloat("_Smoothness",needle ? .19f : .24f);
        if (needle)
        {
            material.SetFloat("_AlphaClip",1);
            material.SetFloat("_Cull",(float)CullMode.Off);
            material.SetFloat("_Cutoff",.27f);
            material.EnableKeyword("_ALPHATEST_ON");
            material.SetOverrideTag("RenderType","TransparentCutout");
            material.renderQueue=(int)RenderQueue.AlphaTest;
        }
        return Persist(material,Home+"/Materials/"+material.name+".mat");
    }

    static GameObject ConvertVariant(string originalPath, string name, bool pine)
    {
        var original=AssetDatabase.LoadAssetAtPath<GameObject>(originalPath);
        var instance=(GameObject)PrefabUtility.InstantiatePrefab(original);
        instance.transform.SetPositionAndRotation(Vector3.zero,Quaternion.identity);
        instance.name=name;
        var converted=new Dictionary<Material,Material>();
        var lod=instance.GetComponentInChildren<LODGroup>();
        if (pine && lod)
        {
            var levels=lod.GetLODs();
            for (int i=3;i<levels.Length;i++)
                foreach (var renderer in levels[i].renderers) if (renderer) renderer.gameObject.SetActive(false);
            lod.SetLODs(new[]{
                new LOD(.21f, levels[0].renderers), new LOD(.095f,levels[1].renderers), new LOD(.012f,levels[2].renderers)});
        }
        foreach (var renderer in instance.GetComponentsInChildren<Renderer>())
        {
            var mats = renderer.sharedMaterials;
            for (int i=0;i<mats.Length;i++)
            {
                var m=mats[i];
                if (!m) continue;
                if (!converted.TryGetValue(m,out var target))
                    converted[m]=target=ConvertMaterial(m,pine && !m.name.Contains("Bark") && !m.name.Contains("Cap"));
                mats[i]=target;
            }
            renderer.sharedMaterials=mats;
            renderer.shadowCastingMode=pine ? ShadowCastingMode.Off : ShadowCastingMode.On;
        }
        var prefab=PrefabUtility.SaveAsPrefabAsset(instance,Home+"/Prefabs/"+name+".prefab");
        Object.DestroyImmediate(instance);
        return prefab;
    }

    static GameObject Place(GameObject prefab, Transform group, Vector3 point, float yaw=0, float scale=1,
        bool collision=true, bool shadows=true)
    {
        var item=(GameObject)PrefabUtility.InstantiatePrefab(prefab,group);
        item.transform.SetPositionAndRotation(point,Quaternion.Euler(0,yaw,0));
        item.transform.localScale=Vector3.one*scale;
        if (!collision)
            foreach (var col in item.GetComponentsInChildren<Collider>()) col.enabled=false;
        if (!shadows)
            foreach (var rend in item.GetComponentsInChildren<Renderer>()) rend.shadowCastingMode=ShadowCastingMode.Off;
        return item;
    }

    static GameObject Prop(string path, Transform group, Vector3 p, float yaw=0, float scale=1,
        bool collision=true, bool shadows=true)
    {
        var asset=AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (!asset) throw new FileNotFoundException(path);
        return Place(asset,group,p,yaw,scale,collision,shadows);
    }

    static Bounds VisualBounds(GameObject gameObject)
    {
        var renderers = gameObject.GetComponentsInChildren<Renderer>();
        var bounds = renderers[0].bounds;
        foreach (var renderer in renderers.Skip(1)) bounds.Encapsulate(renderer.bounds);
        return bounds;
    }

    static BoxCollider Collision(string name, Transform parent, Vector3 localPos, Vector3 size, bool trigger=false)
    {
        var box=Group(name,parent);
        box.transform.localPosition=localPos;
        var volume=box.AddComponent<BoxCollider>();
        volume.size=size;
        volume.isTrigger=trigger;
        return volume;
    }

    static GameObject Landmark(string name, Dictionary<string,Material> materials)
    {
        string assetPath=Home+"/Models/"+name+".fbx";
        if (AssetImporter.GetAtPath(assetPath) is ModelImporter importer && !importer.generateSecondaryUV)
        {
            importer.generateSecondaryUV=true;
            importer.SaveAndReimport();
        }
        var root=Group(name);
        var model=Prop(assetPath,root.transform,Vector3.zero);
        foreach (var rend in model.GetComponentsInChildren<Renderer>())
            rend.sharedMaterials=rend.sharedMaterials.Select(m=>materials[m.name]).ToArray();
        if (name=="Forest Timber Bridge")
        {
            var deck=Collision("Continuous deck collider · wood",root.transform,new Vector3(0,-.10f,0),new Vector3(3.18f,.20f,8.17f));
            deck.gameObject.AddComponent<BTW.BTWSurfaceAudio>().surface=BTW.BTWStepSurface.Wood;
            foreach (float x in new[]{-1.51f,1.51f})
                Collision("Continuous railing collider",root.transform,new Vector3(x,.60f,0),new Vector3(.17f,1.20f,8.16f));
        }
        else if (name=="Forester Shelter")
        {
            var front=model.GetComponentsInChildren<Transform>().Single(t=>t.name=="PorchFront");
            if (front.position.z>0) model.transform.localRotation=Quaternion.Euler(0,180,0);
            Collision("Closed shelter shell",root.transform,new Vector3(0,1.26f,.08f),new Vector3(7.18f,2.6f,3.60f));
            Collision("Porch deck",root.transform,new Vector3(0,.273f,-2.3f),new Vector3(7.32f,.23f,1.0f))
                .gameObject.AddComponent<BTW.BTWSurfaceAudio>().surface=BTW.BTWStepSurface.Wood;
            Collision("Porch step",root.transform,new Vector3(0,.17f,-2.90f),new Vector3(2.63f,.24f,.44f))
                .gameObject.AddComponent<BTW.BTWSurfaceAudio>().surface=BTW.BTWStepSurface.Wood;
            Collision("Lower porch step",root.transform,new Vector3(0,.089f,-3.19f),new Vector3(2.70f,.18f,.35f))
                .gameObject.AddComponent<BTW.BTWSurfaceAudio>().surface=BTW.BTWStepSurface.Wood;
            foreach (float x in new[]{-3.54f,-1.46f,1.72f,3.54f})
                Collision("Porch post",root.transform,new Vector3(x,1.42f,-2.70f),new Vector3(.19f,2.37f,.19f));
        }
        var prefab=PrefabUtility.SaveAsPrefabAsset(root,Home+"/Prefabs/"+name+".prefab");
        Object.DestroyImmediate(root);
        return prefab;
    }

    static Dictionary<string,Material> LandmarkMaterials()
    {
        var wood=AssetDatabase.LoadAssetAtPath<Material>(Support+"/Materials/BTW_Wood_Rough.mat");
        var stone=AssetDatabase.LoadAssetAtPath<Material>(Reference+"/Materials/BTW_Limestone_Baked.mat");
        var iron=AssetDatabase.LoadAssetAtPath<Material>(Support+"/Materials/BTW_Metal_Dark.mat");
        var m=new Dictionary<string,Material>{
            ["Timber"]=LocalLit("Weathered framing",wood,new Color(.65f,.57f,.46f)),
            ["Deck"]=LocalLit("Split pale timber",wood,new Color(.91f,.82f,.67f)),
            ["DeckDark"]=LocalLit("Weathered boards",wood,new Color(.72f,.65f,.51f)),
            ["Roof"]=LocalLit("Silvered roof shakes",wood,new Color(.68f,.66f,.56f)),
            ["Iron"]=iron,
            ["Stone"]=stone,
            ["Deep"]=LocalLit("Char and recesses",null,new Color(.075f,.060f,.045f)),
            ["Embers"]=LocalLit("Live coals",null,new Color(.87f,.25f,.055f)),
            ["Flame"]=LocalLit("Campfire core",null,new Color(.97f,.54f,.12f))};
        foreach (var id in new[]{"Embers","Flame"})
        {
            m[id].EnableKeyword("_EMISSION");
            m[id].SetColor("_EmissionColor",id=="Flame" ? new Color(3.4f,1.03f,.17f) : new Color(1.6f,.22f,.031f));
            EditorUtility.SetDirty(m[id]);
        }
        return m;
    }

    static void CampCanvas(GameObject tent,string materialName,Color tint)
    {
        Material canvas=null;
        foreach (var renderer in tent.GetComponentsInChildren<Renderer>())
        {
            var materials=renderer.sharedMaterials;
            for (int i=0;i<materials.Length;i++)
            {
                if (!materials[i] || !materials[i].name.Contains("Canvas_Tent")) continue;
                if (!canvas)
                {
                    canvas=LocalLit(materialName,materials[i],tint);
                    canvas.SetFloat("_Smoothness",.10f);
                    canvas.SetFloat("_Metallic",0f);
                    canvas.SetTexture("_MetallicGlossMap",null);
                    canvas.DisableKeyword("_METALLICSPECGLOSSMAP");
                    EditorUtility.SetDirty(canvas);
                }
                materials[i]=canvas;
            }
            renderer.sharedMaterials=materials;
        }
    }

    static float Random(float min,float max) => Mathf.Lerp(min,max,(float)vegetation.NextDouble());

    static void Woodland(Transform group)
    {
        vegetation=new System.Random(1545);
        var pines="ABCD".Select(id=>ConvertVariant($"{Nature}/Trees/Pines/Pine_{id}/Pine_{id}.prefab","Forest pine "+id,true))
            .Append(ConvertVariant(Nature+"/Trees/Conifer/Conifer.prefab","Forest conifer",true)).ToArray();
        var stones=new[]{"Rock_D","Rock_Overgrown_D","Rock_B_01","Rock_C_01","Rock_A_01"}
            .Select(id=>ConvertVariant(Nature+"/Rocks/"+id+".prefab","Forest "+id,false)).ToArray();
        var trees=Group("Pine groves · editable LOD prefab variants",group).transform;
        var shore=Group("Riverbanks · bedrock, moss and shale",group).transform;
        var perimeter=Group("Woodland edges · bedrock and approach cover",group).transform;
        var understory=Group("Understory · ferns, shrubs and trampled grass",group).transform;

        GameObject Stone(Transform field, Vector2 where, int kind, float scale, float angle, float sink, bool solid)
        {
            var stone=Place(stones[kind],field,At(where,sink),angle,scale,false);
            if (solid)
            {
                var renderers=stone.GetComponentInChildren<LODGroup>().GetLODs()[0].renderers;
                var meshes=renderers.Select(r=>r.GetComponent<MeshFilter>()).Where(filter=>filter && filter.sharedMesh);
                foreach (var mesh in meshes)
                {
                    var collider=mesh.gameObject.GetComponents<MeshCollider>().FirstOrDefault(c=>c.sharedMesh==mesh.sharedMesh)
                        ?? mesh.gameObject.AddComponent<MeshCollider>();
                    collider.sharedMesh=mesh.sharedMesh;
                    collider.enabled=true;
                }
            }
            return stone;
        }

        foreach (var bank in new[]{South,North})
        {
            bool north=bank==North;
            for (float x=-31.5f;x<32;x+=Random(2.13f,3.03f))
            {
                if (Mathf.Abs(x)<3.25f) continue;
                float z=LineZ(bank,x)+(north?1:-1)*Random(.46f,.80f);
                var center=new Vector2(x,z);
                if (Distance(center,Route)<3.3f) continue;
                Stone(shore,center,vegetation.Next(0,2),Random(.20f,.34f),Random(-28,30),Random(-.48f,-.24f),true);
                var edge=new Vector2(x+Random(-.48f,.48f),z+(north?-1:1)*Random(.32f,.78f));
                Stone(shore,edge,vegetation.Next(2,5),Random(.65f,1.86f),Random(0,360),-.06f,false);
            }
        }

        var outcrops=new[]
        {
            (Map(539,780),1,.42f,32f), (Map(685,776),1,.43f,-23f),
            (Map(466,706),0,.47f,78f), (Map(468,639),1,.35f,60f), (Map(497,586),0,.36f,35f),
            (Map(773,611),1,.36f,-38f), (Map(779,696),0,.43f,-65f),
            (Map(558,477),0,.35f,29f), (Map(748,493),1,.32f,-27f),
            (Map(561,386),1,.38f,56f), (Map(593,359),0,.30f,-32f),
            (Map(557,311),1,.44f,12f), (Map(545,269),0,.48f,59f), (Map(573,218),1,.33f,52f),
            (Map(904,328),1,.51f,14f), (Map(941,270),0,.38f,64f), (Map(951,192),0,.33f,-11f),
            (Map(704,113),1,.35f,11f), (Map(779,103),0,.47f,9f),
            (Map(990,107),0,.35f,-73f), (Map(920,130),1,.27f,-48f),
            (new Vector2(3.35f,8.35f),1,.31f,-20f), (new Vector2(6.8f,6.2f),0,.30f,24f), (new Vector2(7.65f,12.1f),1,.25f,-30f),
            (new Vector2(-2.8f,-7.1f),1,.30f,13f), (new Vector2(-2.55f,-30.8f),1,.53f,12f), (new Vector2(-2.55f,-30.8f),1,.53f,12f)
        };
        foreach (var (pos,kind,scale,yaw) in outcrops)
            Stone(perimeter,pos,kind,scale,yaw,-.38f,true);
        for (int i=0;i<Outline.Length;i++)
        {
            Vector2 a=Outline[i], b=Outline[(i+1)%Outline.Length];
            int pieces=Mathf.CeilToInt(Vector2.Distance(a,b)/3.7f);
            for (int n=0;n<pieces;n++)
            {
                Vector2 point=Vector2.Lerp(a,b,(n+.5f)/pieces);
                if (Distance(point,Route)<2.8f || Shore(point)<.65f) continue;
                var piece=Stone(perimeter,point,vegetation.Next(0,2),Random(.28f,.48f),
                    Mathf.Atan2(-(b-a).y,(b-a).x)*Mathf.Rad2Deg+Random(-22,22),Random(-.65f,-.35f),true);
                piece.name="Perimeter rock shelf";
            }
        }

        var stands = new[]{
            (Map(360,252),5.4f,14), (Map(461,164),5.5f,12), (Map(615,102),4.2f,10),
            (Map(452,337),5.9f,15),(Map(306,352),4.4f,8),(Map(1007,180),5.2f,14),
            (Map(1022,323),6.1f,15),(Map(874,100),4.3f,8), (Map(778,347),5.2f,10),
            (Map(350,568),6.5f,16),(Map(350,690),6.0f,14),(Map(460,816),5.1f,14),
            (Map(920,592),7.3f,18),(Map(854,727),5.6f,14),(Map(754,826),6.1f,13),
            (Map(297,503),4.3f,8), (Map(1006,537),4.3f,8)
        };
        var planted=new List<Vector2>();
        foreach (var (center,spread,count) in stands)
        {
            var copse=Group("Pine copse",trees).transform;
            for (int sample=0, placed=0;sample<count*5 && placed<count;sample++)
            {
                float a=Random(0,Mathf.PI*2); float d=spread*Mathf.Sqrt(Random(0,1));
                Vector2 pos=center+new Vector2(Mathf.Cos(a),Mathf.Sin(a))*d;
                if (!Inside(pos) || Shore(pos)<1.24f || Distance(pos,Route)<3.0f ||
                    Ellipse(pos,Camp,9.65f,5.95f)<1 || Ellipse(pos,Shelter,11.2f,6.25f)<1 ||
                    planted.Any(t=>(t-pos).sqrMagnitude<2.22f)) continue;
                int family=placed%3==0 ? 4 : vegetation.Next(4);
                float size = family<2 ? Random(.25f,.48f) : family==4 ? Random(.29f,.58f) : Random(.32f,.62f);
                bool shadow=placed<3 && Distance(pos,Route)<10f;
                var tree=Place(pines[family],copse,At(pos,-.20f),Random(0,360),size,Distance(pos,Route)<9,true);
                if (shadow)
                    foreach (var rend in tree.GetComponentsInChildren<LODGroup>().SelectMany(l=>l.GetLODs()[0].renderers))
                        rend.shadowCastingMode=ShadowCastingMode.On;
                planted.Add(pos);
                placed++;
            }
        }
        var backdrop=Group("Outer tree silhouettes · no gameplay collision",trees).transform;
        foreach (var (x,z) in new[]{(-33f,-22f),(-35f,-10f),(-34f,9f),(-34f,22f),(-22f,33f),(-9f,34f),
            (5f,34f),(27f,33f),(33f,22f),(35f,12f),(34f,-11f),(30f,-24f),(17f,-31f),(-15f,-34f)})
        {
            for (int j=0;j<3;j++)
            {
                var pos=new Vector2(x+Random(-2.3f,2.3f),z+Random(-2.2f,2.2f));
                if (Shore(pos)<1.20f || Inside(pos)) continue;
                Place(pines[j%2==0 ? 4 : vegetation.Next(4)],backdrop,At(pos,-.22f),Random(0,360),Random(.28f,.50f),false,false);
            }
        }
        var shrubPaths=new[]{
            Reference+"/Prefabs/Nature/BTW_NAT_ShrubCluster_A.prefab",
            Reference+"/Prefabs/Nature/BTW_NAT_BushCluster_A.prefab",
            "Assets/BeyondTheWalls/Art/Prefabs/Vegetation/FOL_BeechFern_A.prefab",
            "Assets/BeyondTheWalls/Art/FoliageVehicleRefinement_20261015/TerrainPainting/BTW_RF_Grass_PathEdge_A_Paint.prefab",
            "Assets/BeyondTheWalls/Art/FoliageVehicleRefinement_20261015/TerrainPainting/BTW_RF_Grass_TuftedClump_B_Paint.prefab"
        };
        for (int i=0;i<306;i++)
        {
            var anchor=i%3==0 ? planted[vegetation.Next(planted.Count)] : Route[vegetation.Next(Route.Length)];
            float phi=Random(0,Mathf.PI*2), distance=Random(.8f,6.8f);
            var pos=anchor+new Vector2(Mathf.Cos(phi),Mathf.Sin(phi))*distance;
            if (!Inside(pos) || Distance(pos,Route)<1.58f || Shore(pos)<.38f ||
                terrain.terrainData.GetSteepness((pos.x-TerrainLeft)/TerrainSize,(pos.y-TerrainSouth)/TerrainSize)>34f) continue;
            bool clearing=Ellipse(pos,Camp,8.55f,5.27f)<.91f || Ellipse(pos,Shelter,10.1f,5.8f)<.90f;
            int index=clearing ? vegetation.Next(3,5) : vegetation.Next(0,5);
            Prop(shrubPaths[index],understory,At(pos,-.03f),Random(0,360),Random(.60f,1.22f),false,false);
        }
    }
}
