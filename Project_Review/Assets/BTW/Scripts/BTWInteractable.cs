using UnityEngine;

namespace BTW
{
    public sealed class BTWInteractable : MonoBehaviour
    {
        public enum InteractionKind { Medicine, Family, Generator, ForestSupplies, ForestRest, BorderAlarm, BorderGate, Stone, Food, Water }
        public InteractionKind kind;
        public string prompt;
        public BTWPowerController power;
        public GameObject collectedVisual;
        public BTWObjectiveState objectives;
        public bool Used { get; private set; }

        public string PromptText => kind == InteractionKind.BorderGate && objectives && objectives.borderOutpost &&
            !objectives.borderOutpost.CanUse(kind) ? "Check gate (locked)" :
            !string.IsNullOrEmpty(prompt) ? prompt :
            kind == InteractionKind.Medicine ? "Take medicine" :
            kind == InteractionKind.Family ? "Check the family house" : "Disable generator";

        public bool IsFieldSupply => kind >= InteractionKind.Stone;
        public bool CanUse => !Used || (kind == InteractionKind.Family && (!objectives || !objectives.occupiedVillageSequence));

        void Awake()
        {
            if (!objectives) objectives = FindFirstObjectByType<BTWObjectiveState>();
            if (!power && kind == InteractionKind.Generator) power = GetComponentInParent<BTWPowerController>();
        }

        public void Interact()
        {
            if (!CanUse || !objectives || objectives.CaughtState || objectives.Escaped) return;
            if (IsFieldSupply)
            {
                var kit = objectives.player ? objectives.player.GetComponent<BTWFieldKit>() : null;
                if (kit && kit.Collect(this)) { Used = true; gameObject.SetActive(false); }
                return;
            }
            if (objectives.borderOutpost)
            {
                if (objectives.borderOutpost.TryUse(kind)) Used = true;
                return;
            }
            if (objectives.forestRoadSequence)
            {
                if (kind != InteractionKind.ForestSupplies && kind != InteractionKind.ForestRest) return;
                var step = kind == InteractionKind.ForestSupplies
                    ? BTWObjectiveState.ForestStep.Scavenge : BTWObjectiveState.ForestStep.Rest;
                if (!objectives.CompleteForestStep(step)) return;
                Used = true;
                if (collectedVisual) collectedVisual.SetActive(false);
                return;
            }
            if (!objectives.CanAdvanceVillage(kind)) return;
            switch (kind)
            {
                case InteractionKind.Medicine:
                    objectives.CollectMedicine();
                    Used = true;
                    if (collectedVisual) collectedVisual.SetActive(false);
                    break;
                case InteractionKind.Family:
                    objectives.VisitFamily();
                    Used = true;
                    if (objectives.occupiedVillageSequence && collectedVisual) collectedVisual.SetActive(false);
                    break;
                case InteractionKind.Generator:
                    if (!power) power = FindFirstObjectByType<BTWPowerController>();
                    if (power) power.DisablePower();
                    else objectives.DisableGenerator();
                    Used = true;
                    break;
            }
        }
    }
}
