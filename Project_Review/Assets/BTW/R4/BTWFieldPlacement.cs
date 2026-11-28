using UnityEngine;
using UnityEngine.AI;

namespace BTW
{
    public static class BTWFieldPlacement
    {
        public static void Populate(BTWObjectiveState state)
        {
            var player = state.player;
            var markers = Object.FindObjectsByType<BTWInteractable>(FindObjectsSortMode.None);
            var root = new GameObject("R4 field supplies").transform;
            Vector3 spawn = player.transform.position;
            Vector3 forward = player.transform.forward;
            Place(root, state, spawn + forward * 1.05f, BTWInteractable.InteractionKind.Stone);
            Place(root, state, spawn + forward * 2.4f + player.transform.right * .55f, BTWInteractable.InteractionKind.Water);
            System.Array.Sort(markers,(a,b)=>a.kind.CompareTo(b.kind));
            int extra = BTWCampaignConfig.Current.Profile.extraSupplies;
            for (int i = 0; i < markers.Length; i++)
            {
                Vector3 anchor = markers[i].transform.position;
                Place(root, state, anchor + Vector3.right * 1.2f, BTWInteractable.InteractionKind.Stone);
            }
            if (markers.Length == 0) return;
            Place(root,state,markers[0].transform.position-Vector3.right*1.4f,BTWInteractable.InteractionKind.Food);
            for (int i=0;i<extra;i++)
            {
                var marker=markers[(i+1)%markers.Length];
                Place(root,state,marker.transform.position+Vector3.forward*1.5f,
                    i%2==0 ? BTWInteractable.InteractionKind.Water : BTWInteractable.InteractionKind.Food);
            }
        }

        static void Place(Transform root, BTWObjectiveState state, Vector3 anchor, BTWInteractable.InteractionKind kind)
        {
            Vector3 floor = anchor;
            if (NavMesh.SamplePosition(anchor, out var nav, 3.5f, NavMesh.AllAreas)) floor = nav.position;
            else if (Physics.Raycast(anchor + Vector3.up, Vector3.down, out var hit, 4, ~0, QueryTriggerInteraction.Ignore)) floor = hit.point;
            else return;
            var obj = new GameObject(kind.ToString());
            obj.transform.SetParent(root);
            obj.transform.position = floor + Vector3.up * .025f;
            var trigger = obj.AddComponent<SphereCollider>();
            trigger.center = Vector3.up * .13f;
            trigger.radius = .24f;
            trigger.isTrigger = true;
            if (kind == BTWInteractable.InteractionKind.Stone) AddStoneVisual(obj.transform, .27f);
            else
            {
                bool water = kind == BTWInteractable.InteractionKind.Water;
                var model = GameObject.CreatePrimitive(water ? PrimitiveType.Capsule : PrimitiveType.Cube);
                var collider = model.GetComponent<Collider>();
                collider.enabled = false; Object.Destroy(collider);
                model.transform.SetParent(obj.transform, false);
                model.transform.localScale = water ? new Vector3(.17f,.145f,.105f) : new Vector3(.24f,.11f,.17f);
                model.transform.localPosition = Vector3.up * (water ? .14f : .055f);
                model.GetComponent<Renderer>().sharedMaterial = water ? BTWCampaignConfig.Current.waterMaterial : BTWCampaignConfig.Current.foodMaterial;
            }
            var item = obj.AddComponent<BTWInteractable>();
            item.kind = kind; item.objectives = state;
            item.prompt = kind == BTWInteractable.InteractionKind.Stone ? "Pick up stone" :
                kind == BTWInteractable.InteractionKind.Water ? "Drink water" : "Collect field ration";
        }

        public static void AddStoneVisual(Transform parent, float size)
        {
            var source = BTWCampaignConfig.Current.stoneSource;
            if (!source) return;
            var mesh = source.GetComponentInChildren<MeshFilter>().sharedMesh;
            var visual = new GameObject("Loose stone");
            visual.transform.SetParent(parent, false);
            Bounds bounds = mesh.bounds;
            float scale = size / Mathf.Max(bounds.size.x, Mathf.Max(bounds.size.y, bounds.size.z));
            visual.transform.localScale = Vector3.one * scale;
            visual.transform.localPosition = -new Vector3(bounds.center.x, bounds.min.y, bounds.center.z) * scale;
            visual.AddComponent<MeshFilter>().sharedMesh = mesh;
            visual.AddComponent<MeshRenderer>().sharedMaterial = BTWCampaignConfig.Current.stoneMaterial;
        }
    }
}
