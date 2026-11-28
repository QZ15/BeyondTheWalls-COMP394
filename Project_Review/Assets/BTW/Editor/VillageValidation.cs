using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;

namespace BTW.EditorTools
{
    public static class VillageValidation
    {
        [Serializable] public class Point { public float x, z; }
        [Serializable] public class Route { public string id; public Point[] points; }
        [Serializable] public class Layout { public Route[] routes; }
        [Serializable] public class BlockedSample { public float x, z; public string collider; public float top_y; }
        [Serializable] public class RouteCheck
        {
            public string id, navigation_mode;
            public bool nav_path_complete, centreline_clear;
            public int sampled_capsules;
            public float path_length_m, max_grade;
            public string[] segment_status;
            public BlockedSample[] blockers;
        }
        [Serializable] public class AccessCheck
        {
            public string objective;
            public bool nav_path_complete, standing_approach_clear, interaction_visible;
            public float[] approach_xyz;
            public string note;
        }
        [Serializable] public class ClearanceCheck
        {
            public bool passed;
            public float[] feet_xyz;
            public float height_m, radius_m;
            public string[] blockers;
        }
        [Serializable] public class CulvertCheck
        {
            public bool crouch_capsule_clear, standing_capsule_blocked;
            public float crouch_height_m, standing_height_m, minimum_clearance_m;
            public BlockedSample[] crouch_blockers;
        }
        [Serializable] public class CoverCheck
        {
            public string object_name;
            public float[] position_xyz;
            public float top_above_ground_m;
            public bool blocks_child_standing_eye, blocks_child_crouch_eye, blocks_adult_eye;
        }
        [Serializable] public class PowerCheck
        {
            public bool passed, power_off, objective_changed, all_lights_off, all_beams_hidden, restored;
            public int searchlights_tested;
            public string note;
        }
        [Serializable] public class SightlineCheck
        {
            public string guard, cover, note;
            public bool crouched_child_hidden, adult_visible, restored;
            public float[] test_player_xyz, test_guard_xyz;
        }
        [Serializable] public class Report
        {
            public string utc, scene, gameplay_integration;
            public bool passed, has_runtime_navmesh;
            public RouteCheck[] macro_routes, guard_patrols;
            public AccessCheck[] objective_access;
            public ClearanceCheck player_spawn;
            public CulvertCheck culvert;
            public CoverCheck[] child_cover;
            public int crouch_cover_adult_exposed_count;
            public PowerCheck generator_test;
            public SightlineCheck cover_sightline;
            public string[] notes;
        }

        const string SceneFile = "Assets/BTW/Level01/Level01_OccupiedVillage.unity";
        static readonly Collider[] overlapHits = new Collider[128];
        static readonly RaycastHit[] rayHits = new RaycastHit[128];
        static Collider ground;
        static BTWPlayerController player;
        static NavMeshData temporaryChildData;
        static NavMeshDataInstance temporaryChildInstance;

        [MenuItem("BTW/Validate Actual Scene")]
        public static void Run()
        {
            if (SceneManager.GetActiveScene().path != SceneFile && File.Exists(SceneFile))
                EditorSceneManager.OpenScene(SceneFile, OpenSceneMode.Single);
            Validate();
        }

        public static string Validate()
        {
            Physics.SyncTransforms();
            ground = GameObject.Find("RainSoakedVillageGround")?.GetComponent<Collider>();
            player = UnityEngine.Object.FindFirstObjectByType<BTWPlayerController>();
            var layoutPath = "Assets/BTW/Documentation/CanonicalLayout.json";
            var layout = File.Exists(layoutPath) ? JsonUtility.FromJson<Layout>(File.ReadAllText(layoutPath)) : new Layout { routes = Array.Empty<Route>() };
            var report = new Report
            {
                utc = DateTime.UtcNow.ToString("O"),
                scene = SceneManager.GetActiveScene().path,
                has_runtime_navmesh = NavMesh.CalculateTriangulation().vertices.Length > 0,
                gameplay_integration = BTWGameplayDiagnostics.ValidateScene()
            };
            var routes = new List<RouteCheck>();
            // First query the saved production navigation. A low crouch passage is tested separately below.
            foreach (string id in new[] { "central_dangerous", "western_stealth" })
            {
                var route = layout.routes.FirstOrDefault(r => r.id == id);
                if (route != null) routes.Add(CheckRoute(route, 1.55f, "saved production NavMesh"));
                else routes.Add(new RouteCheck { id = id, segment_status = new[] { "route absent" }, blockers = Array.Empty<BlockedSample>() });
            }

            report.player_spawn = CheckSpawn();
            report.objective_access = new[] { CheckObjective("FamilyPhotograph"), CheckObjective("ClinicMedicine"), CheckObjective("GeneratorSwitch") };
            report.culvert = CheckCulvert();
            report.child_cover = CheckCover();
            report.crouch_cover_adult_exposed_count = report.child_cover.Count(c => c.blocks_child_crouch_eye && !c.blocks_adult_eye);
            report.cover_sightline = CheckCoverSightline();
            report.generator_test = CheckPower();
            report.guard_patrols = CheckPatrols();
            try
            {
                BuildTemporaryChildNavigation();
                var drain = layout.routes.FirstOrDefault(r => r.id == "drainage_escape");
                if (drain != null) routes.Add(CheckRoute(drain, 1.08f, "temporary 1.08m crouch bake from actual colliders; original navigation preserved"));
                else routes.Add(new RouteCheck { id = "drainage_escape", segment_status = new[] { "route absent" }, blockers = Array.Empty<BlockedSample>() });
            }
            finally
            {
                if (temporaryChildInstance.valid) temporaryChildInstance.Remove();
                if (temporaryChildData) UnityEngine.Object.DestroyImmediate(temporaryChildData);
                temporaryChildData = null;
            }

            report.macro_routes = routes.ToArray();
            report.passed = report.has_runtime_navmesh && ground && player &&
                !report.gameplay_integration.Contains("FAIL") &&
                report.macro_routes.Length == 3 && report.macro_routes.All(r => r.nav_path_complete && r.centreline_clear) &&
                report.objective_access.All(a => a.nav_path_complete && a.standing_approach_clear && a.interaction_visible) &&
                report.player_spawn.passed && report.culvert.crouch_capsule_clear && report.culvert.standing_capsule_blocked &&
                report.crouch_cover_adult_exposed_count >= 6 && report.generator_test.passed &&
                report.cover_sightline.crouched_child_hidden && report.cover_sightline.adult_visible && report.cover_sightline.restored &&
                report.guard_patrols.Length > 0 && report.guard_patrols.All(r => r.nav_path_complete && r.centreline_clear);
            report.notes = new[]
            {
                "Queries use the current scene's actual Physics colliders and baked NavMesh; no reference geometry is inferred.",
                "Production NavMesh checks central/west routes and objective entrances. The low northern culvert is additionally queried using a temporary crouch-height bake built from the same actual collider geometry.",
                "Centreline capsules are sampled every 0.4m with radius 0.25m. Triggers, the player's own collider and steps below 0.22m are excluded from obstacle reports.",
                "Cover checks raycast against each actual cover collider at child standing 1.38m, child crouch 0.88m and adult 1.72m eye height.",
                "A guard and the child are temporarily placed on clear opposite sides of an actual low-cover collider; the runtime HasLineOfSight API must hide a crouched child while seeing an adult eye over that same cover. Both transforms and camera height are restored.",
                "The generator test calls the actual runtime DisablePower API, checks each searchlight Light and beam object, and restores their previous states without saving the scene.",
                "This validates geometry and integration. It does not establish measured frame rate, player route timing or artistic quality."
            };
            string json = JsonUtility.ToJson(report, true);
            string destination = Path.GetFullPath(Application.dataPath + "/../Validation.json");
            File.WriteAllText(destination, json);
            Debug.Log("BTW_SCENE_VALIDATION " + (report.passed ? "PASS" : "FAIL") + " report=" + destination +
                " macro=" + report.macro_routes.Count(r => r.nav_path_complete && r.centreline_clear) + "/3" +
                " access=" + report.objective_access.Count(a => a.nav_path_complete && a.standing_approach_clear && a.interaction_visible) + "/3" +
                " child_cover=" + report.crouch_cover_adult_exposed_count);
            return json;
        }

        static float GroundY(float x, float z)
        {
            if (ground && ground.Raycast(new Ray(new Vector3(x, 40, z), Vector3.down), out var hit, 100)) return hit.point.y;
            return 0;
        }

        static Vector3 Feet(float x, float z)
        {
            float y = GroundY(x, z);
            int count = Physics.RaycastNonAlloc(new Vector3(x, y + 3, z), Vector3.down, rayHits, 4, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                string name = rayHits[i].collider.name;
                if ((name.EndsWith("_Floor") || name.StartsWith("CourtyardApproachStep")) &&
                    rayHits[i].point.y <= y + .65f) y = Mathf.Max(y, rayHits[i].point.y);
            }
            return new Vector3(x, y + .035f, z);
        }

        static Collider[] Blockers(Vector3 feet, float height)
        {
            const float radius = .25f;
            Vector3 a = feet + Vector3.up * (radius + .01f), b = feet + Vector3.up * (height - radius);
            int count = Physics.OverlapCapsuleNonAlloc(a, b, radius * .96f, overlapHits, ~0, QueryTriggerInteraction.Ignore);
            var blockers = new List<Collider>();
            for (int i = 0; i < count; i++)
            {
                Collider c = overlapHits[i];
                if (!c || c == ground || (player && c.transform.IsChildOf(player.transform))) continue;
                if (c.GetComponentInParent<BTWInteractable>() || c.GetComponentInParent<BTWGuardPatrol>()) continue;
                if (c.bounds.max.y <= feet.y + .22f) continue;
                blockers.Add(c);
            }
            return blockers.ToArray();
        }

        static RouteCheck CheckRoute(Route route, float height, string mode, bool useCalculatedPath = false)
        {
            var statuses = new List<string>();
            var blockers = new List<BlockedSample>();
            bool navigation = true;
            float pathLength = 0, maxGrade = 0;
            int sampled = 0;
            if (route.points == null || route.points.Length < 2) navigation = false;
            else
                for (int i = 0; i < route.points.Length - 1; i++)
                {
                    Point aa = route.points[i], bb = route.points[i + 1];
                    Vector3 a = Feet(aa.x, aa.z), b = Feet(bb.x, bb.z);
                    var navPath = new NavMeshPath();
                    bool startFound = NavMesh.SamplePosition(a, out var start, 1.1f, NavMesh.AllAreas);
                    bool endFound = NavMesh.SamplePosition(b, out var end, 1.1f, NavMesh.AllAreas);
                    bool complete = startFound && endFound && NavMesh.CalculatePath(start.position, end.position, NavMesh.AllAreas, navPath) && navPath.status == NavMeshPathStatus.PathComplete;
                    navigation &= complete;
                    statuses.Add(i + ": " + (complete ? "complete" : !startFound ? "start outside NavMesh" : !endFound ? "end outside NavMesh" : navPath.status.ToString()));
                    for (int k = 1; k < navPath.corners.Length; k++) pathLength += Vector3.Distance(navPath.corners[k - 1], navPath.corners[k]);
                    Vector3[] samplePoints = useCalculatedPath && complete ? navPath.corners : new[] { a, b };
                    for (int edge = 0; edge < samplePoints.Length - 1; edge++)
                    {
                        Vector3 edgeA = samplePoints[edge], edgeB = samplePoints[edge + 1];
                        float distance = Vector2.Distance(new Vector2(edgeA.x, edgeA.z), new Vector2(edgeB.x, edgeB.z));
                        int count = Mathf.Max(1, Mathf.CeilToInt(distance / .4f));
                        Vector3 previous = Feet(edgeA.x, edgeA.z);
                        for (int s = 0; s <= count; s++)
                        {
                            float t = s / (float)count;
                            Vector3 foot = Feet(Mathf.Lerp(edgeA.x, edgeB.x, t), Mathf.Lerp(edgeA.z, edgeB.z, t));
                            if (s > 0)
                            {
                                float flat = Vector2.Distance(new Vector2(previous.x, previous.z), new Vector2(foot.x, foot.z));
                                if (flat > .01f) maxGrade = Mathf.Max(maxGrade, Mathf.Abs(foot.y - previous.y) / flat);
                            }
                            previous = foot;
                            sampled++;
                            foreach (var obstacle in Blockers(foot, height))
                            {
                                if (blockers.Count < 80 && !blockers.Any(p => p.collider == obstacle.name && Mathf.Abs(p.x - foot.x) < 1 && Mathf.Abs(p.z - foot.z) < 1))
                                    blockers.Add(new BlockedSample { x = foot.x, z = foot.z, collider = obstacle.name, top_y = obstacle.bounds.max.y });
                            }
                        }
                    }
                }
            return new RouteCheck
            {
                id = route.id, navigation_mode = mode, nav_path_complete = navigation,
                centreline_clear = blockers.Count == 0, blockers = blockers.ToArray(), sampled_capsules = sampled,
                path_length_m = pathLength, max_grade = maxGrade, segment_status = statuses.ToArray()
            };
        }

        static ClearanceCheck CheckSpawn()
        {
            Vector3 position = player ? player.transform.position : Vector3.zero;
            Collider[] blockers = player ? Blockers(position, 1.55f) : Array.Empty<Collider>();
            return new ClearanceCheck
            {
                passed = player && ground && blockers.Length == 0,
                feet_xyz = new[] { position.x, position.y, position.z },
                height_m = 1.55f, radius_m = .25f,
                blockers = blockers.Select(c => c.name).ToArray()
            };
        }

        static AccessCheck CheckObjective(string name)
        {
            var target = GameObject.Find(name);
            var result = new AccessCheck { objective = name, approach_xyz = Array.Empty<float>(), note = "No usable approach" };
            if (!target || !player) { result.note = "Objective or player missing"; return result; }
            Vector3 origin = Feet(player.transform.position.x, player.transform.position.z);
            Vector3 goal = target.transform.position;
            // Test a small ring of physically clear, reachable child-eye approaches, not the prop's occupied point.
            for (int i = 0; i < 24; i++)
            {
                float radius = i < 8 ? 1.0f : i < 16 ? 1.55f : 2.05f;
                float angle = (i % 8) * Mathf.PI / 4;
                Vector3 candidate = Feet(goal.x + Mathf.Sin(angle) * radius, goal.z + Mathf.Cos(angle) * radius);
                if (Blockers(candidate, 1.55f).Length != 0) continue;
                result.standing_approach_clear = true;
                if (!NavMesh.SamplePosition(candidate, out var end, .65f, NavMesh.AllAreas) ||
                    !NavMesh.SamplePosition(origin, out var start, 1.5f, NavMesh.AllAreas)) continue;
                var path = new NavMeshPath();
                if (!NavMesh.CalculatePath(start.position, end.position, NavMesh.AllAreas, path) || path.status != NavMeshPathStatus.PathComplete) continue;
                result.nav_path_complete = true;
                Vector3 eye = candidate + Vector3.up * 1.38f;
                Vector3 direction = goal - eye;
                int count = Physics.RaycastNonAlloc(eye, direction.normalized, rayHits, direction.magnitude + .05f, ~0, QueryTriggerInteraction.Ignore);
                bool occluded = false;
                for (int j = 0; j < count; j++)
                {
                    Transform hit = rayHits[j].transform;
                    if (!hit || hit.IsChildOf(target.transform) || (player && hit.IsChildOf(player.transform))) continue;
                    occluded = true;
                    break;
                }
                if (occluded || direction.magnitude > 2.4f) continue;
                result.interaction_visible = true;
                result.approach_xyz = new[] { candidate.x, candidate.y, candidate.z };
                result.note = "A 1.55m child capsule can reach a clear E-interaction view within 2.4m.";
                return result;
            }
            return result;
        }

        static CulvertCheck CheckCulvert()
        {
            var blockers = new List<BlockedSample>();
            bool standingBlocked = false;
            float clearance = float.PositiveInfinity;
            var lintel = GameObject.Find("CulvertLowLintel")?.GetComponent<Collider>();
            for (float z = 49.8f; z <= 53.7f; z += .35f)
            {
                Vector3 foot = Feet(-28, z);
                if (lintel) clearance = Mathf.Min(clearance, lintel.bounds.min.y - (foot.y - .035f));
                standingBlocked |= Blockers(foot, 1.55f).Length > 0;
                foreach (var c in Blockers(foot, 1.08f))
                    if (!blockers.Any(b => b.collider == c.name))
                        blockers.Add(new BlockedSample { x = -28, z = z, collider = c.name, top_y = c.bounds.max.y });
            }
            return new CulvertCheck
            {
                crouch_capsule_clear = lintel && blockers.Count == 0, standing_capsule_blocked = standingBlocked,
                crouch_height_m = 1.08f, standing_height_m = 1.55f,
                minimum_clearance_m = float.IsPositiveInfinity(clearance) ? 0 : clearance,
                crouch_blockers = blockers.ToArray()
            };
        }

        static CoverCheck[] CheckCover()
        {
            var result = new List<CoverCheck>();
            foreach (var c in UnityEngine.Object.FindObjectsByType<Collider>(FindObjectsSortMode.None))
            {
                if (!c || c.isTrigger || c == ground || (player && c.transform.IsChildOf(player.transform))) continue;
                if (c.GetComponentInParent<BTWInteractable>() || c.GetComponentInParent<BTWGuardPatrol>()) continue;
                Bounds bounds = c.bounds;
                float floor = GroundY(bounds.center.x, bounds.center.z);
                float top = bounds.max.y - floor;
                if (top < .75f || top > 1.7f || bounds.size.y < .5f || bounds.size.x > 8 || bounds.size.z > 8) continue;
                Vector3 direction = bounds.size.x >= bounds.size.z ? Vector3.forward : Vector3.right;
                float travel = Mathf.Max(bounds.extents.x, bounds.extents.z) + 1;
                Func<float, bool> blockedAtEye = height =>
                {
                    Vector3 start = bounds.center - direction * travel;
                    start.y = floor + height;
                    return c.Raycast(new Ray(start, direction), out var hit, travel * 2);
                };
                result.Add(new CoverCheck
                {
                    object_name = c.name, position_xyz = new[] { bounds.center.x, floor, bounds.center.z },
                    top_above_ground_m = top, blocks_child_standing_eye = blockedAtEye(1.38f),
                    blocks_child_crouch_eye = blockedAtEye(.88f), blocks_adult_eye = blockedAtEye(1.72f)
                });
            }
            return result.ToArray();
        }

        static PowerCheck CheckPower()
        {
            var power = UnityEngine.Object.FindFirstObjectByType<BTWPowerController>();
            var state = UnityEngine.Object.FindFirstObjectByType<BTWObjectiveState>();
            var beams = UnityEngine.Object.FindObjectsByType<BTWSearchlight>(FindObjectsSortMode.None);
            var result = new PowerCheck { searchlights_tested = beams.Length };
            if (!power || !state || beams.Length == 0) { result.note = "Power circuit, objective state or searchlight missing"; return result; }
            bool previousPower = power.IsPowered, previousObjective = state.generatorDisabled;
            var previousObjectives = power.objectives;
            var previousBeams = power.searchlights;
            bool[] poweredLampStates = power.poweredLights == null ? Array.Empty<bool>() : power.poweredLights.Select(l => l && l.enabled).ToArray();
            bool[] lightStates = beams.Select(b => b.beamLight && b.beamLight.enabled).ToArray();
            bool[] visualStates = beams.Select(b => b.beamVisual && b.beamVisual.activeSelf).ToArray();
            bool[] beamStates = beams.Select(b => b.IsPowered).ToArray();
            try
            {
                power.objectives = state;
                power.searchlights = beams;
                power.ResetPower();
                power.DisablePower();
                result.power_off = !power.IsPowered;
                result.objective_changed = state.generatorDisabled;
                result.all_lights_off = beams.All(b => b.beamLight && !b.beamLight.enabled);
                result.all_beams_hidden = beams.All(b => !b.beamVisual || !b.beamVisual.activeSelf);
                result.passed = result.power_off && result.objective_changed && result.all_lights_off && result.all_beams_hidden;
                result.note = "Actual DisablePower invoked. A null beamVisual is reported as no volumetric beam object to disable.";
            }
            finally
            {
                if (previousPower) power.ResetPower(); else power.DisablePower();
                for (int i = 0; i < beams.Length; i++)
                {
                    beams[i].SetPowered(beamStates[i]);
                    if (beams[i].beamLight) beams[i].beamLight.enabled = lightStates[i];
                    if (beams[i].beamVisual) beams[i].beamVisual.SetActive(visualStates[i]);
                }
                state.generatorDisabled = previousObjective;
                power.objectives = previousObjectives;
                power.searchlights = previousBeams;
                if (power.poweredLights != null)
                    for (int i = 0; i < power.poweredLights.Length; i++)
                        if (power.poweredLights[i]) power.poweredLights[i].enabled = poweredLampStates[i];
                result.restored = power.IsPowered == previousPower && state.generatorDisabled == previousObjective;
            }
            return result;
        }

        static SightlineCheck CheckCoverSightline()
        {
            var guard = UnityEngine.Object.FindFirstObjectByType<BTWGuardPatrol>();
            var result = new SightlineCheck { note = "No valid low-cover sightline found", test_player_xyz = Array.Empty<float>(), test_guard_xyz = Array.Empty<float>() };
            if (!guard || !player || !player.cameraPivot) return result;
            Vector3 savedPlayer = player.transform.position, savedCamera = player.cameraPivot.localPosition, savedGuard = guard.transform.position;
            Quaternion savedPlayerRotation = player.transform.rotation, savedGuardRotation = guard.transform.rotation;
            var previousPlayerReference = guard.player;
            try
            {
                guard.player = player;
                foreach (var cover in UnityEngine.Object.FindObjectsByType<Collider>(FindObjectsSortMode.None))
                {
                    if (!cover || cover.isTrigger || cover == ground || cover.transform.IsChildOf(player.transform)) continue;
                    Bounds b = cover.bounds;
                    float height = b.max.y - GroundY(b.center.x, b.center.z);
                    if (height < 1.05f || height > 1.55f || b.size.x > 5 || b.size.z > 5 || b.size.y < .6f) continue;
                    Vector3 axis = b.size.x >= b.size.z ? Vector3.forward : Vector3.right;
                    float extent = axis == Vector3.forward ? b.extents.z : b.extents.x;
                    for (int side = -1; side <= 1; side += 2)
                    {
                        Vector3 near = b.center + axis * (extent + .55f) * side;
                        Vector3 far = b.center - axis * (extent + 2.8f) * side;
                        Vector3 childFeet = Feet(near.x, near.z), guardFeet = Feet(far.x, far.z);
                        if (Blockers(childFeet, 1.08f).Length > 0 || Blockers(guardFeet, 1.8f).Length > 0) continue;
                        player.transform.position = childFeet;
                        guard.transform.position = guardFeet;
                        Vector3 look = childFeet - guardFeet; look.y = 0;
                        guard.transform.rotation = Quaternion.LookRotation(look);
                        player.cameraPivot.localPosition = new Vector3(savedCamera.x, .88f, savedCamera.z);
                        Physics.SyncTransforms();
                        bool childHidden = !guard.HasLineOfSight();
                        player.cameraPivot.localPosition = new Vector3(savedCamera.x, 1.72f, savedCamera.z);
                        Physics.SyncTransforms();
                        bool adultVisible = guard.HasLineOfSight();
                        if (!childHidden || !adultVisible) continue;
                        result.guard = guard.name; result.cover = cover.name;
                        result.crouched_child_hidden = true; result.adult_visible = true;
                        result.test_player_xyz = new[] { childFeet.x, childFeet.y, childFeet.z };
                        result.test_guard_xyz = new[] { guardFeet.x, guardFeet.y, guardFeet.z };
                        result.note = "Runtime HasLineOfSight rejects the 0.88m child and accepts the 1.72m adult eye over this actual scene cover.";
                        return result;
                    }
                }
            }
            finally
            {
                player.transform.position = savedPlayer; player.transform.rotation = savedPlayerRotation;
                player.cameraPivot.localPosition = savedCamera;
                guard.transform.position = savedGuard; guard.transform.rotation = savedGuardRotation;
                guard.player = previousPlayerReference;
                Physics.SyncTransforms();
                result.restored = player.transform.position == savedPlayer && guard.transform.position == savedGuard && player.cameraPivot.localPosition == savedCamera;
            }
            return result;
        }

        static RouteCheck[] CheckPatrols()
        {
            var result = new List<RouteCheck>();
            foreach (var patrol in UnityEngine.Object.FindObjectsByType<BTWGuardPatrol>(FindObjectsSortMode.None))
            {
                if (patrol.waypoints == null || patrol.waypoints.Length < 2)
                {
                    result.Add(new RouteCheck { id = patrol.name, segment_status = new[] { "fewer than two patrol points" }, blockers = Array.Empty<BlockedSample>() });
                    continue;
                }
                // The runtime loops from the final point back to the first, so that return segment is validated too.
                var points = patrol.waypoints.Where(w => w).Select(w => new Point { x = w.position.x, z = w.position.z }).ToList();
                if (points.Count > 0) points.Add(points[0]);
                result.Add(CheckRoute(new Route { id = patrol.name, points = points.ToArray() }, 1.8f, "saved production NavMesh; actual path corners sampled with 1.8m adult capsule", true));
            }
            return result.ToArray();
        }

        static void BuildTemporaryChildNavigation()
        {
            var sources = new List<NavMeshBuildSource>();
            var markups = new List<NavMeshBuildMarkup>();
            if (player) markups.Add(new NavMeshBuildMarkup { root = player.transform, ignoreFromBuild = true });
            foreach (var target in UnityEngine.Object.FindObjectsByType<BTWInteractable>(FindObjectsSortMode.None))
                markups.Add(new NavMeshBuildMarkup { root = target.transform, ignoreFromBuild = true });
            Bounds bounds = new Bounds(new Vector3(0, 10, 5), new Vector3(115, 40, 165));
            NavMeshBuilder.CollectSources(bounds, ~(1 << 2), NavMeshCollectGeometry.PhysicsColliders, 0, markups, sources);
            var settings = NavMesh.GetSettingsByIndex(0);
            settings.agentRadius = .25f;
            settings.agentHeight = 1.08f;
            settings.agentClimb = .22f;
            settings.agentSlope = 44;
            temporaryChildData = NavMeshBuilder.BuildNavMeshData(settings, sources, bounds, Vector3.zero, Quaternion.identity);
            if (temporaryChildData)
            {
                temporaryChildData.name = "ValidationOnly_CrouchNavigation";
                temporaryChildInstance = NavMesh.AddNavMeshData(temporaryChildData);
            }
        }
    }
}
