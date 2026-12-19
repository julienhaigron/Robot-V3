using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public static class AISpecialEvaluator
{
	public struct SpecialChoice
	{
		public Tile targetTile;
		public List<Entity> affectedEnemies;
		public int shieldOrientation;
		public float score;
	}

	public struct Context
	{
		public Entity caster;
		public Tile casterTile;
		public HashSet<Entity> visibleEnemies;
		public MatchStrategy? strategy;
		public Entity focus;
		public Tile orderDestination;
	}

	public const float c_minScore = 1f;
	public const float c_overAttackScore = 2f;

	private const float c_shieldTurnScore = 1f;
	private const float c_allyPenaltyFactor = 3f;
	private const float c_alreadyAppliedFactor = 0.2f;
	private const float c_pushValue = 0.6f;
	private const float c_collisionValue = 0.3f;
	private const float c_lethalValue = 5f;
	private const float c_strategyBonus = 1.5f;
	private const float c_payoffBonus = 0.5f;
	private const float c_crowdBonus = 1.2f;
	private const int c_packThreatRange = 2;
	private const float c_blastHitValue = 1.5f;
	private const float c_blastKillValue = 3f;
	private const float c_selfLossCost = 2.5f;
	private const float c_lowHealthSelfLossCost = 1f;
	private const float c_lowHealthRatio = 0.3f;
	private const float c_blockedLineValue = 0.6f;
	private const int c_smokeCoverRadius = 2;
	private const float c_mineValue = 2f;
	private const float c_buffValuePerUnit = 1f;
	private const float c_trapPersistence = 2f;
	private const float c_invocationScore = 2.5f;
	private const float c_sentryValuePerEnemy = 1.2f;
	private const float c_shieldRaiseScore = 2.2f;
	private const float c_thornsScore = 1.5f;
	private const float c_guardScore = 2f;
	private const float c_healScore = 1.2f;
	private const float c_chargeGrantScore = 1.2f;
	private const float c_firstChargeBonus = 1f;
	private const float c_lowHealthHealBonus = 1f;
	private const float c_coverLineFactor = 3f;
	private const int c_threatRange = 5;

	public static bool IsUsableSpecial ( EntityActionData _data )
	{
		if (_data == null || _data.isModAction || _data.IsRotation || _data.GetMainActionType() != EntityActionData.MainActionType.Special)
			return false;

		if (_data.codeType == EntityActionData.ActionCodeType.TurnShield || IsSelfDestruct(_data)
			|| _data.codeType == EntityActionData.ActionCodeType.InvokeEntity || _data.codeType == EntityActionData.ActionCodeType.DeployDrone || IsSingleTargetBuff(_data))
			return true;

		if (_data.codeType == EntityActionData.ActionCodeType.InvokeItem)
			return (_data.invocatedItem is MineItemData mine && (mine.damage > 0 || mine.givenStatus != null))
				|| _data.invocatedItem is CoverItemData
				|| (_data.invocatedItem is ApplyEffectItemData emitter && (emitter.type == ApplyEffectItemData.EffectType.StatBuff || IsHostileEmitter(emitter)));

		return _data.codeType == EntityActionData.ActionCodeType.ApplyEffect
			&& _data.aoeType != EntityActionData.AOEType.Noone
			&& (_data.targetType == EntityActionData.TargetType.Tile || _data.targetType == EntityActionData.TargetType.Self)
			&& _data.passiveEffects != null && _data.passiveEffects.Length > 0;
	}

	public static bool TryGetBestUse ( Context _context, AEntityAction _action, out SpecialChoice _choice )
	{
		_choice = default;
		if (_context.casterTile == null)
			return false;

		EntityActionData data = _action.Data;
		if (data.codeType == EntityActionData.ActionCodeType.TurnShield)
			return TryGetShieldTurn(_context, _action, out _choice);

		if (IsSelfDestruct(data))
			return TryGetSelfDestruct(_context, out _choice);

		if (data.codeType == EntityActionData.ActionCodeType.InvokeItem)
			return TryGetItemPlacement(_context, _action, out _choice);

		if (data.codeType == EntityActionData.ActionCodeType.InvokeEntity)
			return TryGetInvocationTile(_context, _action, out _choice);

		if (data.codeType == EntityActionData.ActionCodeType.DeployDrone)
			return TryGetSentryTile(_context, _action, out _choice);

		if (IsSingleTargetBuff(data))
			return TryGetBuffTarget(_context, _action, out _choice);

		if (data.targetType == EntityActionData.TargetType.Self)
		{
			float selfScore = EvaluateCenter(_context, _action, _context.casterTile, out List<Entity> selfAffected);
			_choice = new SpecialChoice { targetTile = _context.casterTile, affectedEnemies = selfAffected, score = selfScore };
			return selfAffected.Count > 0 && selfScore > 0f;
		}

		if (IsVisionBlocker(data))
			return TryGetSmokeCenter(_context, _action, out _choice);

		int aoeRange = Mathf.Max(0, data.GetAoEMaxRange(_action, _context.caster, null));
		HashSet<Tile> centers = new();
		foreach (Entity enemy in _context.visibleEnemies)
		{
			Tile enemyTile = enemy.Displacement.Coordinates.GetTile();
			if (enemyTile != null)
				centers.UnionWith(GridManager.Instance.GetTilesInVisionRange(enemyTile, 0, aoeRange, true, true, false));
		}

		bool hasChoice = false;
		foreach (Tile center in centers)
		{
			if (!IsInThrowRange(_context, _action, center))
				continue;

			float score = EvaluateCenter(_context, _action, center, out List<Entity> affected);
			if (affected.Count == 0 || (hasChoice && score <= _choice.score))
				continue;

			_choice = new SpecialChoice { targetTile = center, affectedEnemies = affected, score = score };
			hasChoice = true;
		}

		return hasChoice && _choice.score > 0f;
	}

	private static bool IsInThrowRange ( Context _context, AEntityAction _action, Tile _tile )
	{
		int distance = _context.casterTile.coordinates.DistanceTo(_tile.coordinates);
		return distance >= _action.Data.minDistance && distance <= _action.Data.GetMaxRange(_action, _context.caster, null)
			&& (_action.Data.FiresOverWalls || GridManager.Instance.IsInLineOfSight(_context.casterTile, _tile));
	}

	private static float EvaluateCenter ( Context _context, AEntityAction _action, Tile _center, out List<Entity> _affectedEnemies )
	{
		_affectedEnemies = new List<Entity>();
		float score = 0f;

		foreach (Entity entity in GetEntitiesCaughtIn(_context.caster, _context.caster.Equipment.GetTilesInAoERange(_action, _center)))
		{
			bool isAlly = entity.IsAlliedTo(_context.caster.OwnerID);
			if (!isAlly && !_context.visibleEnemies.Contains(entity))
				continue;

			float value = 0f;
			foreach (AEntityPassiveEffect.PassiveEffectContainer container in _action.Data.passiveEffects)
			{
				if (container.targetType != EntityActionData.TargetType.Self)
					value += GetEffectValue(_context, container, entity, _center, isAlly);
			}

			if (isAlly && value >= c_lethalValue)
			{
				_affectedEnemies.Clear();
				return float.MinValue;
			}

			if (isAlly)
				score -= Mathf.Abs(value) * c_allyPenaltyFactor;
			else if (value > 0f)
			{
				score += value;
				_affectedEnemies.Add(entity);
			}
		}

		if (_context.strategy == MatchStrategy.Encerclement && _affectedEnemies.Count >= 2)
			score *= c_crowdBonus;

		return score;
	}

	public static bool CatchesAlly ( Entity _caster, IEnumerable<Tile> _area )
	{
		foreach (Entity entity in GetEntitiesCaughtIn(_caster, _area))
		{
			if (entity != _caster && entity.IsAlliedTo(_caster.OwnerID))
				return true;
		}

		return false;
	}

	private static List<Entity> GetEntitiesCaughtIn ( Entity _caster, IEnumerable<Tile> _area )
	{
		List<Entity> caught = new();
		HashSet<int> areaIDs = new();
		HashSet<int> edgeIDs = new();
		foreach (Tile tile in _area)
		{
			areaIDs.Add(tile.coordinates.ID);
			for (int i = 0; i < 6; i++)
			{
				Tile neighbor = tile.GetNeighbor((HexDirection)i);
				if (neighbor != null)
					edgeIDs.Add(neighbor.coordinates.ID);
			}

			Entity entity = tile.GetCurrentEntity();
			if (entity != null && !entity.Equipment.IsDead && !entity.IsImmortal && !caught.Contains(entity))
				caught.Add(entity);
		}

		foreach (Entity ally in GameManager.Instance.PlayersEntityAnchor[_caster.OwnerID].Entities)
		{
			if (ally != null && ally != _caster && !ally.Equipment.IsDead && !ally.IsImmortal && !caught.Contains(ally)
				&& WillWalkInto(ally, areaIDs, edgeIDs.Contains(ally.Displacement.Coordinates.ID)))
				caught.Add(ally);
		}

		return caught;
	}

	private static bool WillWalkInto ( Entity _entity, HashSet<int> _areaIDs, bool _isAtEdge )
	{
		TurnManager turnManager = TurnManager.Instance;
		return WalksInto(turnManager.ActionsToPlay, _entity.ID, _areaIDs, _isAtEdge) || WalksInto(turnManager.RecordedActions, _entity.ID, _areaIDs, _isAtEdge);
	}

	private static bool WalksInto ( SerializableDictionary<int, Queue<TurnManager.RecordedAction>> _queues, int _entityID, HashSet<int> _areaIDs, bool _isAtEdge )
	{
		if (!_queues.TryGetValue(_entityID, out Queue<TurnManager.RecordedAction> queue) || queue == null)
			return false;

		foreach (TurnManager.RecordedAction recordedAction in queue)
		{
			if (recordedAction.action is MoveToTargetAction move && (_isAtEdge || (move.targetTileIDs != null && move.targetTileIDs.Any(_areaIDs.Contains))))
				return true;

			if (_isAtEdge && recordedAction.action is MoveThenAttackAction)
				return true;
		}

		return false;
	}

	private static float GetEffectValue ( Context _context, AEntityPassiveEffect.PassiveEffectContainer _container, Entity _target, Tile _center, bool _isAlly )
	{
		if (!GameAssets.current.game.entityEffects.TryGetValue(_container.enumID, out AEntityPassiveEffect effect))
			return 0f;

		switch (effect)
		{
			case ApplyStatusPassiveEffect statusEffect:
				float statusValue = GetStatusValue(statusEffect.statusApplied);
				if (_target.Status.Contains(statusEffect.statusApplied))
					statusValue *= c_alreadyAppliedFactor;
				return _isAlly ? statusValue : statusValue * GetStatusContextFactor(_context, statusEffect.statusApplied, _target);

			case PushOrPullPassiveEffect pushEffect:
				PushOrPullPassiveEffect.PushPrediction push = pushEffect.PredictPush(_target, _center, _context.casterTile);
				float pushValue = GetPushValue(push, _target);
				return _isAlly ? pushValue : pushValue * GetControlStrategyFactor(_context, _target) + GetCollisionStatusValue(_context, push, _target);

			case InstantDeathPassiveEffect:
				return c_lethalValue;

			case DealCircleDamagePassiveEffect circleDamage:
				return GetDamageValue(circleDamage.damage, _target);

			case ConsumeStatusDamagePassiveEffect consume:
				return !_isAlly && consume.CanConsumeOn(_context.caster, _target) ? GetDamageValue(consume.GetDamageOn(_target), _target) : 0f;

			default:
				return 0f;
		}
	}

	private static float GetDamageValue ( int _damage, Entity _target )
	{
		return _damage >= _target.Equipment.CurrentHealth ? c_blastKillValue : c_blastHitValue;
	}

	private static float GetPushValue ( PushOrPullPassiveEffect.PushPrediction _push, Entity _target )
	{
		if (_push.fallsIntoVoid)
			return c_lethalValue;

		if (_push.didCollide)
			return c_pushValue + c_collisionValue;

		return _push.destination != _target.Displacement.Coordinates.GetTile() ? c_pushValue : 0f;
	}

	private static float GetStatusValue ( EntityStatusEnumID _status )
	{
		switch (_status)
		{
			case EntityStatusEnumID.Doom:
				return 3f;
			case EntityStatusEnumID.Stun:
				return 2f;
			case EntityStatusEnumID.Burn1:
			case EntityStatusEnumID.Rooted:
				return 1f;
			case EntityStatusEnumID.Marked:
				return 0.6f;
			case EntityStatusEnumID.Sabotaged:
				return 0.5f;
			default:
				return 0f;
		}
	}

	private static float GetCollisionStatusValue ( Context _context, PushOrPullPassiveEffect.PushPrediction _push, Entity _target )
	{
		GameConfig.GameSettings config = GameConfig.current.game;
		if (!_push.didCollide || _push.fallsIntoVoid || config.pushCollisionStatusDuration <= 0)
			return 0f;

		return GetStatusValue(config.pushCollisionStatus) * GetStatusContextFactor(_context, config.pushCollisionStatus, _target);
	}

	private static float GetStatusContextFactor ( Context _context, EntityStatusEnumID _status, Entity _target )
	{
		return GetStatusStrategyFactor(_context, _status, _target) * GetPayoffFactor(_context.caster, _status);
	}

	private static float GetPayoffFactor ( Entity _caster, EntityStatusEnumID _status )
	{
		foreach (Entity ally in GameManager.Instance.PlayersEntityAnchor[_caster.OwnerID].Entities)
		{
			if (ally != null && !ally.Equipment.IsDead && ally.CanExploit(_status))
				return 1f + c_payoffBonus;
		}

		return 1f;
	}

	private static float GetStatusStrategyFactor ( Context _context, EntityStatusEnumID _status, Entity _target )
	{
		if (_status == EntityStatusEnumID.Burn1)
			return _context.strategy == MatchStrategy.Encerclement ? c_strategyBonus : 1f;

		if (_status == EntityStatusEnumID.Marked)
			return _context.strategy == MatchStrategy.Isolation && _target == _context.focus ? 2f : 1f;

		if (_status == EntityStatusEnumID.Stun || _status == EntityStatusEnumID.Rooted)
			return GetControlStrategyFactor(_context, _target);

		return 1f;
	}

	private static float GetControlStrategyFactor ( Context _context, Entity _target )
	{
		switch (_context.strategy)
		{
			case MatchStrategy.Isolation:
				return _context.focus != null && _target != _context.focus ? c_strategyBonus : 1f;
			case MatchStrategy.Groupement:
				return IsWithinRangeOfAlly(_context.caster.OwnerID, _target.Displacement.Coordinates.GetTile(), c_packThreatRange) ? c_strategyBonus : 1f;
			default:
				return 1f;
		}
	}

	private static bool IsWithinRangeOfAlly ( int _ownerID, Tile _tile, int _range, Entity _ignored = null )
	{
		if (_tile == null)
			return false;

		foreach (Entity ally in GameManager.Instance.PlayersEntityAnchor[_ownerID].Entities)
		{
			if (ally == null || ally == _ignored || ally.Equipment.IsDead)
				continue;

			Tile allyTile = ally.Displacement.Coordinates.GetTile();
			if (allyTile != null && allyTile.coordinates.DistanceTo(_tile.coordinates) <= _range)
				return true;
		}

		return false;
	}

	#region Drones and buffs

	private static bool IsHostileEmitter ( ApplyEffectItemData _emitter )
	{
		return _emitter.type == ApplyEffectItemData.EffectType.Status && _emitter.givenStatus != null && GetStatusValue(_emitter.givenStatus.enumID) > 0f;
	}

	private static bool IsSingleTargetBuff ( EntityActionData _data )
	{
		return _data.codeType == EntityActionData.ActionCodeType.ApplyEffect && _data.aoeType == EntityActionData.AOEType.Noone
			&& (_data.targetType == EntityActionData.TargetType.Self || _data.targetsAllies)
			&& _data.passiveEffects != null && _data.passiveEffects.Length > 0;
	}

	private static List<Tile> GetTilesInRange ( Context _context, AEntityAction _action )
	{
		return GridManager.Instance.GetTilesInVisionRange(_context.casterTile, _action.Data.minDistance, _action.Data.GetMaxRange(_action, _context.caster, null), _action.Data.FiresOverWalls, true, true);
	}

	private static bool TryGetInvocationTile ( Context _context, AEntityAction _action, out SpecialChoice _choice )
	{
		_choice = default;
		if (!_action.Data.CanInvokeMore(_context.caster, _action.linkedEquipmentId))
			return false;

		Tile best = null;
		int bestDistance = int.MaxValue;
		foreach (Tile tile in GetTilesInRange(_context, _action))
		{
			if (tile.IsObstacle(true) || tile.GetCurrentEntity() != null)
				continue;

			int distance = GetDistanceToClosestEnemy(_context, tile);
			if (distance >= bestDistance)
				continue;

			best = tile;
			bestDistance = distance;
		}

		_choice = new SpecialChoice { targetTile = best, affectedEnemies = new List<Entity>(), score = c_invocationScore };
		return best != null;
	}

	private static int GetDistanceToClosestEnemy ( Context _context, Tile _tile )
	{
		int closest = int.MaxValue;
		foreach (Entity enemy in _context.visibleEnemies)
			closest = Mathf.Min(closest, _tile.coordinates.DistanceTo(enemy.Displacement.Coordinates));
		return closest;
	}

	private static bool TryGetSentryTile ( Context _context, AEntityAction _action, out SpecialChoice _choice )
	{
		_choice = default;
		if (!_context.caster.Equipment.Weapons.TryGetValue(_action.linkedEquipmentId ?? string.Empty, out Weapon weapon) || weapon is not DroneWeapon drone || drone.IsDeployed)
			return false;

		int radius = _action.Data.GetAoEMaxRange(_action, _context.caster, null);
		bool hasChoice = false;
		foreach (Tile tile in GetTilesInRange(_context, _action))
		{
			if (tile.GroundType == TileGroundType.Wall)
				continue;

			HashSet<Tile> sight = new(GridManager.Instance.GetTilesInVisionRange(tile, 1, radius, false, true, true));
			int covered = 0;
			foreach (Entity enemy in _context.visibleEnemies)
			{
				if (sight.Contains(enemy.Displacement.Coordinates.GetTile()))
					covered++;
			}

			float score = covered * c_sentryValuePerEnemy;
			if (covered == 0 || (hasChoice && score <= _choice.score))
				continue;

			_choice = new SpecialChoice { targetTile = tile, affectedEnemies = new List<Entity>(), score = score };
			hasChoice = true;
		}

		return hasChoice;
	}

	private static bool TryGetBuffTarget ( Context _context, AEntityAction _action, out SpecialChoice _choice )
	{
		_choice = default;
		if (_action.Data.targetType == EntityActionData.TargetType.Self)
		{
			float selfScore = GetBuffValue(_context, _action.Data, _context.caster);
			_choice = new SpecialChoice { targetTile = _context.casterTile, affectedEnemies = new List<Entity>(), score = selfScore };
			return selfScore > 0f;
		}

		bool hasChoice = false;
		foreach (Tile tile in GetTilesInRange(_context, _action))
		{
			Entity ally = tile.GetCurrentEntity();
			if (ally == null || ally == _context.caster || ally.Equipment.IsDead || !ally.IsAlliedTo(_context.caster.OwnerID))
				continue;

			float score = GetBuffValue(_context, _action.Data, ally);
			if (score <= 0f || (hasChoice && score <= _choice.score))
				continue;

			_choice = new SpecialChoice { targetTile = tile, affectedEnemies = new List<Entity> { ally }, score = score };
			hasChoice = true;
		}

		return hasChoice;
	}

	private static float GetBuffValue ( Context _context, EntityActionData _data, Entity _target )
	{
		if (!IsThreatened(_context, _target))
			return 0f;

		float value = 0f;
		foreach (AEntityPassiveEffect.PassiveEffectContainer container in _data.passiveEffects)
		{
			if (!GameAssets.current.game.entityEffects.TryGetValue(container.enumID, out AEntityPassiveEffect effect))
				continue;

			if (effect is ActivateEnergyShieldPassiveEffect && HasLoweredShield(_target))
				value += c_shieldRaiseScore;
			else if (effect is ApplyStatusPassiveEffect statusEffect && !_target.Status.Contains(statusEffect.statusApplied))
				value += GetBuffStatusValue(statusEffect.statusApplied, _target);
			else if (effect is HealPassiveEffect heal)
				value += GetHealValue(heal.healAmount, _target);
			else if (effect is RemoveStatusPassiveEffect removal)
				value += GetCleanseValue(removal, _target);
			else if (effect is GrantAbilityChargePassiveEffect grant && grant.CanGrantTo(_target))
				value += _target.SpecialAbility.Charges == 0 ? c_chargeGrantScore + c_firstChargeBonus : c_chargeGrantScore;
		}

		return value;
	}

	private static float GetCleanseValue ( RemoveStatusPassiveEffect _removal, Entity _target )
	{
		float value = 0f;
		foreach (EntityStatusEnumID statusID in _removal.statusesRemoved)
		{
			if (_target.Status.Contains(statusID))
				value += GetStatusValue(statusID);
		}

		return value;
	}

	private static float GetHealValue ( int _amount, Entity _target )
	{
		int missing = _target.Equipment.MaxHealth - _target.Equipment.CurrentHealth;
		if (_amount <= 0 || missing <= 0 || _target.IsInvocation)
			return 0f;

		float value = c_healScore * Mathf.Min(missing, _amount) / _amount;
		return _target.Equipment.CurrentHealth < _target.Equipment.MaxHealth * c_lowHealthRatio ? value + c_lowHealthHealBonus : value;
	}

	private static float GetBuffStatusValue ( EntityStatusEnumID _status, Entity _target )
	{
		switch (_status)
		{
			case EntityStatusEnumID.Thorns:
				return c_thornsScore;
			case EntityStatusEnumID.Guarded:
				return _target.IsInvocation ? 0f : c_guardScore + 1f - _target.Equipment.CurrentHealth / (float)Mathf.Max(1, _target.Equipment.MaxHealth);
			default:
				return 0f;
		}
	}

	private static bool IsThreatened ( Context _context, Entity _target )
	{
		foreach (Entity enemy in _context.visibleEnemies)
		{
			if (_target.Displacement.Coordinates.DistanceTo(enemy.Displacement.Coordinates) <= c_threatRange)
				return true;
		}

		return false;
	}

	private static bool HasLoweredShield ( Entity _entity )
	{
		foreach (ToolEquipment tool in _entity.Equipment.Tools.Values)
		{
			if (tool is Shield shield && shield.IsActivable && !shield.IsUp)
				return true;
		}

		return false;
	}

	#endregion

	#region Smoke

	private static bool IsVisionBlocker ( EntityActionData _data )
	{
		if (!_data.doesAffectTile || _data.passiveEffects == null)
			return false;

		foreach (AEntityPassiveEffect.PassiveEffectContainer container in _data.passiveEffects)
		{
			if (GameAssets.current.game.entityEffects.TryGetValue(container.enumID, out AEntityPassiveEffect effect)
				&& effect is ApplyStatusPassiveEffect statusEffect
				&& GameAssets.current.game.entityStatus.TryGetValue(statusEffect.statusApplied, out AEntityStatus status)
				&& status is SmokedStatus)
				return true;
		}

		return false;
	}

	private struct FireLine
	{
		public Entity enemy;
		public Tile enemyTile;
		public Tile allyTile;
		public bool canAllyShootBack;
	}

	private static bool TryGetSmokeCenter ( Context _context, AEntityAction _action, out SpecialChoice _choice )
	{
		_choice = default;
		List<FireLine> lines = GetThreateningFireLines(_context);
		if (lines.Count == 0)
			return false;

		HashSet<Tile> centers = new();
		foreach (FireLine line in lines)
			centers.UnionWith(GridManager.Instance.GetTilesInVisionRange(line.allyTile, 0, c_smokeCoverRadius, true, true, false));

		bool hasChoice = false;
		foreach (Tile center in centers)
		{
			if (!IsInThrowRange(_context, _action, center))
				continue;

			HashSet<Tile> cloud = new(_context.caster.Equipment.GetTilesInAoERange(_action, center));
			List<Entity> blinded = new();
			float score = 0f;
			foreach (FireLine line in lines)
			{
				if (GridManager.Instance.IsInLineOfSight(line.enemyTile, line.allyTile, cloud))
					continue;

				score += line.canAllyShootBack ? 0f : c_blockedLineValue;
				if (!blinded.Contains(line.enemy))
					blinded.Add(line.enemy);
			}

			if (blinded.Count == 0 || (hasChoice && score <= _choice.score))
				continue;

			_choice = new SpecialChoice { targetTile = center, affectedEnemies = blinded, score = score };
			hasChoice = true;
		}

		return hasChoice && _choice.score > 0f;
	}

	private static List<FireLine> GetThreateningFireLines ( Context _context )
	{
		List<FireLine> lines = new();
		List<KeyValuePair<Tile, int>> allies = new();
		foreach (Entity ally in GameManager.Instance.PlayersEntityAnchor[_context.caster.OwnerID].Entities)
		{
			Tile allyTile = ally == null || ally.Equipment.IsDead ? null : ally.Displacement.Coordinates.GetTile();
			if (allyTile != null)
				allies.Add(new(allyTile, ally.AI.TryGetMainWeaponRange(out _, out int allyRange) ? allyRange : 0));
		}

		foreach (Entity enemy in _context.visibleEnemies)
		{
			Tile enemyTile = enemy.Displacement.Coordinates.GetTile();
			if (enemyTile == null || !enemy.AI.TryGetMainWeaponRange(out _, out int enemyRange))
				continue;

			foreach (KeyValuePair<Tile, int> ally in allies)
			{
				int distance = enemyTile.coordinates.DistanceTo(ally.Key.coordinates);
				if (distance <= 1 || distance > enemyRange || !GridManager.Instance.IsInLineOfSight(enemyTile, ally.Key))
					continue;

				lines.Add(new FireLine
				{
					enemy = enemy,
					enemyTile = enemyTile,
					allyTile = ally.Key,
					canAllyShootBack = distance <= ally.Value
				});
			}
		}

		return lines;
	}

	#endregion

	#region Items

	private static bool TryGetItemPlacement ( Context _context, AEntityAction _action, out SpecialChoice _choice )
	{
		_choice = default;
		AItemData item = _action.Data.invocatedItem;
		if (item == null || string.IsNullOrEmpty(_action.linkedEquipmentId)
			|| !_context.caster.Equipment.Tools.TryGetValue(_action.linkedEquipmentId, out ToolEquipment tool)
			|| !item.InvokeItemPredicate(tool, _action.Data))
			return false;

		int minRange = _action.Data.minDistance;
		int maxRange = _action.Data.GetMaxRange(_action, _context.caster, null);
		List<Tile> candidates = new();
		foreach (Tile tile in GridManager.Instance.GetTilesInVisionRange(_context.casterTile, minRange, maxRange, _action.Data.FiresOverWalls, true, true))
		{
			if (!tile.IsObstacle(true) && !tile.HasItemFromNow() && tile.GetCurrentEntity() == null && item.CanBePlacedOn(tile))
				candidates.Add(tile);
		}

		if (candidates.Count == 0)
			return false;

		if (item is MineItemData mine)
			return TryGetMinePlacement(_context, mine, candidates, out _choice);

		if (item is CoverItemData cover)
			return TryGetCoverPlacement(_context, cover, candidates, out _choice);

		if (item is ApplyEffectItemData emitter)
			return emitter.type == ApplyEffectItemData.EffectType.StatBuff
				? TryGetBuffPlacement(_context, emitter, candidates, out _choice)
				: TryGetTrapPlacement(_context, emitter, candidates, out _choice);

		return false;
	}

	private static List<KeyValuePair<Entity, HashSet<Tile>>> GetApproachPaths ( Context _context )
	{
		List<KeyValuePair<Entity, HashSet<Tile>>> approaches = new();
		foreach (Entity enemy in _context.visibleEnemies)
		{
			List<Tile> path = GridManager.Instance.GetPath(enemy.Displacement.Coordinates.GetTile(), _context.casterTile, true, _movingEntity: enemy, _canTraverseAllies: true);
			if (path != null && path.Count > 2)
				approaches.Add(new(enemy, new HashSet<Tile>(path)));
		}

		return approaches;
	}

	private static HashSet<Tile> GetWalkway ( Context _context )
	{
		HashSet<Tile> walkway = new() { _context.casterTile };
		if (_context.orderDestination != null && _context.orderDestination != _context.casterTile)
		{
			List<Tile> path = GridManager.Instance.GetPath(_context.casterTile, _context.orderDestination, true, _movingEntity: _context.caster, _canTraverseAllies: true);
			if (path != null)
				walkway.UnionWith(path);
			walkway.Add(_context.orderDestination);
		}

		return walkway;
	}

	private static bool TryGetTrapPlacement ( Context _context, ApplyEffectItemData _trap, List<Tile> _candidates, out SpecialChoice _choice )
	{
		_choice = default;
		EntityStatusEnumID status = _trap.givenStatus.enumID;
		List<KeyValuePair<Entity, HashSet<Tile>>> approaches = GetApproachPaths(_context);
		HashSet<Tile> walkway = GetWalkway(_context);
		bool hasChoice = false;
		foreach (Tile tile in _candidates)
		{
			if (walkway.Any(step => step.coordinates.DistanceTo(tile.coordinates) <= _trap.range)
				|| IsWithinRangeOfAlly(_context.caster.OwnerID, tile, _trap.range, _context.caster))
				continue;

			List<Entity> affected = new();
			float score = 0f;
			foreach (KeyValuePair<Entity, HashSet<Tile>> approach in approaches)
			{
				if (!approach.Value.Any(step => step.coordinates.DistanceTo(tile.coordinates) <= _trap.range))
					continue;

				score += GetStatusValue(status) * GetStatusContextFactor(_context, status, approach.Key) * c_trapPersistence;
				affected.Add(approach.Key);
			}

			if (affected.Count == 0 || (hasChoice && score <= _choice.score))
				continue;

			_choice = new SpecialChoice { targetTile = tile, affectedEnemies = affected, score = score };
			hasChoice = true;
		}

		return hasChoice;
	}

	private static bool TryGetMinePlacement ( Context _context, MineItemData _mine, List<Tile> _candidates, out SpecialChoice _choice )
	{
		_choice = default;
		if (_context.orderDestination == null)
			return false;

		int damage = _mine.damage;
		List<KeyValuePair<Entity, HashSet<Tile>>> approaches = GetApproachPaths(_context);
		HashSet<Tile> walkway = GetWalkway(_context);
		bool hasChoice = false;
		foreach (Tile tile in _candidates)
		{
			if (walkway.Contains(tile) || tile.coordinates.DistanceTo(_context.orderDestination.coordinates) <= _mine.range
				|| IsWithinRangeOfAlly(_context.caster.OwnerID, tile, _mine.range, _context.caster))
				continue;

			List<Entity> affected = new();
			float score = 0f;
			foreach (KeyValuePair<Entity, HashSet<Tile>> approach in approaches)
			{
				if (!approach.Value.Contains(tile))
					continue;

				score += Mathf.Min(1f, damage / (float)Mathf.Max(1, approach.Key.Equipment.CurrentHealth)) * c_mineValue;
				if (_mine.givenStatus != null)
					score += GetStatusValue(_mine.givenStatus.enumID) * GetStatusContextFactor(_context, _mine.givenStatus.enumID, approach.Key);
				affected.Add(approach.Key);
			}

			if (affected.Count == 0 || (hasChoice && score <= _choice.score))
				continue;

			_choice = new SpecialChoice { targetTile = tile, affectedEnemies = affected, score = score };
			hasChoice = true;
		}

		return hasChoice;
	}

	private static bool TryGetCoverPlacement ( Context _context, CoverItemData _cover, List<Tile> _candidates, out SpecialChoice _choice )
	{
		_choice = default;
		List<FireLine> lines = GetThreateningFireLines(_context);
		if (lines.Count == 0)
			return false;

		List<HashSet<Tile>> shotPaths = lines.Select(line => new HashSet<Tile>(GridManager.Instance.GetShotPath(line.enemyTile, line.allyTile))).ToList();
		HashSet<Tile> walkway = GetWalkway(_context);
		bool hasChoice = false;
		foreach (Tile tile in _candidates)
		{
			if (walkway.Contains(tile))
				continue;

			List<Entity> covered = new();
			float score = 0f;
			for (int i = 0; i < lines.Count; i++)
			{
				if (!shotPaths[i].Contains(tile))
					continue;

				score += _cover.coverBonus * c_coverLineFactor;
				if (!covered.Contains(lines[i].enemy))
					covered.Add(lines[i].enemy);
			}

			if (covered.Count == 0 || (hasChoice && score <= _choice.score))
				continue;

			_choice = new SpecialChoice { targetTile = tile, affectedEnemies = covered, score = score };
			hasChoice = true;
		}

		return hasChoice;
	}

	private static bool TryGetBuffPlacement ( Context _context, ApplyEffectItemData _emitter, List<Tile> _candidates, out SpecialChoice _choice )
	{
		_choice = default;
		HashSet<Tile> walkway = GetWalkway(_context);

		bool hasChoice = false;
		foreach (Tile tile in _candidates)
		{
			if (walkway.Contains(tile))
				continue;

			int allies = 0;
			foreach (Entity entity in GridManager.Instance.GetEntitiesInRange(tile, _emitter.range))
			{
				if (!entity.IsImmortal && !entity.IsInvocation && !entity.Equipment.IsDead && entity.IsAlliedTo(_context.caster.OwnerID))
					allies++;
			}

			float score = allies * c_buffValuePerUnit;
			if (hasChoice && score <= _choice.score)
				continue;

			_choice = new SpecialChoice { targetTile = tile, affectedEnemies = new List<Entity>(), score = score };
			hasChoice = true;
		}

		return hasChoice && _choice.score > 0f;
	}

	#endregion

	#region Self

	private static bool IsSelfDestruct ( EntityActionData _data )
	{
		if (_data.targetType != EntityActionData.TargetType.Self || _data.passiveEffects == null)
			return false;

		foreach (AEntityPassiveEffect.PassiveEffectContainer container in _data.passiveEffects)
		{
			if (container.targetType == EntityActionData.TargetType.Self
				&& GameAssets.current.game.entityEffects.TryGetValue(container.enumID, out AEntityPassiveEffect effect)
				&& effect is InstantDeathPassiveEffect)
				return true;
		}

		return false;
	}

	private static bool TryGetSelfDestruct ( Context _context, out SpecialChoice _choice )
	{
		_choice = default;
		Entity caster = _context.caster;
		List<Entity> affected = new();
		float score = 0f;

		foreach (AEntityPassiveEffect.PassiveEffectContainer container in caster.AllPassiveEffects)
		{
			if (!GameAssets.current.game.entityEffects.TryGetValue(container.enumID, out AEntityPassiveEffect effect) || effect is not DamageOnDeathPassiveEffect blast)
				continue;

			int damage = blast.damage;
			foreach (Tile tile in blast.GetBlastTiles(_context.casterTile))
			{
				Entity entity = tile.GetCurrentEntity();
				if (entity == null || entity == caster || entity.Equipment.IsDead || entity.IsImmortal)
					continue;

				bool isAlly = entity.IsAlliedTo(caster.OwnerID);
				if (!isAlly && !_context.visibleEnemies.Contains(entity))
					continue;

				float value = GetDamageValue(damage, entity);
				if (isAlly)
				{
					score -= value * c_allyPenaltyFactor;
					continue;
				}

				score += value;
				if (!affected.Contains(entity))
					affected.Add(entity);
			}
		}

		if (affected.Count == 0)
			return false;

		bool isLowHealth = caster.Equipment.CurrentHealth < caster.Equipment.MaxHealth * c_lowHealthRatio;
		score -= isLowHealth ? c_lowHealthSelfLossCost : c_selfLossCost;
		_choice = new SpecialChoice { targetTile = _context.casterTile, affectedEnemies = affected, score = score };
		return score > 0f;
	}

	private static bool TryGetShieldTurn ( Context _context, AEntityAction _action, out SpecialChoice _choice )
	{
		_choice = default;
		if (string.IsNullOrEmpty(_action.linkedEquipmentId)
			|| !_context.caster.Equipment.Tools.TryGetValue(_action.linkedEquipmentId, out ToolEquipment tool)
			|| tool is not Shield shield || !shield.IsUp)
			return false;

		Entity threat = null;
		int threatDistance = int.MaxValue;
		foreach (Entity enemy in _context.visibleEnemies)
		{
			Tile enemyTile = enemy.Displacement.Coordinates.GetTile();
			if (enemyTile == null || enemyTile == _context.casterTile)
				continue;

			int distance = _context.casterTile.coordinates.DistanceTo(enemyTile.coordinates);
			if (distance >= threatDistance)
				continue;

			threat = enemy;
			threatDistance = distance;
		}

		if (threat == null)
			return false;

		int orientation = GridManager.Instance.GetIncomingSide(threat.Displacement.Coordinates.GetTile(), _context.casterTile);
		Tile neighbor = _context.casterTile.Neighbors[orientation];
		if (shield.IsSideCovered(orientation) || neighbor == null)
			return false;

		_choice = new SpecialChoice
		{
			targetTile = neighbor,
			affectedEnemies = new List<Entity> { threat },
			shieldOrientation = orientation,
			score = c_shieldTurnScore
		};
		return true;
	}

	#endregion
}
