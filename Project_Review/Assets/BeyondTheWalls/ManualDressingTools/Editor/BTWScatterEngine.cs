using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BTW.ManualDressing
{
    // Editor-only. Instances remain normal connected prefabs with shared meshes/materials.
    public static class BTWScatterEngine
    {
        public const string BucketName = "__BTW_ScatterInstances";
        public static Transform FindBucket(Transform parent) => parent ? parent.Find(BucketName) : null;
        public static Transform EnsureBucket(Transform parent)
        {
            var bucket = FindBucket(parent);
            if (bucket) return bucket;
            var go = new GameObject(BucketName);
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go, parent.gameObject.scene);
            Undo.RegisterCreatedObjectUndo(go, "Create scatter group");
            go.transform.SetParent(parent, false);
            return go.transform;
        }

        public static bool ValidParent(Transform parent) => parent && !EditorUtility.IsPersistent(parent)
            && parent.gameObject.scene.IsValid() && parent.gameObject.scene.isLoaded
            && PrefabStageUtility.GetCurrentPrefabStage() == null
            && !PrefabUtility.IsPartOfPrefabInstance(parent) && !EditorApplication.isPlayingOrWillChangePlaymode
            && Mathf.Abs(parent.lossyScale.x)>.0001f && Mathf.Abs(parent.lossyScale.y)>.0001f && Mathf.Abs(parent.lossyScale.z)>.0001f;

        public static bool Hit(Ray ray, int mask, Transform bucket, UnityEngine.SceneManagement.Scene scene, out RaycastHit result)
        {
            result = default;
            float nearest = float.PositiveInfinity;
            // Local physics scene keeps additive-scene surfaces out of the destination scene.
            var hits = Physics.RaycastAll(ray, 10000, mask, QueryTriggerInteraction.Ignore);
            foreach (var h in hits)
            {
                if (h.collider.gameObject.scene != scene || (bucket && h.transform.IsChildOf(bucket))) continue;
                if (h.distance < nearest) { result = h; nearest = h.distance; }
            }
            return !float.IsPositiveInfinity(nearest);
        }

        public static bool SlopeAllowed(Vector3 normal, ScatterSettings s)
        {
            float angle = Vector3.Angle(Vector3.up, normal);
            return angle >= s.slopeMin && angle <= s.slopeMax;
        }

        public static int Paint(RaycastHit center, Transform parent, IList<PrefabChoice> choices, ScatterSettings s, System.Random rng)
        {
            if (!ValidParent(parent)) return 0;
            var enabled = new List<GameObject>();
            foreach (var c in choices)
                if (c.enabled && c.prefab && EditorUtility.IsPersistent(c.prefab) && PrefabUtility.IsPartOfPrefabAsset(c.prefab)) enabled.Add(c.prefab);
            if (enabled.Count == 0 || !SlopeAllowed(center.normal, s)) return 0;
            Transform bucket = EnsureBucket(parent);
            float spacing = Mathf.Max(.01f, s.spacing);
            var grid = new Dictionary<Vector3Int, List<Vector3>>();
            Vector3Int Key(Vector3 p) => new Vector3Int(Mathf.FloorToInt(p.x / spacing), Mathf.FloorToInt(p.y / spacing), Mathf.FloorToInt(p.z / spacing));
            void Add(Vector3 p) { var k = Key(p); if (!grid.TryGetValue(k, out var list)) grid[k] = list = new List<Vector3>(); list.Add(p); }
            bool Near(Vector3 p)
            {
                var k = Key(p);
                for (int x = -1; x <= 1; x++) for (int y = -1; y <= 1; y++) for (int z = -1; z <= 1; z++)
                    if (grid.TryGetValue(k + new Vector3Int(x,y,z), out var list))
                        foreach (var other in list) if ((other-p).sqrMagnitude < spacing*spacing) return true;
                return false;
            }
            foreach (Transform child in bucket) Add(child.position);
            int placed = 0, target = Mathf.Clamp(s.count, 1, 100);
            Vector3 tangent = Vector3.Cross(center.normal, Mathf.Abs(center.normal.y) < .9f ? Vector3.up : Vector3.right).normalized;
            Vector3 bitangent = Vector3.Cross(center.normal, tangent);
            for (int attempt = 0; attempt < target * 12 && placed < target; attempt++)
            {
                double a = rng.NextDouble() * Math.PI * 2;
                float r = Mathf.Sqrt((float)rng.NextDouble()) * Mathf.Clamp(s.radius, .05f, 50f);
                Vector3 p = center.point + (tangent * (float)Math.Cos(a) + bitangent * (float)Math.Sin(a)) * r;
                float height = Mathf.Max(5, s.radius * 2);
                if (!Hit(new Ray(p + center.normal * height, -center.normal), s.layers, bucket, parent.gameObject.scene, out var hit)
                    || !SlopeAllowed(hit.normal, s) || Near(hit.point)) continue;
                var prefab = enabled[rng.Next(enabled.Count)];
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent.gameObject.scene);
                Undo.RegisterCreatedObjectUndo(go, "Paint BTW prefabs");
                go.transform.SetParent(bucket, false);
                go.transform.position = hit.point;
                Quaternion rotation = s.alignNormal ? Quaternion.FromToRotation(Vector3.up, hit.normal) : Quaternion.identity;
                if (s.fullRotation)
                {
                    // Uniform random quaternion (rather than biased Euler triples).
                    double u = rng.NextDouble(), v = rng.NextDouble()*Math.PI*2, w = rng.NextDouble()*Math.PI*2;
                    rotation *= new Quaternion((float)(Math.Sqrt(1-u)*Math.Sin(v)), (float)(Math.Sqrt(1-u)*Math.Cos(v)), (float)(Math.Sqrt(u)*Math.Sin(w)), (float)(Math.Sqrt(u)*Math.Cos(w)));
                }
                else if (s.randomYaw) rotation *= Quaternion.Euler(0, (float)rng.NextDouble()*360, 0);
                go.transform.rotation = rotation * prefab.transform.localRotation;
                float scale = Mathf.Lerp(Mathf.Max(.01f,s.scaleMin), Mathf.Max(s.scaleMin,s.scaleMax), (float)rng.NextDouble());
                // Compensate parent scale so source-prefab scale is preserved in world space.
                Vector3 ps = bucket.lossyScale;
                go.transform.localScale = Vector3.Scale(prefab.transform.localScale * scale, new Vector3(1/ps.x,1/ps.y,1/ps.z));
                PrefabUtility.RecordPrefabInstancePropertyModifications(go.transform);
                Add(hit.point); placed++;
            }
            if (placed > 0) EditorSceneManager.MarkSceneDirty(parent.gameObject.scene);
            return placed;
        }

        public static int Erase(Vector3 center, Transform parent, float radius)
        {
            if (!ValidParent(parent)) return 0;
            var bucket = FindBucket(parent);
            if (!bucket) return 0;
            var remove = new List<GameObject>();
            foreach (Transform child in bucket)
                if ((child.position-center).sqrMagnitude <= radius*radius) remove.Add(child.gameObject);
            foreach (var go in remove) Undo.DestroyObjectImmediate(go);
            return remove.Count;
        }
    }
}
