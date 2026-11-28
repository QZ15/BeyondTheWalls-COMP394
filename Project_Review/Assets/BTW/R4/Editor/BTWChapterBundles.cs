using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using BTW;
using UnityEditor;
using UnityEngine;

internal static class BTWChapterBundles
{
    public static Dictionary<string,string> Build(string staging,string[] scenes)
    {
        Directory.CreateDirectory(staging);
        var use=new Dictionary<string,int>();
        foreach(var scene in scenes)
            foreach(var path in AssetDatabase.GetDependencies(scene,true).Distinct())
                if(path.StartsWith("Assets/") && !path.Contains("/Editor/") && !path.Contains("/Resources/") &&
                    !path.EndsWith(".unity") && !path.EndsWith(".cs"))
                    use[path]=use.TryGetValue(path,out int count) ? count+1 : 1;
        bool Shareable(string path)
        {
            Type t=AssetDatabase.GetMainAssetTypeAtPath(path);
            return t!=null && t!=typeof(DefaultAsset) && t!=typeof(MonoScript) &&
                (typeof(Texture).IsAssignableFrom(t) || t==typeof(Material) || t==typeof(Shader) ||
                t==typeof(GameObject) || t==typeof(AudioClip) || t==typeof(TerrainLayer) ||
                typeof(RuntimeAnimatorController).IsAssignableFrom(t));
        }
        var shared=use.Where(p=>p.Value>1 && Shareable(p.Key)).Select(p=>p.Key).OrderBy(p=>p).ToArray();
        var map=new List<AssetBundleBuild>{new AssetBundleBuild{assetBundleName="common",assetNames=shared}};
        for(int i=0;i<scenes.Length;i++)
            map.Add(new AssetBundleBuild{assetBundleName="chapter"+(i+1),assetNames=new[]{scenes[i]}});
        var manifest=BuildPipeline.BuildAssetBundles(staging,map.ToArray(),BuildAssetBundleOptions.ChunkBasedCompression |
            BuildAssetBundleOptions.StrictMode,BuildTarget.WebGL);
        if (!manifest) throw new InvalidOperationException("Chapter content build failed.");
        return manifest.GetAllAssetBundles().ToDictionary(name=>name, name=>manifest.GetAssetBundleHash(name).ToString());
    }

    public static void Publish(string staging,string output,Dictionary<string,string> hashes)
    {
        string dest=Path.Combine(output,"StreamingAssets/Chapters");Directory.CreateDirectory(dest);
        string Pack(string name)
        {
            string file=name+"-"+hashes[name]+".bundle.gz";
            string final=Path.Combine(dest,file);
            using(var source=File.OpenRead(Path.Combine(staging,name)))
            using(var sink=File.Create(final))
            using(var gzip=new GZipStream(sink,System.IO.Compression.CompressionLevel.Fastest))
                source.CopyTo(gzip);
            return file;
        }
        var catalog=new BTWWebChapters.Catalog {shared=Pack("common"),chapters=Enumerable.Range(1,3).Select(i=>Pack("chapter"+i)).ToArray()};
        File.WriteAllText(Path.Combine(dest,"catalog.json"),JsonUtility.ToJson(catalog,true));
        var current=new HashSet<string>(catalog.chapters){catalog.shared};
        foreach(var oldBundle in Directory.GetFiles(dest,"*.bundle.gz"))
        {
            var name=Path.GetFileName(oldBundle);
            if (!current.Contains(name) && System.Text.RegularExpressions.Regex.IsMatch(name,
                @"^(common|chapter[1-3])-[a-f0-9]{32}\.bundle\.gz$")) File.Delete(oldBundle);
        }
        string licenses=Path.Combine(output,"Licenses");
        Directory.CreateDirectory(licenses);
        File.Copy("Assets/BTW/R4/Audio/R4.1 Footstep Credits.txt",Path.Combine(licenses,"R4.1 Footstep Credits.txt"),true);
        const string characters="Assets/BTW/Level01/OccupiedVillage/Production02/Characters/";
        foreach (var credit in new[]{"Humanoids CC0 License.txt","Quaternius UAL CC0 License.txt","Character Sources.md"})
            File.Copy(characters+credit,Path.Combine(licenses,credit),true);
    }
}
