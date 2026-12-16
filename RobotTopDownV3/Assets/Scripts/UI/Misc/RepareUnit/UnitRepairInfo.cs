using System.Collections.Generic;
using System.Linq;

public readonly struct UnitRepairInfo
{
	public readonly struct DamagedPart
	{
		public readonly EntityEquipmentData data;
		public readonly bool isMain;

		public EntityEquipmentData.EquipmentType Type => data.GetEquipmentType();

		public DamagedPart ( EntityEquipmentData _data, bool _isMain )
		{
			data = _data;
			isMain = _isMain;
		}
	}

	public readonly EntitySavedData unit;
	public readonly List<DamagedPart> parts;
	public readonly int componentCount;
	public readonly int mainCount;
	public readonly string necessaryPriceText;
	public readonly string fullPriceText;
	public readonly bool isRepairOffered;

	public bool IsOutOfService => mainCount > 0;

	public UnitRepairInfo ( EntitySavedData _unit, List<GameDatas.PlayerSave.Component> _matchDamages = null, bool _isRepairOffered = false )
	{
		unit = _unit;
		isRepairOffered = _isRepairOffered;
		parts = new();

		List<GameDatas.PlayerSave.Component> components = _unit.GetAllEquipments();
		List<GameDatas.PlayerSave.Component> mains = _unit.GetAllMainEquipments();
		List<GameDatas.PlayerSave.Component> damaged = components.Where(component => component.isDamaged || (_matchDamages != null && _matchDamages.Contains(component))).ToList();
		foreach (GameDatas.PlayerSave.Component component in damaged)
			if (component.TryGetData(out EntityEquipmentData data))
				parts.Add(new DamagedPart(data, mains.Contains(component)));

		componentCount = components.Count;
		mainCount = parts.Count(part => part.isMain);

		bool isRepairableToday = _matchDamages == null;
		necessaryPriceText = mainCount > 0 ? PriceText(damaged.Where(mains.Contains).ToList(), isRepairableToday) : NoPrice;
		fullPriceText = parts.Count > 0 ? PriceText(damaged, isRepairableToday) : NoPrice;
	}

	public const string NoPrice = "—";

	private static string PriceText ( List<GameDatas.PlayerSave.Component> _components, bool _withDayEvent )
	{
		return DayEventState.FormatPrice(EntitySavedData.GetRepairPrice(_components, _withDayEvent).Item2, EntitySavedData.GetRepairPrice(_components, false).Item2);
	}
}
