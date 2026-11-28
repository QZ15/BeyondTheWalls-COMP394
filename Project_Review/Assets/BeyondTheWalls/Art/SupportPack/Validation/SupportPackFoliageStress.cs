using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Profiling;
public class SupportPackFoliageStress : MonoBehaviour {
 public Mesh[] meshes;public Material[] materials;public Matrix4x4[] meshTransforms;public Camera gameCamera;
 public string resultPath="F:/beyondthewalls_assets/_ASSET_PRODUCTION/UnitySupportPack_20261014/Checkpoints/Foliage_Stress.json";
 [Serializable] public class Phase {public int instances,frames,drawBatches,triangles,gameFrame;public double meanFrameMs,fps,elapsedSeconds;public long allocatedBytes,managedBytes;}
 [Serializable] public class Result {public bool completed;public string device,graphicsApi;public int width,height;public Phase[] phases;public string status;}
 class Batch {public int type;public Matrix4x4[] matrices;}
 List<Batch> batches=new List<Batch>();List<Phase> phases=new List<Phase>();int phaseIndex,frame,measured,instances;double seconds;bool done;RenderTexture target;
 void Start(){Application.runInBackground=true;QualitySettings.vSyncCount=0;Application.targetFrameRate=-1;target=new RenderTexture(1280,720,24);gameCamera.targetTexture=target;gameCamera.enabled=false;Build(10000);}
 void Build(int count){
  instances=count;batches.Clear();var rng=new System.Random(20261014);int types=meshes.Length;
  for(int t=0;t<types;t++){
   int remaining=count/types+(t<count%types?1:0);
   while(remaining>0){int size=Math.Min(1023,remaining);var arr=new Matrix4x4[size];for(int i=0;i<size;i++){var p=new Vector3((float)(rng.NextDouble()-.5)*80,0,(float)(rng.NextDouble()-.5)*80);float yaw=(float)rng.NextDouble()*360,scale=.8f+(float)rng.NextDouble()*.45f;arr[i]=Matrix4x4.TRS(p,Quaternion.Euler(0,yaw,0),Vector3.one*scale)*meshTransforms[t];}batches.Add(new Batch{type=t,matrices=arr});remaining-=size;}
  }frame=0;measured=0;seconds=0;
 }
 void Update(){
  foreach(var batch in batches){int t=batch.type;var rp=new RenderParams(materials[t]){camera=gameCamera,worldBounds=new Bounds(Vector3.zero,new Vector3(100,10,100)),shadowCastingMode=t==3?ShadowCastingMode.On:ShadowCastingMode.Off,receiveShadows=true};Graphics.RenderMeshInstanced(rp,meshes[t],0,batch.matrices,batch.matrices.Length);}
  gameCamera.Render();
  if(done)return;frame++;
  if(frame>60){seconds+=Time.unscaledDeltaTime;measured++;}
  if(frame%60==0)File.WriteAllText(resultPath+".progress",instances+" instances; phase frame "+frame+"; game frame "+Time.frameCount);
  if(measured<180)return;
  int triangles=0;foreach(var batch in batches)triangles+=(int)meshes[batch.type].GetIndexCount(0)/3*batch.matrices.Length;
  phases.Add(new Phase{instances=instances,frames=measured,drawBatches=batches.Count,triangles=triangles,gameFrame=Time.frameCount,meanFrameMs=seconds/measured*1000,fps=measured/seconds,elapsedSeconds=seconds,allocatedBytes=Profiler.GetTotalAllocatedMemoryLong(),managedBytes=GC.GetTotalMemory(false)});
  if(phaseIndex++==0){Build(30000);return;}
  done=true;var res=new Result{completed=true,device=SystemInfo.graphicsDeviceName,graphicsApi=SystemInfo.graphicsDeviceType.ToString(),width=target.width,height=target.height,phases=phases.ToArray(),status=phases[1].fps>=45?"PASS_EDITOR_SANITY":"NEEDS_OPTIMIZATION"};File.WriteAllText(resultPath,JsonUtility.ToJson(res,true));
  var previous=RenderTexture.active;RenderTexture.active=target;var tex=new Texture2D(target.width,target.height,TextureFormat.RGB24,false);tex.ReadPixels(new Rect(0,0,target.width,target.height),0,0);tex.Apply();File.WriteAllBytes("C:/Users/qasim/Documents/Codex/2026-10-14/files-pasted-by-the-user-project/outputs/FoliageStress_30000.png",tex.EncodeToPNG());RenderTexture.active=previous;Destroy(tex);
 }
 void OnGUI(){if(target!=null)GUI.DrawTexture(new Rect(0,0,Screen.width,Screen.height),target,ScaleMode.ScaleToFit,false);}
}
