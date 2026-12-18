using UnityEngine;

[CreateAssetMenu(fileName = "InflictStatusOnStatus", menuName = "ScriptableObject/PassiveEffect/InflictStatusOnStatus")]
public class InflictStatusOnStatusPassiveEffect : AEntityPassiveEffect
{
	public EntityStatusEnumID[] triggerStatuses = { EntityStatusEnumID.Stun, EntityStatusEnumID.Rooted };
	public EntityStatusEnumID addedStatus = EntityStatusEnumID.Marked;
	[Min(1)] public int duration = 1;

	public override void OnStatusInflicted ( Entity _source, Entity _target, EntityStatusEnumID _statusID )
	{
		if (_statusID != addedStatus && System.Array.IndexOf(triggerStatuses, _statusID) >= 0)
			_target.AddStatus(addedStatus, duration, _source);
	}
}
