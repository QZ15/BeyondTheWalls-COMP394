using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace BTW
{
    public sealed class BTWObjectiveState : MonoBehaviour
    {
        public enum SceneMoment { NearbyDanger, FamilySupplies, ClinicMedicine, GeneratorDisabled, Escaped, Caught, CampSupplies, RiverCrossed, ShelterRested, BorderEntered, BorderAlarmOff, BorderGateMoving }
        public event System.Action<SceneMoment> Moment;
        public BTWPlayerController player;
        public Transform familyTarget;
        public bool familyVisited;
        public bool medicineCollected;
        public bool medicineDelivered;
        public bool generatorDisabled;
        public bool drainageDiscovered;
        public bool occupiedVillageSequence;
        public GameObject lockedVillageGate;
        public bool forestRoadSequence;
        public BorderProgression borderOutpost;
        public enum ForestStep { Scavenge, Cross, Rest, Leave }
        public ForestStep CurrentForestStep { get; private set; }
        string ForestObjective => CurrentForestStep switch
        {
            ForestStep.Scavenge => "Scavenge supplies at the forest camp",
            ForestStep.Cross => "Cross the river",
            ForestStep.Rest => "Rest and prepare at the shelter",
            _ => "Follow the trail out of the forest"
        };

        public void CrossForestBridge() => CompleteForestStep(ForestStep.Cross);

        public bool CompleteForestStep(ForestStep step)
        {
            if (!forestRoadSequence || CaughtState || Escaped || step == ForestStep.Leave) return false;
            if (step < CurrentForestStep) return false;
            if (step != CurrentForestStep)
            {
                Notify(ForestObjective);
                return false;
            }

            CurrentForestStep = (ForestStep)((int)step + 1);
            switch (step)
            {
                case ForestStep.Scavenge:
                    Moment?.Invoke(SceneMoment.CampSupplies);
                    Notify("Supplies packed. Look for the bridge.");
                    break;
                case ForestStep.Cross:
                    Moment?.Invoke(SceneMoment.RiverCrossed);
                    Notify("Across the river. Follow the trail to the shelter.");
                    break;
                case ForestStep.Rest:
                    if (player) player.RestoreStamina();
                    Moment?.Invoke(SceneMoment.ShelterRested);
                    Notify("Rested and ready. Follow the trail northeast.");
                    break;
            }
            Debug.Log("BTW_OBJECTIVE forest_" + step.ToString().ToLowerInvariant());
            return true;
        }

        public string VillageObjective => !familyVisited ? "Recover supplies at the Family House" :
            !medicineCollected ? "Collect the Clinic medicine" :
            !generatorDisabled ? "Disable the Generator" : "Escape through the north gate";

        public bool CanAdvanceVillage(BTWInteractable.InteractionKind kind)
        {
            if (!occupiedVillageSequence) return true;
            bool allowed = kind switch
            {
                BTWInteractable.InteractionKind.Family => !familyVisited,
                BTWInteractable.InteractionKind.Medicine => familyVisited && !medicineCollected,
                BTWInteractable.InteractionKind.Generator => medicineCollected && !generatorDisabled,
                _ => false
            };
            if (!allowed) Notify(VillageObjective);
            return allowed;
        }

        public bool CaughtState { get; private set; }
        public bool Escaped { get; private set; }
        public string EscapeRoute { get; private set; }
        public bool PursuitOccurred { get; private set; }
        public void MarkPursuit() => PursuitOccurred = true;
        public string CurrentObjective => borderOutpost ? borderOutpost.Objective : forestRoadSequence ? ForestObjective : VillageObjective;
        public string Notification => Time.time < notificationUntil ? notification : null;
        public float CurrentRisk { get; private set; }

        struct RiskSample { public float value; public float time; }
        readonly Dictionary<int, RiskSample> risks = new Dictionary<int, RiskSample>();
        readonly List<int> expiredRiskIds = new List<int>();
        string notification;
        float notificationUntil;
        string caughtReason;
        public string FailureReason => caughtReason;
        bool signalledDanger;
        GUIStyle objectiveStyle, detailStyle, compassStyle, centreStyle, hintStyle;
        BTWInteractor interactor;

        void Awake()
        {
            if (!player) player = FindFirstObjectByType<BTWPlayerController>();
            if (player) interactor = player.GetComponent<BTWInteractor>();
        }

        void Update()
        {
            CurrentRisk = 0;
            expiredRiskIds.Clear();
            foreach (var pair in risks)
            {
                if (Time.time - pair.Value.time > .6f) expiredRiskIds.Add(pair.Key);
                else CurrentRisk = Mathf.Max(CurrentRisk, pair.Value.value);
            }
            foreach (int id in expiredRiskIds) risks.Remove(id);
            if (!CaughtState && !Escaped && CurrentRisk > .39f && !signalledDanger)
            {
                signalledDanger = true;
                Moment?.Invoke(SceneMoment.NearbyDanger);
            }
            if (CurrentRisk < .12f) signalledDanger = false;
            if ((CaughtState || Escaped) && (!player || !player.CampaignControls) && Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame)
                Restart();
        }

        public void CollectMedicine()
        {
            if (medicineCollected || CaughtState || Escaped) return;
            medicineCollected = true;
            Moment?.Invoke(SceneMoment.ClinicMedicine);
            Notify(occupiedVillageSequence ? "Medicine secured. Head for the generator yard." : "Medicine found. Take it home.");
            Debug.Log("BTW_OBJECTIVE medicine_collected");
        }

        public void VisitFamily()
        {
            if (CaughtState || Escaped) return;
            bool firstVisit = !familyVisited;
            familyVisited = true;
            if (firstVisit) Moment?.Invoke(SceneMoment.FamilySupplies);
            if (occupiedVillageSequence)
            {
                if (firstVisit) Notify("Supplies secured. Find the clinic.");
                return;
            }
            if (medicineCollected && !medicineDelivered)
            {
                medicineDelivered = true;
                Notify("The medicine is safe at home. Find a way out.");
                Debug.Log("BTW_OBJECTIVE medicine_delivered");
            }
            else if (firstVisit) Notify("You made it home. Now find a way beyond the walls.");
            Debug.Log("BTW_OBJECTIVE family_reached");
        }

        public void DisableGenerator()
        {
            if (!generatorDisabled) Moment?.Invoke(SceneMoment.GeneratorDisabled);
            generatorDisabled = true;
            if (occupiedVillageSequence && lockedVillageGate) lockedVillageGate.SetActive(false);
            Notify("The searchlight has gone dark.");
            Debug.Log("BTW_OBJECTIVE generator_disabled");
        }

        public void DiscoverDrainage()
        {
            if (drainageDiscovered) return;
            drainageDiscovered = true;
            Notify("An old drain leads beyond the northern wall. Crouch to enter.");
            Debug.Log("BTW_OBJECTIVE drainage_discovered");
        }

        public void BorderFeedback(SceneMoment moment, string text)
        {
            Moment?.Invoke(moment);
            Notify(text);
            Debug.Log("BTW_OBJECTIVE " + moment);
        }

        public bool TryEscape(string route)
        {
            if (CaughtState || Escaped) return false;
            if (borderOutpost)
            {
                if (!borderOutpost.AllowsEscape(route))
                {
                    Notify(borderOutpost.Objective);
                    return false;
                }
            }
            else if (forestRoadSequence)
            {
                if (route != "Forest Road" || CurrentForestStep != ForestStep.Leave)
                {
                    Notify(ForestObjective);
                    return false;
                }
            }
            else if (occupiedVillageSequence && (!familyVisited || !medicineCollected || !generatorDisabled))
            {
                Notify(VillageObjective);
                return false;
            }
            if (!borderOutpost && !forestRoadSequence && !familyVisited)
            {
                Notify("Reach the family house before leaving the village.");
                return false;
            }
            Escaped = true;
            EscapeRoute = route;
            Moment?.Invoke(SceneMoment.Escaped);
            if (player) player.ControlsLocked = true;
            BTWPlayerController.SetCursorCaptured(false);
            Debug.Log("BTW_OBJECTIVE escaped route=" + route + " medicine=" + medicineDelivered + " generator=" + generatorDisabled);
            return true;
        }

        public void ReportRisk(Object source, float amount)
        {
            if (!source || CaughtState || Escaped) return;
            risks[source.GetInstanceID()] = new RiskSample { value = Mathf.Clamp01(amount), time = Time.time };
        }

        public void Caught(string reason)
        {
            if (CaughtState || Escaped) return;
            CaughtState = true;
            caughtReason = reason;
            Moment?.Invoke(SceneMoment.Caught);
            if (player) player.ControlsLocked = true;
            BTWPlayerController.SetCursorCaptured(false);
            Debug.Log("BTW_OBJECTIVE caught reason=" + reason);
        }

        public void Notify(string message, float duration = 4.2f)
        {
            notification = message;
            notificationUntil = Time.time + duration;
        }

        public void Restart()
        {
            var scene = SceneManager.GetActiveScene();
            if (scene.buildIndex >= 0) SceneManager.LoadScene(scene.buildIndex);
#if UNITY_EDITOR
            else UnityEditor.SceneManagement.EditorSceneManager.LoadSceneInPlayMode(scene.path, new LoadSceneParameters(LoadSceneMode.Single));
#else
            else SceneManager.LoadScene(0);
#endif
        }

        void BuildStyles()
        {
            if (objectiveStyle != null) return;
            objectiveStyle = new GUIStyle(GUI.skin.label) { fontSize = 22, alignment = TextAnchor.MiddleLeft };
            objectiveStyle.normal.textColor = Color.white;
            detailStyle = new GUIStyle(objectiveStyle) { fontSize = 15 };
            compassStyle = new GUIStyle(detailStyle) { alignment = TextAnchor.MiddleCenter, fontSize = 14 };
            centreStyle = new GUIStyle(objectiveStyle) { alignment = TextAnchor.MiddleCenter, fontSize = 30 };
            hintStyle = new GUIStyle(detailStyle) { alignment = TextAnchor.MiddleCenter, fontSize = 16 };
        }

        void OnGUI()
        {
            if (player && player.CampaignControls) return;
            BuildStyles();
            float scale = Mathf.Clamp(Screen.height / 900f, .65f, 1.6f);
            Matrix4x4 previousMatrix = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1));
            float width = Screen.width / scale, height = Screen.height / scale;
            Color previousColor = GUI.color;

            if (CaughtState || Escaped)
            {
                GUI.color = new Color(0, 0, 0, .76f);
                GUI.DrawTexture(new Rect(0, 0, width, height), Texture2D.whiteTexture);
                GUI.color = Color.white;
                GUI.Label(new Rect(width * .5f - 350, height * .4f, 700, 52), Escaped ? (forestRoadSequence ? "The Forest Road" : "Beyond the walls") : "Discovered", centreStyle);
                string detail = Escaped ? (borderOutpost ? "You crossed the border. The village can still be helped." : forestRoadSequence ? "You reached the far edge of the forest." : EscapeRoute == "Forest" ? "The forest is ahead." : "You slipped through the northern checkpoint.") : caughtReason;
                GUI.Label(new Rect(width * .5f - 350, height * .4f + 58, 700, 35), detail, hintStyle);
                if (Escaped && medicineDelivered)
                    GUI.Label(new Rect(width * .5f - 350, height * .4f + 90, 700, 30), "You brought the medicine home.", hintStyle);
                GUI.Label(new Rect(width * .5f - 350, height * .4f + 145, 700, 30), "R  —  Begin again", hintStyle);
                GUI.color = previousColor;
                GUI.matrix = previousMatrix;
                return;
            }

            string title = familyVisited ? "Escape the village" : "Reach the family house";
            string detailText = familyVisited ? (generatorDisabled ? "Cross the darkened checkpoint, or follow the old drain" : "Find a way beyond the northern wall") : "Find a way through the village";
            if (occupiedVillageSequence)
            {
                title = VillageObjective;
                detailText = !familyVisited ? "Leave the holding camp and follow the west lane" :
                    !medicineCollected ? "Look for the red cross in the northwestern courtyard" :
                    !generatorDisabled ? "Cross the central lane to the eastern utility yard" :
                    "The checkpoint is open. Head north.";
            }
            if (forestRoadSequence)
            {
                title = ForestObjective;
                detailText = CurrentForestStep switch
                {
                    ForestStep.Scavenge => "Check the supplies beside the lantern",
                    ForestStep.Cross => "Use the rocks for cover and watch the scout",
                    ForestStep.Rest => "Check the provisions on the porch",
                    _ => "The trail continues past the shelter"
                };
            }
            if (borderOutpost)
            {
                title = borderOutpost.Objective;
                detailText = borderOutpost.Detail;
            }
            GUI.Label(new Rect(44, 39, 580, 34), "◇  " + title, objectiveStyle);
            GUI.Label(new Rect(61, 72, 560, 25), "○  " + detailText, detailStyle);
            DrawCompass(width, player ? player.transform.eulerAngles.y : 0);
            DrawStance(48, height - 78, player && player.Crouched);

            if (medicineCollected)
                GUI.Label(new Rect(width - 170, height - 72, 130, 28), medicineDelivered ? "Medicine delivered" : "Medicine  1", detailStyle);
            if ((occupiedVillageSequence || forestRoadSequence || borderOutpost) && Cursor.lockState == CursorLockMode.Locked)
                GUI.DrawTexture(new Rect(width * .5f - 1.5f, height * .5f - 1.5f, 3, 3), Texture2D.whiteTexture);
            if (interactor && interactor.Current && Cursor.lockState == CursorLockMode.Locked)
                GUI.Label(new Rect(width * .5f - 300, height * .61f, 600, 30), "E  " + interactor.Current.PromptText, hintStyle);
            if (!string.IsNullOrEmpty(notification) && Time.time < notificationUntil)
            {
                GUI.color = new Color(1, 1, 1, Mathf.Min(1, notificationUntil - Time.time));
                GUI.Label(new Rect(width * .5f - 400, height - 138, 800, 28), notification, hintStyle);
            }
            if (CurrentRisk > .04f)
            {
                GUI.color = new Color(1, 1, 1, Mathf.Clamp01(CurrentRisk * 1.7f));
                GUI.Label(new Rect(width * .5f - 130, 111, 260, 26), CurrentRisk > .7f ? "You are being watched" : "Movement noticed", hintStyle);
                GUI.DrawTexture(new Rect(width * .5f - 55, 139, 110 * CurrentRisk, 2), Texture2D.whiteTexture);
            }
            if (player && player.StaminaVisibility > .02f)
            {
                GUI.color = new Color(1, 1, 1, player.StaminaVisibility * .65f);
                GUI.DrawTexture(new Rect(47, height - 25, 100 * player.Stamina, 2), Texture2D.whiteTexture);
            }
            if (Cursor.lockState != CursorLockMode.Locked)
            {
                GUI.color = new Color(1, 1, 1, .65f);
                GUI.Label(new Rect(width * .5f - 300, height - 42, 600, 26), "Click to continue  ·  WASD move  ·  Ctrl crouch  ·  E interact", hintStyle);
            }
            GUI.color = previousColor;
            GUI.matrix = previousMatrix;
        }

        void DrawCompass(float width, float bearing)
        {
            float middle = width * .5f;
            GUI.color = new Color(1, 1, 1, .43f);
            GUI.DrawTexture(new Rect(middle - 174, 51, 348, 1), Texture2D.whiteTexture);
            for (int a = 0; a < 360; a += 15)
            {
                float delta = Mathf.DeltaAngle(bearing, a);
                if (Mathf.Abs(delta) > 67) continue;
                float x = middle + delta * 2.5f;
                GUI.DrawTexture(new Rect(x, 48, 1, a % 90 == 0 ? 9 : 4), Texture2D.whiteTexture);
                if (a % 90 == 0)
                {
                    GUI.color = new Color(1, 1, 1, .88f);
                    string cardinal = a == 0 ? "N" : a == 90 ? "E" : a == 180 ? "S" : "W";
                    GUI.Label(new Rect(x - 16, 28, 32, 21), cardinal, compassStyle);
                    GUI.color = new Color(1, 1, 1, .43f);
                }
            }
            GUI.color = Color.white;
            GUI.Label(new Rect(middle - 12, 35, 24, 22), "▴", compassStyle);
        }

        void DrawStance(float x, float y, bool crouched)
        {
            GUI.color = new Color(1, 1, 1, .78f);
            GUI.DrawTexture(new Rect(x + 14, y, 9, 9), Texture2D.whiteTexture);
            DrawLine(new Vector2(x + 17, y + 11), new Vector2(x + (crouched ? 10 : 17), y + 27), 5);
            DrawLine(new Vector2(x + 15, y + 16), new Vector2(x + 4, y + 27), 4);
            DrawLine(new Vector2(x + 15, y + 17), new Vector2(x + 29, y + 25), 4);
            DrawLine(new Vector2(x + 11, y + 28), new Vector2(x + (crouched ? 22 : 10), y + 38), 5);
            DrawLine(new Vector2(x + (crouched ? 22 : 10), y + 38), new Vector2(x + (crouched ? 31 : 5), y + 49), 4);
            DrawLine(new Vector2(x + 17, y + 28), new Vector2(x + 23, y + 42), 5);
            DrawLine(new Vector2(x + 23, y + 42), new Vector2(x + 28, y + 49), 4);
        }

        static void DrawLine(Vector2 a, Vector2 b, float thickness)
        {
            Matrix4x4 matrix = GUI.matrix;
            float angle = Mathf.Atan2(b.y - a.y, b.x - a.x) * Mathf.Rad2Deg;
            GUIUtility.RotateAroundPivot(angle, a);
            GUI.DrawTexture(new Rect(a.x, a.y - thickness * .5f, Vector2.Distance(a, b), thickness), Texture2D.whiteTexture);
            GUI.matrix = matrix;
        }
    }
}
