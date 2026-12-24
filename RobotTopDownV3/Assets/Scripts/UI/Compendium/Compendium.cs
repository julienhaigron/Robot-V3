using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;

public static class Compendium
{
	public enum Category { Rules, Components, Statuses }

	public abstract class Entry
	{
		public abstract Category Category { get; }
		public abstract string Title { get; }
		public abstract string Subtitle { get; }
		public abstract string Body { get; }
		public virtual string ID => null;
		public virtual Sprite Icon => null;
		public virtual Color IconColor => Color.white;
		public virtual LocalizationKey LockedHint => LocalizationKey.compendium_locked_component;
		public bool IsDiscovered => ID == null || Compendium.IsDiscovered(ID);
		public virtual string SortKey => Title;
		public virtual IEnumerable<EntityActionData> Actions => Enumerable.Empty<EntityActionData>();
		public virtual int GroupKey => -1;
		public virtual string GroupTitle => null;
	}

	private sealed class RuleEntry : Entry
	{
		private readonly LocalizationKey m_title;
		private readonly Func<string> m_body;

		public RuleEntry ( LocalizationKey _title, Func<string> _body )
		{
			m_title = _title;
			m_body = _body;
		}

		public override Category Category => Category.Rules;
		public override Color IconColor => new(.55f, .62f, .75f, 1f);
		public override string Title => Get(m_title);
		public override string Subtitle => Get(LocalizationKey.compendium_rule);
		public override string Body => m_body();
	}

	private sealed class ComponentEntry : Entry
	{
		public readonly EntityEquipmentData data;

		public ComponentEntry ( EntityEquipmentData _data )
		{
			data = _data;
		}

		public override Category Category => Category.Components;
		public override string ID => ComponentID(data);
		public override string Title => data.GetLocalizedName();
		public override Sprite Icon => data.icon;
		public override string SortKey => ((int)data.GetEquipmentType()).ToString("D2") + (int)data.faction + Title;
		public override IEnumerable<EntityActionData> Actions => data.GetKnownActions();
		public override int GroupKey => (int)data.GetEquipmentType();
		public override string GroupTitle => EntityEquipmentData.GetLocalizedTypeName(data.GetEquipmentType());

		public override string Subtitle
		{
			get
			{
				string faction = EntityEquipmentData.GetLocalizedFactionName(data.faction);
				string type = EntityEquipmentData.GetLocalizedTypeName(data.GetEquipmentType());
				return string.IsNullOrEmpty(faction) ? type : type + " · " + faction;
			}
		}

		public override string Body
		{
			get
			{
				StringBuilder text = new();
				foreach (EntityEquipmentData.StatDescription stat in data.GetDesciption())
					if (stat.ID != EntityEquipmentData.SecondaryStat.StatType.Action)
						text.Append(TextTooltip.Line(stat.FullTitle, stat.DisplayValue));
				return text.ToString().TrimStart('\n');
			}
		}
	}

	private sealed class StatusEntry : Entry
	{
		public readonly AEntityStatus data;

		public StatusEntry ( AEntityStatus _data )
		{
			data = _data;
		}

		public override Category Category => Category.Statuses;
		public override string ID => StatusID(data.enumID);
		public override string Title => data.GetLocalizedName();
		public override Sprite Icon => data.icon;
		public override Color IconColor => data.color;
		public override LocalizationKey LockedHint => LocalizationKey.compendium_locked_status;

		public override string Subtitle => Get(LocalizationKey.compendium_status) + " · " + Get(data.durationType switch
		{
			AEntityStatus.DurationType.Round => LocalizationKey.compendium_duration_round,
			AEntityStatus.DurationType.Charges => LocalizationKey.compendium_duration_charges,
			_ => LocalizationKey.compendium_duration_tick
		});

		public override string Body
		{
			get
			{
				StringBuilder text = new(data.GetLocalizedDescription());
				AppendSources(text, LocalizationKey.compendium_applied_by, Appliers(data.enumID));
				return text.ToString();
			}
		}

		private static IEnumerable<(Entry, string)> Appliers ( EntityStatusEnumID _status )
		{
			foreach (ComponentEntry component in GetEntries(Category.Components).OfType<ComponentEntry>())
			{
				string[] actions = component.data.GetKnownActions().Where(_action => Applies(_action, _status)).Select(_action => _action.GetLocalizedName()).ToArray();
				if (actions.Length > 0)
					yield return (component, component.Title + " (" + string.Join(", ", actions) + ")");
			}
		}
	}

	private static readonly Dictionary<Category, List<Entry>> s_entries = new();
	private static HashSet<string> s_known;
	private static GameDatas.PlayerSave s_knownOwner;
	private static int s_knownCount = -1;

	private static GameDatas.PlayerSave Save => GameDatas.current != null ? GameDatas.current.currentPlayerSave : null;

	[RuntimeInitializeOnLoadMethod]
	private static void Register ()
	{
		GameDatas.onBeforeSave -= DiscoverOwned;
		GameDatas.onBeforeSave += DiscoverOwned;
	}

	public static List<Entry> GetEntries ( Category _category )
	{
		if (!s_entries.TryGetValue(_category, out List<Entry> entries))
		{
			entries = Build(_category);
			s_entries[_category] = entries;
		}

		if (_category != Category.Rules)
			entries.Sort(( _a, _b ) => string.CompareOrdinal(_a.SortKey, _b.SortKey));
		return entries;
	}

	public static int CountDiscovered ( List<Entry> _entries )
	{
		int count = 0;
		foreach (Entry entry in _entries)
			if (entry.IsDiscovered)
				count++;
		return count;
	}

	#region Discovery

	public static string ComponentID ( EntityEquipmentData _data ) => "c:" + _data.name;
	public static string StatusID ( EntityStatusEnumID _id ) => "s:" + _id;

	public static bool IsDiscovered ( string _id )
	{
		HashSet<string> known = Known();
		return known != null && known.Contains(_id);
	}

	public static void DiscoverComponent ( EntityEquipmentData _data )
	{
		if (_data != null)
			Discover(ComponentID(_data));
	}

	public static void DiscoverUnit ( EntitySavedData _unit )
	{
		foreach (EntityEquipmentData data in ComponentsOf(_unit))
			DiscoverComponent(data);
	}

	public static void DiscoverStatus ( EntityStatusEnumID _status )
	{
		Discover(StatusID(_status));
	}

	public static void DiscoverOwned ()
	{
		GameDatas.PlayerSave save = Save;
		if (save == null)
			return;

		IEnumerable<EntityEquipmentData> owned = save.equipmentInventory.Where(_component => _component != null).Select(_component => _component.GetData<EntityEquipmentData>())
			.Concat(save.allBuiltUnits.SelectMany(ComponentsOf))
			.Concat(save.ownedBlueprints.Concat(save.unlockedBlueprints).Select(_name => GameAssets.current.equipments.TryGetValue(_name, out EntityEquipmentData data) ? data : null));
		foreach (EntityEquipmentData data in owned.Where(_data => _data != null))
			DiscoverWithStatuses(data);
	}

	public static void DiscoverAllComponents ()
	{
		foreach (EntityEquipmentData data in GameAssets.current.equipments.Values.Where(IsListed))
			DiscoverWithStatuses(data);
	}

	private static void DiscoverWithStatuses ( EntityEquipmentData _data )
	{
		DiscoverComponent(_data);
		foreach (EntityStatusEnumID status in _data.GetKnownActions().SelectMany(AppliedStatuses))
			DiscoverStatus(status);
	}

	private static IEnumerable<EntityEquipmentData> ComponentsOf ( EntitySavedData _unit )
	{
		if (_unit == null)
			yield break;

		foreach (GameDatas.PlayerSave.Component component in _unit.GetAllEquipments())
			if (component != null)
				yield return component.GetData<EntityEquipmentData>();
	}

	private static void Discover ( string _id )
	{
		HashSet<string> known = Known();
		if (known == null || !known.Add(_id))
			return;

		s_knownOwner.discoveredEntries.Add(_id);
		s_knownCount = s_knownOwner.discoveredEntries.Count;
	}

	private static HashSet<string> Known ()
	{
		GameDatas.PlayerSave save = Save;
		if (save == null)
			return null;

		if (s_knownOwner != save || s_knownCount != save.discoveredEntries.Count)
		{
			s_known = new HashSet<string>(save.discoveredEntries);
			s_knownOwner = save;
			s_knownCount = save.discoveredEntries.Count;
		}
		return s_known;
	}

	#endregion

	#region Content

	private static List<Entry> Build ( Category _category )
	{
		switch (_category)
		{
			case Category.Components:
				return GameAssets.current.equipments.Values.Where(IsListed).Select(_data => (Entry)new ComponentEntry(_data)).ToList();

			case Category.Statuses:
				return GameAssets.current.game.entityStatus.Values.Where(_status => _status != null).Select(_status => (Entry)new StatusEntry(_status)).ToList();

			default:
				return BuildRules();
		}
	}

	public static bool IsListed ( EntityEquipmentData _data )
	{
		return _data != null && _data.faction != EntityEquipmentData.EntityFaction.Dummy && !_data.name.Contains("Cheat") && !_data.name.EndsWith("_Broken");
	}

	public static string ActionHeader ( EntityActionData _data )
	{
		ActionTooltipContent content = new(_data, null);
		return "<size=118%><b>" + _data.GetLocalizedName() + "</b></size>\n" + TextTooltip.Label(content.TypeLabel + " · " + content.TargetLabel);
	}

	public static string ActionDetails ( EntityActionData _data, HashSet<string> _explained )
	{
		StringBuilder text = new();
		AppendActionDetails(text, _data, _explained);
		return text.ToString().TrimStart('\n');
	}

	private static void AppendActionDetails ( StringBuilder _text, EntityActionData _data, HashSet<string> _explained )
	{
		ActionTooltipContent content = new(_data, null);
		string description = _data.GetLocalizedDescription();
		if (!string.IsNullOrEmpty(description))
			_text.Append('\n').Append(description).Append(TextTooltip.ROWS_GAP);

		if (content.HasTempo)
		{
			_text.Append(TextTooltip.Line(Get(LocalizationKey.compendium_total_duration), content.CostValue + " " + content.CostUnit));
			AppendPhase(_text, LocalizationKey.compendium_phase_preparation, content.preparation);
			AppendPhase(_text, LocalizationKey.compendium_phase_perform, content.Duration);
			AppendPhase(_text, LocalizationKey.compendium_phase_cooldown, content.cooldown);
		}
		if (content.HasSpeed)
			_text.Append(TextTooltip.Line(Get(LocalizationKey.tooltip_speed), content.SpeedValue));
		if (content.HasRange)
			_text.Append(TextTooltip.Line(Get(LocalizationKey.tooltip_range), content.RangeValue));
		if (content.HasDamage)
			_text.Append(TextTooltip.Line(Get(LocalizationKey.tooltip_damage), _data.baseDamage + (content.hits > 1 ? " x" + content.hits : "")));
		if (content.targets > 1 && _data.GetMainActionType() != EntityActionData.MainActionType.Movement)
			_text.Append(TextTooltip.Line(Get(LocalizationKey.compendium_targets), content.targets.ToString()));

		if (content.hasExchange)
		{
			List<ActionExchange.Row> rows = new();
			content.exchange.GetRows(rows);
			_text.Append(TextTooltip.ROWS_GAP).Append('\n').Append(Get(LocalizationKey.exchange_title).ToUpperInvariant());
			foreach (ActionExchange.Row row in rows)
				_text.Append("\n• ").Append(row.text);
			string exchange = content.exchange.GetDescription();
			if (!string.IsNullOrEmpty(exchange) && _explained.Add(exchange))
				_text.Append('\n').Append(exchange);
		}

		foreach (ActionKeyword keyword in content.keywords)
		{
			_text.Append(TextTooltip.ROWS_GAP).Append("\n<b>").Append(keyword.Title).Append("</b>");
			if (!_explained.Add(keyword.Title + '\n' + keyword.Text + '\n' + keyword.Note))
				continue;
			if (!string.IsNullOrEmpty(keyword.Text) && keyword.Text != description)
				_text.Append('\n').Append(keyword.Text);
			if (!string.IsNullOrEmpty(keyword.Note))
				_text.Append('\n').Append(keyword.Note);
		}
	}

	private static void AppendPhase ( StringBuilder _text, LocalizationKey _label, int _ticks )
	{
		if (_ticks > 0)
			_text.Append(TextTooltip.Line(Get(_label), string.Format(Get(_ticks > 1 ? LocalizationKey.tooltip_duration_ticks : LocalizationKey.tooltip_duration_tick), _ticks)));
	}

	private static bool Applies ( EntityActionData _action, EntityStatusEnumID _status ) => AppliedStatuses(_action).Contains(_status);

	private static IEnumerable<EntityStatusEnumID> AppliedStatuses ( EntityActionData _action )
	{
		if (_action.IsSpecialAbility && _action.abilityEffect == EntityActionData.SpecialAbilityEffect.Status)
			yield return _action.abilityStatus;
		if (_action.IsSpecialAbility && _action.abilityEffect == EntityActionData.SpecialAbilityEffect.Illusion)
			yield return EntityStatusEnumID.Illusion;
		if (_action.passiveEffects == null)
			yield break;

		foreach (AEntityPassiveEffect.PassiveEffectContainer container in _action.passiveEffects)
			if (GameAssets.current.game.entityEffects.TryGetValue(container.enumID, out AEntityPassiveEffect effect)
				&& effect is ApplyStatusPassiveEffect applyStatus && applyStatus.Status != null)
				yield return applyStatus.Status.enumID;
	}

	private static void AppendSources ( StringBuilder _text, LocalizationKey _label, IEnumerable<(Entry, string)> _sources )
	{
		List<string> names = new();
		int unknown = 0;
		foreach ((Entry source, string name) in _sources)
		{
			if (source.IsDiscovered)
				names.Add(name);
			else
				unknown++;
		}

		if (names.Count == 0 && unknown == 0)
			return;

		if (unknown > 0)
			names.Add(unknown == 1 ? Get(LocalizationKey.compendium_unknown_one) : string.Format(Get(LocalizationKey.compendium_unknown_many), unknown));
		_text.Append(TextTooltip.ROWS_GAP).Append(TextTooltip.Line(Get(_label), string.Join(", ", names)));
	}

	private static List<Entry> BuildRules ()
	{
		return new List<Entry>
		{
			new RuleEntry(LocalizationKey.compendium_rule_rounds, () => Format(LocalizationKey.compendium_rule_rounds_body, Rules.actionTokenPerRound)),
			new RuleEntry(LocalizationKey.compendium_rule_interception, () => Get(LocalizationKey.compendium_rule_interception_body)),
			new RuleEntry(LocalizationKey.compendium_rule_hit, HitBody),
			new RuleEntry(LocalizationKey.compendium_rule_area, () => Format(LocalizationKey.compendium_rule_area_body, Rules.aoeEvadedDamageRatio.ToPercentText())),
			new RuleEntry(LocalizationKey.compendium_rule_damage, () => Format(LocalizationKey.compendium_rule_damage_body
				, Flank(Tile.TileDirectionType.ForwardSide), Flank(Tile.TileDirectionType.BackSide), Flank(Tile.TileDirectionType.Back))),
			new RuleEntry(LocalizationKey.compendium_rule_detection, DetectionBody),
			new RuleEntry(LocalizationKey.compendium_rule_stealth, () => Format(LocalizationKey.compendium_rule_stealth_body, Rules.occultedOpticRange)),
			new RuleEntry(LocalizationKey.compendium_rule_items, () => Get(LocalizationKey.compendium_rule_items_body)),
			new RuleEntry(LocalizationKey.compendium_rule_statuses, () => Format(LocalizationKey.compendium_rule_statuses_body, Rules.maxStatusDurationReduction.ToPercentText())),
			new RuleEntry(LocalizationKey.compendium_rule_reactors, () => Get(LocalizationKey.compendium_rule_reactors_body)),
			new RuleEntry(LocalizationKey.compendium_rule_goals, GoalsBody)
		};
	}

	private static GameConfig.GameSettings Rules => GameConfig.current.game;

	private static string Flank ( Tile.TileDirectionType _side ) => Rules.entityFlankRatio[_side].ToPercentText();

	private static string DetectionBody ()
	{
		GameConfig.GameSettings rules = Rules;
		int optic = rules.rangePerVisionType[NeuronalMembraneEquipmentData.VisionTypes.Optic];
		StringBuilder text = new(Get(LocalizationKey.compendium_rule_detection_body));
		foreach (NeuronalMembraneEquipmentData.VisionTypes vision in Enum.GetValues(typeof(NeuronalMembraneEquipmentData.VisionTypes)))
		{
			int range = rules.rangePerVisionType[vision];
			AppendParagraph(text, vision.GetLocalizedTitle(), NeuronalMembraneEquipmentData.GetVisionTip(vision, optic, range, Mathf.Max(rules.heatedThermicRange, range)));
		}
		return text.ToString();
	}

	private static string HitBody ()
	{
		StringBuilder text = new(Format(LocalizationKey.compendium_rule_hit_body, Rules.baseHitChance.ToPercentText()
			, Flank(Tile.TileDirectionType.ForwardSide), Flank(Tile.TileDirectionType.BackSide), Flank(Tile.TileDirectionType.Back)
			, Rules.radarShotPenalty.ToPercentText(), Rules.hitChanceBounds.x.ToPercentText(), Rules.hitChanceBounds.y.ToPercentText()));
		AppendParagraph(text, Get(LocalizationKey.compendium_rule_moving), Format(LocalizationKey.compendium_rule_moving_body, Rules.movingEvasion.ToPercentText()));
		return text.ToString();
	}

	private static string GoalsBody ()
	{
		StringBuilder text = new(Get(LocalizationKey.compendium_rule_goals_body));
		foreach (MissionData.MissionType type in Enum.GetValues(typeof(MissionData.MissionType)))
			AppendParagraph(text, type.GetLocalizedTitle(), type.GetLocalizedGoal());
		if (Rules.stalemateRounds > 0)
			AppendParagraph(text, Get(LocalizationKey.compendium_rule_stalemate), Format(LocalizationKey.compendium_rule_stalemate_body, Rules.stalemateRounds));
		return text.ToString();
	}

	private static void AppendParagraph ( StringBuilder _text, string _title, string _body )
	{
		_text.Append(TextTooltip.ROWS_GAP).Append("\n<b>").Append(_title).Append("</b>\n").Append(_body);
	}

	private static string Get ( LocalizationKey _key ) => LocalizationManager.Instance.Get(_key);

	private static string Format ( LocalizationKey _key, params object[] _args ) => string.Format(Get(_key), _args);

	#endregion
}
