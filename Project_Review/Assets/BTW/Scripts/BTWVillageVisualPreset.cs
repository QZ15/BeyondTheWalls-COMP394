using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace BTW
{
    [RequireComponent(typeof(Camera))]
    public sealed class BTWVillageVisualPreset : MonoBehaviour
    {
        public Volume grade;
        public bool cinematic;
        public UniversalRenderPipelineAsset profilePipeline;
        public int balancedRenderer = -1, cinematicRenderer = -1;
        public float balancedBloom = .078f, cinematicBloom = .14f;
        UniversalAdditionalCameraData cameraData;
        Bloom bloom;

        void Awake()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            if (profilePipeline && !UsesProfile(QualitySettings.renderPipeline))
            {
                for (int i = 0; i < QualitySettings.names.Length; i++)
                {
                    if (!UsesProfile(QualitySettings.GetRenderPipelineAssetAt(i))) continue;
                    QualitySettings.SetQualityLevel(i, true);
                    break;
                }
            }
#endif
            cameraData = GetComponent<Camera>().GetUniversalAdditionalCameraData();
            if (grade) grade.profile.TryGet(out bloom);
            ApplyPreset();
        }

        bool UsesProfile(RenderPipelineAsset pipeline) => pipeline && profilePipeline &&
            (pipeline == profilePipeline || (BTWWebChapters.Available && pipeline.name == profilePipeline.name));

        void Update()
        {
            if (Keyboard.current == null || !Keyboard.current.f6Key.wasPressedThisFrame) return;
            cinematic = !cinematic;
            ApplyPreset();
        }

        public void SetCinematic(bool value) { cinematic = value; ApplyPreset(); }

        void ApplyPreset()
        {
            bool fullCinematic = cinematic;
#if UNITY_WEBGL && !UNITY_EDITOR
            // Keep the browser's render graph and AA targets stable during a quality change.
            fullCinematic = false;
#endif
            cameraData.SetRenderer(UsesProfile(QualitySettings.renderPipeline)
                ? (fullCinematic ? cinematicRenderer : balancedRenderer) : -1);
            cameraData.antialiasing = fullCinematic
                ? AntialiasingMode.SubpixelMorphologicalAntiAliasing
                : AntialiasingMode.FastApproximateAntialiasing;
            if (!bloom) return;
            bloom.highQualityFiltering.value = fullCinematic;
            bloom.intensity.value = cinematic ? cinematicBloom : balancedBloom;
        }
    }
}
