using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace BTW
{
    // Optional component: a bounded, non-destructive integration check after scene creation.
    public sealed class BTWGameplayDiagnostics : MonoBehaviour
    {
        public bool runOnStart = true;

        void Start()
        {
            if (runOnStart) Debug.Log(ValidateScene());
            foreach (string argument in System.Environment.GetCommandLineArgs())
            {
                if (argument == "-btwSmoke") StartCoroutine(RunScenario());
                if (argument == "-btwProfile") StartCoroutine(ProfileFrames());
            }
        }

        IEnumerator ProfileFrames()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                Debug.Log("BTW_FRAME_SAMPLE unavailable: no graphics device; headless timing is not a rendered-frame performance measurement.");
                yield break;
            }
            yield return new WaitForSecondsRealtime(4);
            var times = new List<float>(300);
            float total = 0;
            for (int i = 0; i < 300; i++)
            {
                yield return null;
                float frame = Time.unscaledDeltaTime;
                times.Add(frame);
                total += frame;
            }
            times.Sort();
            float fps = 300 / Mathf.Max(.001f, total);
            float p95 = times[Mathf.Clamp(Mathf.CeilToInt(times.Count * .95f) - 1, 0, times.Count - 1)] * 1000;
            Debug.Log(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "BTW_FRAME_SAMPLE average_fps={0:F1} p95_frame_ms={1:F2} frames=300 resolution={2}x{3} quality={4} gpu={5} viewpoint=current_player_view frame_cap={6}",
                fps, p95, Screen.width, Screen.height, QualitySettings.names[QualitySettings.GetQualityLevel()],
                SystemInfo.graphicsDeviceName, Application.targetFrameRate));
        }

        IEnumerator RunScenario()
        {
            yield return null;
            var state = FindFirstObjectByType<BTWObjectiveState>();
            var power = FindFirstObjectByType<BTWPowerController>();
            var player = FindFirstObjectByType<BTWPlayerController>();
            var failures = new List<string>();
            if (!state || !power || !player)
            {
                Debug.LogError("BTW_GAMEPLAY_SCENARIO FAIL required component missing");
                yield break;
            }
            if (state.TryEscape("StandardGate")) failures.Add("exit accepted before family objective");
            state.CollectMedicine();
            state.VisitFamily();
            power.DisablePower();
            if (!state.medicineCollected || !state.medicineDelivered || !state.familyVisited)
                failures.Add("family or medicine objective did not complete");
            if (!state.generatorDisabled || power.IsPowered) failures.Add("generator power did not shut down");
            foreach (var searchlight in FindObjectsByType<BTWSearchlight>(FindObjectsSortMode.None))
            {
                if (searchlight.IsPowered || (searchlight.beamLight && searchlight.beamLight.enabled))
                    failures.Add("searchlight remains powered: " + searchlight.name);
                if (searchlight.beamVisual && searchlight.beamVisual.activeSelf)
                    failures.Add("searchlight beam remains visible: " + searchlight.name);
            }
            if (!state.TryEscape("Forest") || !state.Escaped || !player.ControlsLocked)
                failures.Add("forest completion did not lock and finish the player state");
            Debug.Log("BTW_GAMEPLAY_SCENARIO " + (failures.Count == 0 ? "PASS" : "FAIL") +
                " checks=family_gate,medicine_delivery,generator_power,searchlight_visual,forest_completion" +
                (failures.Count == 0 ? "" : " failures=" + string.Join(" | ", failures)));
        }

        public static string ValidateScene()
        {
            var failures = new List<string>();
            var players = FindObjectsByType<BTWPlayerController>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            var objectives = FindObjectsByType<BTWObjectiveState>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            var targets = FindObjectsByType<BTWInteractable>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            var exits = FindObjectsByType<BTWExitTrigger>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            var beams = FindObjectsByType<BTWSearchlight>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            var guards = FindObjectsByType<BTWGuardPatrol>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            if (players.Length != 1) failures.Add("expected one player, found " + players.Length);
            if (objectives.Length != 1) failures.Add("expected one objective state, found " + objectives.Length);
            if (players.Length > 0)
            {
                if (!players[0].playerCamera) failures.Add("player camera unassigned");
                if (Mathf.Abs(players[0].standingEyeHeight - 1.38f) > .01f) failures.Add("standing eye differs from 1.38m");
                if (Mathf.Abs(players[0].crouchingEyeHeight - .88f) > .01f) failures.Add("crouch eye differs from 0.88m");
                if (!players[0].GetComponent<BTWInteractor>()) failures.Add("player interactor missing");
            }
            bool medicine = false, family = false, generator = false, standard = false, forest = false, drainage = false;
            foreach (var target in targets)
            {
                medicine |= target.kind == BTWInteractable.InteractionKind.Medicine;
                family |= target.kind == BTWInteractable.InteractionKind.Family;
                generator |= target.kind == BTWInteractable.InteractionKind.Generator;
                if (!target.GetComponentInChildren<Collider>() && !target.GetComponent<Collider>())
                    failures.Add("interaction collider missing: " + target.name);
            }
            foreach (var exit in exits)
            {
                standard |= exit.kind == BTWExitTrigger.ExitKind.StandardGate;
                forest |= exit.kind == BTWExitTrigger.ExitKind.Forest;
                drainage |= exit.kind == BTWExitTrigger.ExitKind.Drainage;
            }
            if (!medicine) failures.Add("medicine interaction missing");
            if (!family) failures.Add("family interaction missing");
            if (!generator) failures.Add("generator interaction missing");
            if (!standard) failures.Add("standard exit missing");
            if (!forest) failures.Add("forest exit missing");
            if (!drainage) failures.Add("drainage discovery trigger missing");
            if (beams.Length == 0) failures.Add("searchlight missing");
            foreach (var beam in beams) if (!beam.beamLight) failures.Add("searchlight Light unassigned: " + beam.name);
            if (guards.Length == 0) failures.Add("guard patrol missing");
            var message = new StringBuilder("BTW_GAMEPLAY_SMOKE ");
            message.Append(failures.Count == 0 ? "PASS" : "FAIL");
            message.Append(" players=").Append(players.Length).Append(" targets=").Append(targets.Length)
                .Append(" exits=").Append(exits.Length).Append(" guards=").Append(guards.Length).Append(" searchlights=").Append(beams.Length);
            foreach (var failure in failures) message.Append("\n - ").Append(failure);
            return message.ToString();
        }
    }
}
