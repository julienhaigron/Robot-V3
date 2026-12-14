using UnityEngine;
using StatType = EntityEquipmentData.SecondaryStat.StatType;

public readonly struct DamageModifiers
{
	public readonly float general;
	public readonly float flank;
	public readonly float final;

	public float Multiplier => (1f + general) * (1f + flank) * (1f + final);

	public DamageModifiers ( Entity _user, Entity _target, AEntityAction _action, Tile.TileDirectionType? _side )
	{
		GameConfig.GameSettings config = GameConfig.current.game;
		bool isFront = _side == Tile.TileDirectionType.Front;
		float resistance = Resistance(_target, StatType.GeneralDamageResistance) + (isFront ? Resistance(_target, StatType.FrontResistance) : 0f);
		float flankStats = !_side.HasValue || isFront ? 0f
			: Bonus(_user, StatType.FlankDamageBonus, _action) - Resistance(_target, StatType.FlankResistance);

		general = Combine(Bonus(_user, StatType.GeneralDamageBonus, _action), Mathf.Min(resistance, config.maxDamageResistance));
		flank = _side.HasValue ? Mathf.Max(config.entityFlankRatio[_side.Value] + flankStats, 0f) : 0f;
		final = Combine(Bonus(_user, StatType.FinalDamageBonus, _action), 0f);
	}

	public static float Combine ( float _bonus, float _resistance )
	{
		return Mathf.Max(_bonus - _resistance, -1f);
	}

	private static float Bonus ( Entity _user, StatType _stat, AEntityAction _action )
	{
		return _user == null ? 0f : _user.GetStatBonus(_stat, _action);
	}

	private static float Resistance ( Entity _target, StatType _stat )
	{
		return _target == null ? 0f : _target.GetStatBonus(_stat);
	}
}
