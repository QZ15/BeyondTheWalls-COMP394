using UnityEngine;

namespace BTW
{
    // The final level keeps its sequence local. The shared HUD and completion state
    // display this scene's text only when the scene explicitly assigns this component.
    public sealed class BorderProgression : MonoBehaviour
    {
        public enum Step { Infiltrate, Alarm, Gate, Leave }
        public Step Current { get; private set; }
        public BTWObjectiveState objectives;
        public BorderGate gate;
        public GameObject alarmBeacon;
        public Light[] alarmFloods;
        public AudioSource machinery;
        public const string Route = "Border Outpost";

        public string Objective => Current switch
        {
            Step.Infiltrate => "Infiltrate the outpost",
            Step.Alarm => "Disable the alarm",
            Step.Gate => "Open the border gate",
            _ => "Cross the border"
        };

        public string Detail => Current switch
        {
            Step.Infiltrate => "Enter the supply yard and watch the patrol",
            Step.Alarm => "Find the red panel at the base of the control tower",
            Step.Gate => "Use the gate control beside the northern gate",
            _ => "Go through the gate and follow the road out"
        };

        public void EnterYard()
        {
            if (Current != Step.Infiltrate || objectives.CaughtState || objectives.Escaped) return;
            Current = Step.Alarm;
            objectives.BorderFeedback(BTWObjectiveState.SceneMoment.BorderEntered, "Inside the outpost. Find the alarm panel.");
        }

        public bool CanUse(BTWInteractable.InteractionKind kind) =>
            (kind == BTWInteractable.InteractionKind.BorderAlarm && Current == Step.Alarm) ||
            (kind == BTWInteractable.InteractionKind.BorderGate && Current == Step.Gate);

        public bool TryUse(BTWInteractable.InteractionKind kind)
        {
            if (objectives.CaughtState || objectives.Escaped) return false;
            if (!CanUse(kind))
            {
                objectives.Notify(kind == BTWInteractable.InteractionKind.BorderGate && Current < Step.Gate
                    ? "Gate locked. Disable the alarm at the tower." : Objective);
                return false;
            }
            if (Current == Step.Alarm)
            {
                Current = Step.Gate;
                if (alarmBeacon) alarmBeacon.SetActive(false);
                foreach (var flood in alarmFloods) if (flood) flood.gameObject.SetActive(false);
                if (machinery) machinery.Stop();
                objectives.BorderFeedback(BTWObjectiveState.SceneMoment.BorderAlarmOff, "Alarm disabled. The gate controls are unlocked.");
            }
            else
            {
                if (!gate || !gate.BeginOpening()) return false;
                Current = Step.Leave;
                objectives.BorderFeedback(BTWObjectiveState.SceneMoment.BorderGateMoving, "Gate opening. Cross the border.");
            }
            return true;
        }

        public bool AllowsEscape(string route) => Current == Step.Leave && gate && gate.IsOpen && route == Route;
    }
}

