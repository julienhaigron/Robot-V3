using System.Collections.Generic;

public readonly struct ActionExchange
{
	public enum Tone { Up, Down, Neutral }

	public readonly struct Row
	{
		public readonly Tone tone;
		public readonly string text;

		public Row ( Tone _tone, string _text )
		{
			tone = _tone;
			text = _text;
		}
	}

	public readonly EntityActionData data;
	public readonly bool isAttack;
	public readonly bool movesItsUnit;
	public readonly bool yieldsTile;
	public readonly bool hasArea;
	public readonly bool isInterceptable;
	public readonly EntityActionData.ActionType? intercepted;
	public readonly List<EntityActionData.ActionType> aimsAtArrival;

	private ActionExchange ( EntityActionData _data )
	{
		data = _data;
		isAttack = _data.GetMainActionType() == EntityActionData.MainActionType.Attack;
		movesItsUnit = _data.MovesItsUnit;
		yieldsTile = _data.ClaimsTargetTiles;
		hasArea = _data.aoeType != EntityActionData.AOEType.Noone && _data.aoeType != EntityActionData.AOEType.Chain;
		isInterceptable = false;
		intercepted = null;
		aimsAtArrival = new();

		List<EntityActionData.ActionType> moverTypes = new();
		foreach (EntityActionData other in GameAssets.current.game.entityActionsData.Values)
		{
			if (other == null)
				continue;

			if (other.MovesItsUnit && !moverTypes.Contains(other.type))
				moverTypes.Add(other.type);
			if (movesItsUnit && other.GetMainActionType() == EntityActionData.MainActionType.Attack && other.Intercepts(_data.type))
				isInterceptable = true;
		}
		moverTypes.Sort(( a, b ) => MoverOrder(a).CompareTo(MoverOrder(b)));

		if (isAttack)
		{
			foreach (EntityActionData.ActionType moverType in moverTypes)
			{
				if (_data.Intercepts(moverType))
					intercepted = moverType;
				else
					aimsAtArrival.Add(moverType);
			}
		}
	}

	public static bool TryGet ( EntityActionData _data, out ActionExchange _exchange )
	{
		_exchange = _data == null || _data.IsRotation ? default : new ActionExchange(_data);
		return _exchange.data != null && (_exchange.isAttack || _exchange.movesItsUnit || _exchange.yieldsTile);
	}

	public bool HasClass => isAttack ? intercepted.HasValue : movesItsUnit;

	public string ClassName => !HasClass ? "" : isAttack ? LocalizationManager.Instance.Get(LocalizationKey.exchange_class_intercept) : data.type.GetExchangeClassName();

	public string ClassTypeLabel => isAttack ? data.type.GetLocalizedTitle() : "";

	public void GetRows ( List<Row> _rows )
	{
		_rows.Clear();
		LocalizationManager localization = LocalizationManager.Instance;

		if (isAttack)
			_rows.Add(intercepted.HasValue
				? new Row(Tone.Up, string.Format(localization.Get(LocalizationKey.exchange_row_intercepts), intercepted.Value.GetMoversLabel()))
				: new Row(Tone.Neutral, localization.Get(LocalizationKey.exchange_row_no_intercept)));

		if (movesItsUnit)
			_rows.Add(isInterceptable
				? new Row(Tone.Down, string.Format(localization.Get(LocalizationKey.exchange_row_intercepted_by), data.type.GetMoversLabel()))
				: new Row(Tone.Up, localization.Get(LocalizationKey.exchange_row_never_intercepted)));

		if (yieldsTile)
			_rows.Add(new Row(Tone.Down, localization.Get(LocalizationKey.exchange_row_claim_yield)));
	}

	public string GetDescription ()
	{
		LocalizationManager localization = LocalizationManager.Instance;
		List<string> sentences = new();

		if (isAttack)
		{
			string reach = localization.Get(hasArea ? LocalizationKey.exchange_reach_area : LocalizationKey.exchange_reach_range);
			if (intercepted.HasValue)
				sentences.Add(string.Format(localization.Get(LocalizationKey.exchange_text_intercepts), intercepted.Value.GetMoverVerb()));
			if (aimsAtArrival.Count > 0)
				sentences.Add(string.Format(localization.Get(intercepted.HasValue ? LocalizationKey.exchange_text_misses_after : LocalizationKey.exchange_text_misses)
					, JoinVerbs(aimsAtArrival), reach));
		}

		if (movesItsUnit)
			sentences.Add(isInterceptable
				? string.Format(localization.Get(LocalizationKey.exchange_text_mover), data.type.GetMoversLabel()
					, isAttack ? "" : localization.Get(LocalizationKey.exchange_text_mover_dodge))
				: localization.Get(LocalizationKey.exchange_text_mover_never));

		if (yieldsTile)
			sentences.Add(localization.Get(LocalizationKey.exchange_text_claim_yield));

		return string.Join(" ", sentences);
	}

	private static int MoverOrder ( EntityActionData.ActionType _type )
	{
		return _type switch
		{
			EntityActionData.ActionType.Movement => 0,
			EntityActionData.ActionType.MeleeAttack => 1,
			EntityActionData.ActionType.DistanceAttack => 2,
			_ => 3
		};
	}

	private static string JoinVerbs ( List<EntityActionData.ActionType> _types )
	{
		List<string> verbs = new(_types.Count);
		foreach (EntityActionData.ActionType type in _types)
			verbs.Add(type.GetMoverVerb());

		return verbs.Count == 1 ? verbs[0] : string.Join(", ", verbs.GetRange(0, verbs.Count - 1)) + LocalizationManager.Instance.Get(LocalizationKey.tooltip_or) + verbs[^1];
	}
}
