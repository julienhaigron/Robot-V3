using UnityEngine;

[CreateAssetMenu(fileName = "Overdrive", menuName = "ScriptableObject/Status/Overdrive")]
public class OverdriveStatus : AEntityStatus
{
	public int bonusTargets = 2;
	public int bonusZoneRange = 1;
}
