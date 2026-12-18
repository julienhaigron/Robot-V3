using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(fileName = "DamageOnDeath", menuName = "ScriptableObject/PassiveEffect/DamageOnDeath")]
public class DamageOnDeathPassiveEffect : AEntityPassiveEffect
{
	public int explosionRange = 1;
	public int damage;

	public List<Tile> GetBlastTiles ( Tile _center )
	{
		return GridManager.Instance.GetTilesInVisionRange(_center, 1, explosionRange, false, true, true);
	}

	public override void OnDeathTrigger ( Entity _deadEntity )
	{
		base.OnDeathTrigger(_deadEntity);

		foreach (Tile tile in GetBlastTiles(_deadEntity.Displacement.Coordinates.GetTile()))
		{
			Entity victim = tile.GetCurrentEntity();
			if (victim == null || victim == _deadEntity || victim.Equipment.IsDead)
				continue;

			victim.Equipment.TakeDamage(new EntityEquipmentPlugin.TakeDamageCallback()
			{
				damage = victim.Equipment.GetDamageAfterResistances(damage),
				entityAttacker = _deadEntity,
				entityTargeted = victim
			});
		}
	}
}
