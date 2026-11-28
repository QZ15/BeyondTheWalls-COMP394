using UnityEngine;

namespace BTW
{
    public sealed class BTWThrownStone : MonoBehaviour
    {
        bool landed;
        void OnCollisionEnter(Collision other)
        {
            if (landed) return;
            landed = true;
            Vector3 point = other.GetContact(0).point;
            BTWGuardPatrol.HearImpact(point);
            BTWFieldKit.Sound(BTWCampaignConfig.Current.impact, point, .82f);
            Destroy(gameObject);
        }
    }
}
