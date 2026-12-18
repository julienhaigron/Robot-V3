using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using System.Linq;

public class EntityAIPlugin : EntityPlugin
{
	private List<Entity> m_entitiesInVisionRange = new();
	private List<EntityInRangeInfo> m_entitiesInActionRangeInfos = new();
	private Dictionary<EntityActionData.MainActionType, ActionReplacements> m_actionPriorityQueues = new();
	public Dictionary<EntityActionData.MainActionType, ActionReplacements> ActionPriorityQueues => m_actionPriorityQueues;

	[System.Serializable]
	public class ActionReplacements
	{
		public List<EntityActionEnumID> priorityQueue = new();
	}

	private struct EntityInRangeInfo
	{
		public Tile tile;
		public Entity entity;
		public EntityActionEnumID actionID;
		public string linkedEquipmentID;
		public AEntityAction action;
	}

	private List<Entity> m_lastEntitiesTargeted = new();
	private Tile m_lastTargetedStructure;

	private Entity m_committedTarget;
	private int m_committedDestinationID = -1;
	private Tile m_patrolNode;
	public Tile PatrolNode { get => m_patrolNode; set => m_patrolNode = value; }
	private bool m_hasEngagedTarget;
	public bool HasEngagedTarget => m_hasEngagedTarget;
	private int m_lastKnownHealth;
	private Tile m_leashCenter;
	private int m_leashRadius = -1;
	private bool HasLeash => m_leashCenter != null && m_leashRadius >= 0;
	private const int c_guardTileBonus = 3000;
	private const float c_retreatHealthRatio = 0.5f;
	private bool m_usesBotTactics;
	private bool m_canGuardAllies;
	private MatchStrategy? m_teamStrategy;
	private Entity m_teamFocus;
	private Tile m_orderDestination;
	private readonly Dictionary<EntityActionEnumID, int> m_specialUseRound = new();
	private readonly List<EntityActionEnumID> m_specialActionIDs = new();

	public struct CheckActionResultInfo
	{
		public bool isActionChanging;
		public AEntityAction replacedAction;
		public AEntityAction replacedFreeAction;
		public string replacementReasonTxt;

		public void ReplaceAction ( AEntityAction _replacedAction, string _reasonTxt, bool _keepsFacingOrder = false )
		{
			isActionChanging = true;
			replacedAction = _replacedAction;
			replacementReasonTxt = _reasonTxt;

			if ((replacedFreeAction is SpecialAbilityAction && !_replacedAction.Data.CanCarrySpecialAbility(replacedFreeAction.Data))
				|| (!_keepsFacingOrder && replacedFreeAction is RotateEntityAction { isFacingOrder: true }))
				replacedFreeAction = null;
		}

		public void ReplaceFreeAction ( AEntityAction _replacedFreeAction, string _reasonTxt )
		{
			isActionChanging = true;
			replacedFreeAction = _replacedFreeAction;
			replacementReasonTxt = _reasonTxt;
		}
	}

	private void Awake ()
	{
		m_linkedEntity.Equipment.onHealthChangeDamage += OnTakeDamage;
	}

	private void OnDestroy ()
	{
		m_linkedEntity.Equipment.onHealthChangeDamage -= OnTakeDamage;
	}

	public override void Init ( EntitySavedData _entityData )
	{
		base.Init(_entityData);

		m_committedTarget = null;
		m_hasEngagedTarget = false;
		m_committedDestinationID = -1;
		m_patrolNode = null;
		SetLeash(null, -1);
		m_usesBotTactics = false;
		m_teamStrategy = null;
		m_teamFocus = null;
		m_orderDestination = null;
		m_specialUseRound.Clear();
		m_specialActionIDs.Clear();
		m_specialActionIDs.AddRange(m_linkedEntity.KnownedActions.Where(actionID => AISpecialEvaluator.IsUsableSpecial(GameAssets.current.game.entityActionsData[actionID])));
		m_canGuardAllies = m_specialActionIDs.Any(actionID => GameAssets.current.game.entityActionsData[actionID].targetsAllies);
		m_lastKnownHealth = m_linkedEntity.Equipment.CurrentHealth;

		foreach (EntityActionEnumID actionID in m_linkedEntity.KnownedActions)
		{
			if (actionID == EntityActionEnumID.Wait)
				continue;

			EntityActionData.MainActionType mainType = GameAssets.current.game.entityActionsData[actionID].GetMainActionType();

			if (!m_actionPriorityQueues.ContainsKey(mainType))
				m_actionPriorityQueues.Add(mainType, new());

			m_actionPriorityQueues[mainType].priorityQueue.Add(actionID);
		}

		foreach (KeyValuePair<EntityActionData.MainActionType, ActionReplacements> queue in m_actionPriorityQueues)
			queue.Value.priorityQueue = ApplySavedOrder(queue.Value.priorityQueue, _entityData.GetActionPriorityOrder(queue.Key));
	}

	private static List<EntityActionEnumID> ApplySavedOrder ( List<EntityActionEnumID> _defaultOrder, List<EntityActionEnumID> _savedOrder )
	{
		if (_savedOrder == null || _savedOrder.Count == 0)
			return _defaultOrder;

		List<EntityActionEnumID> order = _savedOrder.Where(_defaultOrder.Contains).Distinct().ToList();
		order.AddRange(_defaultOrder.Where(actionID => !order.Contains(actionID)));
		return order;
	}

	public void SetActionPriorityQueue ( EntityActionData.MainActionType _mainType, List<EntityActionEnumID> _actionsInOrder )
	{
		m_actionPriorityQueues[_mainType].priorityQueue = new(_actionsInOrder);
		m_linkedEntity.Data.SetActionPriorityOrder(_mainType, _actionsInOrder);
	}

	public CheckActionResultInfo CheckAction ( TurnManager.RecordedAction _recordedAction )
	{
		CheckActionResultInfo resultInfo = new CheckActionResultInfo() { isActionChanging = false, replacedAction = _recordedAction.action, replacedFreeAction = _recordedAction.freeAction };
		if (_recordedAction.action.lifetime > 0 && !m_linkedEntity.Status.Contains(EntityStatusEnumID.Stun))
		{
			//already started doing an action so no changes
			return resultInfo;
		}
		else if (m_linkedEntity.Equipment.IsDead)
		{
			//we dont handle it here
			return resultInfo;
		}
		else if (m_linkedEntity.IsPendingInvocation)
		{
			if (_recordedAction.action is not WaitAction)
				resultInfo.ReplaceAction(GetWaitActionFor(_recordedAction), "Invocation not spawned yet");
			return resultInfo;
		}
		else if (Condition.IsCheckedAtResolution(_recordedAction.action.Data.conditionType)
			&& !Condition.UseConditionPredicate(_recordedAction.action, m_linkedEntity, null, _recordedAction.action.Data.conditionType))
		{
			resultInfo.ReplaceAction(GetWaitActionFor(_recordedAction), _recordedAction.action.Data.name + " is unavailable");
			return resultInfo;
		}
		else if (m_linkedEntity.Status.Contains(EntityStatusEnumID.Stun))
		{
			resultInfo.ReplaceAction(GetWaitActionFor(_recordedAction), "Unit is stun");
			return resultInfo;
		}

		bool isFleeing = _recordedAction.entityState == Entity.EntityState.Fleeing;
		if (isFleeing && TryFlee(_recordedAction, ref resultInfo))
			return resultInfo;

		bool isPrewarmed = false;
		if (m_usesBotTactics && _recordedAction.entityState == Entity.EntityState.Patroling
			&& TryReplaceActionWithSpecial(_recordedAction, ref resultInfo, out isPrewarmed))
			return resultInfo;

		if (_recordedAction.entityState == Entity.EntityState.Patroling && TryEscortInvoker(_recordedAction, ref resultInfo))
			return resultInfo;

		bool isExecutingOrders = _recordedAction.entityState == Entity.EntityState.NoAIChange || isFleeing;
		if (isExecutingOrders && m_linkedEntity.Status.Contains(EntityStatusEnumID.Rooted) && IsMovementOrder(_recordedAction))
		{
			resultInfo.ReplaceAction(GetWaitActionFor(_recordedAction), "Unit is rooted", _keepsFacingOrder: true);
			return resultInfo;
		}

		bool needsTarget = _recordedAction.action.Data.DoesResolveItsOwnTarget();
		string failureReason = null;
		if (needsTarget)
		{
			if (TryResolveEntityTarget(_recordedAction, ref resultInfo, out failureReason))
				return resultInfo;

			if (isExecutingOrders)
			{
				resultInfo.ReplaceAction(GetWaitActionFor(_recordedAction), failureReason ?? "No target in reach for " + _recordedAction.type);
				return resultInfo;
			}
		}

		if (isExecutingOrders)
			return resultInfo;

		DropStaleFacing(_recordedAction, ref resultInfo);

		if (!isPrewarmed)
			DOAllPrewarmCheck(_recordedAction.action, _recordedAction.entityState == Entity.EntityState.Patroling);

		EntityActionData movementAction = GetWalkingAction();
		bool canMove = !m_linkedEntity.Status.Contains(EntityStatusEnumID.Stun) && !m_linkedEntity.Status.Contains(EntityStatusEnumID.Rooted) && GetMovementAction() != null;
		bool hasEnemyInWeaponRange = HasEnemyInWeaponRange(out List<Entity> enemies, out EntityActionEnumID attackEnumID, out string equipmentID);
		bool hasEnemyInVisionRange = HasEnemyInVisionRange();
		EntityActionData.MainActionType currentActionMainType = _recordedAction.action.Data.GetMainActionType();

		Entity committedTarget = GetCommittedTarget();
		if (committedTarget != null && (!CanEngageATarget() || IsTrailCold(committedTarget)))
			committedTarget = CommitTo(null);

		if (committedTarget == null && hasEnemyInVisionRange && CanEngageATarget())
			committedTarget = CommitTo(GetClosestEnemyInVisionRangeFrom(GetActionDestination(_recordedAction.action), true));

		bool isTargetVisible = IsInVisionRange(committedTarget);
		EntityActionData preferredAttack = null;
		bool isClosingIn = canMove && movementAction != null && isTargetVisible && _recordedAction.entityState == Entity.EntityState.Patroling
			&& TryGetPreferredFiringTile(committedTarget, true, out Tile preferredTile, out preferredAttack)
			&& preferredTile != m_linkedEntity.Displacement.Coordinates.GetTile() && IsWithinLeash(preferredTile);
		if (isClosingIn && hasEnemyInWeaponRange && DelaysClosingIn(attackEnumID, preferredAttack))
			hasEnemyInWeaponRange = false;

		bool keepsPlannedMovement = !ShouldRepathTowardTarget(committedTarget) && HasPlannedMovement(_recordedAction.action);

		if (hasEnemyInWeaponRange && currentActionMainType == EntityActionData.MainActionType.Movement)
		{
			if (!TryReplaceActionWithAttack(_recordedAction, enemies, attackEnumID, equipmentID
				, "Has enemy in range, action replaced with " + attackEnumID, ref resultInfo))
				return WaitIfStillUntargeted(_recordedAction, resultInfo, failureReason);
		}
		else if (canMove && !isTargetVisible && !keepsPlannedMovement && committedTarget != null
			&& TryGetLastKnownTileOf(committedTarget, out Tile lastKnownTargetTile) && IsWithinLeash(lastKnownTargetTile))
		{
			TryMoveTowardTile(_recordedAction, movementAction, lastKnownTargetTile, "Keeps hunting " + committedTarget.Data.name + " at its last known position", ref resultInfo);
		}
		else if (canMove && movementAction != null && isTargetVisible && !hasEnemyInWeaponRange)
		{
			Tile currentTile = m_linkedEntity.Displacement.Coordinates.GetTile();
			Tile targetResolutionTile = GetResolutionTileOf(GetFirstAvailableAttackAction(), committedTarget);
			int orientationTowardTarget = targetResolutionTile == null || targetResolutionTile == currentTile
				? m_linkedEntity.Displacement.CurrentOrientation
				: GridManager.Instance.GetClosestOrientation(currentTile, targetResolutionTile);
			bool isAtCorrectOrientation = orientationTowardTarget == m_linkedEntity.Displacement.CurrentOrientation;

			bool isTravellingThisTick = _recordedAction.action.DoesLeaveTileThisTick(currentTile.coordinates.ID);

			if (_recordedAction.entityState == Entity.EntityState.Patroling)
			{
				//only rotate weapon, no movement if entity is too far
				TargetEntity(committedTarget);

				List<Entity> enemiesOnceRotated = null;
				EntityActionEnumID rotatedAttackEnumID = EntityActionEnumID.Unknowned;
				string rotatedEquipmentID = null;
				bool wouldReachEnemyOnceRotated = !isAtCorrectOrientation && !isTravellingThisTick
					&& TryGetEnemiesInWeaponRangeAt(_recordedAction.action, currentTile, orientationTowardTarget
						, out enemiesOnceRotated, out rotatedAttackEnumID, out rotatedEquipmentID)
					&& !(isClosingIn && DelaysClosingIn(rotatedAttackEnumID, preferredAttack));

				if (wouldReachEnemyOnceRotated)
				{
					resultInfo.ReplaceFreeAction(GetRotationActionFor(_recordedAction, orientationTowardTarget), "Rotates toward target");

					if (_recordedAction.action.Data.codeType == EntityActionData.ActionCodeType.Wait)
						TryReplaceActionWithAttack(_recordedAction, enemiesOnceRotated, rotatedAttackEnumID, rotatedEquipmentID
							, "Rotates and shoots target with " + rotatedAttackEnumID, ref resultInfo);
				}
				else
				{
					Tile from = m_linkedEntity.Displacement.Coordinates.GetTile();
					Tile targetTile = committedTarget.Displacement.Coordinates.GetTile();
					Tile firingTile = GetStickyFiringTile(_recordedAction.action, committedTarget, true);
					if (firingTile != null && firingTile != from && !IsWithinLeash(firingTile))
						firingTile = GetClosestFiringTileWithinLeash(committedTarget);

					if (firingTile == null)
					{
						if (HasLeash)
							return WaitIfStillUntargeted(_recordedAction, resultInfo, failureReason);

						firingTile = GetClosestApproachTile(targetTile);
						if (firingTile == null)
							return WaitIfStillUntargeted(_recordedAction, resultInfo, failureReason);
					}

					List<int> tileIDs = new();
					if (firingTile != from)
					{
						List<Tile> pathToFiringTile = GridManager.Instance.GetPath(from, firingTile, true, _movingEntity: m_linkedEntity, _canTraverseAllies: true);
						if (pathToFiringTile == null || pathToFiringTile.Count < 2)
							return WaitIfStillUntargeted(_recordedAction, resultInfo, failureReason);

						pathToFiringTile.Reverse();
						for (int i = 0; i < movementAction.movementSpeed && i + 1 < pathToFiringTile.Count; i++)
							tileIDs.Add(pathToFiringTile[i + 1].coordinates.ID);
					}

					if (tileIDs.Count > 0)
					{
						MoveToTargetAction moveToAction = (TurnManager.Instance.GetAction(movementAction.enumID, m_linkedEntity.ID, null, TurnManager.currentTick) as MoveToTargetAction);
						moveToAction.mode = MoveToTargetAction.MoveActionMode.Coordinate;
						moveToAction.targetTileID = firingTile.coordinates.ID;
						moveToAction.targetTileIDs = tileIDs.ToArray();
						moveToAction.Init(GameAssets.current.game.entityActionsData[movementAction.enumID], null, m_linkedEntity.ID, _recordedAction.action.supposedPositionAtActionStartID, TurnManager.currentTick);
						resultInfo.ReplaceAction(moveToAction, "Gets in position to shoot target");
					}
					else
					{
						resultInfo.ReplaceAction(GetWaitActionFor(_recordedAction), "Already in position to shoot target");
					}

					if (tileIDs.Count == 0 && CanFireFrom(from, committedTarget, true))
					{
						Tile orientationTo = GetResolutionTileOf(GetFirstAvailableAttackAction(), committedTarget);
						int firingOrientation = orientationTo == null || orientationTo == from
							? m_linkedEntity.Displacement.CurrentOrientation
							: GridManager.Instance.GetClosestOrientation(from, orientationTo);

						if (firingOrientation != m_linkedEntity.Displacement.CurrentOrientation)
						{
							resultInfo.ReplaceFreeAction(GetRotationActionFor(_recordedAction, firingOrientation), "Rotate to shoot target");

							if (TryGetEnemiesInWeaponRangeAt(_recordedAction.action, from, firingOrientation
								, out List<Entity> enemiesOnceAimed, out EntityActionEnumID aimedAttackEnumID, out string aimedEquipmentID))
								TryReplaceActionWithAttack(_recordedAction, enemiesOnceAimed, aimedAttackEnumID, aimedEquipmentID
									, "Rotates and shoots target with " + aimedAttackEnumID, ref resultInfo);
						}
					}
				}
			}
		}
		else if (!canMove && IsMovementOrder(_recordedAction))
		{
			resultInfo.ReplaceAction(GetWaitActionFor(_recordedAction), "Unit cannot move", _keepsFacingOrder: true);
		}

		return WaitIfStillUntargeted(_recordedAction, resultInfo, failureReason);
	}

	private static bool IsMovementOrder ( TurnManager.RecordedAction _recordedAction )
	{
		EntityActionData data = _recordedAction.action.Data;
		return _recordedAction.type != EntityActionEnumID.Wait && (data.type == EntityActionData.ActionType.Movement || data.IsRotation
			|| data.codeType == EntityActionData.ActionCodeType.MoveThenAttack);
	}

	private CheckActionResultInfo WaitIfStillUntargeted ( TurnManager.RecordedAction _recordedAction, CheckActionResultInfo _resultInfo, string _failureReason )
	{
		if (_recordedAction.action.Data.DoesResolveItsOwnTarget() && _resultInfo.replacedAction == _recordedAction.action)
			_resultInfo.ReplaceAction(GetWaitActionFor(_recordedAction), _failureReason ?? "No target in reach for " + _recordedAction.type);

		return _resultInfo;
	}

	public void SetBotTactics ( MatchStrategy? _strategy, Entity _focus )
	{
		m_usesBotTactics = true;
		m_teamStrategy = _strategy;
		m_teamFocus = _focus;
		m_orderDestination = null;
	}

	public void SetOrderDestination ( Tile _destination )
	{
		m_orderDestination = _destination;
	}

	private bool TryReplaceActionWithSpecial ( TurnManager.RecordedAction _recordedAction, ref CheckActionResultInfo _resultInfo, out bool _isPrewarmed )
	{
		_isPrewarmed = false;
		EntityActionData currentData = _recordedAction.action.Data;
		if (m_specialActionIDs.Count == 0 || currentData.GetMainActionType() == EntityActionData.MainActionType.Special
			|| currentData.codeType == EntityActionData.ActionCodeType.InvokeItem)
			return false;

		int remainingTokens = GameConfig.current.game.actionTokenPerRound - TurnManager.currentTick;
		int round = TurnManager.Instance.RoundCount;
		List<EntityActionEnumID> candidates = new();
		foreach (EntityActionEnumID actionID in m_specialActionIDs)
		{
			if ((!m_specialUseRound.TryGetValue(actionID, out int usedRound) || usedRound != round)
				&& GameAssets.current.game.entityActionsData[actionID].GetTokenTotalCost(null, m_linkedEntity, null) <= remainingTokens)
				candidates.Add(actionID);
		}

		if (candidates.Count == 0)
			return false;

		DOAllPrewarmCheck(_recordedAction.action, true);
		_isPrewarmed = true;
		AISpecialEvaluator.Context context = new()
		{
			caster = m_linkedEntity,
			casterTile = m_linkedEntity.Displacement.Coordinates.GetTile(),
			visibleEnemies = new HashSet<Entity>(m_entitiesInVisionRange.Where(enemy => !enemy.Equipment.IsDead && !enemy.IsImmortal)),
			strategy = m_teamStrategy,
			focus = m_teamFocus,
			orderDestination = m_orderDestination
		};

		if (context.visibleEnemies.Count == 0)
			return false;

		AEntityAction bestAction = null;
		AISpecialEvaluator.SpecialChoice bestChoice = default;
		foreach (EntityActionEnumID actionID in candidates)
		{
			EntityActionData data = GameAssets.current.game.entityActionsData[actionID];
			AEntityAction action = TurnManager.Instance.GetAction(data, m_linkedEntity.ID, m_linkedEntity.ComponentLinkedToAction[actionID][0], TurnManager.currentTick);
			if (action == null || !Condition.UseConditionPredicate(action, m_linkedEntity, null, data.conditionType))
				continue;

			if (!AISpecialEvaluator.TryGetBestUse(context, action, out AISpecialEvaluator.SpecialChoice choice)
				|| (bestAction != null && choice.score <= bestChoice.score))
				continue;

			bestAction = action;
			bestChoice = choice;
		}

		if (bestAction == null || bestChoice.score < AISpecialEvaluator.c_minScore)
			return false;

		if (bestAction is TurnShieldAction && currentData.codeType != EntityActionData.ActionCodeType.Wait)
			return false;

		bool isAttackPlanned = currentData.GetMainActionType() == EntityActionData.MainActionType.Attack;
		if (bestChoice.score < AISpecialEvaluator.c_overAttackScore && (isAttackPlanned || HasEnemyInWeaponRange(out _, out _, out _)))
			return false;

		DropStaleFacing(_recordedAction, ref _resultInfo);
		bestAction.Init(bestAction.Data, bestAction.linkedEquipmentId, m_linkedEntity.ID, _recordedAction.action.supposedPositionAtActionStartID, TurnManager.currentTick);
		if (bestAction is TurnShieldAction shieldAction)
			shieldAction.targetedOrientation = bestChoice.shieldOrientation;

		if (bestAction is InvokeItemAction itemAction)
			itemAction.PlaceItemOn(bestChoice.targetTile);
		else
			bestAction.SetResolvedTargets(new int[] { bestChoice.targetTile.coordinates.ID }, bestChoice.affectedEnemies.Select(enemy => enemy.ID).ToArray());
		_resultInfo.ReplaceAction(bestAction, "Uses " + bestAction.Data.name);
		m_specialUseRound[bestAction.enumID] = round;
		return true;
	}

	private bool TryEscortInvoker ( TurnManager.RecordedAction _recordedAction, ref CheckActionResultInfo _resultInfo )
	{
		Entity invoker = m_linkedEntity.Invoker;
		if (invoker == null || invoker.Equipment.IsDead || m_linkedEntity.IsAdjacentTo(invoker) || m_linkedEntity.Status.Contains(EntityStatusEnumID.Rooted)
			|| _recordedAction.action.Data.codeType == EntityActionData.ActionCodeType.Escort)
			return false;

		foreach (EntityActionEnumID actionID in m_linkedEntity.KnownedActions)
		{
			if (GameAssets.current.game.entityActionsData[actionID].codeType != EntityActionData.ActionCodeType.Escort
				|| TurnManager.Instance.GetAction(actionID, m_linkedEntity.ID, m_linkedEntity.ComponentLinkedToAction[actionID][0], TurnManager.currentTick) is not EscortAction escort)
				continue;

			escort.escortedID = invoker.ID;
			_resultInfo.ReplaceAction(escort, "Escorts " + invoker.Data.name);
			return true;
		}

		return false;
	}

	private bool TryReplaceActionWithAttack ( TurnManager.RecordedAction _recordedAction, List<Entity> _enemies, EntityActionEnumID _attackEnumID
		, string _equipmentID, string _reason, ref CheckActionResultInfo _resultInfo )
	{
		AttackAction attackAction = (TurnManager.Instance.GetAction(_attackEnumID, m_linkedEntity.ID, _equipmentID, TurnManager.currentTick) as AttackAction);

		if (attackAction == null)
		{
			Debug.LogError("error, action " + _attackEnumID + " isnt an AttackAction code type", gameObject);
			return false;
		}

		m_lastEntitiesTargeted = _enemies;

		Tile from = m_linkedEntity.Displacement.Coordinates.GetTile();
		int maxAmount = attackAction.Data.GetMaxTargetAmount(attackAction, m_linkedEntity, null) * attackAction.actualDuration;
		int[] targetTilesID = new int[maxAmount];
		int[] targetEntitiesID = new int[maxAmount];
		for (int i = 0; i < maxAmount; i++)
		{
			Entity target = m_lastEntitiesTargeted[i % m_lastEntitiesTargeted.Count];
			targetTilesID[i] = GetAoETargetTile(attackAction, from, GetAimTileOf(target)).coordinates.ID;
			targetEntitiesID[i] = target.ID;
		}

		attackAction.linkedEquipmentId = _equipmentID;
		attackAction.targetedEntityIDs = targetEntitiesID;
		attackAction.targetTileIDs = targetTilesID;
		attackAction.Init(GameAssets.current.game.entityActionsData[attackAction.enumID], _equipmentID, m_linkedEntity.ID, _recordedAction.action.supposedPositionAtActionStartID, TurnManager.currentTick);
		_resultInfo.ReplaceAction(attackAction, _reason);
		return true;
	}

	private Tile GetResolutionTileOf ( AEntityAction _action, Entity _entity )
	{
		if (_entity == null)
			return null;

		return _action is AttackAction attackAction
			? attackAction.GetExchangeTileOf(_entity)
			: _entity.Displacement.Coordinates.GetTile();
	}

	private AEntityAction GetFirstAvailableAttackAction ()
	{
		System.Tuple<EntityActionData, string> pair = GetAvailableAttackAction(_ignoreRemainingTokens: true).FirstOrDefault();

		return pair == null ? null : TurnManager.Instance.GetAction(pair.Item1, m_linkedEntity.ID, pair.Item2, TurnManager.currentTick);
	}

	private bool TryGetEnemiesInWeaponRangeAt ( AEntityAction _action, Tile _from, int _orientation, out List<Entity> _enemies
		, out EntityActionEnumID _attackEnumID, out string _equipmentID, bool _isThisTurn = true )
	{
		_enemies = null;
		_attackEnumID = EntityActionEnumID.Unknowned;
		_equipmentID = null;

		if (_from == null)
			return false;

		foreach (System.Tuple<EntityActionData, string> pair in GetAvailableAttackAction())
		{
			AEntityAction relatedAction = _action.enumID == pair.Item1.enumID
				? _action
				: TurnManager.Instance.GetAction(GameAssets.current.game.entityActionsData[pair.Item1.enumID], m_linkedEntity.ID, pair.Item2, _action.timeAtStart);

			HashSet<Tile> tilesInRange = m_linkedEntity.Equipment.GetTilesInWeaponRange(relatedAction, _isThisTurn, _from, _orientation, true).ToHashSet();
			List<Entity> enemiesInCone = new();
			foreach (Entity entity in GetLivingEnemies())
			{
				Tile aimTile = IsDetectedByTeam(entity) ? GetResolutionTileOf(relatedAction, entity)
					: !pair.Item1.NeedsDetectedTarget && TryGetLastKnownTileOf(entity, out Tile lastKnownTile) ? lastKnownTile : null;
				if (aimTile != null && tilesInRange.Contains(aimTile) && !WouldHitAlly(relatedAction, _from, aimTile))
					enemiesInCone.Add(entity);
			}

			if (enemiesInCone.Count == 0)
				continue;

			_enemies = enemiesInCone;
			_attackEnumID = pair.Item1.enumID;
			_equipmentID = pair.Item2;
			return true;
		}

		return false;
	}

	private bool HasPlannedMovement ( AEntityAction _action )
	{
		if (_action.Data.codeType == EntityActionData.ActionCodeType.Wait || _action.Data.IsRotation)
			return false;

		if (_action.Data.type != EntityActionData.ActionType.Movement
			&& _action.Data.codeType != EntityActionData.ActionCodeType.MoveThenAttack)
			return false;

		int destinationID = _action is MoveToTargetAction moveAction && moveAction.targetTileIDs != null && moveAction.targetTileIDs.Length > 0
			? moveAction.targetTileIDs[0]
			: _action.positionAtActionEndID;

		return destinationID >= 0 && destinationID != m_linkedEntity.Displacement.Coordinates.ID;
	}

	private void DropStaleFacing ( TurnManager.RecordedAction _recordedAction, ref CheckActionResultInfo _resultInfo )
	{
		AEntityAction freeAction = _recordedAction.freeAction;
		if (freeAction == null || !EntityActionData.IsRotationAction(freeAction.enumID)
			|| freeAction is RotateEntityAction { isFacingOrder: true })
			return;

		freeAction.CancelAction();

		_recordedAction.freeAction = null;
		_recordedAction.freeActionType = EntityActionEnumID.Wait;
		_resultInfo.replacedFreeAction = null;
	}

	private bool ShouldRepathTowardTarget ( Entity _committedTarget )
	{
		return _committedTarget != null && GridManager.Instance.WasWallDestroyedThisRound;
	}

	private Tile GetActionDestination ( AEntityAction _action )
	{
		if (_action is MoveToTargetAction moveAction && moveAction.finalTargetTileID >= 0
			&& moveAction.finalTargetTileID < GridManager.Instance.Tiles.Length)
			return GridManager.Instance.Tiles[moveAction.finalTargetTileID];

		return m_linkedEntity.Displacement.Coordinates.GetTile();
	}

	public void TryAttachSpecialAbility ( TurnManager.RecordedAction _recordedAction )
	{
		SpecialAbilityState ability = m_linkedEntity.SpecialAbility;
		if (ability == null || ability.Charges < 1 || _recordedAction.HasFreeAction || !_recordedAction.action.Data.CanCarrySpecialAbility(ability.data)
			|| ability.IsActiveAt(TurnManager.Instance.AbsoluteTick(TurnManager.currentTick)) || !IsWorthUsing(ability))
			return;

		_recordedAction.AddActionMod(TurnManager.Instance.GetAction(ability.data, m_linkedEntity.ID, ability.componentID, TurnManager.currentTick));
	}

	public void RefillTargetsAfterBoost ( AEntityAction _action )
	{
		if (m_lastTargetedStructure != null || m_lastEntitiesTargeted.Count == 0 || _action.targetedEntityIDs == null || _action.targetedEntityIDs.Length == 0
			|| !m_lastEntitiesTargeted.Exists(_enemy => _enemy.ID == _action.targetedEntityIDs[0]))
			return;

		int maxAmount = _action.Data.GetMaxTargetAmount(_action, m_linkedEntity, null) * _action.actualDuration;
		if (maxAmount <= _action.targetedEntityIDs.Length)
			return;

		FillActionTargets(_action, m_lastEntitiesTargeted, null, m_linkedEntity.Displacement.Coordinates.GetTile(), -1, out int[] targetTileIDs, out int[] targetedEntityIDs);
		_action.SetResolvedTargets(targetTileIDs, targetedEntityIDs);
		if (_action.IsPerformingAtTick(TurnManager.currentTick))
			_action.ConflictCheckPrewarm();
	}

	private bool IsWorthUsing ( SpecialAbilityState _ability )
	{
		if (!HasEnemyInVisionRange())
			return false;

		return _ability.data.abilityEffect != EntityActionData.SpecialAbilityEffect.Retreat || _ability.IsFull
			|| m_linkedEntity.Equipment.CurrentHealth < m_linkedEntity.Equipment.MaxHealth * c_retreatHealthRatio;
	}

	private RotateEntityAction GetRotationActionFor ( TurnManager.RecordedAction _recordedAction, int _orientation )
	{
		RotateEntityAction rotateAction = TurnManager.Instance.GetAction(EntityActionEnumID.RotateEntity, m_linkedEntity.ID, null, TurnManager.currentTick) as RotateEntityAction;
		rotateAction.targetedOrientationID = new int[1] { _orientation };
		rotateAction.Init(GameAssets.current.game.entityActionsData[EntityActionEnumID.RotateEntity], null, m_linkedEntity.ID
			, _recordedAction.action.supposedPositionAtActionStartID, TurnManager.currentTick);
		return rotateAction;
	}

	private WaitAction GetWaitActionFor ( TurnManager.RecordedAction _recordedAction )
	{
		WaitAction waitAction = TurnManager.Instance.GetAction(EntityActionEnumID.Wait, m_linkedEntity.ID, null, TurnManager.currentTick) as WaitAction;
		waitAction.Init(GameAssets.current.game.entityActionsData[EntityActionEnumID.Wait], null, m_linkedEntity.ID
			, _recordedAction.action.supposedPositionAtActionStartID, TurnManager.currentTick);
		return waitAction;
	}

	public void DOAllPrewarmCheck ( AEntityAction _action, bool _includeAlliesVision = false )
	{
		RefreshEnemiesInVisionRange(_includeAlliesVision);
		WeaponCheck(_action);
	}

	private List<System.Tuple<EntityActionData, string>> GetAvailableAttackAction ( bool _ignoreRemainingTokens = false )
	{
		List<System.Tuple<EntityActionData, string>> actionEquipmentPairs = new();
		foreach (EntityActionEnumID actionEnumID in m_linkedEntity.ComponentLinkedToAction.Keys)
		{
			EntityActionData data = GameAssets.current.game.entityActionsData[actionEnumID];
			if (!_ignoreRemainingTokens && data.GetTokenTotalCost(null, m_linkedEntity, null) > (GameConfig.current.game.actionTokenPerRound - TurnManager.currentTick))
				continue;

			if (data.type == EntityActionData.ActionType.DistanceAttack || data.type == EntityActionData.ActionType.MeleeAttack)
			{
				foreach (string equipmentID in m_linkedEntity.ComponentLinkedToAction[actionEnumID])
				{
					if (MeetsCondition(actionEnumID, LastTargetedEntity))
						actionEquipmentPairs.Add(new(data, equipmentID));
				}
			}
		}

		List<EntityActionEnumID> priorityQueue = AttackPriorityQueue;
		return priorityQueue == null ? actionEquipmentPairs
			: actionEquipmentPairs.OrderBy(pair => GetPriorityIndexIn(priorityQueue, pair.Item1.enumID)).ToList();
	}

	private List<EntityActionEnumID> AttackPriorityQueue => m_actionPriorityQueues.TryGetValue(EntityActionData.MainActionType.Attack, out ActionReplacements queue) ? queue.priorityQueue : null;

	private bool IsBelowInPriority ( EntityActionEnumID _attack, EntityActionData _reference )
	{
		List<EntityActionEnumID> priorityQueue = AttackPriorityQueue;
		return _reference != null && priorityQueue != null && GetPriorityIndexIn(priorityQueue, _attack) > GetPriorityIndexIn(priorityQueue, _reference.enumID);
	}

	private bool DelaysClosingIn ( EntityActionEnumID _attack, EntityActionData _preferredAttack )
	{
		return IsBelowInPriority(_attack, _preferredAttack)
			&& GameAssets.current.game.entityActionsData[_attack].codeType != EntityActionData.ActionCodeType.MoveThenAttack;
	}

	public void OrderAttacksByExpectedDamage ()
	{
		List<EntityActionEnumID> priorityQueue = AttackPriorityQueue;
		if (priorityQueue == null)
			return;

		Dictionary<EntityActionEnumID, float> expectedDamage = priorityQueue.ToDictionary(actionID => actionID, GetExpectedDamagePerToken);
		SetActionPriorityQueue(EntityActionData.MainActionType.Attack, priorityQueue.OrderByDescending(actionID => expectedDamage[actionID]).ToList());
	}

	private float GetExpectedDamagePerToken ( EntityActionEnumID _actionID )
	{
		if (!m_linkedEntity.ComponentLinkedToAction.TryGetValue(_actionID, out List<string> equipmentIDs) || equipmentIDs.Count == 0)
			return 0f;

		EntityActionData data = GameAssets.current.game.entityActionsData[_actionID];
		if (TurnManager.Instance.GetAction(data, m_linkedEntity.ID, equipmentIDs[0], TurnManager.currentTick) is not AttackAction action)
			return 0f;

		float hitChance = data.aoeType == EntityActionData.AOEType.Noone ? m_linkedEntity.Equipment.GetHitChanceWithoutDefense(action) : 1f;
		return data.baseDamage * data.damageFactor * data.GetHitAmount(action, m_linkedEntity, null) * hitChance
			/ Mathf.Max(1, data.GetTokenTotalCost(action, m_linkedEntity, null));
	}

	public EntityActionData GetMovementAction ()
	{
		if (!m_actionPriorityQueues.TryGetValue(EntityActionData.MainActionType.Movement, out ActionReplacements queue))
			return null;

		foreach (EntityActionEnumID actionEnumID in queue.priorityQueue)
		{
			if (MeetsCondition(actionEnumID, LastTargetedEntity))
				return GameAssets.current.game.entityActionsData[actionEnumID];
		}

		return null;
	}

	public EntityActionData GetWalkingAction ( int _remainingTiles = 1, int _remainingTokens = int.MaxValue )
	{
		if (!m_actionPriorityQueues.TryGetValue(EntityActionData.MainActionType.Movement, out ActionReplacements queue))
			return null;

		EntityActionData best = null;
		float bestPace = 0f;
		foreach (EntityActionEnumID actionEnumID in queue.priorityQueue)
		{
			EntityActionData data = GameAssets.current.game.entityActionsData[actionEnumID];
			if (data.codeType != EntityActionData.ActionCodeType.TargetTileMove || !MeetsCondition(actionEnumID, LastTargetedEntity))
				continue;

			int cost = Mathf.Max(1, data.GetTokenTotalCost(null, m_linkedEntity, null));
			float pace = Mathf.Min(data.movementSpeed, _remainingTiles) / (float)cost;
			if (best != null && (cost > _remainingTokens || pace <= bestPace))
				continue;

			best = data;
			bestPace = pace;
		}

		return best;
	}

	private Entity LastTargetedEntity => m_lastEntitiesTargeted.Count > 0 ? m_lastEntitiesTargeted[0] : null;

	private bool MeetsCondition ( EntityActionEnumID _actionID, Entity _target )
	{
		return Condition.UseConditionPredicate(TurnManager.Instance.GetAction(_actionID, m_linkedEntity.ID, m_linkedEntity.ComponentLinkedToAction[_actionID][0], TurnManager.currentTick)
			, m_linkedEntity, _target, GameAssets.current.game.entityActionsData[_actionID].conditionType);
	}

	public EntityActionData GetAttackOrSpecialAction ( int _remainingTokens, Entity _target = null )
	{
		EntityActionData specialAction = GetFirstAvailableActionIn(EntityActionData.MainActionType.Special, _remainingTokens, _target);
		return specialAction != null ? specialAction : GetFirstAvailableActionIn(EntityActionData.MainActionType.Attack, _remainingTokens, _target);
	}

	private EntityActionData GetFirstAvailableActionIn ( EntityActionData.MainActionType _mainType, int _remainingTokens, Entity _target )
	{
		if (!m_actionPriorityQueues.ContainsKey(_mainType))
			return null;

		foreach (EntityActionEnumID actionEnumID in m_actionPriorityQueues[_mainType].priorityQueue)
		{
			EntityActionData data = GameAssets.current.game.entityActionsData[actionEnumID];
			if (data.DoesResolveItsOwnTarget() && data.GetTokenTotalCost(null, m_linkedEntity, _target) <= _remainingTokens && MeetsCondition(actionEnumID, _target))
				return data;
		}

		return null;
	}

	#region Vision

	public List<Entity> RefreshEnemiesInVisionRange ( bool _includeAlliesVision = false )
	{
		m_entitiesInVisionRange.Clear();

		foreach (Entity entity in GetLivingEnemies())
		{
			bool isDetected = _includeAlliesVision
				? IsDetectedByTeam(entity)
				: GridManager.Instance.CanDetect(m_linkedEntity, m_linkedEntity.Displacement.Coordinates.GetTile(), entity, entity.Displacement.Coordinates.GetTile(), out _);
			if (isDetected)
				m_entitiesInVisionRange.Add(entity);
		}

		return m_entitiesInVisionRange;
	}

	private IEnumerable<Entity> GetLivingEnemies ()
	{
		foreach (EntityAnchor anchor in GameManager.Instance.PlayersEntityAnchor)
		{
			foreach (Entity entity in anchor.Entities)
			{
				if (entity != null && !entity.Equipment.IsDead && !entity.IsAlliedTo(m_linkedEntity.OwnerID))
					yield return entity;
			}
		}
	}

	private bool TryGetAimTileOf ( Entity _enemy, bool _needsDetection, out Tile _aimTile )
	{
		_aimTile = null;
		if (IsDetectedByTeam(_enemy))
			_aimTile = _enemy.Displacement.Coordinates.GetTile();
		else if (!_needsDetection)
			TryGetLastKnownTileOf(_enemy, out _aimTile);

		return _aimTile != null;
	}

	private Tile GetAimTileOf ( Entity _enemy )
	{
		return TryGetAimTileOf(_enemy, false, out Tile aimTile) ? aimTile : _enemy.Displacement.Coordinates.GetTile();
	}

	private bool IsDetectedByTeam ( Entity _enemy )
	{
		return GridManager.Instance.IsDetectedBy(m_linkedEntity.OwnerID, _enemy);
	}

	private bool WillDetectFrom ( Tile _from, Entity _target )
	{
		return GridManager.Instance.TryGetDetectionOf(m_linkedEntity.OwnerID, _target, out _, m_linkedEntity)
			|| GridManager.Instance.CanDetect(m_linkedEntity, _from, _target, _target.Displacement.Coordinates.GetTile(), out _);
	}

	private bool HasReached ( Tile _tile )
	{
		return _tile != null && GetRangeTo(_tile) <= 1;
	}

	private bool HasEnemyInVisionRange ()
	{
		foreach (Entity entity in m_entitiesInVisionRange)
		{
			if (!entity.IsAlliedTo(m_linkedEntity.OwnerID))
				return true;
		}
		return false;
	}

	private List<EntityInRangeInfo> WeaponCheck ( AEntityAction _action, bool _isThisTurn = true )
	{
		m_entitiesInActionRangeInfos.Clear();
		Tile from = m_linkedEntity.Displacement.Coordinates.GetTile();

		foreach (System.Tuple<EntityActionData, string> pair in GetAvailableAttackAction())
		{
			AEntityAction relatedAction = _action.enumID == pair.Item1.enumID ? _action : TurnManager.Instance.GetAction(GameAssets.current.game.entityActionsData[pair.Item1.enumID], m_linkedEntity.ID, pair.Item2, _action.timeAtStart);

			HashSet<Tile> tilesInWeaponCone = m_linkedEntity.Equipment.GetTilesInWeaponRange(relatedAction, _isThisTurn, true).ToHashSet();
			foreach (Entity entity in GetLivingEnemies())
			{
				if (TryGetAimTileOf(entity, pair.Item1.NeedsDetectedTarget, out Tile aimTile) && tilesInWeaponCone.Contains(aimTile) && !WouldHitAlly(relatedAction, from, aimTile))
					m_entitiesInActionRangeInfos.Add(new() { tile = aimTile, actionID = pair.Item1.enumID, entity = entity, linkedEquipmentID = pair.Item2, action = relatedAction });
			}
		}

		return m_entitiesInActionRangeInfos;
	}

	private static int GetPriorityIndexIn ( List<EntityActionEnumID> _priorityQueue, EntityActionEnumID _actionID )
	{
		int index = _priorityQueue.IndexOf(_actionID);

		return index < 0 ? int.MaxValue : index;
	}

	private bool HasEnemyInWeaponRange ( out List<Entity> _enemies, out EntityActionEnumID _attackEnumID, out string _equipmentID )
	{
		if (m_entitiesInActionRangeInfos == null || m_entitiesInActionRangeInfos.Count == 0)
		{
			_enemies = null;
			_attackEnumID = EntityActionEnumID.Unknowned;
			_equipmentID = null;
			return false;
		}
		else
		{
			List<EntityActionEnumID> priorityQueue = m_actionPriorityQueues[EntityActionData.MainActionType.Attack].priorityQueue;
			m_entitiesInActionRangeInfos.Sort(( _a, _b ) => GetPriorityIndexIn(priorityQueue, _a.actionID).CompareTo(GetPriorityIndexIn(priorityQueue, _b.actionID)));

			_enemies = new();
			_attackEnumID = m_entitiesInActionRangeInfos[0].actionID;
			_equipmentID = m_entitiesInActionRangeInfos[0].linkedEquipmentID;
			foreach (EntityInRangeInfo info in m_entitiesInActionRangeInfos)
			{
				if (info.actionID == _attackEnumID && string.Equals(info.linkedEquipmentID, _equipmentID))
					_enemies.Add(info.entity);
			}

			SortEnemiesForAttack(_enemies, m_linkedEntity.Displacement.Coordinates.GetTile(), GetStickyTarget(), m_entitiesInActionRangeInfos[0].action);
			return _enemies.Count > 0;
		}
	}

	#endregion

	#region Targeting


	public Tile GetClosestFreeNeighborOf ( Tile _tile, bool _isThisTurn = true )
	{
		Tile from = m_linkedEntity.Displacement.Coordinates.GetTile();
		Tile closest = null;

		for (int i = 0; i < 6; i++)
		{
			Tile neighbor = _tile.GetNeighbor((HexDirection)i);
			if (neighbor == null || neighbor.Distance == int.MaxValue || neighbor.IsObstacle(_isThisTurn))
				continue;

			if (neighbor != from && neighbor.GetEntity(_isThisTurn) != null)
				continue;

			if (closest == null || neighbor.Distance < closest.Distance)
				closest = neighbor;
		}

		return closest;
	}

	private bool IsUsableFiringTile ( Tile _tile, Entity _target, bool _isThisTurn, EntityActionData _attack = null )
	{
		if (_tile == null || _tile.IsObstacle(_isThisTurn))
			return false;

		Entity occupant = _tile.GetEntity(_isThisTurn);
		if (occupant != null && occupant != m_linkedEntity)
			return false;

		return CanFireFrom(_tile, _target, _isThisTurn, _attack);
	}

	private Tile GetStickyFiringTile ( AEntityAction _currentAction, Entity _target, bool _isThisTurn = true )
	{
		Tile from = m_linkedEntity.Displacement.Coordinates.GetTile();

		if (!TryGetPreferredFiringTile(_target, _isThisTurn, out Tile preferredTile, out EntityActionData attack))
		{
			m_committedDestinationID = -1;
			return null;
		}

		if (preferredTile == from)
		{
			m_committedDestinationID = from.coordinates.ID;
			return from;
		}

		if (m_committedDestinationID >= 0 && m_committedDestinationID < GridManager.Instance.Tiles.Length)
		{
			Tile committed = GridManager.Instance.Tiles[m_committedDestinationID];
			if (IsUsableFiringTile(committed, _target, _isThisTurn, attack)
				&& (committed == from || GridManager.Instance.GetPath(from, committed, _isThisTurn, _movingEntity: m_linkedEntity, _canTraverseAllies: true) != null))
				return committed;
		}

		Tile firingTile = GetCommittedFiringTile(_currentAction, _target, _isThisTurn, attack) ?? preferredTile;
		m_committedDestinationID = firingTile.coordinates.ID;
		return firingTile;
	}

	private Tile GetCommittedFiringTile ( AEntityAction _currentAction, Entity _target, bool _isThisTurn = true, EntityActionData _attack = null )
	{
		if (_currentAction is not MoveToTargetAction currentMove || currentMove.finalTargetTileID == -1)
			return null;

		Tile committed = GridManager.Instance.Tiles[currentMove.finalTargetTileID];
		if (committed == null || committed.IsObstacle(_isThisTurn))
			return null;

		Entity occupant = committed.GetEntity(_isThisTurn);
		if (occupant != null && occupant != m_linkedEntity)
			return null;

		return CanFireFrom(committed, _target, _isThisTurn, _attack) ? committed : null;
	}

	public bool CanFireFrom ( Tile _from, Entity _target, bool _isThisTurn = true, EntityActionData _attack = null )
	{
		return _target != null && CanFireAtTileFrom(_from, _target.Displacement.Coordinates.GetTile(), _isThisTurn, _attack, _target);
	}

	public bool CanFireAtTileFrom ( Tile _from, Tile _targetTile, bool _isThisTurn = true, EntityActionData _attack = null, Entity _target = null )
	{
		if (_from == null || _targetTile == null)
			return false;

		int orientation = GridManager.Instance.GetClosestOrientation(_from, _targetTile);
		bool? willDetect = null;
		foreach (System.Tuple<EntityActionData, string> pair in GetAvailableAttackAction(_ignoreRemainingTokens: true))
		{
			if (_attack != null && pair.Item1 != _attack)
				continue;

			if (_target != null && pair.Item1.NeedsDetectedTarget && !(willDetect ??= WillDetectFrom(_from, _target)))
				continue;

			AEntityAction attackAction = TurnManager.Instance.GetAction(pair.Item1, m_linkedEntity.ID, pair.Item2, TurnManager.currentTick);
			if (m_linkedEntity.Equipment.IsTileInWeaponRange(attackAction, _isThisTurn, _from, orientation, _targetTile, true))
				return true;
		}

		return false;
	}

	public Tile GetClosestFiringTile ( Entity _target, bool _isThisTurn = true )
	{
		return _target == null ? null : GetClosestFiringTileAt(_target.Displacement.Coordinates.GetTile(), _isThisTurn, _target);
	}

	public Tile GetClosestFiringTileAt ( Tile _targetTile, bool _isThisTurn = true, Entity _targetEntity = null )
	{
		return GetBestFiringTileAt(_targetTile, _targetEntity, ClosestFiringCost(_targetTile), _isThisTurn);
	}

	private System.Func<Tile, int, int> ClosestFiringCost ( Tile _targetTile )
	{
		return ( candidate, walkDistance ) => walkDistance * 1000 + GetRangeBetween(candidate, _targetTile) - GetGuardTileBonus(candidate);
	}

	public int GetSupportFollowDistance ( int _defaultDistance )
	{
		int reach = 0;
		foreach (EntityActionEnumID actionID in m_specialActionIDs)
		{
			EntityActionData data = GameAssets.current.game.entityActionsData[actionID];
			if (data.targetsAllies)
				reach = Mathf.Max(reach, data.maxDistance);
		}

		return reach > 0 ? Mathf.Min(reach, _defaultDistance) : _defaultDistance;
	}

	public int GetGuardTileBonus ( Tile _tile )
	{
		if (!m_canGuardAllies || _tile == null)
			return 0;

		foreach (Entity entity in GridManager.Instance.GetEntitiesInRange(_tile, 1))
		{
			if (entity != m_linkedEntity && !entity.IsInvocation && !entity.Equipment.IsDead && entity.IsAlliedTo(m_linkedEntity.OwnerID))
				return c_guardTileBonus;
		}

		return 0;
	}

	public Tile GetClosestApproachTile ( Tile _targetTile )
	{
		if (TryGetBestFiringTileAt(_targetTile, null, ( candidate, walkDistance ) => GetRangeBetween(candidate, _targetTile) * 1000 + walkDistance, true, out Tile tile, out _))
			return tile;

		return GetClosestFreeNeighborOf(_targetTile, true);
	}

	private bool TryGetPreferredFiringTile ( Entity _target, bool _isThisTurn, out Tile _tile, out EntityActionData _attack )
	{
		Tile targetTile = _target == null ? null : _target.Displacement.Coordinates.GetTile();
		return TryGetBestFiringTileAt(targetTile, _target, ClosestFiringCost(targetTile), _isThisTurn, out _tile, out _attack);
	}

	public Tile GetBestFiringTile ( Entity _target, System.Func<Tile, int, int> _costOf, bool _isThisTurn = true )
	{
		return _target == null ? null : GetBestFiringTileAt(_target.Displacement.Coordinates.GetTile(), _target, _costOf, _isThisTurn);
	}

	public void SetSabotageTarget ( Tile _point )
	{
		CommitTo(null);
		TargetEntity(null);
		m_lastTargetedStructure = _point;
	}

	private Tile GetBestFiringTileAt ( Tile _targetTile, Entity _target, System.Func<Tile, int, int> _costOf, bool _isThisTurn )
	{
		return TryGetBestFiringTileAt(_targetTile, _target, _costOf, _isThisTurn, out Tile tile, out _) ? tile : null;
	}

	private bool TryGetBestFiringTileAt ( Tile _targetTile, Entity _target, System.Func<Tile, int, int> _costOf, bool _isThisTurn, out Tile _tile, out EntityActionData _attack )
	{
		_tile = null;
		_attack = null;
		if (_targetTile == null)
			return false;

		Tile from = m_linkedEntity.Displacement.Coordinates.GetTile();
		GridManager.Instance.BFS(from, -1, null, _isThisTurn);
		bool isDetectedByAllies = _target != null && GridManager.Instance.TryGetDetectionOf(m_linkedEntity.OwnerID, _target, out _, m_linkedEntity);

		foreach (System.Tuple<EntityActionData, string> pair in GetAvailableAttackAction(_ignoreRemainingTokens: true))
		{
			bool needsOwnDetection = _target != null && pair.Item1.NeedsDetectedTarget && !isDetectedByAllies;
			int bestCost = int.MaxValue;
			AEntityAction rangeAction = TurnManager.Instance.GetAction(pair.Item1, m_linkedEntity.ID, pair.Item2, TurnManager.currentTick);
			int maxRange = pair.Item1.GetMaxRange(rangeAction, m_linkedEntity, _target);
			IEnumerable<Tile> candidates = m_linkedEntity.Equipment.CanCurveShot(rangeAction)
				? GridManager.Instance.GetTilesInCurvedShotReach(_targetTile, pair.Item1.minDistance, maxRange)
				: GridManager.Instance.GetTilesInVisionRange(_targetTile, pair.Item1.minDistance, maxRange, pair.Item1.FiresOverWalls, _isThisTurn, true);

			foreach (Tile candidate in candidates)
			{
				if (candidate.Distance == int.MaxValue || candidate.IsObstacle(_isThisTurn))
					continue;

				if (candidate != from && candidate.GetEntity(_isThisTurn) != null)
					continue;

				int cost = _costOf(candidate, candidate.Distance);
				if (cost >= bestCost || !CanFireAtTileFrom(candidate, _targetTile, _isThisTurn, pair.Item1)
					|| (needsOwnDetection && !GridManager.Instance.CanDetect(m_linkedEntity, candidate, _target, _targetTile, out _)))
					continue;

				_tile = candidate;
				bestCost = cost;
			}

			if (_tile != null)
			{
				_attack = pair.Item1;
				return true;
			}
		}

		return false;
	}

	public void SetLeash ( Tile _center, int _radius )
	{
		m_leashCenter = _radius < 0 ? null : _center;
		m_leashRadius = m_leashCenter == null ? -1 : _radius;
	}

	private bool IsWithinLeash ( Tile _tile )
	{
		return !HasLeash || (_tile != null && GetRangeBetween(_tile, m_leashCenter) <= m_leashRadius);
	}

	private Tile GetClosestFiringTileWithinLeash ( Entity _target )
	{
		Tile from = m_linkedEntity.Displacement.Coordinates.GetTile();
		Tile closestTile = null;
		int closestRange = int.MaxValue;

		foreach (Tile tile in GridManager.Instance.GetTilesInVisionRange(m_leashCenter, 0, m_leashRadius, true, true, false))
		{
			int range = GetRangeBetween(from, tile);
			if (range >= closestRange || !IsUsableFiringTile(tile, _target, true))
				continue;

			closestTile = tile;
			closestRange = range;
		}

		m_committedDestinationID = closestTile == null ? -1 : closestTile.coordinates.ID;
		return closestTile;
	}

	public bool TryGetMainWeaponRange ( out int _minRange, out int _maxRange )
	{
		AEntityAction attackAction = GetFirstAvailableAttackAction();
		_minRange = attackAction == null ? 0 : attackAction.Data.minDistance;
		_maxRange = attackAction == null ? 0 : attackAction.Data.GetMaxRange(attackAction, m_linkedEntity, null);
		return attackAction != null;
	}

	public Entity GetClosestEnemyInVisionRange ( bool _isThisTurn = true )
	{
		return GetClosestEnemyInVisionRangeFrom(m_linkedEntity.Displacement.Coordinates.GetTile(), _isThisTurn);
	}

	public Entity GetClosestEnemyInVisionRangeFrom ( Tile _from, bool _isThisTurn = true )
	{
		if (_from == null)
			return null;

		GridManager.Instance.BFS(_from, -1, null, _isThisTurn);

		Entity closestEntity = null;
		foreach (Entity entity in m_entitiesInVisionRange)
		{
			if (entity.IsAlliedTo(m_linkedEntity.OwnerID) || entity.IsImmortal)
				continue;

			if (closestEntity == null || entity.Displacement.Coordinates.GetTile().Distance < closestEntity.Displacement.Coordinates.GetTile().Distance)
			{
				closestEntity = entity;
			}
		}

		return closestEntity;
	}

	public Tile GetReachableDestinationFor ( Tile _tile, bool _isThisTurn = true )
	{
		Tile from = m_linkedEntity.Displacement.Coordinates.GetTile();
		if (_tile == null || _tile == from)
			return null;

		Entity occupant = _tile.GetEntity(_isThisTurn);
		if (!_tile.IsObstacle(_isThisTurn) && (occupant == null || occupant == m_linkedEntity))
			return _tile;

		GridManager.Instance.BFS(from, -1, null, _isThisTurn);
		Tile neighbor = GetClosestFreeNeighborOf(_tile, _isThisTurn);
		return neighbor == from ? null : neighbor;
	}

	public bool TryGetLastKnownTileOf ( Entity _entity, out Tile _tile )
	{
		_tile = null;

		if (_entity == null || !GridManager.Instance.EntitiesVisions.TryGetValue(m_linkedEntity.OwnerID, out GridManager.PlayerVisionRangeInfo visionInfo))
			return false;

		return visionInfo.lastKnownEnemyPositions.TryGetValue(_entity, out _tile) && _tile != null;
	}

	private bool TryMoveTowardTile ( TurnManager.RecordedAction _recordedAction, EntityActionData _movementActionData, Tile _destination
		, string _reasonTxt, ref CheckActionResultInfo _resultInfo, bool _isThisTurn = true )
	{
		if (_movementActionData == null || _destination == null)
			return false;

		Tile from = m_linkedEntity.Displacement.Coordinates.GetTile();
		_destination = GetReachableDestinationFor(_destination, _isThisTurn);
		if (_destination == null)
			return false;

		List<Tile> path = GridManager.Instance.GetPath(from, _destination, _isThisTurn, _movingEntity: m_linkedEntity, _canTraverseAllies: true);
		if (path == null || path.Count < 2)
			return false;

		path.Reverse();
		List<int> tileIDs = new();
		for (int i = 0; i < _movementActionData.movementSpeed && i + 1 < path.Count; i++)
			tileIDs.Add(path[i + 1].coordinates.ID);

		if (tileIDs.Count == 0)
			return false;

		MoveToTargetAction moveToAction = TurnManager.Instance.GetAction(_movementActionData.enumID, m_linkedEntity.ID, null, TurnManager.currentTick) as MoveToTargetAction;
		if (moveToAction == null)
			return false;

		moveToAction.mode = MoveToTargetAction.MoveActionMode.Coordinate;
		moveToAction.targetTileID = _destination.coordinates.ID;
		moveToAction.targetTileIDs = tileIDs.ToArray();
		moveToAction.Init(GameAssets.current.game.entityActionsData[_movementActionData.enumID], null, m_linkedEntity.ID
			, _recordedAction.action.supposedPositionAtActionStartID, TurnManager.currentTick);
		_resultInfo.ReplaceAction(moveToAction, _reasonTxt);

		return true;
	}

	private bool TryFlee ( TurnManager.RecordedAction _recordedAction, ref CheckActionResultInfo _resultInfo )
	{
		RefreshEnemiesInVisionRange(true);
		if (!HasEnemyInVisionRange())
			return false;

		EntityActionData movementAction = GetWalkingAction();
		if (movementAction == null || m_linkedEntity.Status.Contains(EntityStatusEnumID.Rooted))
			return false;

		DropStaleFacing(_recordedAction, ref _resultInfo);

		Tile fleeTile = GetFleeTile(movementAction.movementSpeed, GetActionDestination(_recordedAction.action));
		if (fleeTile != null && TryMoveTowardTile(_recordedAction, movementAction, fleeTile, "Flees from enemies", ref _resultInfo))
			return true;

		_resultInfo.ReplaceAction(GetWaitActionFor(_recordedAction), "Cannot flee further, holds position");
		return true;
	}

	private Tile GetFleeTile ( int _movementSpeed, Tile _destination )
	{
		Tile from = m_linkedEntity.Displacement.Coordinates.GetTile();
		int currentThreatRange = GetRangeToClosestVisibleEnemy(from);

		Tile bestTile = null;
		int bestDestinationRange = int.MaxValue;
		int bestThreatRange = -1;
		int bestSteps = int.MaxValue;

		int[] stepsPerTile = GridManager.Instance.GetWalkDistances(from, m_linkedEntity.OwnerID, _movementSpeed);
		foreach (Tile tile in GridManager.Instance.Tiles)
		{
			int steps = tile == null ? -1 : stepsPerTile[tile.coordinates.ID];
			if (steps <= 0)
				continue;

			Entity occupant = tile.GetEntity(true);
			if (occupant != null && occupant != m_linkedEntity)
				continue;

			int threatRange = GetRangeToClosestVisibleEnemy(tile);
			if (threatRange <= currentThreatRange)
				continue;

			int destinationRange = GetRangeBetween(tile, _destination);
			if (destinationRange > bestDestinationRange)
				continue;

			if (destinationRange == bestDestinationRange
				&& (threatRange < bestThreatRange || (threatRange == bestThreatRange && steps >= bestSteps)))
				continue;

			bestTile = tile;
			bestDestinationRange = destinationRange;
			bestThreatRange = threatRange;
			bestSteps = steps;
		}

		return bestTile;
	}

	private int GetRangeToClosestVisibleEnemy ( Tile _tile )
	{
		int closestRange = int.MaxValue;
		foreach (Entity enemy in m_entitiesInVisionRange)
		{
			if (enemy.Equipment.IsDead)
				continue;

			closestRange = Mathf.Min(closestRange, GetRangeBetween(_tile, enemy.Displacement.Coordinates.GetTile()));
		}

		return closestRange;
	}

	public void FaceClosestVisibleEnemy ()
	{
		if (m_linkedEntity.Equipment.IsDead || m_linkedEntity.Status.Contains(EntityStatusEnumID.Stun))
			return;

		Tile from = m_linkedEntity.Displacement.Coordinates.GetTile();
		int currentOrientation = m_linkedEntity.Displacement.CurrentOrientation;
		Entity closestEnemy = null;
		int closestRange = int.MaxValue;
		int smallestTurn = int.MaxValue;
		int bestOrientation = currentOrientation;

		foreach (Entity enemy in GetLivingEnemies())
		{
			Tile enemyTile = enemy.Displacement.Coordinates.GetTile();
			if (enemy.IsImmortal || enemyTile == null || enemyTile == from || !IsDetectedByTeam(enemy))
				continue;

			int range = GetRangeBetween(from, enemyTile);
			int orientation = GridManager.Instance.GetClosestOrientation(from, enemyTile);
			int turn = GetTurnStepsBetween(currentOrientation, orientation);
			if (closestEnemy != null && (range > closestRange
				|| (range == closestRange && (turn > smallestTurn || (turn == smallestTurn && enemy.ID > closestEnemy.ID)))))
				continue;

			closestEnemy = enemy;
			closestRange = range;
			smallestTurn = turn;
			bestOrientation = orientation;
		}

		if (closestEnemy != null)
			m_linkedEntity.Displacement.Rotate(bestOrientation, GameConfig.current.game.entityRotationDuration);
	}

	private static int GetTurnStepsBetween ( int _fromOrientation, int _toOrientation )
	{
		int steps = Mathf.Abs(_toOrientation - _fromOrientation) % 6;
		return Mathf.Min(steps, 6 - steps);
	}

	public void TargetEntity ( Entity _targetedEntity )
	{
		m_lastEntitiesTargeted = _targetedEntity == null ? new() : new() { _targetedEntity };
	}

	public Entity GetCommittedTarget ()
	{
		if (m_committedTarget != null && m_committedTarget.Equipment.IsDead)
			m_committedTarget = null;

		return m_committedTarget;
	}

	public Entity CommitTo ( Entity _target )
	{
		if (m_committedTarget != _target)
			m_committedDestinationID = -1;

		m_committedTarget = _target;
		if (_target != null)
		{
			m_hasEngagedTarget = true;
			TargetEntity(_target);
		}

		return m_committedTarget;
	}

	public bool IsInVisionRange ( Entity _entity )
	{
		return _entity != null && m_entitiesInVisionRange.Contains(_entity);
	}

	public bool CanEngageATarget ()
	{
		return m_linkedEntity.Equipment.Weapons.Count > 0;
	}

	private void OnTakeDamage ( EntityEquipmentPlugin.TakeDamageCallback _damageInfo )
	{
		int previousHealth = m_lastKnownHealth;
		m_lastKnownHealth = m_linkedEntity.Equipment.CurrentHealth;

		Entity attacker = _damageInfo.entityAttacker;
		if (attacker == null || attacker == m_linkedEntity || attacker.Equipment.IsDead || attacker.IsImmortal
			|| attacker.IsAlliedTo(m_linkedEntity.OwnerID) || m_linkedEntity.Equipment.IsDead)
			return;

		if (m_lastKnownHealth >= previousHealth)
			return;

		Entity currentTarget = GetCommittedTarget();
		int currentTargetRange = currentTarget != null && TryGetLastKnownTileOf(currentTarget, out Tile currentTargetTile)
			? GetRangeTo(currentTargetTile)
			: int.MaxValue;

		if (GetRangeTo(attacker.Displacement.Coordinates.GetTile()) >= currentTargetRange)
			return;

		if (m_linkedEntity.IsAlliedTo(GameManager.Instance.PlayerID))
			LogConsole.AddLog(m_linkedEntity.Data.name + " switches to " + attacker.Data.name + ", hit by a closer enemy", LogConsole.LogEventType.AICheck);

		GridManager.Instance.SetLastKnownPositionOf(m_linkedEntity.OwnerID, attacker, attacker.Displacement.Coordinates.GetTile());
		CommitTo(attacker);
	}

	private int GetRangeTo ( Tile _tile )
	{
		return _tile == null ? int.MaxValue : GetRangeBetween(m_linkedEntity.Displacement.Coordinates.GetTile(), _tile);
	}

	private bool TryResolveEntityTarget ( TurnManager.RecordedAction _recordedAction, ref CheckActionResultInfo _resultInfo, out string _failureReason )
	{
		if ((_recordedAction.freeAction is SpecialAbilityAction && TryResolveEntityTarget(_recordedAction, true, ref _resultInfo, out _failureReason))
			|| TryResolveEntityTarget(_recordedAction, false, ref _resultInfo, out _failureReason))
			return true;

		AEntityAction action = _recordedAction.action;
		if (_failureReason == null && action.Data.NeedsDetectedTarget && HasHiddenEnemyInReach(action))
		{
			_failureReason = string.Format(LocalizationManager.Instance.Get(LocalizationKey.log_target_not_detected), m_linkedEntity.Data.name, action.Data.GetLocalizedName());
			LogConsole.AddLog(m_linkedEntity.Data.name + " has no detected target for " + action.enumID, LogConsole.LogEventType.DebugSys);
		}

		return false;
	}

	private bool HasHiddenEnemyInReach ( AEntityAction _action )
	{
		foreach ((IEnumerable<Tile> tiles, int orientation) reach in GetReachSets(_action, m_linkedEntity.Displacement.Coordinates.GetTile(), false))
		{
			foreach (Tile tile in reach.tiles)
			{
				Entity entity = tile.GetCurrentEntity();
				if (entity != null && entity != m_linkedEntity && !entity.Equipment.IsDead
					&& !entity.IsAlliedTo(m_linkedEntity.OwnerID) && !IsDetectedByTeam(entity))
					return true;
			}
		}

		return false;
	}

	public bool IsTrailCold ( Entity _target )
	{
		return !IsDetectedByTeam(_target) && (!TryGetLastKnownTileOf(_target, out Tile lastKnownTile) || HasReached(lastKnownTile));
	}

	private bool TryResolveEntityTarget ( TurnManager.RecordedAction _recordedAction, bool _keepsFacing, ref CheckActionResultInfo _resultInfo, out string _failureReason )
	{
		_failureReason = null;
		AEntityAction action = _recordedAction.action;
		Tile from = m_linkedEntity.Displacement.Coordinates.GetTile();
		bool isStrict = _recordedAction.entityState != Entity.EntityState.Patroling;

		List<Entity> targets;
		Tile structureTarget = null;
		int orientation;
		int slotCount = -1;
		Entity lostTarget = null;

		if (action.HasDesignatedItem && TryGetDesignatedItemInReach(action, from, _keepsFacing, out structureTarget, out orientation))
			targets = new();
		else if (action.HasDesignatedEntities && TryGetDesignatedTargetsInReach(action, from, isStrict, _keepsFacing, out targets, out orientation, out lostTarget))
			slotCount = targets.Count;
		else if (action.HasDesignatedTargets && isStrict)
		{
			_failureReason = string.Format(LocalizationManager.Instance.Get(LocalizationKey.log_designated_target_lost)
				, m_linkedEntity.Data.name, action.Data.GetLocalizedName(), GetDesignatedTargetName(action, lostTarget));
			return false;
		}
		else if (!TryGetTargetsInReach(action, from, out targets, out structureTarget, out orientation, _keepsFacing))
			return false;
		else if (action.HasDesignatedEntities)
			lostTarget = GameManager.Instance.GetEntityFromID(action.designatedEntityIDs[0]);

		m_lastEntitiesTargeted = targets;
		m_lastTargetedStructure = structureTarget;

		AEntityAction targetedAction = TurnManager.Instance.GetAction(action.enumID, m_linkedEntity.ID, action.linkedEquipmentId, TurnManager.currentTick);
		if (targetedAction == null)
			return false;

		targetedAction.Init(action.Data, action.linkedEquipmentId, m_linkedEntity.ID, action.supposedPositionAtActionStartID, TurnManager.currentTick);
		FillActionTargets(targetedAction, targets, structureTarget, from, slotCount, out int[] targetTileIDs, out int[] targetedEntityIDs);
		targetedAction.SetResolvedTargets(targetTileIDs, targetedEntityIDs);
		string reason = lostTarget != null && structureTarget == null
			? string.Format(LocalizationManager.Instance.Get(LocalizationKey.log_designated_target_fallback)
				, m_linkedEntity.Data.name, action.Data.GetLocalizedName(), lostTarget.Data.name, targets[0].Data.name)
			: action.enumID + " targets " + (structureTarget != null ? "a structure" : targets[0].Data.name);
		_resultInfo.ReplaceAction(targetedAction, reason);

		if (orientation != m_linkedEntity.Displacement.CurrentOrientation)
		{
			EntityActionEnumID rotateEnumID = EntityActionEnumID.RotateToEntity;
			if (!GameAssets.current.game.entityActionsData.ContainsKey(rotateEnumID))
			{
				Debug.LogError("No action data registered for " + rotateEnumID + ", press ReloadActions on GameAssets. Falling back to " + EntityActionEnumID.RotateEntity, gameObject);
				rotateEnumID = EntityActionEnumID.RotateEntity;
			}

			RotateEntityAction rotateAction = TurnManager.Instance.GetAction(rotateEnumID, m_linkedEntity.ID, null, TurnManager.currentTick) as RotateEntityAction;
			rotateAction.Init(GameAssets.current.game.entityActionsData[rotateEnumID], null, m_linkedEntity.ID
				, action.supposedPositionAtActionStartID, TurnManager.currentTick);

			rotateAction.targetedOrientationID = new int[1] { orientation };
			rotateAction.SetResolvedTargets(targetTileIDs, targetedEntityIDs);
			_resultInfo.ReplaceFreeAction(rotateAction, "Rotates toward target");
		}

		return true;
	}

	private bool TryGetTargetsInReach ( AEntityAction _action, Tile _from, out List<Entity> _targets, out Tile _structure, out int _orientation, bool _keepsFacing = false )
	{
		_targets = new();
		_structure = null;
		_orientation = m_linkedEntity.Displacement.CurrentOrientation;

		Entity stickyTarget = GetStickyTarget();

		if (_action.Data.GetMainActionType() != EntityActionData.MainActionType.Attack)
		{
			_targets = GetEnemiesOn(GridManager.Instance.GetTilesInVisionRange(_from, _action.Data.minDistance
				, _action.Data.GetMaxRange(_action, m_linkedEntity, null), _action.Data.FiresOverWalls, true, true), _from, stickyTarget, _action.Data.NeedsDetectedTarget, _action);
			return _targets.Count > 0;
		}

		Tile stickyStructure = stickyTarget == null && m_lastEntitiesTargeted.Count == 0 ? m_lastTargetedStructure : null;
		int bestRange = int.MaxValue;
		int bestPriority = int.MinValue;

		for (int i = 0; i < OrientationCount(_keepsFacing); i++)
		{
			int orientation = (m_linkedEntity.Displacement.CurrentOrientation + i) % 6;
			List<Tile> cone = m_linkedEntity.Equipment.GetTilesInWeaponRange(_action, true, _from, orientation, true);
			List<Entity> targetsInCone = GetEnemiesOn(cone, _from, stickyTarget, _action.Data.NeedsDetectedTarget, _action);
			Tile structureInCone = GetEnemyStructureOn(cone, _from, stickyStructure);
			if (targetsInCone.Count == 0 && structureInCone == null)
				continue;

			bool isEntitySticky = targetsInCone.Count > 0 && stickyTarget != null && targetsInCone[0] == stickyTarget;
			bool isStructureSticky = structureInCone != null && structureInCone == stickyStructure;
			int entityRange = targetsInCone.Count > 0 ? GetRangeBetween(_from, GetAimTileOf(targetsInCone[0])) : int.MaxValue;
			int structureRange = structureInCone != null ? GetRangeBetween(_from, structureInCone) : int.MaxValue;

			bool isEntityRemembered = targetsInCone.Count > 0 && !IsDetectedByTeam(targetsInCone[0]);
			bool targetsStructure = targetsInCone.Count == 0
				|| (structureInCone != null && (isEntityRemembered || (!isEntitySticky && (isStructureSticky || structureRange < entityRange))));

			int priority = targetsStructure ? (isStructureSticky ? 1 : 0) : isEntityRemembered ? -1 : (isEntitySticky ? 2 : 0);
			int range = targetsStructure ? structureRange : entityRange;

			if (priority < bestPriority || (priority == bestPriority && range >= bestRange))
				continue;

			_targets = targetsStructure ? new() : targetsInCone;
			_structure = targetsStructure ? structureInCone : null;
			_orientation = orientation;
			bestRange = range;
			bestPriority = priority;
		}

		return _targets.Count > 0 || _structure != null;
	}

	private bool TryGetDesignatedTargetsInReach ( AEntityAction _action, Tile _from, bool _isStrict, bool _keepsFacing, out List<Entity> _targets, out int _orientation, out Entity _lostTarget )
	{
		_targets = new();
		_orientation = m_linkedEntity.Displacement.CurrentOrientation;
		_lostTarget = null;

		List<Entity> designated = _action.designatedEntityIDs.Select(GameManager.Instance.GetEntityFromID).Where(entity => entity != null).ToList();
		int maxTargets = Mathf.Max(1, _action.Data.GetMaxTargetAmount(_action, m_linkedEntity, null));
		int reservedSlots = Mathf.Min(maxTargets, _action.designatedEntityIDs.Length);
		Entity stickyTarget = GetStickyTarget();
		int bestDesignatedCount = 0;
		int bestRange = int.MaxValue;

		foreach ((IEnumerable<Tile> tiles, int orientation) in GetReachSets(_action, _from, _keepsFacing))
		{
			List<Entity> enemies = GetEnemiesOn(tiles, _from, stickyTarget, _action.Data.NeedsDetectedTarget);
			List<Entity> designatedInReach = designated.Where(enemies.Contains).ToList();
			int autoSlots = Mathf.Max(0, maxTargets - (_isStrict ? reservedSlots : designatedInReach.Count));
			List<Entity> candidates = designatedInReach.Concat(enemies.Where(enemy => !designated.Contains(enemy)).Take(autoSlots)).ToList();
			if (candidates.Count == 0)
				continue;

			int range = GetRangeBetween(_from, GetAimTileOf(candidates[0]));
			bool isBetter = designatedInReach.Count > bestDesignatedCount
				|| (designatedInReach.Count == bestDesignatedCount
					&& (candidates.Count > _targets.Count || (candidates.Count == _targets.Count && range < bestRange)));
			if (!isBetter)
				continue;

			_targets = candidates;
			_orientation = orientation;
			bestDesignatedCount = designatedInReach.Count;
			bestRange = range;
		}

		if (!_isStrict && bestDesignatedCount == 0)
		{
			_targets = new();
			return false;
		}

		List<Entity> chosenTargets = _targets;
		_lostTarget = designated.FirstOrDefault(entity => !chosenTargets.Contains(entity));
		return chosenTargets.Count > 0;
	}

	private static int OrientationCount ( bool _keepsFacing )
	{
		return _keepsFacing ? 1 : 6;
	}

	private IEnumerable<(IEnumerable<Tile> tiles, int orientation)> GetReachSets ( AEntityAction _action, Tile _from, bool _keepsFacing )
	{
		int currentOrientation = m_linkedEntity.Displacement.CurrentOrientation;
		if (_action.Data.GetMainActionType() != EntityActionData.MainActionType.Attack)
		{
			yield return (GridManager.Instance.GetTilesInVisionRange(_from, _action.Data.minDistance
				, _action.Data.GetMaxRange(_action, m_linkedEntity, null), _action.Data.FiresOverWalls, true, true), currentOrientation);
			yield break;
		}

		for (int i = 0; i < OrientationCount(_keepsFacing); i++)
		{
			int orientation = (currentOrientation + i) % 6;
			yield return (m_linkedEntity.Equipment.GetTilesInWeaponRange(_action, true, _from, orientation, true), orientation);
		}
	}

	private bool TryGetDesignatedItemInReach ( AEntityAction _action, Tile _from, bool _keepsFacing, out Tile _itemTile, out int _orientation )
	{
		_itemTile = null;
		_orientation = m_linkedEntity.Displacement.CurrentOrientation;
		Item item = _action.DesignatedItem;
		if (item == null || !item.IsTargetableBy(m_linkedEntity.OwnerID, true))
			return false;

		foreach ((IEnumerable<Tile> tiles, int orientation) in GetReachSets(_action, _from, _keepsFacing))
		{
			if (!tiles.Contains(item.CurrentPosition))
				continue;

			_itemTile = item.CurrentPosition;
			_orientation = orientation;
			return true;
		}

		return false;
	}

	private static string GetDesignatedTargetName ( AEntityAction _action, Entity _lostTarget )
	{
		if (_lostTarget != null)
			return _lostTarget.Data.name;

		List<string> names = _action.GetDesignatedTargetNames();
		return names.Count > 0 ? names[0] : "?";
	}

	private Tile GetEnemyStructureOn ( IEnumerable<Tile> _tiles, Tile _from, Tile _stickyStructure )
	{
		Tile closest = null;
		int closestRange = int.MaxValue;
		foreach (Tile tile in _tiles)
		{
			if (!IsEnemyStructure(tile))
				continue;

			if (tile == _stickyStructure)
				return tile;

			int range = GetRangeBetween(_from, tile);
			if (range < closestRange)
			{
				closest = tile;
				closestRange = range;
			}
		}

		return closest;
	}

	private bool IsEnemyStructure ( Tile _tile )
	{
		return (SabotagePoints.TryGetLivingPoint(_tile, out int ownerID) && ownerID != m_linkedEntity.OwnerID)
			|| (_tile.GetItem(true) is Item item && item.IsTargetableBy(m_linkedEntity.OwnerID, true));
	}

	private List<Entity> GetEnemiesOn ( IEnumerable<Tile> _tiles, Tile _from, Entity _stickyTarget, bool _needsDetection, AEntityAction _blastAction = null )
	{
		HashSet<Tile> tiles = _tiles as HashSet<Tile> ?? new HashSet<Tile>(_tiles);
		List<Entity> enemies = new();
		foreach (Entity entity in GetLivingEnemies())
		{
			if (TryGetAimTileOf(entity, _needsDetection, out Tile aimTile) && tiles.Contains(aimTile) && !WouldHitAlly(_blastAction, _from, aimTile))
				enemies.Add(entity);
		}

		SortEnemiesForAttack(enemies, _from, _stickyTarget, _blastAction);

		return enemies;
	}

	public Entity GetStickyTarget ()
	{
		Entity committedTarget = GetCommittedTarget();
		Entity stickyTarget = committedTarget != null ? committedTarget : LastTargetedEntity;

		return stickyTarget != null && stickyTarget.IsImmortal ? null : stickyTarget;
	}

	private void SortEnemiesForAttack ( List<Entity> _enemies, Tile _from, Entity _stickyTarget, AEntityAction _attack )
	{
		Dictionary<Entity, (bool isDetected, bool hasBonus, int range)> keys = new();
		foreach (Entity enemy in _enemies)
			keys[enemy] = (IsDetectedByTeam(enemy), _attack != null && _attack.Data.HasTargetBonusAgainst(_attack, m_linkedEntity, enemy), GetRangeBetween(_from, GetAimTileOf(enemy)));

		_enemies.Sort(( _a, _b ) =>
		{
			if (keys[_a].isDetected != keys[_b].isDetected)
				return keys[_a].isDetected ? -1 : 1;

			if (keys[_a].hasBonus != keys[_b].hasBonus)
				return keys[_a].hasBonus ? -1 : 1;

			bool isAsticky = _a == _stickyTarget;
			bool isBsticky = _b == _stickyTarget;
			if (isAsticky != isBsticky)
				return isAsticky ? -1 : 1;

			return keys[_a].range.CompareTo(keys[_b].range);
		});
	}

	private void FillActionTargets ( AEntityAction _action, List<Entity> _targets, Tile _structure, Tile _from, int _slotCount, out int[] _targetTileIDs, out int[] _targetedEntityIDs )
	{
		int maxTargets = _action.Data.GetMaxTargetAmount(_action, m_linkedEntity, null);
		int maxAmount = (_slotCount > 0 ? Mathf.Min(_slotCount, maxTargets) : maxTargets) * _action.actualDuration;

		_targetTileIDs = new int[maxAmount];
		_targetedEntityIDs = new int[maxAmount];
		for (int i = 0; i < maxAmount; i++)
		{
			Entity target = _structure == null ? _targets[i % _targets.Count] : null;
			Tile targetTile = target != null ? GetAimTileOf(target) : _structure;
			_targetTileIDs[i] = GetAoETargetTile(_action, _from, targetTile).coordinates.ID;
			_targetedEntityIDs[i] = target != null ? target.ID : -1;
		}
	}

	private static Tile GetAoETargetTile ( AEntityAction _action, Tile _from, Tile _aimTile )
	{
		return _action.Data.aoeType != EntityActionData.AOEType.Noone && _action.Data.aoECenterType == EntityActionData.AOECenterType.Self
			? _from.GetNeighbor((HexDirection)GridManager.Instance.GetClosestOrientation(_from, _aimTile))
			: _aimTile;
	}

	private bool WouldHitAlly ( AEntityAction _action, Tile _from, Tile _aimTile )
	{
		if (_action == null || _action.Data.aoeType == EntityActionData.AOEType.Noone || _from == null || _aimTile == null)
			return false;

		Tile aoeTarget = GetAoETargetTile(_action, _from, _aimTile);
		if (aoeTarget == null)
			return false;

		int orientation = aoeTarget == _from ? m_linkedEntity.Displacement.CurrentOrientation : GridManager.Instance.GetClosestOrientation(_from, aoeTarget);
		return AISpecialEvaluator.CatchesAlly(m_linkedEntity, m_linkedEntity.Equipment.GetTilesInAoERangeFrom(_action, _from, aoeTarget, orientation));
	}

	private static int GetRangeBetween ( Tile _from, Tile _to )
	{
		return _from.coordinates.DistanceTo(_to.coordinates);
	}

	#endregion
}
