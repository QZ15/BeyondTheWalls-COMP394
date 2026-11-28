using UnityEngine;
public sealed class V2PerformanceProfile:MonoBehaviour{
 int previousRate,previousVsync;float previousLod;bool previousBackground,set;
 void Awake(){previousRate=Application.targetFrameRate;previousVsync=QualitySettings.vSyncCount;previousLod=QualitySettings.lodBias;previousBackground=Application.runInBackground;Application.runInBackground=true;Application.targetFrameRate=Application.isEditor?-1:60;QualitySettings.vSyncCount=0;QualitySettings.lodBias=1;set=true;}
 void OnDisable(){if(!set)return;Application.targetFrameRate=previousRate;Application.runInBackground=previousBackground;QualitySettings.vSyncCount=previousVsync;QualitySettings.lodBias=previousLod;set=false;}
}
