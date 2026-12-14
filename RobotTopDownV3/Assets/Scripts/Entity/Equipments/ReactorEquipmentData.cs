using UnityEngine;
using Sirenix.OdinInspector;

[CreateAssetMenu(fileName = "ReactorData", menuName = "ScriptableObject/Equipment/ReactorData", order = 1)]
public class ReactorEquipmentData : EntityEquipmentData
{
	[BoxGroup(GroupID = "Stat"), Parsing("Charges"), Min(0)]
	public int abilityCharges;
	[BoxGroup(GroupID = "Stat"), Parsing("Ratio (pts/charge)"), Min(0)]
	public int abilityRatio;

	public bool HasAbilityCharges => abilityCharges > 0 && abilityRatio > 0;
}
