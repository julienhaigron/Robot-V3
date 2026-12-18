#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;

public static class CsvTypeConverter
{
    private static readonly HashSet<Type> s_assetTypes = new()
    {
        typeof(FrameEquipmentData), typeof(ReactorEquipmentData), typeof(BrainEquipmentData), typeof(NeuronalMembraneEquipmentData),
        typeof(WeaponEquipmentData), typeof(ToolEquipmentData), typeof(ArmorEquipmentData), typeof(OccultorEquipmentData),
        typeof(ChipsetEquipmentData), typeof(AItemData)
    };

    private static readonly HashSet<Type> s_assetListTypes = new()
    {
        typeof(ChipsetEquipmentData[]), typeof(EntityEquipmentData[]), typeof(AEntityStatus[])
    };

    private static IEnumerable<string> SplitNames ( string _rawValue )
    {
        foreach (string raw in _rawValue.Split(","))
        {
            if (!string.IsNullOrWhiteSpace(raw))
                yield return raw.Trim();
        }
    }

    private static float ParseStatValue ( EntityEquipmentData.SecondaryStat.StatType _type, string _rawValue )
    {
        float value = float.Parse(_rawValue);
        bool isPercentage = GameConfig.current.meta.formatPerStartTypeDictionary.TryGetValue(_type, out EntityEquipmentData.SecondaryStat.StatTypeFormat format)
            && format == EntityEquipmentData.SecondaryStat.StatTypeFormat.Percentage;
        return isPercentage && Mathf.Abs(value) > 1f ? value / 100f : value;
    }

    public static object Convert ( string _rawValue, Type _targetType )
    {
        #region Base Vars
        if (string.IsNullOrEmpty(_rawValue) || string.Equals(_rawValue, "-") || string.Equals(_rawValue, " "))
            return default;
        else if (_targetType == typeof(string))
            return _rawValue;
        else if (_targetType == typeof(int))
            return int.Parse(_rawValue);
        else if (_targetType == typeof(float))
		{
            if (float.TryParse(_rawValue, out float value) && Mathf.Abs(value) > 1)
                return value / 100f;
            else
                return float.Parse(_rawValue);
		}
        else if (_targetType == typeof(ulong))
            return ulong.Parse(_rawValue);
        else if (_targetType == typeof(bool))
		{
            if (!string.IsNullOrEmpty(_rawValue) && string.Equals(_rawValue, "TRUE"))
                return true;
            else if (!string.IsNullOrEmpty(_rawValue) && string.Equals(_rawValue, "FALSE"))
                return false;
            else
                return bool.Parse(_rawValue);
		}
        else if (_targetType == typeof(Vector2Int))
		{
            Vector2Int value = new(0, 0);
            if(string.IsNullOrEmpty(_rawValue))
                return value;
            string[] splits = _rawValue.Split("-");
            if (splits.Length >= 1)
                value.x = int.Parse(splits[0]);
            if(splits.Length >= 2)
                value.y = int.Parse(splits[1]);

            return value;
		}
        #endregion

        #region Scriptables
        else if (s_assetTypes.Contains(_targetType))
            return TryGetAsset(_rawValue, _targetType, out ScriptableObject asset) ? asset : null;
        else if (s_assetListTypes.Contains(_targetType))
            return GetAssets(_rawValue, _targetType.GetElementType());
        #endregion

        #region Class

        else if (_targetType == typeof(EntityEquipmentData.SecondaryStat))
        {
            if (string.IsNullOrEmpty(_rawValue))
                return null;
            EntityEquipmentData.SecondaryStat stat = new();
            string[] vars = _rawValue.Replace(" ", "").Split(";");
            if (vars.Length < 2)
                return null;

            stat.type = (EntityEquipmentData.SecondaryStat.StatType)Convert(vars[0], typeof(EntityEquipmentData.SecondaryStat.StatType));
            stat.value = ParseStatValue(stat.type, vars[1]);

            return stat;
        }
        else if (_targetType == typeof(EntityEquipmentData.SecondaryStat[]))
            return ConvertList<EntityEquipmentData.SecondaryStat>(_rawValue);

        else if (_targetType == typeof(ChipsetEquipmentData.ConditionalStatBonus))
        {
            if (string.IsNullOrEmpty(_rawValue))
                return null;
            ChipsetEquipmentData.ConditionalStatBonus stat = new();
            string[] vars = _rawValue.Replace(" ", "").Split(";");
            if (vars.Length < 3)
                return null;

            EntityEquipmentData.SecondaryStat.StatType type = (EntityEquipmentData.SecondaryStat.StatType)Convert(vars[0], typeof(EntityEquipmentData.SecondaryStat.StatType));
            stat.bonus = new()
            {
                type = type,
                value = ParseStatValue(type, vars[1])
            };
            stat.conditionType = (Condition.ConditionType)Convert(vars[2], typeof(Condition.ConditionType));

            return stat;
        }
        else if (_targetType == typeof(ChipsetEquipmentData.ConditionalStatBonus[]))
            return ConvertList<ChipsetEquipmentData.ConditionalStatBonus>(_rawValue);

        else if (_targetType == typeof(AEntityPassiveEffect.PassiveEffectContainer))
        {
            if (string.IsNullOrEmpty(_rawValue))
                return null;
            string[] vars = _rawValue.Replace(" ", "").Split(";");
            if (vars.Length < 5)
                return null;

            AEntityPassiveEffect.PassiveEffectContainer passiveEffect = new()
            {
                enumID = (EntityPassiveEffectEnumID)Convert(vars[0], typeof(EntityPassiveEffectEnumID)),
                conditionType = (Condition.ConditionType)Convert(vars[1], typeof(Condition.ConditionType)),
                targetType = (EntityActionData.TargetType)Convert(vars[2], typeof(EntityActionData.TargetType)),
                aoeType = (EntityActionData.AOEType)Convert(vars[3], typeof(EntityActionData.AOEType)),
                centerType = (EntityActionData.AOECenterType)Convert(vars[4], typeof(EntityActionData.AOECenterType)),
                effectRange = vars.Length == 6 ? (Vector2Int)Convert(vars[5], typeof(Vector2Int)) : new(-1,-1)
            };

            return passiveEffect;
        }
        else if (_targetType == typeof(AEntityPassiveEffect.PassiveEffectContainer[]))
            return ConvertList<AEntityPassiveEffect.PassiveEffectContainer>(_rawValue);


        #endregion

        #region Enums
        else if (_targetType == typeof(EntityActionEnumID[]))
        {
            string[] raw = _rawValue.Replace(" ", "").Split(",");

            List<EntityActionEnumID> result = new();
            foreach (string item in raw)
            {
                if (!Enum.TryParse(typeof(EntityActionEnumID), item, out object rawResult))
                    Debug.Log("Missing action value: " + item);
                else
                    result.Add((EntityActionEnumID)rawResult);
            }

            return result.ToArray();
        }
        else if (_targetType == typeof(Entity.EntityState[]))
        {
            string[] raw = _rawValue.Replace(" ", "").Split(",");

            List<Entity.EntityState> result = new();
            foreach (string item in raw)
            {
                result.Add((Entity.EntityState)Enum.Parse(typeof(Entity.EntityState), item));
            }

            return result.ToArray();
        }
        else if (_targetType.IsEnum)
            return Enum.Parse(_targetType, _rawValue);
		#endregion

		Debug.Log("Unsupported CSV type: " + _targetType.Name);
        return null;
    }

    private static T[] ConvertList<T> ( string _rawValue )
    {
        List<T> items = new();
        foreach (string rawItem in _rawValue.Replace(" ", "").Split(","))
            items.Add((T)Convert(rawItem.Replace("[", "").Replace("]", ""), typeof(T)));

        return items.ToArray();
    }

    private static Array GetAssets ( string _rawValue, Type _elementType )
    {
        List<ScriptableObject> assets = new();
        foreach (string raw in SplitNames(_rawValue))
        {
            if (TryGetAsset(raw, _elementType, out ScriptableObject asset) || TryGetAsset(raw.Replace(" ", ""), _elementType, out asset))
                assets.Add(asset);
        }

        Array result = Array.CreateInstance(_elementType, assets.Count);
        for (int i = 0; i < assets.Count; i++)
            result.SetValue(assets[i], i);
        return result;
    }

    private static bool TryGetAsset ( string _name, Type _type, out ScriptableObject _asset )
    {
        foreach (string guid in AssetDatabase.FindAssets("t:" + _type.Name))
        {
            _asset = AssetDatabase.LoadAssetAtPath(AssetDatabase.GUIDToAssetPath(guid), _type) as ScriptableObject;
            if (_asset != null && string.Equals(_asset.name, _name))
                return true;
        }

        _asset = null;
        return false;
    }
}
#endif
