using System.Collections.Generic;
using UnityEngine;

namespace BTW
{
    // The houses share imported materials. Keep the WebGL correction local to the
    // two camp-side instances, including every LOD.
    internal sealed class BTWVillageWebLighting : MonoBehaviour
    {
        static readonly string[] CampHouses =
        {
            "01 Architecture/Laundry row/Wing 1.1",
            "01 Architecture/South wall barracks/Wing 1.1"
        };

        readonly Dictionary<Material, Material> facades = new();

        internal static void FillCampExit()
        {
            if (Application.platform != RuntimePlatform.WebGLPlayer) return;
            var template = Resources.Load<Material>("Camp facade");
            if (!template) return;
            var correction = new GameObject("Camp façade materials").AddComponent<BTWVillageWebLighting>();
            foreach (string path in CampHouses)
            {
                var house = GameObject.Find(path);
                if (house) correction.Restore(house, template);
            }
        }

        void Restore(GameObject house, Material template)
        {
            foreach (var renderer in house.GetComponentsInChildren<MeshRenderer>(true))
            {
                var materials = renderer.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < materials.Length; i++)
                {
                    var source = materials[i];
                    if (!source || !source.shader.name.StartsWith("BeyondTheWalls/Graph/") ||
                        !source.mainTexture || source.GetFloat("_Surface") > 0) continue;
                    if (!facades.TryGetValue(source, out var material))
                    {
                        material = new Material(source) { shader = template.shader };
                        material.EnableKeyword("_EMISSION");
                        material.SetTexture("_EmissionMap", source.mainTexture);
                        material.SetTextureScale("_EmissionMap", source.mainTextureScale);
                        material.SetTextureOffset("_EmissionMap", source.mainTextureOffset);
                        material.SetColor("_EmissionColor", source.color * .24f);
                        facades.Add(source, material);
                    }
                    materials[i] = material;
                    changed = true;
                }
                if (changed) renderer.sharedMaterials = materials;
            }
        }

        void OnDestroy()
        {
            foreach (var material in facades.Values) Destroy(material);
        }
    }
}
