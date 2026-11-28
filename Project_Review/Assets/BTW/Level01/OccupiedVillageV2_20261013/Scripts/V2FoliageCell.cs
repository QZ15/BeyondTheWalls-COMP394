using System;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Serialized world-space foliage batches. Plants share validated meshes and materials;
/// no plant GameObjects, collider generation, material cloning, or mesh CPU copies.
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
public sealed class V2FoliageCell : MonoBehaviour
{
    [Serializable]
    public sealed class Batch
    {
        public string species;
        public Mesh mesh;
        public Material material;
        public Matrix4x4[] matrices;
        public Bounds bounds;
        public float drawDistance;
        public int trianglesPerInstance;

        [NonSerialized] internal Matrix4x4[] visible;
        [NonSerialized] internal Vector3[] centers;
        [NonSerialized] internal float[] radii;
    }

    [SerializeField] private Batch[] batches = new Batch[0];
    [SerializeField] private Bounds worldBounds;
    [NonSerialized] private Plane[] frustum = new Plane[6];
    [NonSerialized] private bool warned;
    [NonSerialized] public int lastVisibleInstances;
    [NonSerialized] public long lastVisibleTriangles;
    [NonSerialized] public int lastDrawCalls;
    [NonSerialized] public string lastCameraName;

    public int TotalInstances
    {
        get
        {
            int count = 0;
            foreach (var batch in batches)
                if (batch != null && batch.matrices != null) count += batch.matrices.Length;
            return count;
        }
    }

    public void AddBatch(string species, Mesh mesh, Material material,
        Matrix4x4[] matrices, Bounds bounds, float drawDistance, int triangles)
    {
        if (mesh == null || material == null || matrices == null ||
            matrices.Length == 0 || matrices.Length > 1023 || mesh.subMeshCount != 1)
            throw new ArgumentException("Foliage batch needs one shared submesh and 1-1023 matrices.");
        if (!material.enableInstancing)
            throw new ArgumentException("Validated foliage material has instancing disabled.");
        Array.Resize(ref batches, batches.Length + 1);
        batches[batches.Length - 1] = new Batch
        {
            species = species, mesh = mesh, material = material, matrices = matrices,
            bounds = bounds, drawDistance = drawDistance, trianglesPerInstance = triangles
        };
        if (batches.Length == 1) worldBounds = bounds;
        else worldBounds.Encapsulate(bounds);
        Prepare(batches[batches.Length - 1]);
    }

    private void OnEnable()
    {
        if (frustum == null || frustum.Length != 6) frustum = new Plane[6];
        RenderPipelineManager.beginCameraRendering += BeginCameraRendering;
        Camera.onPreCull += BeforeBuiltInCamera;
    }

    private void OnDisable()
    {
        RenderPipelineManager.beginCameraRendering -= BeginCameraRendering;
        Camera.onPreCull -= BeforeBuiltInCamera;
    }

    private void OnValidate()
    {
        if (batches == null) batches = new Batch[0];
        foreach (var batch in batches)
        {
            if (batch == null) continue;
            batch.visible = null;
            batch.centers = null;
            batch.radii = null;
        }
    }

    private void BeginCameraRendering(ScriptableRenderContext context, Camera camera)
    {
        if (GraphicsSettings.currentRenderPipeline != null) Render(camera);
    }

    private void BeforeBuiltInCamera(Camera camera)
    {
        if (GraphicsSettings.currentRenderPipeline == null) Render(camera);
    }

    private static void Prepare(Batch batch)
    {
        if (batch == null || batch.mesh == null || batch.matrices == null) return;
        int count = batch.matrices.Length;
        batch.visible = new Matrix4x4[Mathf.Min(1023, count)];
        batch.centers = new Vector3[count];
        batch.radii = new float[count];
        Bounds localBounds = batch.mesh.bounds;
        for (int index = 0; index < count; index++)
        {
            Matrix4x4 matrix = batch.matrices[index];
            batch.centers[index] = matrix.MultiplyPoint3x4(localBounds.center);
            float scale = Mathf.Max(matrix.GetColumn(0).magnitude,
                Mathf.Max(matrix.GetColumn(1).magnitude, matrix.GetColumn(2).magnitude));
            batch.radii[index] = localBounds.extents.magnitude * scale;
        }
    }

    private void Render(Camera camera)
    {
        if (!isActiveAndEnabled || camera == null ||
            (camera.cameraType != CameraType.Game && camera.cameraType != CameraType.SceneView))
            return;
        if ((camera.cullingMask & (1 << gameObject.layer)) == 0) return;
        lastVisibleInstances = 0;
        lastVisibleTriangles = 0;
        lastDrawCalls = 0;
        lastCameraName = camera.name;
        if (!SystemInfo.supportsInstancing)
        {
            if (!warned)
            {
                warned = true;
                Debug.LogWarning("V2 foliage requires GPU instancing; render skipped.", this);
            }
            return;
        }

        if (frustum == null || frustum.Length != 6) frustum = new Plane[6];
        GeometryUtility.CalculateFrustumPlanes(camera, frustum);
        if (!GeometryUtility.TestPlanesAABB(frustum, worldBounds)) return;
        Vector3 cameraPosition = camera.transform.position;
        foreach (var batch in batches)
        {
            if (batch == null || batch.mesh == null || batch.material == null ||
                batch.matrices == null || batch.matrices.Length == 0) continue;
            if (batch.matrices.Length > 1023 || !batch.material.enableInstancing) continue;
            if (!GeometryUtility.TestPlanesAABB(frustum, batch.bounds)) continue;
            if (batch.bounds.SqrDistance(cameraPosition) >
                batch.drawDistance * batch.drawDistance) continue;
            if (batch.visible == null || batch.centers == null ||
                batch.centers.Length != batch.matrices.Length) Prepare(batch);

            int visibleCount = 0;
            float distanceSquared = batch.drawDistance * batch.drawDistance;
            for (int index = 0; index < batch.matrices.Length; index++)
            {
                Vector3 center = batch.centers[index];
                if ((center - cameraPosition).sqrMagnitude > distanceSquared) continue;
                float radius = batch.radii[index];
                bool inFrustum = true;
                for (int planeIndex = 0; planeIndex < frustum.Length; planeIndex++)
                {
                    if (frustum[planeIndex].GetDistanceToPoint(center) < -radius)
                    {
                        inFrustum = false;
                        break;
                    }
                }
                if (inFrustum) batch.visible[visibleCount++] = batch.matrices[index];
            }
            if (visibleCount == 0) continue;
#pragma warning disable 0618
            Graphics.DrawMeshInstanced(batch.mesh, 0, batch.material, batch.visible,
                visibleCount, null, ShadowCastingMode.Off, true, gameObject.layer,
                camera, LightProbeUsage.Off, null);
#pragma warning restore 0618
            lastVisibleInstances += visibleCount;
            lastVisibleTriangles += (long)visibleCount * batch.trianglesPerInstance;
            lastDrawCalls++;
        }
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(0.2f, 0.8f, 0.4f, 0.7f);
        Gizmos.DrawWireCube(worldBounds.center, worldBounds.size);
    }
}
