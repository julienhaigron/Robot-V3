using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Sirenix.OdinInspector;

[CreateAssetMenu(fileName = "UnitPreset", menuName = "ScriptableObject/UnitPreset", order = 1)]
public class UnitPreset : AParsableScriptableObject
{
    [Parsing("Name")]
    public string displayName;
    [OnValueChanged("@RefreshTotalEnergyCostRemaining()"), Parsing("Frame")]
    public FrameEquipmentData frame;
    [OnValueChanged("@RefreshTotalEnergyCostRemaining()"), Parsing("Reactor")]
    public ReactorEquipmentData reactor;
    [OnValueChanged("@RefreshTotalEnergyCostRemaining()"), Parsing("AI Module")]
    public BrainEquipmentData brain;
    [OnValueChanged("@RefreshTotalEnergyCostRemaining()"), Parsing("Neural Interface")]
    public NeuronalMembraneEquipmentData neuronalMembrane;
    [OnValueChanged("@RefreshTotalEnergyCostRemaining()")] //parsing done manualy
    public EntityEquipmentData[] arms;
    [OnValueChanged("@RefreshTotalEnergyCostRemaining()")] //parsing done manualy
    public EntityEquipmentData[] auxiliary;
    [OnValueChanged("@RefreshTotalEnergyCostRemaining()"), Parsing("Chipset")]
    public ChipsetEquipmentData[] chipsets;

    public Sprite icon;

    [Parsing("Role")]
    public EnnemiAIRole aiRole = EnnemiAIRole.PatrolPath;

    [Parsing("Archetype")]
    public Archetype archetype = Archetype.Mobility;

    [ReadOnly, SerializeField]
    private int m_totalEnergyCostRemaining;

    [Button]
    private void RefreshTotalEnergyCostRemaining ()
	{
        m_totalEnergyCostRemaining = FrameEquipmentData.GetEnergyCapacity(frame, reactor) - GetEnergyCost();
    }

    public int GetEnergyCost ()
	{
        int energyCost = 0;
        foreach (EntityEquipmentData component in new EntityEquipmentData[] { frame, reactor, brain, neuronalMembrane })
            if (component != null)
                energyCost += component.energyCost;

        foreach (EntityEquipmentData[] components in new EntityEquipmentData[][] { arms, auxiliary, chipsets })
        {
            if (components == null)
                continue;

            foreach (EntityEquipmentData component in components)
                if (component != null)
                    energyCost += component.energyCost;
        }

        return energyCost;
    }

    public EntitySavedData GetSavedData ()
	{
        EntitySavedData newUnit = new();
        newUnit.name = this.GetLocalizedName();
        newUnit.isRepairing = false;
        newUnit.aiRole = aiRole;
        newUnit.frame = NewComponent(frame);
        newUnit.reactor = NewComponent(reactor);
        newUnit.neuronalMembrane = NewComponent(neuronalMembrane);
        newUnit.brain = NewComponent(brain);
        newUnit.arms = arms.Select(NewComponent).ToArray();
        newUnit.auxiliar = auxiliary.Select(NewComponent).ToArray();
        newUnit.chipsets = chipsets.Select(NewComponent).ToArray();
        newUnit.currentHp = newUnit.GetMaxHealth();

        return newUnit;
    }

    private static GameDatas.PlayerSave.Component NewComponent ( EntityEquipmentData _data )
    {
        return new() { ID = _data.name + GameDatas.current.GetNextEquipmentIndex(), dataID = _data.name };
    }

    [Button]
    public void AddToUnits (bool _addToSquadIfAble, string _name = null)
	{
        GameDatas.PlayerSave save = GameDatas.current.currentPlayerSave;
        EntitySavedData unit = GetSavedData();
        if (!string.IsNullOrEmpty(_name))
            unit.name = _name;

        if (!save.IsHangarFull)
            save.AddNewUnit(unit, _addToSquadIfAble);
        else
            foreach (GameDatas.PlayerSave.Component component in unit.GetAllComponents())
                save.AddEquipmentToInventory(component);
    }

	protected override string GetSheetID ()
	{
        return "0";
	}

	public override void OnParse ( ImportedData _data )
	{
#if UNITY_EDITOR
        List<EntityEquipmentData> newArms = new();
        if (_data.TryGetValue("Weapon", out EntityEquipmentData[] weapons))
            newArms.AddRange(weapons);
        if(_data.TryGetValue("Tool", out EntityEquipmentData[] tools))
            newArms.AddRange(tools);
        arms = newArms.ToArray();

        List<EntityEquipmentData> newAux = new();
        if (_data.TryGetValue("Armouring", out EntityEquipmentData[] armors))
            newAux.AddRange(armors);
        if (_data.TryGetValue("Occultor", out EntityEquipmentData[] occultors))
            newAux.AddRange(occultors);
        auxiliary = newAux.ToArray();
#endif
    }
}

[System.Serializable]
public enum Archetype
{
    Mobility,
    Tank,
    DirectDamage,
    DiluatedDamage,
    IndirectDamage,
    Control,
    Support,
}

[System.Serializable]
public enum EnnemiAIRole
{
    PatrolPath,
    Immobile,
    Aggressive,
    Recon,
    Support,
}
