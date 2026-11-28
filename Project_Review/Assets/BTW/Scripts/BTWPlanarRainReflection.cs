using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
namespace BTW {
[ExecuteAlways] public sealed class BTWPlanarRainReflection : MonoBehaviour {
    public int resolution=768;
    public int frameInterval=4;
    Camera mirror;RenderTexture texture;bool rendering;int lastFrame=-100;
    void OnEnable(){RenderPipelineManager.beginCameraRendering+=BeforeCamera;}
    void OnDisable(){RenderPipelineManager.beginCameraRendering-=BeforeCamera;if(mirror)DestroyImmediate(mirror.gameObject);if(texture)DestroyImmediate(texture);}
    void BeforeCamera(ScriptableRenderContext ctx,Camera camera){if(!Application.isPlaying||rendering||camera==mirror||camera.cameraType==CameraType.Reflection||camera.orthographic)return;if(Time.frameCount-lastFrame<frameInterval)return;RenderFor(camera);lastFrame=Time.frameCount;}
    public void RenderFor(Camera camera){if(!camera||rendering)return;rendering=true;try{
        if(!mirror){var o=new GameObject("RainReflectionCamera_Internal");o.hideFlags=HideFlags.HideAndDontSave;mirror=o.AddComponent<Camera>();mirror.enabled=false;}
        if(!texture||texture.width!=resolution){if(texture)DestroyImmediate(texture);texture=new RenderTexture(resolution,resolution,16,RenderTextureFormat.ARGBHalf);texture.Create();}
        float level=0;if(Physics.Raycast(camera.transform.position+Vector3.up,Vector3.down,out var hit,10,~(1<<2),QueryTriggerInteraction.Ignore))level=hit.point.y;
        var reflection=Matrix4x4.identity;reflection.m11=-1;reflection.m13=2*level;
        mirror.CopyFrom(camera);mirror.enabled=false;mirror.cameraType=CameraType.Reflection;mirror.cullingMask=camera.cullingMask&~(1<<2);mirror.targetTexture=texture;mirror.allowMSAA=false;mirror.useOcclusionCulling=false;mirror.transform.position=new Vector3(camera.transform.position.x,2*level-camera.transform.position.y,camera.transform.position.z);mirror.transform.rotation=Quaternion.Euler(-camera.transform.eulerAngles.x,camera.transform.eulerAngles.y,0);mirror.worldToCameraMatrix=camera.worldToCameraMatrix*reflection;
        Vector3 cp=mirror.worldToCameraMatrix.MultiplyPoint(new Vector3(0,level+.025f,0));Vector3 cn=mirror.worldToCameraMatrix.MultiplyVector(Vector3.up);Vector4 clip=new Vector4(cn.x,cn.y,cn.z,-Vector3.Dot(cp,cn));mirror.projectionMatrix=camera.CalculateObliqueMatrix(clip);mirror.GetUniversalAdditionalCameraData().renderPostProcessing=false;
        GL.invertCulling=true;RenderPipeline.SubmitRenderRequest(mirror,new UniversalRenderPipeline.SingleCameraRequest{destination=texture});GL.invertCulling=false;
        Shader.SetGlobalTexture("_BTWRainReflection",texture);Shader.SetGlobalMatrix("_BTWRainReflectionVP",GL.GetGPUProjectionMatrix(mirror.projectionMatrix,true)*mirror.worldToCameraMatrix);
    }finally{GL.invertCulling=false;rendering=false;}}
}
}
