using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Sirenix.OdinInspector;
using System.Linq;

[CreateAssetMenu(fileName = "OccultorData", menuName = "ScriptableObject/Equipment/OccultorData", order = 1)]
public class OccultorEquipmentData : EntityEquipmentData
{
    [BoxGroup(GroupID = "Stat"), Parsing("Radar camo")]
    public float soundCamo = .3f;
    [BoxGroup(GroupID = "Stat"), Parsing("Optic camo")]
    public float visualCamo = .2f;
    [BoxGroup(GroupID = "Stat"), Parsing("Thermic camo")]
    public float thermicCamo = .2f;
    [BoxGroup(GroupID = "Stat"), Parsing("SecondaryStat")]
    public SecondaryStat[] statBonuses;

    public float GetCamo ( NeuronalMembraneEquipmentData.VisionTypes _vision )
    {
        return _vision switch
        {
            NeuronalMembraneEquipmentData.VisionTypes.Thermic => thermicCamo,
            NeuronalMembraneEquipmentData.VisionTypes.Radar => soundCamo,
            _ => visualCamo
        };
    }

	public override StatDescription[] GetDesciption ()
    {
        List<StatDescription> description = base.GetDesciption().ToList();
        description.Add(new() { ID = SecondaryStat.StatType.RadarCamo, floatValue = soundCamo, stringValue = (soundCamo *100f) + " %" });
        description.Add(new() { ID = SecondaryStat.StatType.VisualCamo, floatValue = visualCamo, stringValue = (visualCamo * 100f) + " %" });
        description.Add(new() { ID = SecondaryStat.StatType.ThermicCamo, floatValue = thermicCamo, stringValue = (thermicCamo * 100f) + " %" });
        foreach (SecondaryStat bonus in statBonuses)
            description.Add(bonus.GetDescription());

        LocalizationManager localization = LocalizationManager.Instance;
        if (visualCamo > 0f)
            description.Add(Info(localization.Get(LocalizationKey.stat_signature_optic), string.Format(localization.Get(LocalizationKey.stat_value_signature_optic), GameConfig.current.game.occultedOpticRange)));
        if (thermicCamo > 0f)
            description.Add(Info(localization.Get(LocalizationKey.stat_signature_thermic), localization.Get(LocalizationKey.stat_value_signature_thermic)));
        if (soundCamo > 0f)
            description.Add(Info(localization.Get(LocalizationKey.stat_signature_radar), localization.Get(LocalizationKey.stat_value_signature_radar)));

        return description.ToArray();
	}
}
