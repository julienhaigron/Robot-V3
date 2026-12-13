using UnityEngine;

[CreateAssetMenu(fileName = "Thorns", menuName = "ScriptableObject/Status/Thorns")]
public class ThornsStatus : AEntityStatus
{
	[Range(0f, 1f)] public float reflectRatio = .3f;

	public override void OnDamageTaken ( Entity _holder, EntityEquipmentPlugin.TakeDamageCallback _damageInfo )
	{
		_holder.Equipment.ReflectDamage(_damageInfo, reflectRatio);
	}
}
