using UnityEngine;
using UnityEngine.Rendering;
namespace BTW.OccupiedDraft {
[ExecuteAlways] public sealed class DraftGroundCover : MonoBehaviour {
 public Mesh mesh; public Material material; public Vector3[] positions; public Vector3[] scales; public float[] rotations; public float distance=58;
 Matrix4x4[][] batches; Vector3[] centres; Bounds[] batchBounds;
 void OnEnable(){batches=null;}
 void Build(){if(positions==null)return;int count=Mathf.CeilToInt(positions.Length/256f);batches=new Matrix4x4[count][];centres=new Vector3[count];batchBounds=new Bounds[count];for(int b=0;b<count;b++){int n=Mathf.Min(256,positions.Length-b*256);batches[b]=new Matrix4x4[n];Vector3 c=Vector3.zero;for(int i=0;i<n;i++){int k=b*256+i;batches[b][i]=Matrix4x4.TRS(positions[k],Quaternion.Euler(0,rotations[k],0),scales[k]);c+=positions[k];if(i==0)batchBounds[b]=new Bounds(positions[k],Vector3.one*3);else batchBounds[b].Encapsulate(new Bounds(positions[k],Vector3.one*3));}centres[b]=c/n;}}
 void LateUpdate(){if(!mesh||!material||positions==null)return;if(batches==null)Build();var camera=Camera.main;if(!camera)return;for(int i=0;i<batches.Length;i++){if(Vector3.Distance(camera.transform.position,batchBounds[i].ClosestPoint(camera.transform.position))>distance)continue;var rp=new RenderParams(material){shadowCastingMode=ShadowCastingMode.Off,receiveShadows=true,worldBounds=batchBounds[i]};Graphics.RenderMeshInstanced(rp,mesh,0,batches[i]);}}
}
}

