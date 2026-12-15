using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Sirenix.OdinInspector;
using System.Linq;

[CreateAssetMenu(fileName = "NeuronalMembrane", menuName = "ScriptableObject/Equipment/NeuronalMembrane", order = 1)]
public class NeuronalMembraneEquipmentData : EntityEquipmentData
{
    [BoxGroup(GroupID = "Stat"), Parsing("Equipment slot")]
    public int equipmentSlotAvailable = 2;
    /*[Min(0), BoxGroup(GroupID = "Stat"), Parsing("Vision range")]
    public int visionRange = 8;*/

    [BoxGroup(GroupID = "AI"), Parsing("Vision type")]
    public VisionTypes visionType;

    public enum VisionTypes
    {
        Optic,
        Thermic,
        Radar
    }

    public static SecondaryStat.StatType GetCamoStat ( VisionTypes _vision )
    {
        return _vision switch
        {
            VisionTypes.Thermic => SecondaryStat.StatType.ThermicCamo,
            VisionTypes.Radar => SecondaryStat.StatType.RadarCamo,
            _ => SecondaryStat.StatType.VisualCamo
        };
    }

    public static SecondaryStat.StatType GetPerceptionStat ( VisionTypes _vision )
    {
        return _vision switch
        {
            VisionTypes.Thermic => SecondaryStat.StatType.ThermicPerception,
            VisionTypes.Radar => SecondaryStat.StatType.RadarPerception,
            _ => SecondaryStat.StatType.VisualPerception
        };
    }

	public override StatDescription[] GetDesciption ()
    {
        List<StatDescription> description = base.GetDesciption().ToList();
        description.Add(new() { ID = SecondaryStat.StatType.EquipmentSlot, floatValue = equipmentSlotAvailable, stringValue = null });
        //description.Add(new() { ID = SecondaryStat.StatType.VisionRange, floatValue = visionRange, stringValue = visionRange + " C" });
        description.Add(new() { ID = SecondaryStat.StatType.VisionType, floatValue = 0, stringValue = visionType.GetLocalizedTitle() });
        description.AddRange(GetSenseDescriptions());

        return description.ToArray();
    }

	private IEnumerable<StatDescription> GetSenseDescriptions ()
	{
		GameConfig.GameSettings rules = GameConfig.current.game;
		LocalizationManager localization = LocalizationManager.Instance;
		int range = rules.rangePerVisionType[visionType];
		string Tiles ( int _range ) => string.Format(localization.Get(LocalizationKey.stat_value_tiles), _range);
		switch (visionType)
		{
			case VisionTypes.Thermic:
				yield return Info(localization.Get(LocalizationKey.stat_sense_walls), Tiles(range));
				yield return Info(localization.Get(LocalizationKey.stat_sense_hot), Tiles(Mathf.Max(range, rules.heatedThermicRange)));
				break;
			case VisionTypes.Radar:
				yield return Info(localization.Get(LocalizationKey.stat_sense_motion), Tiles(range));
				break;
			default:
				yield return Info(SecondaryStat.StatType.VisionRange.GetLocalizedTitle(), Tiles(range));
				break;
		}
	}

	public string GetSenseSummary ()
	{
		GameConfig.GameSettings rules = GameConfig.current.game;
		LocalizationManager localization = LocalizationManager.Instance;
		int range = rules.rangePerVisionType[visionType];
		return visionType switch
		{
			VisionTypes.Thermic => string.Format(localization.Get(LocalizationKey.component_card_sense_thermic), range, Mathf.Max(range, rules.heatedThermicRange), rules.heatDuration),
			VisionTypes.Radar => string.Format(localization.Get(LocalizationKey.component_card_sense_radar), range, rules.radarMotionDuration),
			_ => string.Format(localization.Get(LocalizationKey.component_card_sense_optic), range)
		};
	}

	public static string GetVisionTip ( VisionTypes _vision, int _opticRange, int _range, int _heatedRange )
	{
		GameConfig.GameSettings rules = GameConfig.current.game;
		LocalizationManager localization = LocalizationManager.Instance;
		return _vision switch
		{
			VisionTypes.Thermic => string.Format(localization.Get(LocalizationKey.stat_tip_vision_thermic), _opticRange, _range, _heatedRange, rules.heatDuration),
			VisionTypes.Radar => string.Format(localization.Get(LocalizationKey.stat_tip_vision_radar), _opticRange, _range, rules.radarMotionDuration, rules.radarShotPenalty.ToPercentText()),
			_ => string.Format(localization.Get(LocalizationKey.stat_tip_vision_optic), _opticRange, rules.occultedOpticRange)
		};
	}

	public static string GetOccultationText ( VisionTypes _vision )
	{
		LocalizationManager localization = LocalizationManager.Instance;
		return _vision switch
		{
			VisionTypes.Thermic => localization.Get(LocalizationKey.stat_value_occult_thermic),
			VisionTypes.Radar => localization.Get(LocalizationKey.stat_value_occult_radar),
			_ => string.Format(localization.Get(LocalizationKey.stat_value_occult_optic), GameConfig.current.game.occultedOpticRange)
		};
	}

	public override void OnParse ( ImportedData _data )
	{
		base.OnParse(_data);

	}
}
