using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.SceneManagement;

namespace BTW
{
    // The browser player keeps only the menu resident between chapters.
    public static class BTWWebChapters
    {
        [Serializable] public class Catalog { public string shared; public string[] chapters; }
        static AssetBundle common, chapter;
        static Catalog catalog;
        public static int Next { get; set; } = -1;
        static bool? streamedPlayer;
        public static bool Available => streamedPlayer ??= Application.platform == RuntimePlatform.WebGLPlayer &&
            SceneManager.sceneCountInBuildSettings == 1 && Application.CanStreamedLevelBeLoaded(BTWCampaign.Menu);

        public static IEnumerator FromMenu(int index, Action<string> status, Action<string> failed)
        {
            if (chapter) { chapter.Unload(true); chapter=null; }
            if (index<0)
            {
                if(common) {common.Unload(true);common=null;}
                yield break;
            }
            yield return Resources.UnloadUnusedAssets();
            string root=Application.streamingAssetsPath.TrimEnd('/')+"/Chapters/";
            if(catalog==null)
            {
                using var request=UnityWebRequest.Get(root+"catalog.json");
                yield return request.SendWebRequest();
                if(request.result!=UnityWebRequest.Result.Success){failed(request.error);yield break;}
                catalog=JsonUtility.FromJson<Catalog>(request.downloadHandler.text);
            }
            if(catalog?.chapters==null || catalog.chapters.Length!=BTWCampaign.Levels.Length)
            {catalog=null;failed("The chapter catalog could not be read.");yield break;}
            if (!common)
            {
                yield return Fetch(root+catalog.shared,"Loading shared assets",status,b=>common=b,failed);
                if(!common)yield break;
            }
            yield return Fetch(root+catalog.chapters[index],"Loading "+BTWCampaign.Titles[index],status,b=>chapter=b,failed);
            if(!chapter)yield break;
            string[] paths=chapter.GetAllScenePaths();
            if(paths.Length!=1 || System.IO.Path.GetFileNameWithoutExtension(paths[0])!=BTWCampaign.Levels[index])
            {chapter.Unload(true);chapter=null;failed("The selected chapter could not be opened.");yield break;}
            status("Entering "+BTWCampaign.Titles[index]);
            var operation=SceneManager.LoadSceneAsync(paths[0],LoadSceneMode.Single);
            if(operation==null){failed("Scene activation failed.");yield break;}
            yield return operation;
        }

        static IEnumerator Fetch(string url,string label,Action<string> status,Action<AssetBundle> assign,Action<string> failed)
        {
            using var request=UnityWebRequestAssetBundle.GetAssetBundle(url);
            var download=request.SendWebRequest();
            int last=-1;
            while(!download.isDone)
            {
                int percent=Mathf.RoundToInt(request.downloadProgress*100);
                if(percent!=last){last=percent;status(label+"   "+percent+"%");}
                yield return null;
            }
            if(request.result!=UnityWebRequest.Result.Success){failed(request.error);yield break;}
            var bundle=DownloadHandlerAssetBundle.GetContent(request);
            if(!bundle){failed("The chapter download was incomplete.");yield break;}
            assign(bundle);
        }
    }
}
