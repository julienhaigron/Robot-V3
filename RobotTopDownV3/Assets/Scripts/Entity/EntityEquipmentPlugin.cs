using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using System.Linq;
using Sirenix.OdinInspector;
public class EntityEquipmentPlugin : EntityPlugin
{
	public static System.Action<Entity> onAnyEntityDeath;
	public static System.Action<TakeDamageCallback> onAnyEntityDamaged;
	public System.Action<int> onDeath;
	public System.Action<TakeDamageCallback> onHealthChangeDamage;
	public System.Action<int> onHeal;

	private Dictionary<string, Weapon> m_weapons = new();
	public Dictionary<string, Weapon> Weapons => m_weapons;

	private Dictionary<string, ToolEquipment> m_tools = new();
	private EquipmentDisplay m_display;
	public Dictionary<string, ToolEquipment> Tools => m_tools;

	private Dictionary<string, AItemLinkedData> m_itemsLinkedDataDictionary = new();
	public Dictionary<string, AItemLinkedData> ItemsLinkedDataDictionary => m_itemsLinkedDataDictionary;

	private int m_currentHealth;
	public int CurrentHealth => m_currentHealth;
	private int m_healedThisMatch;
	public float LastingHealthRatio => Mathf.Max(0, m_currentHealth - m_healedThisMatch) / (float)Mathf.Max(1, m_maxHealth);
	private int m_ablativeArmor;
	public int AblativeArmor => m_ablativeArmor;

	private int m_maxHealth;
	public int MaxHealth => m_maxHealth;

	private bool m_isDead = false;
	public DeathCause LastDeathCause { get; private set; }
	public Vector3 DeathFallDirection { get; private set; }
	public bool IsDead => m_isDead;

	public int Heal ( int _amount )
	{
		int healed = m_isDead ? 0 : Mathf.Min(_amount, m_maxHealth - m_currentHealth);
		if (healed <= 0)
			return 0;

		m_currentHealth += healed;
		m_healedThisMatch += healed;
		onHeal?.Invoke(healed);
		return healed;
	}

	public void RaiseMaxHealth ( float _ratio )
	{
		int bonus = Mathf.RoundToInt(m_maxHealth * _ratio);
		m_maxHealth += bonus;
		m_currentHealth += bonus;
		m_linkedEntity.UI.RefreshHealth();
	}

	private bool m_didAttackThisTurn = false;
	public bool DidAttackThisTurn => m_didAttackThisTurn;

	private void Awake ()
	{
		m_linkedEntity.onStartPerformAction += OnStartPerformAction;
		TurnManager.onStartInputPhase += OnNewTurnBegin;
	}

	private void OnDestroy ()
	{
		m_linkedEntity.onStartPerformAction -= OnStartPerformAction;
		TurnManager.onStartInputPhase -= OnNewTurnBegin;
	}

	public override void Init ( EntitySavedData _entityData )
	{
		m_display ??= new EquipmentDisplay(m_linkedEntity);
		if (_entityData.arms != null && _entityData.arms.Length > 0)
		{
			for (int armIndex = 0; armIndex < _entityData.arms.Length; armIndex++)
			{
				GameDatas.PlayerSave.Component stringContainer = _entityData.arms[armIndex];
				if (stringContainer == null || !stringContainer.TryGetData(out EntityEquipmentData data))
					continue;

				if (data is WeaponEquipmentData weaponData)
					m_display.Add(stringContainer.ID, AddWeapon(weaponData, stringContainer.ID, m_linkedEntity.Skin.GetEquipmentMount(weaponData.prefab, armIndex)), armIndex % 2 == 1);
				else if (data is ToolEquipmentData toolData)
					m_display.Add(stringContainer.ID, AddTool(toolData, stringContainer.ID, m_linkedEntity.Skin.GetEquipmentMount(toolData.prefab, armIndex)), armIndex % 2 == 1);
			}
		}

		m_maxHealth = m_linkedEntity.Data.GetMaxHealth();
		m_currentHealth = _entityData.currentHp <= 0 ? m_maxHealth : Mathf.Min(_entityData.currentHp, m_maxHealth);
		m_healedThisMatch = 0;
		RefillAblativeArmor();
		m_isDead = false;

		base.Init(_entityData);
	}

	#region Callbacks

	private void OnStartPerformAction ( AEntityAction _actionPerformed )
	{
		if (_actionPerformed.Data.type == EntityActionData.ActionType.MeleeAttack || _actionPerformed.Data.type == EntityActionData.ActionType.DistanceAttack)
			m_didAttackThisTurn = true;
	}

	private void OnNewTurnBegin ()
	{
		m_didAttackThisTurn = false;
	}

	#endregion

	#region Weapon

	public struct TakeDamageCallback
	{
		public Entity entityAttacker;
		public Entity entityTargeted;
		public int damage;
		public Tile shotOrigin;
		public Tile hitTile;
		public int absorbedDamage;
		public Shield absorbingShield;
		public int ablatedDamage;
		public bool isRedirected;
		public bool isReflected;
		public bool critical;
		public Vector3 hitPos;
		public Vector3 hitNormal;
	}

	private Weapon AddWeapon ( WeaponEquipmentData _data, string _id, Transform _socket )
	{
		Weapon newWeapon = Instantiate(_data.prefab, _socket);
		if (m_linkedEntity.Skin.IK != null)
			m_linkedEntity.Skin.IK.FitInHand(newWeapon.transform);
		newWeapon.Init(m_linkedEntity, _data, _id);
		newWeapon.transform.localScale = Vector3.one;
		m_weapons.Add(newWeapon.ID, newWeapon);

		return newWeapon;
	}


	public List<Tile> GetTilesInWeaponRange ( AEntityAction _action, bool _isThisTurn = false, bool _ignoreVisibility = false )
	{
		Tile from = _isThisTurn ? m_linkedEntity.Displacement.Coordinates.GetTile() : GridManager.Instance.Tiles[_action.supposedPositionAtActionStartID];
		int orientation = m_linkedEntity.Displacement.CurrentOrientation;
		return GetTilesInWeaponRange(_action, _isThisTurn, from, orientation, _ignoreVisibility);
	}

	public List<Tile> GetTilesInWeaponRange( AEntityAction _action, bool _isThisTurn, Tile _from, int _orientation, bool _ignoreVisibility = false )
	{
		List<Tile> tilesInRange = new();
		int maxDistance = _action.Data.GetMaxRange(_action, m_linkedEntity, null);
		int minDistance = _action.Data.minDistance;
		bool overWalls = _action.Data.FiresOverWalls;

		if (_ignoreVisibility && CanCurveShot(_action))
		{
			foreach (Tile tile in GridManager.Instance.GetTilesInCurvedShotReach(_from, minDistance, maxDistance))
			{
				if (GridManager.Instance.IsInVisionCone(_from, tile, _orientation))
					tilesInRange.Add(tile);
			}

			return tilesInRange;
		}

		switch (_action.Data.aoeType)
		{
			case EntityActionData.AOEType.Noone:
			case EntityActionData.AOEType.LargeArc:
			case EntityActionData.AOEType.ThinArc:
			case EntityActionData.AOEType.Chain:
			case EntityActionData.AOEType.Ray:
				tilesInRange.AddRange(GridManager.Instance.GetTilesInVisionCone(_from, minDistance, maxDistance, _orientation, overWalls, _isThisTurn, _ignoreVisibility));
				break;
			case EntityActionData.AOEType.LargeCone:
			case EntityActionData.AOEType.ThinCone:
				if (_action.Data.aoECenterType == EntityActionData.AOECenterType.Self)
					tilesInRange.AddRange(GridManager.Instance.GetTilesInCone(_from, minDistance, maxDistance, _orientation, _action.Data.aoeType, _isThisTurn));
				else
					tilesInRange.AddRange(GridManager.Instance.GetTilesInVisionCone(_from, minDistance, maxDistance, _orientation, overWalls, _isThisTurn, _ignoreVisibility));
				break;
			case EntityActionData.AOEType.Circle:
				if (_action.Data.aoECenterType == EntityActionData.AOECenterType.Self)
					tilesInRange.AddRange(GridManager.Instance.GetTilesInVisionRange(_from, minDistance, maxDistance, overWalls, _isThisTurn, _ignoreVisibility));
				else
					tilesInRange.AddRange(GridManager.Instance.GetTilesInVisionCone(_from, minDistance, maxDistance, _orientation, overWalls, _isThisTurn, _ignoreVisibility));
				break;
		}


		return tilesInRange;
	}

	public bool IsTileInWeaponRange ( AEntityAction _action, bool _isThisTurn, Tile _from, int _orientation, Tile _tile, bool _ignoreVisibility = false )
	{
		if (_from == null || _tile == null)
			return false;

		if (!_ignoreVisibility || !CanCurveShot(_action))
			return GetTilesInWeaponRange(_action, _isThisTurn, _from, _orientation, _ignoreVisibility).Contains(_tile);

		return GridManager.Instance.IsInVisionCone(_from, _tile, (HexDirection)_orientation)
			&& GridManager.Instance.IsInCurvedShotReach(_from, _tile, _action.Data.minDistance, _action.Data.GetMaxRange(_action, m_linkedEntity, null));
	}

	public bool CanCurveShot ( AEntityAction _action )
	{
		if (_action == null || _action.effects == null || !_action.Data.FiresProjectileAtTarget())
			return false;

		foreach (AEntityPassiveEffect.PassiveEffectContainer passiveContainer in _action.effects)
		{
			if (passiveContainer.enumID == EntityPassiveEffectEnumID.TrajectoryControl
				&& (passiveContainer.conditionType == Condition.ConditionType.Noone || Condition.UseConditionPredicate(_action, m_linkedEntity, null, passiveContainer.conditionType)))
				return true;
		}

		return false;
	}

	public bool TryCurveShot ( AEntityAction _action, Tile _from, Tile _to, out Tile _curveTile )
	{
		_curveTile = null;

		return CanCurveShot(_action)
			&& GridManager.Instance.TryGetCurvedShotTile(_from, _to, _action.Data.GetMaxRange(_action, m_linkedEntity, null), out _curveTile);
	}

	public Tile GetShotOrigin ( AEntityAction _action, Tile _from, Tile _to )
	{
		Tile strikeTile = _action is AttackAction attackAction ? attackAction.GetPlannedStrikeTile(_from, _to) : _from;
		return GridManager.Instance.IsThereBlockingWallBetween(strikeTile, _to, true, out _) && TryCurveShot(_action, strikeTile, _to, out Tile curveTile) ? curveTile : strikeTile;
	}

	public HashSet<Tile> GetWeaponReachAt ( Tile _from )
	{
		HashSet<Tile> reachTiles = new();
		if (_from == null || m_linkedEntity.ComponentLinkedToAction == null)
			return reachTiles;

		foreach (KeyValuePair<EntityActionEnumID, List<string>> pair in m_linkedEntity.ComponentLinkedToAction)
		{
			EntityActionData data = GameAssets.current.game.entityActionsData.TryGetValue(pair.Key, out EntityActionData actionData) ? actionData : null;
			if (data == null || pair.Value == null || pair.Value.Count == 0
				|| (data.type != EntityActionData.ActionType.DistanceAttack && data.type != EntityActionData.ActionType.MeleeAttack))
				continue;

			AEntityAction action = TurnManager.Instance.GetAction(data, m_linkedEntity.ID, pair.Value[0], TurnManager.currentTick);
			if (action != null)
				reachTiles.UnionWith(GetTilesInReach(action, _from, false, true));
		}

		return reachTiles;
	}

	public HashSet<Tile> GetTilesInReach ( AEntityAction _action, Tile _from, bool _isThisTurn = true, bool _ignoreVisibility = false )
	{
		HashSet<Tile> tilesInReach = new();
		if (_action == null || _from == null)
			return tilesInReach;

		if (_action.Data.GetMainActionType() != EntityActionData.MainActionType.Attack)
		{
			foreach (Tile tile in GridManager.Instance.GetTilesInVisionRange(_from, _action.Data.minDistance
				, _action.Data.GetMaxRange(_action, m_linkedEntity, null), _action.Data.FiresOverWalls, _isThisTurn, _ignoreVisibility))
				tilesInReach.Add(tile);

			return tilesInReach;
		}

		if (!HasSelfCentredCone(_action))
		{
			tilesInReach.UnionWith(GetTilesInWeaponRange(_action, _isThisTurn, _from, -1, _ignoreVisibility));
			return tilesInReach;
		}

		for (int orientation = 0; orientation < 6; orientation++)
		{
			foreach (Tile tile in GetTilesInWeaponRange(_action, _isThisTurn, _from, orientation, _ignoreVisibility))
				tilesInReach.Add(tile);
		}

		return tilesInReach;
	}

	private static bool HasSelfCentredCone ( AEntityAction _action )
	{
		return _action.Data.aoECenterType == EntityActionData.AOECenterType.Self
			&& (_action.Data.aoeType == EntityActionData.AOEType.LargeCone || _action.Data.aoeType == EntityActionData.AOEType.ThinCone);
	}

	public List<Tile> GetTilesInAoERange ( AEntityAction _action, Tile _targetTile, bool _isThisTurn = false, bool _usePlannedPose = false, System.Func<Tile, Entity> _entityOnTile = null )
	{
		Tile casterTile = _usePlannedPose ? GridManager.Instance.Tiles[_action.supposedPositionAtActionStartID]
			: _action.PerformingEntity.Displacement.Coordinates.GetTile();
		int orientation = _usePlannedPose && _targetTile != null && casterTile != null && _targetTile != casterTile
			? GridManager.Instance.GetClosestOrientation(casterTile, _targetTile)
			: m_linkedEntity.Displacement.CurrentOrientation;
		return GetTilesInAoERangeFrom(_action, casterTile, _targetTile, orientation, _isThisTurn, _entityOnTile);
	}

	public List<Tile> GetTilesInAoERangeFrom ( AEntityAction _action, Tile _casterTile, Tile _targetTile, int _orientation, bool _isThisTurn = false, System.Func<Tile, Entity> _entityOnTile = null )
	{
		bool isCenteredOnCaster = _action.Data.aoECenterType == EntityActionData.AOECenterType.Self;
		int maxDistance = _action.Data.GetZoneMaxRange(_action, m_linkedEntity, null);
		int minDistance = isCenteredOnCaster ? _action.Data.minDistance : _action.Data.aoeMinEffectRange;
		Tile from = !isCenteredOnCaster ? _targetTile : _casterTile;
		return GridManager.Instance.GetTilesInAoERange(_action.Data.aoeType, m_linkedEntity, from, _targetTile, minDistance, maxDistance, _action.Data.maxChainedTarget, _isThisTurn, _orientation, _entityOnTile);
	}

	public bool AttackRoll ( AttackAction _attackAction, AttackAction.SingleAttackInfo _singleAttackInfo, Entity _targetEntity, LogCard _entry, out Tile _coverTile, Tile _forcedBend = null )
	{
		Tile strikeTile = _singleAttackInfo.StrikeTile;
		Tile targetTile = _attackAction.GetExchangeTileOf(_targetEntity);
		Tile curveTile = _forcedBend;
		bool overWalls = _attackAction.Data.FiresOverWalls;
		_coverTile = null;

		bool isBlocked = !overWalls && (_forcedBend != null
			? GridManager.Instance.IsThereBlockingWallBetween(_forcedBend, targetTile, true, out _coverTile)
			: GridManager.Instance.IsThereBlockingWallBetween(strikeTile, targetTile, true, out _coverTile) && !TryCurveShot(_attackAction, strikeTile, targetTile, out curveTile));
		if (isBlocked)
		{
			_entry.steps.Add(LogCard.Note(LocalizationKey.log_card_wall, LogConsole.Unit(_targetEntity)));
			return false;
		}

		_singleAttackInfo.curveTileID = curveTile == null ? -1 : curveTile.coordinates.ID;

		HitOdds odds = GetHitOdds(_attackAction, _targetEntity, strikeTile, targetTile, _singleAttackInfo.ShotOrigin, curveTile, true);
		if (odds.usesScanner)
			_entry.steps.Add(LogCard.Note(LocalizationKey.log_card_scanner, LogConsole.Unit(_targetEntity)));
		_coverTile = odds.coverTile;
		string coverName = odds.hasCover ? GridManager.GetLocalizedCoverName(_coverTile) : null;

		float userHitScore = odds.Attack;
		float targetEvasionScore = odds.Defense;
		float finalScore = userHitScore - targetEvasionScore;
		float hitChance = odds.Chance;

		float roll = Random.Range(0f, 1f);
		bool isAttackSuccessful = roll < hitChance;

		if (isAttackSuccessful || !odds.hasCover || roll < 1f - odds.cover)
			_coverTile = null;

		LocalizationManager localization = LocalizationManager.Instance;
		LogCard card = LogCard.Roll(LogCard.Kind.HitRoll, LocalizationKey.log_card_hit_roll, LogConsole.Unit(m_linkedEntity), LogConsole.Unit(_targetEntity), hitChance, roll, isAttackSuccessful
			, LocalizationKey.log_card_hit, LocalizationKey.log_card_miss);
		card.equation = string.Format(localization.Get(LocalizationKey.log_card_hit_equation), userHitScore.ToPercentText(), targetEvasionScore.ToPercentText(), finalScore.ToPercentText());

		LogCard.Column attack = card.AddColumn(LogCard.ColumnKind.Attack, LocalizationKey.log_card_attack, userHitScore);
		attack.Add(LocalizationKey.log_card_base_chance, odds.baseChance);
		attack.Add(LocalizationKey.log_card_accuracy, odds.aim);
		attack.Add(string.Format(localization.Get(LocalizationKey.log_card_flank), odds.side.GetLocalizedTitle()), odds.flank);
		attack.Add(LocalizationKey.log_card_previous_action, odds.previousAction);
		if (odds.perception > 0f)
			attack.Add(odds.perceptionStat.GetLocalizedTitle(), odds.perception);
		if (odds.radarPenalty > 0f)
			attack.Add(LocalizationKey.log_card_radar_target, -odds.radarPenalty);

		LogCard.Column defense = card.AddColumn(LogCard.ColumnKind.Defense, LocalizationKey.log_card_defense, targetEvasionScore);
		defense.Add(string.Format(localization.Get(LocalizationKey.log_card_stealth), odds.seenWith.GetLocalizedTitle().ToLower()), -odds.camo);
		defense.Add(LocalizationKey.log_card_evasion, -odds.evasion);
		if (odds.moving > 0f)
			defense.Add(LocalizationKey.log_card_moving, -odds.moving);
		defense.Add(string.IsNullOrEmpty(coverName) ? localization.Get(LocalizationKey.log_card_cover) : string.Format(localization.Get(LocalizationKey.log_card_cover_named), coverName), -odds.cover);
		card.AddFact(LocalizationKey.log_card_detection, odds.detectedWith.GetLocalizedTitle());
		card.attackSide = odds.side;
		card.hasCover = odds.hasCover;
		card.isInterception = _attackAction.Intercepts(_targetEntity);

		_entry.steps.Add(card);
		return isAttackSuccessful;
	}

	public struct HitOdds
	{
		public float baseChance;
		public float aim;
		public float flank;
		public float previousAction;
		public float perception;
		public float radarPenalty;
		public float camo;
		public float evasion;
		public float moving;
		public float cover;
		public bool hasCover;
		public bool usesScanner;
		public Tile coverTile;
		public Tile.TileDirectionType side;
		public NeuronalMembraneEquipmentData.VisionTypes detectedWith;
		public NeuronalMembraneEquipmentData.VisionTypes seenWith;
		public EntityEquipmentData.SecondaryStat.StatType perceptionStat;

		public float Attack => baseChance + aim + flank + previousAction + perception - radarPenalty;
		public float Defense => camo + evasion + moving + cover;
		public float Chance => BoundHitChance(Attack - Defense);
		public float UpperBound => BoundHitChance(baseChance + aim + flank + previousAction - radarPenalty - cover);
	}

	private HitOdds GetHitOdds ( AttackAction _attackAction, Entity _target, Tile _strikeTile, Tile _targetTile, Tile _shotOrigin, Tile _curveTile, bool _isResolution )
	{
		HitOdds odds = new()
		{
			baseChance = GameConfig.current.game.baseHitChance,
			aim = GetAimScore(_attackAction),
			previousAction = m_linkedEntity.PreviousActionAttackModificator,
			usesScanner = _attackAction.IsBoostedBy(EntityStatusEnumID.TacticalScanner)
		};
		odds.hasCover = !_attackAction.Data.FiresOverWalls && GridManager.Instance.IsThereCoverBeween(_strikeTile, _targetTile, out odds.coverTile, out odds.cover, _curveTile);

		GridManager.Instance.TryGetDetectionOf(m_linkedEntity.OwnerID, _target, out odds.detectedWith);
		odds.radarPenalty = odds.detectedWith == NeuronalMembraneEquipmentData.VisionTypes.Radar ? GameConfig.current.game.radarShotPenalty : 0f;
		odds.seenWith = odds.usesScanner ? GetWeakestCamoVisionOf(_target) : odds.detectedWith;
		NeuronalMembraneEquipmentData.VisionTypes perceivedWith = odds.usesScanner ? GetStrongestPerceptionVision(_attackAction) : odds.detectedWith;

		odds.camo = GetCamoOf(_target, odds.seenWith);
		odds.perceptionStat = NeuronalMembraneEquipmentData.GetPerceptionStat(perceivedWith);
		odds.perception = Mathf.Clamp(m_linkedEntity.GetStatBonus(odds.perceptionStat, _attackAction), 0f, Mathf.Max(odds.camo, 0f));
		odds.evasion = _target.Equipment.GetEvasionAgainst(_attackAction);
		odds.moving = _isResolution ? _target.Equipment.GetMovingEvasionAgainst(_attackAction) : 0f;

		odds.side = GridManager.Instance.GetHitTileSide(m_linkedEntity, _target, _targetTile, _shotOrigin);
		odds.flank = GameConfig.current.game.entityFlankRatio[odds.side]
			+ (odds.side == Tile.TileDirectionType.Front ? 0f : m_linkedEntity.GetStatBonus(EntityEquipmentData.SecondaryStat.StatType.FlankBonus, _attackAction));
		return odds;
	}

	public HitOdds EstimateHitOdds ( AttackAction _attackAction, Entity _target, out bool _isBlocked )
	{
		Tile from = GridManager.Instance.Tiles[_attackAction.supposedPositionAtActionStartID];
		Tile targetTile = _target.Displacement.Coordinates.GetTile();
		Tile strikeTile = _attackAction.GetPlannedStrikeTile(from, targetTile);
		Tile shotOrigin = GetShotOrigin(_attackAction, from, targetTile);
		Tile curveTile = shotOrigin != strikeTile ? shotOrigin : null;
		_isBlocked = !_attackAction.Data.FiresOverWalls && curveTile == null && GridManager.Instance.IsThereBlockingWallBetween(strikeTile, targetTile, true, out _);
		return GetHitOdds(_attackAction, _target, strikeTile, targetTile, shotOrigin, curveTile, false);
	}

	public AttackAction PrepareRiposte ( Entity _target, Tile _origin, Tile _targetTile )
	{
		if (m_isDead || !TryGetRiposteAction(out EntityActionData data, out string weaponID))
			return null;

		int range = data.GetMaxRange(null, m_linkedEntity, _target);
		if (GridManager.Instance.GetDistanceBetween(_origin, _targetTile, range, true) > range)
			return null;

		if (TurnManager.Instance.GetAction(data, m_linkedEntity.ID, weaponID, TurnManager.currentTick) is not AttackAction riposte)
			return null;

		riposte.isRiposte = true;
		riposte.statusClaimTick = TurnManager.currentTick;
		riposte.originTileID = _origin.coordinates.ID;
		riposte.targetTileIDs = new[] { _targetTile.coordinates.ID };
		riposte.targetedEntityIDs = new[] { _target.ID };
		riposte.orientationAtPerform = GridManager.Instance.GetClosestOrientation(_origin, _targetTile);
		riposte.ConflictCheckPrewarm();
		riposte.Prepare(m_linkedEntity.State);
		return riposte;
	}

	public void PlayRiposte ( AttackAction _riposte )
	{
		Entity target = _riposte.GetTargetEntityAt(0);
		if (m_isDead || target == null || target.Equipment.IsDead)
			return;

		LogConsole.AddLog(string.Format(LocalizationManager.Instance.Get(LocalizationKey.log_riposte), LogConsole.Unit(m_linkedEntity), LogConsole.Unit(target)), LogConsole.LogEventType.ActionResolution, null, m_linkedEntity);
		_riposte.LogPendingEntry();

		TurnManager.RecordedEvent riposteEvent = new("Riposte " + m_linkedEntity.Data.name);
		TurnManager.Instance.AddGameEvent(riposteEvent);
		m_weapons[_riposte.linkedEquipmentId].QueueAttack(_riposte, riposteEvent.EndEvent);
	}

	private bool TryGetRiposteAction ( out EntityActionData _data, out string _weaponID )
	{
		_data = null;
		_weaponID = null;
		foreach (EntityActionEnumID actionID in m_linkedEntity.KnownedActions)
		{
			EntityActionData data = GameAssets.current.game.entityActionsData[actionID];
			if (data.type != EntityActionData.ActionType.MeleeAttack || data.codeType != EntityActionData.ActionCodeType.Attack
				|| !m_linkedEntity.ComponentLinkedToAction.TryGetValue(actionID, out List<string> componentIDs) || componentIDs.Count == 0
				|| !m_weapons.ContainsKey(componentIDs[0]))
				continue;

			if (_data == null || data.GetTokenTotalCost(null, m_linkedEntity, null) < _data.GetTokenTotalCost(null, m_linkedEntity, null))
			{
				_data = data;
				_weaponID = componentIDs[0];
			}
		}

		return _data != null;
	}

	private static float GetCamoOf ( Entity _target, NeuronalMembraneEquipmentData.VisionTypes _vision )
	{
		return _target.Data.GetOccultorCamo(_vision) + _target.GetStatBonus(NeuronalMembraneEquipmentData.GetCamoStat(_vision));
	}

	private static NeuronalMembraneEquipmentData.VisionTypes GetWeakestCamoVisionOf ( Entity _target )
	{
		NeuronalMembraneEquipmentData.VisionTypes weakest = NeuronalMembraneEquipmentData.VisionTypes.Optic;
		foreach (NeuronalMembraneEquipmentData.VisionTypes vision in System.Enum.GetValues(typeof(NeuronalMembraneEquipmentData.VisionTypes)))
		{
			if (GetCamoOf(_target, vision) < GetCamoOf(_target, weakest))
				weakest = vision;
		}

		return weakest;
	}

	private NeuronalMembraneEquipmentData.VisionTypes GetStrongestPerceptionVision ( AttackAction _attackAction )
	{
		NeuronalMembraneEquipmentData.VisionTypes strongest = NeuronalMembraneEquipmentData.VisionTypes.Optic;
		foreach (NeuronalMembraneEquipmentData.VisionTypes vision in System.Enum.GetValues(typeof(NeuronalMembraneEquipmentData.VisionTypes)))
		{
			if (m_linkedEntity.GetStatBonus(NeuronalMembraneEquipmentData.GetPerceptionStat(vision), _attackAction)
				> m_linkedEntity.GetStatBonus(NeuronalMembraneEquipmentData.GetPerceptionStat(strongest), _attackAction))
				strongest = vision;
		}

		return strongest;
	}

	private static float BoundHitChance ( float _score )
	{
		Vector2 bounds = GameConfig.current.game.hitChanceBounds;
		return Mathf.Clamp(_score, bounds.x, bounds.y);
	}

	public float GetHitChanceWithoutDefense ( AttackAction _attackAction )
	{
		return BoundHitChance(GameConfig.current.game.baseHitChance + GetAimScore(_attackAction));
	}

	public float GetEvasionAgainst ( AttackAction _attackAction )
	{
		return _attackAction.Data.type == EntityActionData.ActionType.DistanceAttack
			? m_linkedEntity.Data.BrainData.distanceEvasion + m_linkedEntity.GetStatBonus(EntityEquipmentData.SecondaryStat.StatType.DistanceEvasion)
			: m_linkedEntity.Data.BrainData.meleeEvasion + m_linkedEntity.GetStatBonus(EntityEquipmentData.SecondaryStat.StatType.MeleeEvasion);
	}

	public float GetAreaEvadeChance ( AttackAction _attackAction, Tile _origin, Tile _hitTile, bool _isResolution )
	{
		if (_attackAction.IsBoostedBy(EntityStatusEnumID.TacticalScanner))
			return 0f;

		float cover = 0f;
		if (_origin != null && _hitTile != null && _origin != _hitTile && !_attackAction.Data.FiresOverWalls)
			GridManager.Instance.IsThereCoverBeween(_origin, _hitTile, out _, out cover);

		float moving = _isResolution ? GetMovingEvasionAgainst(_attackAction) : 0f;
		return Mathf.Clamp01(GameConfig.current.game.aoeDefenseFactor * (GetEvasionAgainst(_attackAction) + moving + cover));
	}

	public float GetMovingEvasionAgainst ( AttackAction _attackAction )
	{
		return _attackAction.Data.type == EntityActionData.ActionType.DistanceAttack
			&& TurnManager.Instance.GetActionPerformedAtTick(m_linkedEntity.ID) is { Data: { type: EntityActionData.ActionType.Movement } }
			? GameConfig.current.game.movingEvasion
			: 0f;
	}

	private float GetAimScore ( AttackAction _attackAction )
	{
		return _attackAction.Data.type == EntityActionData.ActionType.DistanceAttack
			? m_linkedEntity.Data.BrainData.distanceAccuracy + m_linkedEntity.GetStatBonus(EntityEquipmentData.SecondaryStat.StatType.DistanceAccuracy, _attackAction)
			: m_linkedEntity.Data.BrainData.agility + m_linkedEntity.GetStatBonus(EntityEquipmentData.SecondaryStat.StatType.MeleeAccuracy, _attackAction);
	}

	public bool StructureAttackRoll ( AttackAction _attackAction, AttackAction.SingleAttackInfo _singleAttackInfo, Tile _pointTile, LogCard _entry, out Tile _coverTile )
	{
		bool isSabotagePoint = SabotagePoints.TryGetLivingPoint(_pointTile, out _);
		string pointName = AttackAction.GetStructureName(_pointTile) ?? "?";
		Tile strikeTile = _singleAttackInfo.StrikeTile;

		if (GridManager.Instance.IsThereBlockingWallBetween(strikeTile, _pointTile, true, out _coverTile))
		{
			if (!TryCurveShot(_attackAction, strikeTile, _pointTile, out Tile curveTile))
			{
				_entry.steps.Add(LogCard.Note(LocalizationKey.log_card_wall, pointName));
				return false;
			}

			_singleAttackInfo.curveTileID = curveTile.coordinates.ID;
			_coverTile = null;
		}

		float baseChance = GameConfig.current.game.baseHitChance;
		float userAim = GetAimScore(_attackAction);
		float modAction = m_linkedEntity.PreviousActionAttackModificator;
		float demolisherBonus = isSabotagePoint && m_linkedEntity.MatchRole == Entity.MatchRoleType.Demolisher ? GameConfig.current.game.demolisherSabotageHitBonus : 0f;
		float finalScore = baseChance + userAim + modAction + demolisherBonus;
		float hitChance = BoundHitChance(finalScore);

		float roll = Random.Range(0f, 1f);
		bool isAttackSuccessful = roll < hitChance;

		LogCard card = LogCard.Roll(LogCard.Kind.HitRoll, LocalizationKey.log_card_hit_roll, LogConsole.Unit(m_linkedEntity), pointName, hitChance, roll, isAttackSuccessful
			, LocalizationKey.log_card_hit, LocalizationKey.log_card_miss);
		LogCard.Column attack = card.AddColumn(LogCard.ColumnKind.Attack, LocalizationKey.log_card_attack, finalScore);
		attack.Add(LocalizationKey.log_card_base_chance, baseChance);
		attack.Add(LocalizationKey.log_card_accuracy, userAim);
		attack.Add(LocalizationKey.log_card_previous_action, modAction);
		attack.Add(LocalizationKey.log_card_demolisher, demolisherBonus);

		_entry.steps.Add(card);
		return isAttackSuccessful;
	}

	public bool StatusRoll ( Entity _target, AEntityStatus _effect, AEntityAction _action, LogCard _entry )
	{
		float actionProbability = _action.Data.statusHitProbability;
		float userStatusChance = m_linkedEntity.GetStatBonus(EntityEquipmentData.SecondaryStat.StatType.StatusChance, _action);
		float targetResistance = _target.GetStatBonus(EntityEquipmentData.SecondaryStat.StatType.StatusResistance);
		float hitProba = actionProbability + userStatusChance - targetResistance;
		float roll = Random.Range(0f, 1f);
		bool isAttackSuccessful = hitProba >= 1f || roll <= hitProba;

		LogCard card = LogCard.Roll(LogCard.Kind.StatusRoll, LocalizationKey.log_card_status_roll, LogConsole.Unit(m_linkedEntity), LogConsole.Unit(_target), hitProba, roll, isAttackSuccessful
			, LocalizationKey.log_card_applied, LocalizationKey.log_card_resisted);
		card.status = _effect;
		card.description = _effect.GetLocalizedDescription();

		LogCard.Column chance = card.AddColumn(LogCard.ColumnKind.Neutral, LocalizationKey.log_card_status_chance, Mathf.Clamp01(hitProba));
		chance.Add(LocalizationKey.log_card_base_chance, actionProbability);
		chance.Add(LocalizationKey.log_card_chance_bonus, userStatusChance);
		chance.Add(LocalizationKey.log_card_target_resistance, -targetResistance);

		_entry.steps.Add(card);
		return isAttackSuccessful;
	}

	#endregion

	#region Tool

	private ToolEquipment AddTool ( ToolEquipmentData _data, string _id, Transform _socket )
	{
		ToolEquipment newTool = Instantiate(_data.prefab, _socket);
		if (m_linkedEntity.Skin.IK != null)
			m_linkedEntity.Skin.IK.FitInHand(newTool.transform);
		newTool.Init(m_linkedEntity, _data, _id);
		newTool.transform.localScale = Vector3.one;
		m_tools.Add(newTool.ID, newTool);

		return newTool;
	}

	#endregion

	#region Heatlh

	public void TakeDamage ( TakeDamageCallback _damageInfo )
	{
		if (TryRedirectDamage(ref _damageInfo))
		{
			_damageInfo.entityTargeted.Equipment.TakeDamage(_damageInfo);
			return;
		}

		if (m_linkedEntity.Data.FrameData.isImmortal)
		{
			onHealthChangeDamage?.Invoke(_damageInfo);
			return;
		}

		foreach (Shield shield in GetShieldsCovering(GetIncomingSide(_damageInfo)))
		{
			int absorbed = shield.Absorb(_damageInfo.damage, GetHitOrigin(_damageInfo).transform.position);
			if (absorbed <= 0)
				continue;

			_damageInfo.damage -= absorbed;
			_damageInfo.absorbedDamage += absorbed;
			_damageInfo.absorbingShield = shield;
		}

		_damageInfo.ablatedDamage = Mathf.Min(m_ablativeArmor, _damageInfo.damage);
		m_ablativeArmor -= _damageInfo.ablatedDamage;
		_damageInfo.damage -= _damageInfo.ablatedDamage;

		m_currentHealth -= _damageInfo.damage;
		if (m_currentHealth <= 0)
			Death(_damageInfo);

		onHealthChangeDamage?.Invoke(_damageInfo);
		onAnyEntityDamaged?.Invoke(_damageInfo);

		float reflection = m_linkedEntity.GetStatBonus(EntityEquipmentData.SecondaryStat.StatType.DamageReflection);
		if (reflection > 0f)
			ReflectDamage(_damageInfo, reflection);

		foreach (EntityStatusEnumID statusID in m_linkedEntity.Status.ToArray())
			GameAssets.current.game.entityStatus[statusID].OnDamageTaken(m_linkedEntity, _damageInfo);
	}

	private bool TryRedirectDamage ( ref TakeDamageCallback _damageInfo )
	{
		foreach (EntityStatusEnumID statusID in m_linkedEntity.Status)
		{
			if (GameAssets.current.game.entityStatus[statusID].TryRedirectDamage(m_linkedEntity, ref _damageInfo))
				return true;
		}

		return false;
	}

	public Entity GetDamageTaker ( Entity _attacker )
	{
		return m_linkedEntity.Status.Select(statusID => GameAssets.current.game.entityStatus[statusID].GetDamageTaker(m_linkedEntity, _attacker))
			.FirstOrDefault(taker => taker != m_linkedEntity) ?? m_linkedEntity;
	}

	public bool WouldDieFrom ( int _damage, int _incomingSide )
	{
		return !m_isDead && !m_linkedEntity.Data.FrameData.isImmortal
			&& _damage - m_ablativeArmor - GetShieldsCovering(_incomingSide).Sum(shield => shield.CurrentHp) >= m_currentHealth;
	}

	public IEnumerable<Shield> GetShieldsCovering ( int _incomingSide )
	{
		if (_incomingSide < 0)
			yield break;

		foreach (Shield shield in GetCoveringShieldsOf(m_linkedEntity, _incomingSide))
			yield return shield;

		foreach (Entity escort in GameManager.Instance.PlayersEntityAnchor[m_linkedEntity.OwnerID].Entities)
		{
			if (escort == m_linkedEntity || !escort.IsEscorting(m_linkedEntity))
				continue;

			foreach (Shield shield in GetCoveringShieldsOf(escort, _incomingSide))
				yield return shield;
		}
	}

	private static IEnumerable<Shield> GetCoveringShieldsOf ( Entity _entity, int _incomingSide )
	{
		foreach (ToolEquipment tool in _entity.Equipment.m_tools.Values)
		{
			if (tool is Shield shield && shield.Covers(_incomingSide))
				yield return shield;
		}
	}

	public int GetDamageAfterResistances ( int _damage )
	{
		return Mathf.RoundToInt(_damage * new DamageModifiers(null, m_linkedEntity, null, null).Multiplier);
	}

	public void ReflectDamage ( TakeDamageCallback _damageInfo, float _ratio )
	{
		Entity attacker = _damageInfo.entityAttacker;
		if (_damageInfo.isReflected || attacker == null || attacker == m_linkedEntity || attacker.Equipment.IsDead)
			return;

		int reflected = Mathf.CeilToInt(_damageInfo.damage * _ratio);
		if (reflected <= 0)
			return;

		LogConsole.AddLog(string.Format(LocalizationManager.Instance.Get(LocalizationKey.log_thorns_reflect), LogConsole.Unit(m_linkedEntity), LogConsole.Value(reflected), LogConsole.Unit(attacker)), LogConsole.LogEventType.Status, null, m_linkedEntity);
		attacker.Equipment.TakeDamage(new TakeDamageCallback()
		{
			entityAttacker = m_linkedEntity,
			entityTargeted = attacker,
			damage = reflected,
			isReflected = true
		});
	}

	public void RefillAblativeArmor ()
	{
		m_ablativeArmor = m_linkedEntity.Data == null ? 0
			: Mathf.RoundToInt(m_linkedEntity.Data.GetPermanentStatBonus(EntityEquipmentData.SecondaryStat.StatType.AblativeArmor));
	}

	private int GetIncomingSide ( TakeDamageCallback _damageInfo )
	{
		if (_damageInfo.entityAttacker == null)
			return -1;

		Tile hitTile = _damageInfo.hitTile != null ? _damageInfo.hitTile : m_linkedEntity.Displacement.Coordinates.GetTile();
		return GridManager.Instance.GetIncomingSide(GetHitOrigin(_damageInfo), hitTile);
	}

	public Vector3 HitDirectionOf ( TakeDamageCallback _damageInfo )
	{
		Vector3 back = -m_linkedEntity.transform.forward;
		Tile origin = _damageInfo.shotOrigin != null || _damageInfo.entityAttacker != null ? GetHitOrigin(_damageInfo) : null;
		Vector3 away = origin != null ? m_linkedEntity.transform.position - origin.transform.position : back;
		away.y = 0f;
		return away.sqrMagnitude > .01f ? away.normalized : back;
	}

	private static Tile GetHitOrigin ( TakeDamageCallback _damageInfo )
	{
		return _damageInfo.shotOrigin != null ? _damageInfo.shotOrigin : _damageInfo.entityAttacker.Displacement.Coordinates.GetTile();
	}

	public void SyncHealth ( int _health, int _ablativeArmor )
	{
		m_ablativeArmor = _ablativeArmor;
		if (m_currentHealth == _health)
			return;

		m_currentHealth = _health;
		m_linkedEntity.UI.RefreshHealth();
	}

	public enum DeathCause { Default, Doom, Vanish }

	public void Dismiss ()
	{
		m_isDead = true;
		m_linkedEntity.Skin.Hide();
		m_linkedEntity.UI.gameObject.SetActive(false);
	}

	public void InstantDeath ( DeathCause _cause = DeathCause.Default )
	{
		m_currentHealth = 0;
		TakeDamageCallback deathInfo = new TakeDamageCallback()
		{
			critical = false,
			damage = 999999,
			entityAttacker = m_linkedEntity,
			entityTargeted = m_linkedEntity,
			hitPos = Vector3.zero,
			hitNormal = Vector3.zero
		};

		onHealthChangeDamage?.Invoke(deathInfo);
		Death(deathInfo, _cause);
	}

	private LogCard BuildDeathCard ( TakeDamageCallback _damageInfo )
	{
		LocalizationManager localization = LocalizationManager.Instance;
		LogCard card = new(LogCard.Kind.Death, localization.Get(LocalizationKey.log_card_destroyed))
		{
			actor = LogConsole.Unit(m_linkedEntity),
			verdict = string.Format(localization.Get(LocalizationKey.log_card_tick), TurnManager.currentTick)
		};

		Entity attacker = _damageInfo.entityAttacker;
		if (attacker != null && attacker != m_linkedEntity)
			card.AddFact(LocalizationKey.log_card_by, attacker.LastPerformedAction == null ? LogConsole.Unit(attacker)
				: LogConsole.Unit(attacker) + " · " + attacker.LastPerformedAction.Data.GetLocalizedName());

		if (_damageInfo.damage > 0)
			card.AddFact(LocalizationKey.log_card_killing_blow, _damageInfo.damage
				+ (_damageInfo.critical ? localization.Get(LocalizationKey.log_card_critical) : ""));

		card.SetHealth(Mathf.Max(0, m_currentHealth), m_maxHealth);
		return card;
	}


	private void Death ( TakeDamageCallback _damageInfo, DeathCause _cause = DeathCause.Default )
	{
		if (m_isDead)
			return;

		if (m_linkedEntity.LastPerformedAction != null && m_linkedEntity.LastPerformedAction.IsPerforming)
			m_linkedEntity.LastPerformedAction.CancelAction();
		
		//Every tile, not just the one under it: CancelAction above may also have re-registered it, and a booked
		//destination lives on a tile the entity never reached.
		GridManager.Instance.ClearEntityFromAllTiles(m_linkedEntity);

		LocalizationKey deathKey = _cause == DeathCause.Vanish ? LocalizationKey.log_illusion_vanished : LocalizationKey.log_death;
		LogConsole.AddLog(string.Format(LocalizationManager.Instance.Get(deathKey), LogConsole.Unit(m_linkedEntity)), LogConsole.LogEventType.Death
			, new LogConsole.LogDetails(BuildDeathCard(_damageInfo)), m_linkedEntity, LogConsole.LogWeight.Important);

		m_isDead = true;
		LastDeathCause = _cause;
		DeathFallDirection = HitDirectionOf(_damageInfo);
		onDeath?.Invoke(m_linkedEntity.ID);
		onAnyEntityDeath?.Invoke(m_linkedEntity);
	}

	public void PlayDeathVFX ( Vector3 _position )
	{
		PoolData deathVFXPool = LastDeathCause == DeathCause.Doom
			? GameAssets.current.game.doomDeathVFXPoolData
			: GameAssets.current.game.deathVFXPoolData;

		if (deathVFXPool != null)
			deathVFXPool.Get(_position, Quaternion.identity);
	}

	#endregion
}
