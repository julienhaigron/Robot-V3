using System.Collections.Generic;
using System.Text;
using UnityEngine;

public static class LocalizedDataExtensions
{
	private static readonly Dictionary<Object, string> m_keys = new();

	public static string GetLocalizedName ( this EntityActionData _data )
	{
		return _data == null ? "" : LocalizationManager.Instance.Get(KeyOf(_data, "action"), _data.displayName);
	}

	public static string GetCarrierTypeLabel ( this EntityActionData _ability )
	{
		return _ability == null ? "" : _ability.type.GetLocalizedTitle().ToLowerInvariant();
	}

	public static string GetLocalizedDescription ( this EntityActionData _data )
	{
		if (_data != null && _data.IsSpecialAbility && _data.abilityEffect == EntityActionData.SpecialAbilityEffect.Status)
			return GameAssets.current.game.entityStatus[_data.abilityStatus].GetLocalizedDescription();

		return _data == null ? "" : LocalizationManager.Instance.Get(KeyOf(_data, "action") + "_desc", "");
	}

	public static string GetLocalizedName ( this EntityEquipmentData _data )
	{
		return _data == null ? "" : LocalizationManager.Instance.Get(KeyOf(_data, "component"), _data.displayName);
	}

	public static string GetLocalizedName ( this AEntityStatus _data )
	{
		return _data == null ? "" : LocalizationManager.Instance.Get(KeyOf(_data, "status"), _data.name);
	}

	public static string GetLocalizedDescription ( this AEntityStatus _data )
	{
		return _data == null ? "" : LocalizationManager.Instance.Get(KeyOf(_data, "status") + "_desc", _data.description);
	}

	public static string GetDurationText ( this AEntityStatus _data, int _duration )
	{
		bool isRound = _data != null && _data.durationType == AEntityStatus.DurationType.Round;
		LocalizationKey key = isRound
			? _duration > 1 ? LocalizationKey.tooltip_duration_rounds : LocalizationKey.tooltip_duration_round
			: _duration > 1 ? LocalizationKey.tooltip_duration_ticks : LocalizationKey.tooltip_duration_tick;
		return string.Format(LocalizationManager.Instance.Get(key), _duration);
	}

	public static string GetLocalizedName ( this AEntityPassiveEffect _data )
	{
		return _data == null ? "" : LocalizationManager.Instance.Get(KeyOf(_data, "effect"), _data.displayName);
	}

	public static string GetLocalizedName ( this AItemData _data )
	{
		return _data == null ? "" : LocalizationManager.Instance.Get(KeyOf(_data, "item"), _data.name);
	}

	public static string GetLocalizedDescription ( this AItemData _data )
	{
		return _data == null ? "" : string.Format(LocalizationManager.Instance.Get(KeyOf(_data, "item") + "_desc", ""), _data.GetDescriptionValues());
	}

	public static string GetLocalizedName ( this DayEventData _data )
	{
		return _data == null ? "" : LocalizationManager.Instance.Get(KeyOf(_data, "event"), _data.displayName);
	}

	public static string GetLocalizedLore ( this DayEventData _data )
	{
		return _data == null ? "" : LocalizationManager.Instance.Get(KeyOf(_data, "event") + "_lore", _data.lore);
	}

	public static string GetLocalizedName ( this MissionData _data )
	{
		return _data == null ? "" : LocalizationManager.Instance.Get(KeyOf(_data, "mission"), _data.missionName);
	}

	public static string GetLocalizedName ( this UpgradeAsset _data )
	{
		return _data == null ? "" : LocalizationManager.Instance.Get(KeyOf(_data, "upgrade"), _data.displayName);
	}

	public static string GetLocalizedName ( this UnitPreset _data )
	{
		return _data == null ? "" : LocalizationManager.Instance.Get(KeyOf(_data, "unit"), _data.displayName);
	}

	public static string GetLocalizedName ( this Currency _data )
	{
		return _data == null ? "" : LocalizationManager.Instance.Get(KeyOf(_data, "currency"), _data.displayName);
	}

	private static string KeyOf ( Object _asset, string _section )
	{
		if (m_keys.TryGetValue(_asset, out string key))
			return key;

		key = _section + "/" + Sanitize(_asset.name);
		m_keys[_asset] = key;
		return key;
	}

	private static string Sanitize ( string _name )
	{
		StringBuilder builder = new StringBuilder(_name.Length);

		for (int i = 0; i < _name.Length; i++)
		{
			char character = _name[i];
			builder.Append(char.IsLetterOrDigit(character) ? char.ToLowerInvariant(character) : '_');
		}

		return builder.ToString();
	}
}
