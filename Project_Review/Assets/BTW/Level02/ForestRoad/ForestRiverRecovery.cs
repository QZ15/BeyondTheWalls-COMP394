using UnityEngine;
using BTW;

[RequireComponent(typeof(BoxCollider))]
public sealed class ForestRiverRecovery : MonoBehaviour
{
    [SerializeField] Transform southLanding;
    [SerializeField] Transform northLanding;
    [SerializeField] BTWObjectiveState objectives;

    public void Configure(Transform south, Transform north, BTWObjectiveState state)
    {
        southLanding = south;
        northLanding = north;
        objectives = state;
    }

    void OnTriggerEnter(Collider other)
    {
        var player = other.GetComponentInParent<BTWPlayerController>();
        if (!player || !objectives || objectives.CaughtState || objectives.Escaped) return;
        var landing = objectives.CurrentForestStep >= BTWObjectiveState.ForestStep.Rest &&
            player.transform.position.z > transform.position.z ? northLanding : southLanding;
        if (!landing) return;
        player.GetComponent<BTWFieldKit>()?.Hurt(.24f);
        player.Teleport(landing.position);
        objectives.Notify("The bank is too steep. Stay on the bridge trail.");
    }
}
