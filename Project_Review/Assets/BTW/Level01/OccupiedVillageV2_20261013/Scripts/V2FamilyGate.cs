using UnityEngine;using BTW;
public sealed class V2FamilyGate:MonoBehaviour{
 public BTWObjectiveState objectives;public Transform leaf;public Collider closedCollider;public Vector3 hingeWorld;Quaternion closedRotation;Vector3 closedPosition;bool initialized;
 void Awake(){Init();}
 void Init(){if(initialized)return;if(!objectives)objectives=FindFirstObjectByType<BTWObjectiveState>();if(leaf){closedRotation=leaf.rotation;closedPosition=leaf.position;}initialized=true;}
 void Update(){Init();bool open=objectives&&objectives.familyVisited;if(closedCollider)closedCollider.enabled=!open;if(leaf){float angle=open?100:0;leaf.rotation=Quaternion.AngleAxis(angle,Vector3.up)*closedRotation;leaf.position=hingeWorld+Quaternion.AngleAxis(angle,Vector3.up)*(closedPosition-hingeWorld);}}
}
