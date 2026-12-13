using UnityEngine;

[CreateAssetMenu(fileName = "Smoked", menuName = "ScriptableObject/Status/Smoked")]
public class SmokedStatus : AEntityStatus
{
	public override void ApplyStatus ( Tile _tile )
	{
		base.ApplyStatus(_tile);

		_tile.SetOpticVisionBlocked(true);
	}

	public override void RemoveStatus ( Tile _tile )
	{
		base.RemoveStatus(_tile);

		_tile.SetOpticVisionBlocked(false);
	}
}
