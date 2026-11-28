using System.Collections.Generic;
using System.Globalization;
using UnityEditor;
using UnityEngine;

namespace BTW.EditorTools
{
    /// <summary>Unit box geometry with face UVs measured from its intended world dimensions.</summary>
    public static class SurfaceGeometry
    {
        private const string Folder = "Assets/BTW/Level01/Geometry/BoxMeshes";
        private static readonly Dictionary<string, Mesh> Cache = new Dictionary<string, Mesh>();

        // Vertices stay in [-0.5,0.5], preserving the caller's existing transform.localScale = size.
        // Every UV tile covers two metres on each face rather than stretching to the entire wall.
        public static Mesh BoxMesh(Vector3 size)
        {
            Vector3 physical = new Vector3(Quantize(size.x), Quantize(size.y), Quantize(size.z));
            string key = "Box_" + Token(physical.x) + "_" + Token(physical.y) + "_" + Token(physical.z);
            Mesh mesh;
            if (Cache.TryGetValue(key, out mesh) && mesh != null) return mesh;
            string path = Folder + "/" + key + ".asset";
            mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (mesh != null) { Cache[key] = mesh; return mesh; }
            EnsureFolder(Folder);
            Vector3[] vertices = new Vector3[24];
            Vector3[] normals = new Vector3[24];
            Vector4[] tangents = new Vector4[24];
            Vector2[] uv = new Vector2[24];
            int[] triangles = new int[36];
            Face(0, Vector3.forward, Vector3.right, Vector3.up, physical.x, physical.y, vertices, normals, tangents, uv, triangles);
            Face(1, Vector3.back, Vector3.left, Vector3.up, physical.x, physical.y, vertices, normals, tangents, uv, triangles);
            Face(2, Vector3.right, Vector3.back, Vector3.up, physical.z, physical.y, vertices, normals, tangents, uv, triangles);
            Face(3, Vector3.left, Vector3.forward, Vector3.up, physical.z, physical.y, vertices, normals, tangents, uv, triangles);
            Face(4, Vector3.up, Vector3.right, Vector3.back, physical.x, physical.z, vertices, normals, tangents, uv, triangles);
            Face(5, Vector3.down, Vector3.right, Vector3.forward, physical.x, physical.z, vertices, normals, tangents, uv, triangles);
            mesh = new Mesh { name = key, vertices = vertices, normals = normals, tangents = tangents, uv = uv, triangles = triangles };
            mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh, path);
            Cache[key] = mesh;
            return mesh;
        }

        private static void Face(int face, Vector3 n, Vector3 u, Vector3 v, float width, float height,
            Vector3[] positions, Vector3[] normals, Vector4[] tangents, Vector2[] uv, int[] triangles)
        {
            int i = face * 4, t = face * 6;
            positions[i] = (n - u - v) * 0.5f;
            positions[i + 1] = (n + u - v) * 0.5f;
            positions[i + 2] = (n + u + v) * 0.5f;
            positions[i + 3] = (n - u + v) * 0.5f;
            for (int c = 0; c < 4; c++) { normals[i + c] = n; tangents[i + c] = new Vector4(u.x, u.y, u.z, 1f); }
            uv[i] = Vector2.zero;
            uv[i + 1] = new Vector2(width * 0.5f, 0f);
            uv[i + 2] = new Vector2(width * 0.5f, height * 0.5f);
            uv[i + 3] = new Vector2(0f, height * 0.5f);
            triangles[t] = i; triangles[t + 1] = i + 1; triangles[t + 2] = i + 2;
            triangles[t + 3] = i; triangles[t + 4] = i + 2; triangles[t + 5] = i + 3;
        }

        private static float Quantize(float value) { return Mathf.Max(0.001f, Mathf.Round(Mathf.Abs(value) * 1000f) / 1000f); }
        private static string Token(float value) { return value.ToString("F3", CultureInfo.InvariantCulture).Replace('.', 'p'); }
        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            int split = path.LastIndexOf('/');
            EnsureFolder(path.Substring(0, split));
            AssetDatabase.CreateFolder(path.Substring(0, split), path.Substring(split + 1));
        }
    }
}
