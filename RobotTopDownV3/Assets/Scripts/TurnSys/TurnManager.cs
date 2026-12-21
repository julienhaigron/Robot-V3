using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Sirenix.OdinInspector;
using Unity.Netcode;
using System.Linq;
using System;
using DG.Tweening;

public class TurnManager : Singleton<TurnManager>
{
	public static Action<RecordedAction> onActionAdded;
	public static Action<RecordedAction> onActionRemoved;
	public static Action<AEntityAction> onActionSelected;
	public static Action<Entity.EntityState> onStateSelected;
	public static Action onStartInputPhase;
	public static Action onEndInputPhase;
	public static Action onEndPlayPhase;
	public static Action onNewRoundStart;
	private int m_roundCount = 0;
	public int RoundCount => m_roundCount;
	private int m_lastDamageRound = 0;
	public int QuietRounds => Mathf.Max(0, m_roundCount - 1 - m_lastDamageRound);
	public bool IsStalemateRuleOn => GameConfig.current.game.stalemateRounds > 0 && GameManager.Instance.CurrentMission is { endsOnStalemate: true };
	public bool HasStalled => IsStalemateRuleOn && m_roundCount - m_lastDamageRound >= GameConfig.current.game.stalemateRounds;
	public static Action onEndLevel;
	public static Action<EndLevelPopup.GameResult> onLevelResult;
	public static Action onActionTargetsChanged;
	public static Action<AEntityAction> onDesignatedTargetsChanged;
	public static Action<RecordedAction> onActionModChanged;
	public static Action onSpecialAbilityPlanChanged;
	
	public static int currentTick = 0;
	public bool IsLastTickOfRound => currentTick >= GameConfig.current.game.actionTokenPerRound - 1;
	public int RemainingTicksInRound => Mathf.Max(1, GameConfig.current.game.actionTokenPerRound - currentTick);

	public int AbsoluteTick ( int _tick )
	{
		return Mathf.Max(0, m_roundCount - 1) * GameConfig.current.game.actionTokenPerRound + _tick;
	}

	public int CurrentAbsoluteTick => AbsoluteTick(currentTick);

	public bool IsWithinLastTicks ( int _absoluteTick, int _duration )
	{
		return _absoluteTick >= 0 && CurrentAbsoluteTick - _absoluteTick < _duration;
	}
#if UNITY_EDITOR
	public static bool isMatchEndDisabled;
#endif

	private float m_currentTickStartTime;
	private float m_tickPlayStartTime;
	private Tween m_tickEndDelay;
	private const float c_minActionTimeShare = .25f;
	private const float c_tickEndTolerance = .02f;
	public static float TickDuration => GameConfig.current.game.actionDuration;
	public float CurrentTickElapsedTime => currentPhase == TurnPhase.Playing ? Time.time - m_currentTickStartTime : 0f;

	[SerializeField] private NetworkedTurnSystem m_networkedTurnSystem;

	[SerializeField] private SerializableDictionary<int, Queue<RecordedAction>> m_recordedActionInput = new(); //all actions this turn
	public SerializableDictionary<int, Queue<RecordedAction>> RecordedActions => m_recordedActionInput;
	[SerializeField] private SerializableDictionary<int, Queue<RecordedAction>> m_actionsToPlay = new(); //this tick actions
	public SerializableDictionary<int, Queue<RecordedAction>> ActionsToPlay => m_actionsToPlay;
	private SerializableDictionary<int, Tuple<RecordedAction, bool>> m_actionsBeingDone = new(); //current actions running
	public SerializableDictionary<int, Tuple<RecordedAction, bool>> ActionsBeingDone => m_actionsBeingDone;

	private SerializableDictionary<int, int> m_remainingActionToken = new();
	public SerializableDictionary<int, int> RemainingActionToken => m_remainingActionToken;

	private readonly Dictionary<int, Entity.EntityState> m_stateOfLastPlayedAction = new();
	private readonly HashSet<int> m_entitiesHoldingFacingOrder = new();
	private FacingPicker m_facingPicker;

	private List<RecordedAction> m_recordedConflict;

	private AEntityAction m_currentEntityAction;
	public AEntityAction CurrentActionSelected => m_currentEntityAction;
	private EntityActionEnumID m_currentActionTypeSelected;
	private AEntityAction m_currentEntityModAction;
	private string m_currentEquipmentLinkedToActionTypeSelected;

	public Entity.EntityState CurrentStateTypeSelected => PlayerController.Instance == null || PlayerController.Instance.SelectedEntity == null
		? Entity.EntityState.NoAIChange
		: PlayerController.Instance.SelectedEntity.DefaultState;

	private List<Tile> m_currentActionTargetTiles = new();
	private bool m_isShowingPickTargets;
	public List<Tile> CurrentActionTargetTiles => m_currentActionTargetTiles;
	private AEntityAction m_designationReachAction;
	private HashSet<Tile> m_designationReach = new();

	public enum TurnPhase { Recording, Calculating, Playing, Off }
	public TurnPhase currentPhase = TurnPhase.Off;
	public bool IsResolvingConflicts { get; private set; }
	public bool hasModActionSelected = false;

	//prevision
	private Dictionary<int, TrackedEntityEvents> m_trackedEventsPerEntity = new();
	private RecordedEntityActionsContainer[] m_receivedPlan = Array.Empty<RecordedEntityActionsContainer>();
	public Dictionary<int, TrackedEntityEvents> TrackedEventsPerEntity => m_trackedEventsPerEntity;
	[Serializable]
	public class TrackedEntityEvents
	{
		public int firstTimeEntityMoved;
		public int firstTimeEntityAttacked;
		public int traveledTileCountThisTurn;
		public HashSet<EntityActionEnumID> usedActionThisTurn = new();

		public void ResetAllValues ()
		{
			firstTimeEntityMoved = -1;
			firstTimeEntityAttacked = -1;
			traveledTileCountThisTurn = 0;
			usedActionThisTurn.Clear();
		}
	}

	private Dictionary<int, EntireGameTrackedEvents> m_entireGameTrackedEventsPerEntity = new();
	[Serializable]
	public class EntireGameTrackedEvents
	{
		public HashSet<EntityActionEnumID> usedActions = new();
	}

	private List<RecordedEvent> m_inPlayEventBeingDone = new();
	public IReadOnlyList<RecordedEvent> InPlayEvents => m_inPlayEventBeingDone;

	public class RecordedEvent
	{
		public readonly string label;
		public readonly int startTick;
		public readonly float startTime;

		public Action<RecordedEvent> onEventFinished;

		public RecordedEvent ( string _label = null )
		{
			label = string.IsNullOrEmpty(_label) ? "Unnamed event" : _label;
			startTick = currentTick;
			startTime = Time.time;
		}

		public void EndEvent ()
		{
			onEventFinished?.Invoke(this);
		}
	}

	[Serializable]
	public class RecordedAction : INetworkSerializable
	{
		public int timeAtStart;
		public int performingEntityID;
		public string linkedEquipmentID;
		public Entity.EntityState entityState;
		public EntityActionEnumID type;
		public AEntityAction action;
		public EntityActionEnumID freeActionType;
		public AEntityAction freeAction;
		public bool isLocked;

		public bool HasFreeAction => freeAction != null && freeActionType != EntityActionEnumID.Wait && freeActionType != EntityActionEnumID.Unknowned;

		public RecordedAction ()
		{

		}

		public RecordedAction ( AEntityAction _action, Entity.EntityState _state, AEntityAction _freeAction = null )
		{
			timeAtStart = _action.timeAtStart;
			performingEntityID = _action.performingEntityID;
			type = _action.enumID;
			action = _action;
			entityState = _state;
			freeAction = _freeAction;
			freeActionType = _freeAction == null ? EntityActionEnumID.Wait : _freeAction.enumID;
		}

		public void NetworkSerialize<T> ( BufferSerializer<T> serializer ) where T : IReaderWriter
		{
			serializer.SerializeValue(ref timeAtStart);
			serializer.SerializeValue(ref performingEntityID);
			serializer.SerializeNullable(ref linkedEquipmentID);
			serializer.SerializeValue(ref entityState);
			serializer.SerializeValue(ref type);

			if (serializer.IsWriter)
			{
				action.NetworkSerialize(serializer);
			}
			else
			{
				action = CreateAction(GameAssets.current.game.entityActionsData[type]);

				if (action == null)
				{
					Debug.LogError("ERROR : action is null when " + (serializer.IsWriter ? "writing" : "reading") + " with type " + type);
				}
				action.NetworkSerialize(serializer);
			}

			serializer.SerializeValue(ref freeActionType);

			bool hasFreeAction = freeAction != null;
			serializer.SerializeValue(ref hasFreeAction);

			if (!hasFreeAction)
			{
				if (serializer.IsReader)
					freeAction = null;

				return;
			}

			if (serializer.IsReader)
			{
				freeAction = CreateAction(GameAssets.current.game.entityActionsData[freeActionType]);

				if (freeAction == null)
				{
					Debug.LogError("ERROR : freeAction is null when reading with type " + freeActionType);
					return;
				}
			}

			freeAction.NetworkSerialize(serializer);
		}

		public void AddActionMod ( AEntityAction _actionMod )
		{
			_actionMod.OnModActionAdded(action);
			freeActionType = _actionMod.enumID;
			freeAction = _actionMod;
		}
	}

	public struct TickResolution : INetworkSerializable
	{
		public int tick;
		public RecordedEntityActionsContainer[] entityActions;
		public RecordedAction[] sentryShots;
		public Entity.Snapshot[] entities;

		public void NetworkSerialize<T> ( BufferSerializer<T> serializer ) where T : IReaderWriter
		{
			serializer.SerializeValue(ref tick);
			serializer.SerializeValue(ref entityActions);
			serializer.SerializeValue(ref sentryShots);
			serializer.SerializeValue(ref entities);
		}
	}

	public struct RecordedEntityActionsContainer : INetworkSerializable
	{
		public int entityId;
		public RecordedAction[] actions;
		public void NetworkSerialize<T> ( BufferSerializer<T> serializer ) where T : IReaderWriter
		{
			serializer.SerializeValue(ref entityId);
			serializer.SerializeValue(ref actions);
		}
	}

	public override void Awake ()
	{
		base.Awake();
		EntityAnchor.onEntityAdded += OnEntityAdded;
		PlayerController.onEntitySelected += OnEntitySelected;
		EntityActionDisplay.onSelect += OnActionDisplaySelected;
		EntityEquipmentPlugin.onAnyEntityDamaged += OnAnyEntityDamaged;
		SabotagePoints.onAnyChanged += MarkDamageThisRound;
	}

	private void OnDestroy ()
	{
		EntityAnchor.onEntityAdded -= OnEntityAdded;
		PlayerController.onEntitySelected -= OnEntitySelected;
		EntityActionDisplay.onSelect -= OnActionDisplaySelected;
		EntityEquipmentPlugin.onAnyEntityDamaged -= OnAnyEntityDamaged;
		SabotagePoints.onAnyChanged -= MarkDamageThisRound;
	}

	#region Callbacks

	private void OnAnyEntityDamaged ( EntityEquipmentPlugin.TakeDamageCallback _damageInfo )
	{
		if (_damageInfo.damage + _damageInfo.absorbedDamage + _damageInfo.ablatedDamage > 0)
			MarkDamageThisRound();
	}

	private void MarkDamageThisRound ()
	{
		m_lastDamageRound = m_roundCount;
	}

	private void OnEntitySelected ( int? _selectedEntity )
	{
		CloseFacingPicker(false);
		PlayerController.Instance.ClearHoverPreviews();

		if (EntityActionDisplay.SelectedDisplay != null)
			EntityActionDisplay.SelectedDisplay.Deselect();

		hasModActionSelected = false;
		m_currentEntityModAction = null;

		if (_selectedEntity.HasValue)
		{
			Entity selectedEntity = GameManager.Instance.GetEntityFromID(_selectedEntity.Value);
			SetCurrentActionSelected(selectedEntity.AI.GetMovementAction().enumID, null, true);
			SetCurrentStateSelected(GetDefaultStateOf(selectedEntity));
		}
		RefreshActionDisplay(_selectedEntity, false);
	}

	public void OnEntityAdded ( Entity _entity )
	{
		_entity.Equipment.onDeath += OnEntityDeath;
		m_trackedEventsPerEntity.Add(_entity.ID, new TrackedEntityEvents()
		{
			firstTimeEntityMoved = -1,
			firstTimeEntityAttacked = -1,
			traveledTileCountThisTurn = 0
		});

		m_entireGameTrackedEventsPerEntity.Add(_entity.ID, new EntireGameTrackedEvents());
	}

	private void OnActionDisplaySelected ( EntityActionDisplay _selectedDisplay, bool _isModAction )
	{
		CloseFacingPicker(false);
		PlayerController.Instance.ClearHoverPreviews();

		if (_selectedDisplay != null && _isModAction && _selectedDisplay.RecordedAction.freeAction is RotateEntityAction { isFacingOrder: true })
		{
			hasModActionSelected = true;
			if (TryOpenFacingPicker(_selectedDisplay.RecordedAction.action.PerformingEntity, _selectedDisplay.RecordedAction))
				return;
		}

		if (_selectedDisplay != null)
		{
			hasModActionSelected = _isModAction;
			m_currentActionTargetTiles.Clear();
			AEntityAction action = _isModAction ? _selectedDisplay.RecordedAction.freeAction : _selectedDisplay.RecordedAction.action;
			if (action == null)
			{
				hasModActionSelected = false;
				RefreshActionDisplay(_selectedDisplay.RecordedAction.action.performingEntityID, false, _selectedDisplay.RecordedAction.action.TimeAtEnd);
				return;
			}

			if (action.targetTileIDs != null)
			{
				foreach (int tileID in action.targetTileIDs)
				{
					if (tileID < 0)
						continue;

					m_currentActionTargetTiles.Add(GridManager.Instance.Tiles[tileID]);
				}
			}

			if (action.Data.GetMainActionType() != EntityActionData.MainActionType.Movement)
			{
				m_currentEntityAction = action;
				m_currentActionTypeSelected = action.enumID;
				m_currentEquipmentLinkedToActionTypeSelected = action.linkedEquipmentId;
				AnnounceSelectedAction(action);
			}

			RefreshActionDisplay(action.performingEntityID, false, action.TimeAtEnd);

			ApplyTargetOutlines(action);
		}
		else
		{
			hasModActionSelected = false;
			PlayerController.Instance.ClearTargetOutlines();
			if (PlayerController.Instance.SelectedEntity != null)
			{
				SetCurrentActionSelected(PlayerController.Instance.SelectedEntity.AI.GetMovementAction().enumID, null, true);
				SetCurrentStateSelected(GetDefaultStateOf(PlayerController.Instance.SelectedEntity));
			}
		}
	}

	#endregion

	public void Init ()
	{
		currentPhase = TurnPhase.Off;
		currentTick = 0;
		m_roundCount = 0;
		m_lastDamageRound = 0;
		m_trackedEventsPerEntity.Clear();
		m_entireGameTrackedEventsPerEntity.Clear();
		m_stateOfLastPlayedAction.Clear();
		m_entitiesHoldingFacingOrder.Clear();
		CloseFacingPicker(false);
		m_tickEndDelay?.Kill();
		m_tickEndDelay = null;
	}

	public static float GetTickTimeLeft ( float _reserve = 0f )
	{
		float elapsed = Instance != null && Instance.currentPhase == TurnPhase.Playing ? Time.time - Instance.m_tickPlayStartTime : 0f;
		return Mathf.Max(TickDuration * c_minActionTimeShare, TickDuration - elapsed - _reserve);
	}

	public int CountUnclaimedQueuedActionsBefore ( int _entityID, AEntityAction _action, Func<AEntityAction, bool> _predicate )
	{
		int count = 0;
		foreach (SerializableDictionary<int, Queue<RecordedAction>> queues in new[] { m_actionsToPlay, m_recordedActionInput })
		{
			if (!queues.TryGetValue(_entityID, out Queue<RecordedAction> queue) || queue == null)
				continue;

			foreach (RecordedAction recordedAction in queue)
			{
				if (recordedAction.action == _action)
					return count;
				if (!recordedAction.action.HasClaimedStatusCharges && _predicate(recordedAction.action))
					count++;
			}
		}

		return count;
	}

	public void TrackEntireGameAction ( int _entityID, EntityActionEnumID _actionType )
	{
		if (!m_entireGameTrackedEventsPerEntity.ContainsKey(_entityID))
			m_entireGameTrackedEventsPerEntity.Add(_entityID, new EntireGameTrackedEvents());

		m_entireGameTrackedEventsPerEntity[_entityID].usedActions.Add(_actionType);
	}

	public bool DidUseActionThisGame ( int _entityID, EntityActionEnumID _actionType )
	{
		return m_entireGameTrackedEventsPerEntity.ContainsKey(_entityID)
			&& m_entireGameTrackedEventsPerEntity[_entityID].usedActions.Contains(_actionType);
	}

	#region Input phase

	public Entity.EntityState GetDefaultStateOf ( Entity _entity )
	{
		return _entity == null ? Entity.EntityState.NoAIChange : _entity.DefaultState;
	}

	public Entity.EntityState GetDefaultStateOf ( int _entityID )
	{
		return GetDefaultStateOf(GameManager.Instance.GetEntityFromID(_entityID));
	}

	public void SetCurrentStateSelected ( Entity.EntityState _state )
	{
		Entity selectedEntity = PlayerController.Instance.SelectedEntity;
		if (selectedEntity != null)
			selectedEntity.SetDefaultState(_state);

		onStateSelected?.Invoke(_state);

		RefreshActionDisplay(selectedEntity != null ? selectedEntity.ID : null, false);
	}

	public void SetCurrentActionSelected ( EntityActionEnumID _action, string _linkedEquipmentID, bool _isResetingAction )
	{
		SelectAction(_action, _linkedEquipmentID, _isResetingAction, false);
	}

	public void SetCurrentModActionSelected ( EntityActionEnumID _action, string _linkedEquipmentID, bool _isResetingAction )
	{
		SelectAction(_action, _linkedEquipmentID, _isResetingAction, true);
	}

	public void LeaveSelectedDisplay ()
	{
		if (EntityActionDisplay.SelectedDisplay == null || hasModActionSelected)
			return;

		EntityActionEnumID pendingAction = m_currentActionTypeSelected;
		string pendingEquipmentID = m_currentEquipmentLinkedToActionTypeSelected;
		EntityActionDisplay.SelectedDisplay.Deselect();
		SetCurrentActionSelected(pendingAction, pendingEquipmentID, true);
	}

	private void SelectAction ( EntityActionEnumID _action, string _linkedEquipmentID, bool _isResetingAction, bool _isModAction )
	{
		if (PlayerController.Instance.SelectedEntity == null)
			return;

		int performingEntityID = PlayerController.Instance.SelectedEntity.ID;

		bool wasPickingFacing = IsFacingPickerOpen;
		CloseFacingPicker(false);
		hasModActionSelected = _isModAction;
		if (!_isModAction)
			m_currentActionTypeSelected = _action;
		m_currentEquipmentLinkedToActionTypeSelected = _linkedEquipmentID;

		if (_isResetingAction)
		{
			ClearPickTargetOutlines();
			m_currentActionTargetTiles.Clear();
			m_currentEntityAction = GetAction(_action, performingEntityID, _linkedEquipmentID, GetNextActionStartTime(performingEntityID));

			AnnounceSelectedAction(m_currentEntityAction);
		}

		if (wasPickingFacing)
			RefreshActionDisplay(performingEntityID, false);
	}

	public int GetNextActionStartTime ( int _entityID )
	{
		RecordedAction lastRecordedAction = GetLastRecordedAction(_entityID);
		return lastRecordedAction == null ? currentTick : lastRecordedAction.action.TimeAtEnd;
	}

	#region Special abilities planning

	public bool IsSpecialAbilityPending ( int _entityID )
	{
		return m_currentEntityModAction is SpecialAbilityAction && m_currentEntityModAction.performingEntityID == _entityID;
	}

	public bool TryGetSpecialAbilityHost ( int _entityID, out RecordedAction _host )
	{
		_host = null;
		if (!m_recordedActionInput.TryGetValue(_entityID, out Queue<RecordedAction> queue) || queue == null)
			return false;

		foreach (RecordedAction recordedAction in queue)
		{
			if (recordedAction.freeAction is SpecialAbilityAction)
			{
				_host = recordedAction;
				return true;
			}
		}

		return false;
	}

	public int GetPlannedAbilityTick ( int _entityID )
	{
		return TryGetSpecialAbilityHost(_entityID, out RecordedAction host) ? host.action.timeAtStart
			: IsSpecialAbilityPending(_entityID) ? GetNextActionStartTime(_entityID) : -1;
	}

	public int PredictSpecialAbilityCharges ( Entity _entity, int _tick )
	{
		m_recordedActionInput.TryGetValue(_entity.ID, out Queue<RecordedAction> queue);
		return _entity.SpecialAbility == null ? 0 : _entity.SpecialAbility.PredictChargesAt(queue, _tick, AbsoluteTick);
	}

	public bool IsStatusPlannedAt ( Entity _entity, EntityStatusEnumID _statusID, int _tick )
	{
		int remaining = _entity.Status.Contains(_statusID) ? _entity.GetRemainingStatusDuration(_statusID) : 0;
		if (currentPhase != TurnPhase.Recording)
			return remaining > 0;
		if (_tick < remaining)
			return true;

		SpecialAbilityState ability = _entity.SpecialAbility;
		if (ability == null || ability.data.abilityEffect != EntityActionData.SpecialAbilityEffect.Status || ability.data.abilityStatus != _statusID)
			return false;

		int activationTick = GetPlannedAbilityTick(_entity.ID);
		return activationTick >= 0 && _tick >= activationTick && _tick < activationTick + PredictSpecialAbilityCharges(_entity, activationTick);
	}

	public bool IsRotationLockedFor ( AEntityAction _action )
	{
		if (EntityActionDisplay.SelectedDisplay != null)
			return EntityActionDisplay.SelectedDisplay.RecordedAction.action == _action && EntityActionDisplay.SelectedDisplay.RecordedAction.freeAction is SpecialAbilityAction;

		return m_currentEntityModAction is SpecialAbilityAction ability && ability.performingEntityID == _action.performingEntityID
			&& _action.Data.CanCarrySpecialAbility(ability.Data);
	}

	public int GetPlannedMoveStart ( AEntityAction _move )
	{
		int lastPosition = GetLastRegisteredPositionOfEntity(_move.performingEntityID);
		if (EntityActionDisplay.SelectedDisplay != null || m_currentEntityModAction is not SpecialAbilityAction { IsRetreat: true } retreat
			|| retreat.performingEntityID != _move.performingEntityID || !_move.Data.CanCarrySpecialAbility(retreat.Data))
			return lastPosition;

		Entity entity = _move.PerformingEntity;
		int startTick = GetNextActionStartTime(entity.ID);
		int charges = PredictSpecialAbilityCharges(entity, startTick);
		if (charges <= 0)
			return lastPosition;

		Tile destination = GridManager.Instance.GetNearestFreeTile(GridManager.Instance.Tiles[GetPlannedTileAtTickStart(entity, AbsoluteTick(startTick) - charges)], entity);
		return destination != null ? destination.coordinates.ID : lastPosition;
	}

	private int GetPlannedTileAtTickStart ( Entity _entity, int _absoluteTick )
	{
		if (_absoluteTick < AbsoluteTick(0))
			return _entity.GetTileAtTickStart(_absoluteTick);

		int tileID = _entity.Displacement.Coordinates.ID;
		if (m_recordedActionInput.TryGetValue(_entity.ID, out Queue<RecordedAction> queue) && queue != null)
		{
			foreach (RecordedAction recordedAction in queue)
			{
				if (AbsoluteTick(recordedAction.action.TimeAtEnd) > _absoluteTick)
					break;

				tileID = recordedAction.action.positionAtActionEndID;
			}
		}

		return tileID;
	}

	public bool CanPlanSpecialAbility ( Entity _entity, out LocalizationKey _reason )
	{
		_reason = LocalizationKey.tooltip_ability_ready;
		SpecialAbilityState ability = _entity == null ? null : _entity.SpecialAbility;
		if (ability == null || currentPhase != TurnPhase.Recording)
			return false;

		RecordedAction host = GetSelectedHostOf(_entity.ID);
		if (TryGetSpecialAbilityHost(_entity.ID, out RecordedAction plannedHost) && plannedHost != host)
		{
			_reason = LocalizationKey.tooltip_ability_planned;
			return false;
		}

		if (host != null && host.freeAction is SpecialAbilityAction)
		{
			_reason = LocalizationKey.tooltip_ability_detach;
			return true;
		}

		if (host == null && IsSpecialAbilityPending(_entity.ID))
		{
			_reason = LocalizationKey.tooltip_ability_pending;
			return true;
		}

		if (host != null && (!host.action.Data.CanCarrySpecialAbility(ability.data) || host.HasFreeAction))
		{
			_reason = host.HasFreeAction ? LocalizationKey.tooltip_ability_rotation : LocalizationKey.tooltip_ability_wrong_action;
			return false;
		}

		if (host == null && (!m_remainingActionToken.TryGetValue(_entity.ID, out int remainingTokens) || remainingTokens <= 0))
		{
			_reason = LocalizationKey.tooltip_ability_no_tick;
			return false;
		}

		int startTick = host != null ? host.action.timeAtStart : GetNextActionStartTime(_entity.ID);
		if (ability.IsActiveAt(AbsoluteTick(startTick)))
		{
			_reason = LocalizationKey.tooltip_ability_active;
			return false;
		}

		if (PredictSpecialAbilityCharges(_entity, startTick) <= 0)
		{
			_reason = LocalizationKey.tooltip_ability_no_charge;
			return false;
		}

		_reason = host != null ? LocalizationKey.tooltip_ability_attach : LocalizationKey.tooltip_ability_ready;
		return true;
	}

	public void ToggleSpecialAbility ( Entity _entity )
	{
		if (!CanPlanSpecialAbility(_entity, out _))
			return;

		RecordedAction host = GetSelectedHostOf(_entity.ID);
		if (host != null)
		{
			if (host.freeAction is SpecialAbilityAction)
			{
				host.freeAction = null;
				host.freeActionType = EntityActionEnumID.Wait;
			}
			else
			{
				host.AddActionMod(GetAction(_entity.SpecialAbility.data, _entity.ID, _entity.SpecialAbility.componentID, host.action.timeAtStart));
				if (IsSpecialAbilityPending(_entity.ID))
					m_currentEntityModAction = null;
			}

			OnSpecialAbilityPlanChanged(_entity, host);
			return;
		}

		m_currentEntityModAction = IsSpecialAbilityPending(_entity.ID)
			? null : GetAction(_entity.SpecialAbility.data, _entity.ID, _entity.SpecialAbility.componentID, GetNextActionStartTime(_entity.ID));
		OnSpecialAbilityPlanChanged(_entity, null);
	}

	public void OnSpecialAbilityPlanChanged ( Entity _entity, RecordedAction _host )
	{
		if (m_recordedActionInput.TryGetValue(_entity.ID, out Queue<RecordedAction> queue) && queue != null)
		{
			foreach (RecordedAction recordedAction in queue)
				_entity.RefreshPlannedAbilityStatus(recordedAction.action);
		}

		if (_host != null)
		{
			onActionModChanged?.Invoke(_host);
			onActionTargetsChanged?.Invoke();
		}

		onSpecialAbilityPlanChanged?.Invoke();
		RefreshActionDisplay(_entity.ID, _host == null, _host != null ? _host.action.TimeAtEnd : -1);
	}

	private static RecordedAction GetSelectedHostOf ( int _entityID )
	{
		return EntityActionDisplay.SelectedDisplay != null && EntityActionDisplay.SelectedDisplay.RecordedAction.performingEntityID == _entityID
			? EntityActionDisplay.SelectedDisplay.RecordedAction : null;
	}

	#endregion

	public void AddTargetTileInCurrentAction ( Tile _tile, AEntityAction _action = null )
	{
		m_currentActionTargetTiles.Add(_tile);
		RefreshPickTargetOutlines(_action ?? m_currentEntityAction, _tile);
	}

	private void RefreshPickTargetOutlines ( AEntityAction _action, Tile _lastTile )
	{
		if (_action == null || EntityActionDisplay.SelectedDisplay != null || _action.Data.DoesResolveItsOwnTarget() || PlayerController.Instance == null)
			return;

		int targetCount = _action.Data.GetMaxTargetAmount(_action, _action.PerformingEntity, _lastTile != null ? _lastTile.GetEntity(true) : null) * _action.Data.tokenDuration;
		if (m_currentActionTargetTiles.Count >= targetCount)
		{
			ClearPickTargetOutlines();
			return;
		}

		ApplyTargetOutlines(_action);
		m_isShowingPickTargets = true;
	}

	private void ClearPickTargetOutlines ()
	{
		if (!m_isShowingPickTargets)
			return;

		m_isShowingPickTargets = false;
		if (EntityActionDisplay.SelectedDisplay == null && PlayerController.Instance != null)
			PlayerController.Instance.ClearTargetOutlines();
	}

	public AEntityAction GetSelectedDisplayAction ()
	{
		if (EntityActionDisplay.SelectedDisplay == null)
			return null;

		return hasModActionSelected
			? EntityActionDisplay.SelectedDisplay.RecordedAction.freeAction
			: EntityActionDisplay.SelectedDisplay.RecordedAction.action;
	}

	public bool CanAddTargetOnSelectedDisplay ( Tile _tile )
	{
		AEntityAction action = GetSelectedDisplayAction();

		if (action == null || _tile == null || action.Data.DoesResolveItsOwnTarget() || m_currentActionTargetTiles.Contains(_tile))
			return false;

		int maxTargetAmount = action.Data.GetMaxTargetAmount(action, action.PerformingEntity, _tile.GetEntity(true)) * action.Data.tokenDuration;

		return m_currentActionTargetTiles.Count < maxTargetAmount;
	}

	public bool TryAddTargetTileOnSelectedDisplay ( Tile _tile )
	{
		if (!CanAddTargetOnSelectedDisplay(_tile))
			return false;

		m_currentActionTargetTiles.Add(_tile);
		RefreshSelectedDisplayTargets(GetSelectedDisplayAction());
		return true;
	}

	public bool TryRemoveTargetTileOnSelectedDisplay ( Tile _tile )
	{
		AEntityAction action = GetSelectedDisplayAction();

		if (action == null || _tile == null || !m_currentActionTargetTiles.Remove(_tile))
			return false;

		RefreshSelectedDisplayTargets(action);
		return true;
	}

	private void RefreshSelectedDisplayTargets ( AEntityAction _action )
	{
		WriteCurrentTargetTilesInto(_action);
		if (_action is AMovementAction movementAction)
			movementAction.SyncEndWithPath();
		if (_action.Data.GetMainActionType() != EntityActionData.MainActionType.Movement)
			AnnounceSelectedAction(_action);

		PlayerController.Instance.ClearHoverPreviews();
		RefreshActionDisplay(_action.performingEntityID, false, _action.TimeAtEnd);
		ApplyTargetOutlines(_action);

		if (EntityActionDisplay.SelectedDisplay != null)
			EntityActionDisplay.SelectedDisplay.RefreshMissingTargetWarning();

		onActionTargetsChanged?.Invoke();
	}

	private void AnnounceSelectedAction ( AEntityAction _action )
	{
		_action.OnSelectActionTileInteractPredicatePrewarm();
		onActionSelected?.Invoke(_action);
	}

	public bool HasActionMissingTarget ( int _entityID )
	{
		if (!m_recordedActionInput.ContainsKey(_entityID))
			return false;

		foreach (RecordedAction recordedAction in m_recordedActionInput[_entityID])
		{
			if (recordedAction.action != null && recordedAction.action.IsMissingTarget())
				return true;

			if (recordedAction.HasFreeAction && recordedAction.freeAction.IsMissingTarget())
				return true;
		}

		return false;
	}

	public bool TryGetFirstEntityWithMissingTarget ( out Entity _entity )
	{
		_entity = null;

		foreach (Entity entity in GameManager.Instance.PlayersEntityAnchor[GameManager.Instance.PlayerID].Entities)
		{
			if (entity.Equipment.IsDead || !HasActionMissingTarget(entity.ID))
				continue;

			_entity = entity;
			return true;
		}

		return false;
	}

	private void ApplyTargetOutlines ( AEntityAction _action )
	{
		if (CanDesignateTargetsOf(_action))
		{
			ShowDesignatedTargetsOf(_action);
			return;
		}

		List<Tile> zoneTiles = new();

		if (_action.PerformingEntity != null && !_action.Data.DoesResolveItsOwnTarget() && _action.Data.aoeType != EntityActionData.AOEType.Noone)
		{
			foreach (Tile targetTile in m_currentActionTargetTiles)
			{
				if (targetTile != null)
					zoneTiles.AddRange(_action.PerformingEntity.Equipment.GetTilesInAoERange(_action, targetTile, true, _usePlannedPose: true));
			}
		}

		PlayerController.Instance.SetTargetOutlines(m_currentActionTargetTiles, zoneTiles, _action.Data.GetMainActionType());
	}

	private void WriteCurrentTargetTilesInto ( AEntityAction _action )
	{
		int[] previousTileIDs = _action.targetTileIDs;
		List<int> entitiesIds = new();
		List<int> tilesIds = new();
		foreach (Tile tile in m_currentActionTargetTiles)
		{
			if (tile.TryGetEntity(true, out Entity entity))
				entitiesIds.Add(entity.ID);
			tilesIds.Add(tile.coordinates.ID);
		}
		_action.targetedEntityIDs = entitiesIds.ToArray();
		_action.targetTileIDs = tilesIds.ToArray();
		_action.OnTargetTilesRewritten(previousTileIDs);
	}

	public bool TryRegisterActionWithoutTarget ()
	{
		if (m_currentEntityAction == null || m_currentEntityAction.Data.DoesNeedATargetTile())
			return false;

		AEntityAction registeredAction = m_currentEntityAction;
		int performingEntityID = registeredAction.performingEntityID;
		RegisterAction(performingEntityID, registeredAction, GetDefaultStateOf(performingEntityID));
		RefreshActionDisplay(performingEntityID, true);
		return true;
	}

	public static bool CanDesignateTargetsOf ( AEntityAction _action )
	{
		return _action != null && _action.Data.DoesResolveItsOwnTarget();
	}

	public static bool HoldsDesignatedTarget ( Entity.EntityState _state )
	{
		return _state != Entity.EntityState.Patroling;
	}

	public bool IsAiming
	{
		get
		{
			Entity selectedEntity = PlayerController.Instance == null ? null : PlayerController.Instance.SelectedEntity;
			return currentPhase == TurnPhase.Recording && selectedEntity != null && !hasModActionSelected && EntityActionDisplay.SelectedDisplay == null && m_facingPicker == null
				&& CanDesignateTargetsOf(m_currentEntityAction) && m_currentEntityAction.performingEntityID == selectedEntity.ID && !IsQueued(m_currentEntityAction);
		}
	}

	public bool IsAimingWith ( EntityActionEnumID _action, string _linkedEquipmentID )
	{
		return IsAiming && m_currentEntityAction.enumID == _action && m_currentEquipmentLinkedToActionTypeSelected == _linkedEquipmentID;
	}

	public bool TryCancelAim ()
	{
		return IsAiming && CancelToDefaultMovement();
	}

	public bool TryCancelSelectedAction ()
	{
		Entity selectedEntity = PlayerController.Instance == null ? null : PlayerController.Instance.SelectedEntity;
		return currentPhase == TurnPhase.Recording && selectedEntity != null && !hasModActionSelected && EntityActionDisplay.SelectedDisplay == null
			&& m_currentEntityAction != null && m_currentEntityAction.performingEntityID == selectedEntity.ID
			&& m_currentEntityAction.Data.GetMainActionType() != EntityActionData.MainActionType.Movement && CancelToDefaultMovement();
	}

	private bool CancelToDefaultMovement ()
	{
		Entity selectedEntity = PlayerController.Instance.SelectedEntity;
		SelectDefaultMovementOf(selectedEntity);
		RefreshActionDisplay(selectedEntity.ID, false);
		return true;
	}

	private void SelectDefaultMovementOf ( Entity _entity )
	{
		EntityActionData movementAction = _entity == null ? null : _entity.AI.GetMovementAction();
		if (movementAction != null && !CanAffordNext(_entity, movementAction) && _entity.AI.GetWalkingAction() is EntityActionData walkingAction)
			movementAction = walkingAction;

		if (movementAction != null)
			SetCurrentActionSelected(movementAction.enumID, null, true);
	}

	private bool CanAffordNext ( Entity _entity, EntityActionData _data )
	{
		AEntityAction nextAction = GetAction(_data, _entity.ID, null, GetNextActionStartTime(_entity.ID));
		return m_remainingActionToken.TryGetValue(_entity.ID, out int remainingTokens) && remainingTokens >= _data.GetTokenTotalCost(nextAction, _entity, null);
	}

	public Entity.EntityState GetPlannedStateOf ( AEntityAction _action )
	{
		if (m_recordedActionInput.TryGetValue(_action.performingEntityID, out Queue<RecordedAction> queue) && queue != null)
			foreach (RecordedAction recordedAction in queue)
				if (recordedAction.action == _action)
					return recordedAction.entityState;

		return GetDefaultStateOf(_action.performingEntityID);
	}

	public bool IsDesignationStrict ( AEntityAction _action )
	{
		return HoldsDesignatedTarget(GetPlannedStateOf(_action));
	}

	public static bool TryGetReachDistance ( AEntityAction _action, Tile _target, out int _distance, out int _maxRange )
	{
		_distance = 0;
		_maxRange = 0;
		Entity performer = _action == null ? null : _action.PerformingEntity;
		if (performer == null || _target == null || !IsValidTileID(_action.supposedPositionAtActionStartID))
			return false;

		_distance = GridManager.Instance.Tiles[_action.supposedPositionAtActionStartID].coordinates.DistanceTo(_target.coordinates);
		_maxRange = _action.Data.GetMaxRange(_action, performer, _target.GetCurrentEntity());
		return true;
	}

	public static bool IsAtReachLimit ( AEntityAction _action, Tile _target )
	{
		return TryGetReachDistance(_action, _target, out int distance, out int maxRange) && maxRange > 1
			&& (distance >= maxRange || (_action.Data.minDistance > 0 && distance <= _action.Data.minDistance));
	}

	public void ReplaceActionState ( RecordedAction _recordedAction, Entity.EntityState _state )
	{
		_recordedAction.entityState = _state;
		onDesignatedTargetsChanged?.Invoke(_recordedAction.action);
		RefreshActionDisplay(_recordedAction.action.performingEntityID, false);
	}

	public AEntityAction GetDesignationFocusAction ()
	{
		Entity selectedEntity = PlayerController.Instance == null ? null : PlayerController.Instance.SelectedEntity;
		if (currentPhase != TurnPhase.Recording || selectedEntity == null)
			return null;

		if (EntityActionDisplay.SelectedDisplay != null)
		{
			AEntityAction selectedAction = EntityActionDisplay.SelectedDisplay.RecordedAction.action;
			return !hasModActionSelected && CanDesignateTargetsOf(selectedAction) && selectedAction.performingEntityID == selectedEntity.ID
				? selectedAction : null;
		}

		return IsAiming ? m_currentEntityAction : null;
	}

	public HashSet<Tile> GetDesignationReach ( AEntityAction _action )
	{
		Entity performer = _action == null ? null : _action.PerformingEntity;
		if (performer == null)
			return new HashSet<Tile>();

		if (m_designationReachAction != _action)
		{
			m_designationReachAction = _action;
			m_designationReach = performer.Equipment.GetTilesInReach(_action, GridManager.Instance.Tiles[_action.supposedPositionAtActionStartID], false, true);
		}

		return m_designationReach;
	}

	public List<Entity> GetDesignableEnemies ( AEntityAction _action )
	{
		List<Entity> enemies = new();
		Entity performer = _action == null ? null : _action.PerformingEntity;
		if (performer == null)
			return enemies;

		foreach (Tile tile in GetDesignationReach(_action))
		{
			Entity entity = tile.GetCurrentEntity();
			if (IsDesignableBy(performer, entity) && !enemies.Contains(entity))
				enemies.Add(entity);
		}

		return enemies;
	}

	public bool TryGetDesignableEnemyOn ( Tile _tile, AEntityAction _action, out Entity _enemy )
	{
		_enemy = _tile == null || _action == null ? null : _tile.GetCurrentEntity();
		return _enemy != null && IsDesignableBy(_action.PerformingEntity, _enemy) && GetDesignationReach(_action).Contains(_tile);
	}

	public bool TryGetDesignableItemOn ( Tile _tile, AEntityAction _action, out Item _item )
	{
		_item = _tile == null || _action == null ? null : _tile.GetItem(true);
		return _item != null && IsItemDesignableBy(_action, _item) && GetDesignationReach(_action).Contains(_tile);
	}

	public List<Item> GetDesignableItems ( AEntityAction _action )
	{
		List<Item> items = new();
		if (_action == null)
			return items;

		foreach (Tile tile in GetDesignationReach(_action))
		{
			Item item = tile.GetItem(true);
			if (item != null && IsItemDesignableBy(_action, item) && !items.Contains(item))
				items.Add(item);
		}

		return items;
	}

	public bool TryToggleDesignatedTarget ( Tile _tile )
	{
		AEntityAction action = GetDesignationFocusAction();
		if (TryGetDesignableEnemyOn(_tile, action, out Entity enemy))
			action.ToggleDesignatedTarget(enemy.ID, action.Data.GetMaxTargetAmount(action, action.PerformingEntity, enemy));
		else if (TryGetDesignableItemOn(_tile, action, out Item item))
			action.ToggleDesignatedItem(item);
		else
			return false;

		if (IsQueued(action))
			OnDesignatedTargetsChanged(action);
		else
			TryRegisterActionWithoutTarget();
		return true;
	}

	public bool TryRemoveDesignatedTarget ( Tile _tile )
	{
		AEntityAction action = GetDesignationFocusAction();
		if (_tile == null || action == null)
			return false;

		Entity entity = _tile.GetCurrentEntity();
		bool isRemoved = entity != null ? action.RemoveDesignatedTarget(entity.ID) : action.RemoveDesignatedItem(_tile.GetItem(true));
		if (!isRemoved)
			return false;

		OnDesignatedTargetsChanged(action);
		return true;
	}

	private static bool IsItemDesignableBy ( AEntityAction _action, Item _item )
	{
		Entity performer = _action.PerformingEntity;
		return performer != null && _action.Data.GetMainActionType() == EntityActionData.MainActionType.Attack
			&& _item.IsTargetableBy(performer.OwnerID, false) && _item.IsShownToLocalPlayer;
	}

	private static bool IsDesignableBy ( Entity _performer, Entity _target )
	{
		return _performer != null && _target != null && _target != _performer && !_target.Equipment.IsDead
			&& !_target.IsAlliedTo(_performer.OwnerID) && _target.IsVisible
			&& (int)_target.HowIsUnitVisible < (int)NeuronalMembraneEquipmentData.VisionTypes.Radar;
	}

	private bool IsQueued ( AEntityAction _action )
	{
		return m_recordedActionInput.TryGetValue(_action.performingEntityID, out Queue<RecordedAction> queue)
			&& queue != null && queue.Any(recordedAction => recordedAction.action == _action);
	}

	private void OnDesignatedTargetsChanged ( AEntityAction _action )
	{
		PlayerController.Instance.ClearHoverPreviews();
		ShowDesignatedTargetsOf(_action);
		onDesignatedTargetsChanged?.Invoke(_action);
		RefreshActionDisplay(_action.performingEntityID, false, EntityActionDisplay.SelectedDisplay != null ? _action.TimeAtEnd : -1);
		PlayerController.Instance.RefreshDesignationHover();
	}

	private void ShowDesignatedTargetsOf ( AEntityAction _action )
	{
		PlayerController.Instance.SetTargetOutlines(_action.GetDesignatedTargetTiles(), Array.Empty<Tile>(), _action.Data.GetMainActionType());
	}

	public sealed class FacingPicker
	{
		public int entityID;
		public Tile pivot;
		public RecordedAction host;
		public RotateEntityAction probe;
		public int hoveredOrientation = -1;
		public bool isDrawn;
		public bool isDragged;
		public HashSet<Tile> reachTiles;
	}

	public sealed class ActionGhostGroup
	{
		public readonly List<RecordedAction> orders = new();
		public Tile tile;
		public int orientation;
		public int slot;
		public int slotCount = 1;
	}

	public bool IsFacingPickerOpen => m_facingPicker != null;
	public bool IsFacingPickerDragged => m_facingPicker is { isDragged: true };

	public static bool CanHostFacingOrder ( RecordedAction _recordedAction )
	{
		if (_recordedAction == null || _recordedAction.action == null)
			return false;

		bool hasFreeSlot = !_recordedAction.HasFreeAction || _recordedAction.freeAction is RotateEntityAction { isFacingOrder: true };
		EntityActionData.ActionCodeType codeType = _recordedAction.action.Data.codeType;
		return hasFreeSlot && (codeType == EntityActionData.ActionCodeType.Wait || codeType == EntityActionData.ActionCodeType.TargetTileMove);
	}

	public bool TryOpenFacingPickerAt ( Entity _entity, Tile _tile )
	{
		return _tile != null && _entity != null && EntityActionDisplay.SelectedDisplay == null
			&& _tile.coordinates.ID == GetLastRegisteredPositionOfEntity(_entity.ID) && CanPlanFacingOf(_entity) && TryOpenFacingPicker(_entity, null);
	}

	public bool CanPlanFacingOf ( Entity _entity )
	{
		RecordedAction lastRecordedAction = GetLastRecordedAction(_entity.ID);
		return (lastRecordedAction != null && CanHostFacingOrder(lastRecordedAction))
			|| (m_remainingActionToken.TryGetValue(_entity.ID, out int remainingTokens) && remainingTokens > 0);
	}

	public void ToggleFacingPickerOf ( Entity _entity )
	{
		if (IsFacingPickerOpen)
		{
			CloseFacingPicker();
			return;
		}

		if (EntityActionDisplay.SelectedDisplay != null)
			EntityActionDisplay.SelectedDisplay.Deselect();
		TryOpenFacingPickerAt(_entity, GridManager.Instance.Tiles[GetLastRegisteredPositionOfEntity(_entity.ID)]);
	}

	public bool TryStartFacingDrag ( Entity _entity, Tile _pivot )
	{
		if (m_facingPicker == null && !TryOpenFacingPickerAt(_entity, _pivot))
			return false;

		if (m_facingPicker.pivot != _pivot)
			return false;

		m_facingPicker.isDragged = true;
		return true;
	}

	private bool TryOpenFacingPicker ( Entity _entity, RecordedAction _host )
	{
		if (currentPhase != TurnPhase.Recording || _entity == null || _entity.Equipment.IsDead
			|| !_entity.IsAlliedTo(GameManager.Instance.PlayerID))
			return false;

		Tile pivot = GridManager.Instance.Tiles[_host != null ? _host.action.positionAtActionEndID : GetLastRegisteredPositionOfEntity(_entity.ID)];
		RotateEntityAction probe = GetAction(EntityActionEnumID.RotateEntity, _entity.ID, null, currentTick) as RotateEntityAction;
		if (probe == null)
			return false;

		CloseFacingPicker(false);
		PlayerController.Instance.ClearHoverPreviews();
		m_currentActionTargetTiles.Clear();

		probe.supposedPositionAtActionStartID = pivot.coordinates.ID;
		probe.positionAtActionEndID = pivot.coordinates.ID;
		m_facingPicker = new FacingPicker { entityID = _entity.ID, pivot = pivot, host = _host, probe = probe };

		onActionSelected?.Invoke(probe);
		RefreshFacingPicker(null);
		return true;
	}

	public bool IsFacingPickerOption ( Tile _tile )
	{
		return m_facingPicker != null && (m_facingPicker.isDragged ? _tile != null && _tile != m_facingPicker.pivot : m_facingPicker.probe.TileInteractPredicate(_tile));
	}

	public void RefreshFacingPicker ( Tile _hoveredTile )
	{
		if (m_facingPicker == null)
			return;

		int hoveredOrientation = IsFacingPickerOption(_hoveredTile)
			? GridManager.Instance.GetClosestOrientation(m_facingPicker.pivot, _hoveredTile) : -1;
		if (m_facingPicker.isDrawn && hoveredOrientation == m_facingPicker.hoveredOrientation)
			return;

		m_facingPicker.hoveredOrientation = hoveredOrientation;
		m_facingPicker.isDrawn = true;
		RefreshActionDisplay(m_facingPicker.entityID, false, GetFacingPickerTokenCount());
	}

	private int GetFacingPickerTokenCount ()
	{
		if (m_facingPicker.host != null)
			return m_facingPicker.host.action.TimeAtEnd;

		RecordedAction lastRecordedAction = GetLastRecordedAction(m_facingPicker.entityID);
		return lastRecordedAction == null ? 0 : lastRecordedAction.action.TimeAtEnd;
	}

	private void DrawFacingPicker ()
	{
		if (m_facingPicker == null || !GameManager.Instance.GetEntityFromID(out Entity entity, m_facingPicker.entityID))
			return;

		RecordedAction host = GetFacingPickerHost();
		int plannedOrientation = GetPlannedOrientationOf(m_facingPicker.entityID, GetFacingPickerTokenCount());
		int fromOrientation = host != null ? GetOrientationBeforeFreeRotation(host) : plannedOrientation;
		int shownOrientation = m_facingPicker.hoveredOrientation >= 0 ? m_facingPicker.hoveredOrientation : plannedOrientation;

		m_facingPicker.reachTiles ??= entity.Equipment.GetWeaponReachAt(m_facingPicker.pivot);
		PlayerController.Instance.ShowFacingPicker(entity, m_facingPicker.pivot, fromOrientation, shownOrientation, m_facingPicker.reachTiles);
	}

	private RecordedAction GetFacingPickerHost ()
	{
		RecordedAction host = m_facingPicker.host ?? GetLastRecordedAction(m_facingPicker.entityID);
		return host != null && CanHostFacingOrder(host) && host.action.positionAtActionEndID == m_facingPicker.pivot.coordinates.ID ? host : null;
	}

	public bool IsEditingFacingOf ( RecordedAction _host )
	{
		return m_facingPicker != null && _host != null && _host == GetFacingPickerHost();
	}

	public bool TryValidateFacing ( Tile _tile )
	{
		if (!IsFacingPickerOption(_tile))
			return false;

		FacingPicker picker = m_facingPicker;
		int orientation = GridManager.Instance.GetClosestOrientation(picker.pivot, _tile);
		RecordedAction host = GetFacingPickerHost();
		bool canHost = host != null;

		if (!canHost && (!m_remainingActionToken.TryGetValue(picker.entityID, out int remainingTokens) || remainingTokens <= 0))
			return false;

		int timeAtStart = canHost ? host.action.timeAtStart : GetFacingPickerTokenCount();
		RotateEntityAction facingOrder = GetAction(EntityActionEnumID.RotateEntity, picker.entityID, null, timeAtStart) as RotateEntityAction;
		facingOrder.SetFacingOrder(picker.pivot, orientation, _tile);

		CloseFacingPicker();

		if (canHost)
		{
			host.AddActionMod(facingOrder);
			onActionTargetsChanged?.Invoke();
			onActionModChanged?.Invoke(host);
		}
		else
			RegisterActionAndMod(picker.entityID, GetAction(EntityActionEnumID.Wait, picker.entityID, null, timeAtStart), facingOrder, GetDefaultStateOf(picker.entityID));

		RefreshActionDisplay(picker.entityID, true);
		return true;
	}

	public void RemoveFacingOrderOf ( RecordedAction _host )
	{
		if (_host == null || _host.freeAction is not RotateEntityAction { isFacingOrder: true })
			return;

		if (m_facingPicker != null && m_facingPicker.host == _host)
			CloseFacingPicker();

		_host.freeAction = null;
		_host.freeActionType = EntityActionEnumID.Wait;

		onActionTargetsChanged?.Invoke();
		onActionModChanged?.Invoke(_host);
		RefreshActionDisplay(_host.action.performingEntityID, false);
	}

	public void CloseFacingPicker ( bool _restoreSelection = true )
	{
		if (m_facingPicker == null)
			return;

		RecordedAction host = m_facingPicker.host;
		m_facingPicker = null;

		if (PlayerController.Instance == null)
			return;

		PlayerController.Instance.ClearRangePreviewOutlines();

		if (!_restoreSelection)
			return;

		if (host != null && EntityActionDisplay.SelectedDisplay != null && EntityActionDisplay.SelectedDisplay.RecordedAction == host)
		{
			EntityActionDisplay.SelectedDisplay.Deselect();
			return;
		}

		if (m_currentEntityAction != null && PlayerController.Instance.SelectedEntity != null
			&& m_currentEntityAction.performingEntityID == PlayerController.Instance.SelectedEntity.ID)
		{
			AnnounceSelectedAction(m_currentEntityAction);
		}

		RefreshActionDisplay(PlayerController.Instance.SelectedEntity != null ? PlayerController.Instance.SelectedEntity.ID : null, false);
	}

	private void CloseFacingPickerOf ( int _entityID )
	{
		if (m_facingPicker != null && m_facingPicker.entityID == _entityID)
			CloseFacingPicker(false);
	}

	private RecordedAction GetLastRecordedAction ( int _entityID )
	{
		RecordedAction lastRecordedAction = null;
		if (m_recordedActionInput.TryGetValue(_entityID, out Queue<RecordedAction> queue) && queue != null)
		{
			foreach (RecordedAction recordedAction in queue)
				lastRecordedAction = recordedAction;
		}

		return lastRecordedAction;
	}

	public int GetPlannedOrientationOf ( int _entityID, int _tokenCount = int.MaxValue )
	{
		Entity entity = GameManager.Instance.GetEntityFromID(_entityID);
		int orientation = entity == null ? 0 : entity.Displacement.CurrentOrientation;
		if (!m_recordedActionInput.TryGetValue(_entityID, out Queue<RecordedAction> queue) || queue == null)
			return orientation;

		int totalCost = 0;
		foreach (RecordedAction recordedAction in queue)
		{
			totalCost += recordedAction.action.TotalDuration;
			if (totalCost > _tokenCount)
				break;

			orientation = GetPlannedOrientationAfter(recordedAction, orientation);
		}

		return orientation;
	}

	public int GetPlannedShieldOrientation ( Shield _shield, int _tokenCount = int.MaxValue )
	{
		int orientation = _shield.Orientation;
		if (!m_recordedActionInput.TryGetValue(_shield.LinkedEntity.ID, out Queue<RecordedAction> queue) || queue == null)
			return orientation;

		int totalCost = 0;
		foreach (RecordedAction recordedAction in queue)
		{
			totalCost += recordedAction.action.TotalDuration;
			if (totalCost > _tokenCount)
				break;

			if (recordedAction.action is TurnShieldAction turn && turn.linkedEquipmentId == _shield.ID)
				orientation = turn.targetedOrientation;
		}

		return orientation;
	}

	public int GetOrientationBeforeFreeRotation ( RecordedAction _host )
	{
		return GetFacingAfterMovementOf(_host, GetPlannedOrientationOf(_host.action.performingEntityID, _host.action.timeAtStart));
	}

	private static int GetFacingAfterMovementOf ( RecordedAction _recordedAction, int _orientationBefore )
	{
		return _recordedAction.freeAction is RotateEntityAction { IsPlayedFirst: true }
			? _orientationBefore : GetMovementFacingOf(_recordedAction.action, _orientationBefore);
	}

	public static int GetPlannedOrientationAfter ( RecordedAction _recordedAction, int _orientationBefore )
	{
		RotateEntityAction rotation = _recordedAction.HasFreeAction ? _recordedAction.freeAction as RotateEntityAction : null;
		bool hasRotation = rotation != null && rotation.FacingOrientation >= 0;

		if (hasRotation && rotation.IsPlayedFirst)
			return rotation.FacingOrientation;

		int orientation = GetMovementFacingOf(_recordedAction.action, _orientationBefore);
		return hasRotation ? rotation.FacingOrientation : orientation;
	}

	private static int GetMovementFacingOf ( AEntityAction _action, int _orientationBefore )
	{
		if (_action is not (MoveToTargetAction or JumpToTarget) || _action.targetTileIDs == null || _action.targetTileIDs.Length == 0)
			return _orientationBefore;

		int walkedTileCount = Mathf.Min(_action.targetTileIDs.Length, Mathf.Max(1, _action.Data.movementSpeed));
		int lastTileID = _action.targetTileIDs[walkedTileCount - 1];
		int previousTileID = walkedTileCount > 1 ? _action.targetTileIDs[walkedTileCount - 2] : _action.supposedPositionAtActionStartID;

		Tile[] tiles = GridManager.Instance.Tiles;
		return IsValidTileID(lastTileID) && IsValidTileID(previousTileID) && lastTileID != previousTileID
			? GridManager.Instance.GetClosestOrientation(tiles[previousTileID], tiles[lastTileID])
			: _orientationBefore;
	}

	private static bool IsValidTileID ( int _tileID )
	{
		return _tileID >= 0 && _tileID < GridManager.Instance.Tiles.Length;
	}

	public static bool HasActionGhost ( AEntityAction _action )
	{
		EntityActionData data = _action.Data;
		return !data.IsRotation && data.codeType != EntityActionData.ActionCodeType.Wait && data.codeType != EntityActionData.ActionCodeType.TurnEntity
			&& !(data.codeType == EntityActionData.ActionCodeType.TargetTileMove && data.movementSpeed <= 1);
	}

	public static Tile GetActionGhostTarget ( AEntityAction _action )
	{
		if (_action.Data.GetMainActionType() == EntityActionData.MainActionType.Movement)
			return null;

		Entity designated = _action.HasDesignatedEntities ? GameManager.Instance.GetEntityFromID(_action.designatedEntityIDs[0]) : null;
		if (designated != null && designated.IsShownToLocalPlayer)
			return designated.Displacement.Coordinates.GetTile();
		if (_action.DesignatedItem != null)
			return _action.DesignatedItem.CurrentPosition;

		return _action.targetTileIDs != null && _action.targetTileIDs.Length > 0 && IsValidTileID(_action.targetTileIDs[0])
			&& _action.targetTileIDs[0] != _action.supposedPositionAtActionStartID ? GridManager.Instance.Tiles[_action.targetTileIDs[0]] : null;
	}

	private static void AddToActionGhostGroups ( List<ActionGhostGroup> _groups, RecordedAction _recordedAction, RecordedAction _previousAction, Tile _tile, int _orientation )
	{
		ActionGhostGroup lastGroup = _groups.Count > 0 ? _groups[^1] : null;
		if (lastGroup != null && lastGroup.orders[^1] == _previousAction && lastGroup.tile == _tile && IsSameOrder(lastGroup.orders[0], _recordedAction))
		{
			lastGroup.orders.Add(_recordedAction);
			return;
		}

		ActionGhostGroup group = new() { tile = _tile, orientation = _orientation, slot = _groups.Count(_group => _group.tile == _tile) };
		group.orders.Add(_recordedAction);
		_groups.Add(group);
	}

	private static bool IsOutOfFocus ( ActionGhostGroup _group )
	{
		RecordedAction focusedOrder = PlayerController.Instance.FocusedOrder;
		return focusedOrder != null && !_group.orders.Contains(focusedOrder);
	}

	private static bool IsSameOrder ( RecordedAction _first, RecordedAction _second )
	{
		return _first.action.enumID == _second.action.enumID && _first.action.linkedEquipmentId == _second.action.linkedEquipmentId && _first.entityState == _second.entityState;
	}

	private static bool TryGetActionGhostPose ( AEntityAction _action, int _plannedOrientation, out Tile _tile, out int _orientation )
	{
		int tileID = _action.Data.MovesItsUnit ? _action.positionAtActionEndID : _action.supposedPositionAtActionStartID;
		_tile = IsValidTileID(tileID) ? GridManager.Instance.Tiles[tileID] : null;
		_orientation = _plannedOrientation;
		if (_tile == null)
			return false;

		Tile target = GetActionGhostTarget(_action);
		if (target != null && target != _tile)
			_orientation = GridManager.Instance.GetClosestOrientation(_tile, target);
		return true;
	}

	public AEntityAction GetAction ( EntityActionEnumID _actionType, int _performingEntityID, string _linkedEquipmentID, int _timeAtStart )
	{
		return GetAction(GameAssets.current.game.entityActionsData[_actionType], _performingEntityID, _linkedEquipmentID, _timeAtStart);
	}

	public AEntityAction GetAction ( EntityActionData _actionData, int _performingEntityID, string _linkedEquipmentID, int _timeAtStart )
	{
		AEntityAction action = CreateAction(_actionData);
		action?.Init(GameAssets.current.game.entityActionsData[_actionData.enumID], _linkedEquipmentID, _performingEntityID, GetLastRegisteredPositionOfEntity(_performingEntityID), _timeAtStart);
		return action;
	}

	private static AEntityAction CreateAction ( EntityActionData _actionData )
	{
		AEntityAction action = null;
		if (_actionData == null)
			return null;

		//for base actions or exceptions
		switch (_actionData.codeType)
		{
			case EntityActionData.ActionCodeType.TargetTileMove:
				action = new MoveToTargetAction();
				break;
			case EntityActionData.ActionCodeType.Attack:
				action = new AttackAction();
				break;
			case EntityActionData.ActionCodeType.MoveThenAttack:
				action = new MoveThenAttackAction();
				break;
			case EntityActionData.ActionCodeType.TurnEntity:
				action = new RotateEntityAction();
				break;
			case EntityActionData.ActionCodeType.TurnShield:
				action = new TurnShieldAction();
				break;
			case EntityActionData.ActionCodeType.Special:
			case EntityActionData.ActionCodeType.ApplyEffect:
				action = new SpecialAction();
				break;
			case EntityActionData.ActionCodeType.InvokeEntity:
				action = new InvokeEntityAction();
				break;
			case EntityActionData.ActionCodeType.AddEffectToAction:
				action = new AddEffectToAction();
				break;
			case EntityActionData.ActionCodeType.Wait:
				action = new WaitAction();
				break;
			case EntityActionData.ActionCodeType.InvokeItem:
				action = new InvokeItemAction();
				break;
			case EntityActionData.ActionCodeType.JumpMove:
				action = new JumpToTarget();
				break;
			case EntityActionData.ActionCodeType.MoveItem:
				action = new MoveItemAction();
				break;
			case EntityActionData.ActionCodeType.SwapWithIllusion:
				action = new SwapWithIllusionAction();
				break;
			case EntityActionData.ActionCodeType.SpecialAbility:
				action = new SpecialAbilityAction();
				break;
			case EntityActionData.ActionCodeType.DeployDrone:
				action = new DeployDroneAction();
				break;
			case EntityActionData.ActionCodeType.Escort:
				action = new EscortAction();
				break;
			default:
				Debug.LogError("Missing entree in TurnManager.CreateAction for type \"" + _actionData.codeType + "\"");
				break;
		}

		return action;
	}

	public void RegisterAction ( int _entityID, AEntityAction _action, Entity.EntityState _state )
	{
		if (!hasModActionSelected)
			AddAction(_entityID, _action, _state);
		else if (EntityActionDisplay.SelectedDisplay != null)
			ReplaceModActionOf(EntityActionDisplay.SelectedDisplay.RecordedAction, _action, _state);
		else
		{
			m_currentEntityModAction = _action;
			hasModActionSelected = false;
		}
	}

	private void ReplaceModActionOf ( RecordedAction _host, AEntityAction _modAction, Entity.EntityState _state )
	{
		if (_host.freeAction != null && _host.freeAction != _modAction)
			_host.freeAction.CancelAction();

		if (m_currentActionTargetTiles.Count > 0)
			WriteCurrentTargetTilesInto(_modAction);
		m_currentActionTargetTiles.Clear();
		_host.freeAction = _modAction;
		_host.freeActionType = _modAction.enumID;
		_host.entityState = _state;
		onActionTargetsChanged?.Invoke();
	}

	public bool AddAction ( int _entityID, EntityActionEnumID _actionType, Entity.EntityState _state, string _linkedEquipmentID )
	{
		return AddAction(_entityID, GetAction(_actionType, _entityID, _linkedEquipmentID, GetNextActionStartTime(_entityID)), _state);
	}

	public bool AddAction ( int _entityID, AEntityAction _action, Entity.EntityState _state )
	{
		return RegisterActionAndMod(_entityID, _action, m_currentEntityModAction, _state);
	}

	public bool RegisterActionAndMod ( int _entityID, AEntityAction _action, AEntityAction _modAction, Entity.EntityState _state )
	{
		CloseFacingPickerOf(_entityID);
		if (!m_recordedActionInput.ContainsKey(_entityID))
			m_recordedActionInput.Add(_entityID, new());

		if (m_remainingActionToken[_entityID] < Mathf.Max(1, _action.TotalDuration))
			return false;

		if (m_currentActionTargetTiles.Count > 0)
			WriteCurrentTargetTilesInto(_action);
		m_currentActionTargetTiles.Clear();

		AEntityAction modAction = _modAction is SpecialAbilityAction && !_action.Data.CanCarrySpecialAbility(_modAction.Data) ? null : _modAction;
		RecordedAction recordedAction = new(_action, _state);
		if (modAction != null)
			recordedAction.AddActionMod(modAction);
		if (modAction == m_currentEntityModAction || m_currentEntityModAction is not SpecialAbilityAction)
			m_currentEntityModAction = null;

		m_recordedActionInput[_entityID].Enqueue(recordedAction);
		m_remainingActionToken[_entityID] -= _action.TotalDuration;

		TrackedEventCheck();

		LogConsole.AddLog("Add " + _action.ToString() + " action to queue.", LogConsole.LogEventType.InputPhase);
		onActionAdded?.Invoke(recordedAction);
		return true;
	}

	public void RemoveActionFrom ( RecordedAction _actionToStartRemoveFrom, int _recordedActionPositionInQueue )
	{
		if (!m_recordedActionInput.ContainsKey(_actionToStartRemoveFrom.performingEntityID)
			|| m_recordedActionInput[_actionToStartRemoveFrom.performingEntityID].Count <= _recordedActionPositionInQueue)
			return;

		CloseFacingPickerOf(_actionToStartRemoveFrom.performingEntityID);

		List<RecordedAction> actionQueue = m_recordedActionInput[_actionToStartRemoveFrom.performingEntityID].ToList();
		if (actionQueue[_recordedActionPositionInQueue].isLocked)
			return;

		for (int i = actionQueue.Count - 1; i >= _recordedActionPositionInQueue; i--)
		{
			actionQueue[i].action.CancelAction();
			m_remainingActionToken[_actionToStartRemoveFrom.performingEntityID] += actionQueue[i].action.TotalDuration;
			actionQueue.RemoveAt(i);
		}

		if (actionQueue.Count > 0)
			m_recordedActionInput[_actionToStartRemoveFrom.performingEntityID] = new Queue<RecordedAction>(actionQueue);
		else
			m_recordedActionInput.Remove(_actionToStartRemoveFrom.performingEntityID);

		if (EntityActionDisplay.SelectedDisplay != null && !IsQueued(EntityActionDisplay.SelectedDisplay.RecordedAction.action))
			EntityActionDisplay.SelectedDisplay.Deselect();

		if (m_currentEntityAction != null && !IsQueued(m_currentEntityAction))
			m_currentEntityAction.timeAtStart = GetNextActionStartTime(_actionToStartRemoveFrom.performingEntityID);

		onActionRemoved?.Invoke(_actionToStartRemoveFrom);

		TrackedEventCheck();
		RefreshActionDisplay(_actionToStartRemoveFrom.performingEntityID, true);
	}

	public AEntityAction GetActionPerformedAtTick ( int _entityID )
	{
		return GetRecordedActionPerformedAtTick(_entityID)?.action;
	}

	public AEntityAction GetActionInProgressOf ( int _entityID )
	{
		RecordedAction queued = m_actionsToPlay.TryGetValue(_entityID, out Queue<RecordedAction> queue) && queue != null && queue.Count > 0
			&& queue.Peek().action.timeAtStart <= currentTick ? queue.Peek() : null;
		RecordedAction beingDone = m_actionsBeingDone.TryGetValue(_entityID, out Tuple<RecordedAction, bool> tuple) ? tuple?.Item1 : null;

		return (currentPhase == TurnPhase.Calculating ? queued ?? beingDone : beingDone ?? queued)?.action;
	}

	public int GetEntityPositionAtEndOfTick ( Entity _entity )
	{
		AEntityAction action = GetActionPerformedAtTick(_entity.ID);
		if (action == null)
			return _entity.Displacement.Coordinates.ID;

		int tickStartID = _entity.GetTileAtCurrentTickStart();
		return action.positionAtActionEndID != action.supposedPositionAtActionStartID || action.DoesLeaveTileThisTick(tickStartID)
			? action.positionAtActionEndID
			: tickStartID;
	}

	private RecordedAction GetRecordedActionPerformedAtTick ( int _entityID )
	{
		if (currentPhase == TurnPhase.Calculating)
			return FindQueuedActionPerformedAtTick(_entityID) ?? FindActionBeingDonePerformedAtTick(_entityID);

		return FindActionBeingDonePerformedAtTick(_entityID) ?? FindQueuedActionPerformedAtTick(_entityID);
	}

	private RecordedAction FindQueuedActionPerformedAtTick ( int _entityID )
	{
		if (!m_actionsToPlay.ContainsKey(_entityID) || m_actionsToPlay[_entityID] == null)
			return null;

		foreach (RecordedAction recordedAction in m_actionsToPlay[_entityID])
		{
			if (recordedAction.action.IsPerformingAtTick(currentTick))
				return recordedAction;
		}

		return null;
	}

	private RecordedAction FindActionBeingDonePerformedAtTick ( int _entityID )
	{
		if (!m_actionsBeingDone.ContainsKey(_entityID) || m_actionsBeingDone[_entityID] == null)
			return null;

		RecordedAction actionBeingDone = m_actionsBeingDone[_entityID].Item1;
		return actionBeingDone.action.IsPerformingAtTick(currentTick) ? actionBeingDone : null;
	}

	public bool IsEntityLeavingTileThisTick ( int _entityID, int _tileID )
	{
		if (m_actionsToPlay.ContainsKey(_entityID) && m_actionsToPlay[_entityID] != null)
		{
			foreach (RecordedAction recordedAction in m_actionsToPlay[_entityID])
			{
				if (recordedAction.action.IsPerformingAtTick(currentTick) && recordedAction.action.DoesLeaveTileThisTick(_tileID))
					return true;
			}
		}

		if (m_actionsBeingDone.ContainsKey(_entityID) && m_actionsBeingDone[_entityID] != null)
		{
			AEntityAction actionBeingDone = m_actionsBeingDone[_entityID].Item1.action;
			if (actionBeingDone.IsPerformingAtTick(currentTick) && actionBeingDone.DoesLeaveTileThisTick(_tileID))
				return true;
		}

		return false;
	}

	public int GetLastRegisteredPositionOfEntity ( int _entityID )
	{
		RecordedAction lastRecordedAction = GetLastRecordedAction(_entityID);
		return lastRecordedAction == null
			? GameManager.Instance.GetEntityFromID(_entityID).Displacement.Coordinates.ID
			: lastRecordedAction.action.positionAtActionEndID;
	}

	public int GetLastRegisteredOrientationOfEntity(int _entityID )
	{
		return GetPlannedOrientationOf(_entityID);
	}

	private void TrackedEventCheck ()
	{
		foreach (KeyValuePair<int, TrackedEntityEvents> pair in m_trackedEventsPerEntity)
		{
			pair.Value.ResetAllValues();

			if (!m_recordedActionInput.ContainsKey(pair.Key))
				continue;

			foreach (RecordedAction recordedAction in m_recordedActionInput[pair.Key])
			{
				EntityActionData.ActionType actionType = recordedAction.action.Data.type;
				if (actionType == EntityActionData.ActionType.Movement)
				{
					pair.Value.firstTimeEntityMoved = recordedAction.action.timeAtStart;
					pair.Value.traveledTileCountThisTurn++;
				}
				if (actionType == EntityActionData.ActionType.DistanceAttack || actionType == EntityActionData.ActionType.MeleeAttack)
					pair.Value.firstTimeEntityAttacked = recordedAction.action.timeAtStart;
				pair.Value.usedActionThisTurn.Add(recordedAction.type);
			}
		}
	}

	public void RefreshActionDisplay ( int? _selectedEntityID, bool _isResetingAction, int _specificTokenCount = -1 )
	{
		PlayerController.Instance.ClearActionOnTileDisplay();
		PlayerController.Instance.ClearGhostActionOnTileDisplay();
		PlayerController.Instance.ClearGhostEntitiesAndItems();
		PlayerController.Instance.ClearAoEPreviewOutlines();

		AEntityAction editedAction = GetSelectedDisplayAction();
		if (_isResetingAction && editedAction != null && editedAction == m_currentEntityAction)
			AnnounceSelectedAction(editedAction);
		else if (_selectedEntityID.HasValue && _isResetingAction && EntityActionDisplay.SelectedDisplay == null)
			SelectDefaultMovementOf(GameManager.Instance.GetEntityFromID(_selectedEntityID.Value));

		AEntityAction currentSelectedAction = EntityActionDisplay.SelectedDisplay != null ? GetSelectedDisplayAction() : m_currentEntityAction;

		foreach (int entityID in m_recordedActionInput.Keys)
		{
			int totalCost = 0;
			Entity entity = GameManager.Instance.GetEntityFromID(entityID);
			Tile lastRecordedPosition = entity.Displacement.Coordinates.GetTile();
			int plannedOrientation = entity.Displacement.CurrentOrientation;
			int lastRecordedOrientation = plannedOrientation;
			int ghostTokenCount = _specificTokenCount == -1 && entityID == _selectedEntityID && EntityActionDisplay.SelectedDisplay == null
				? int.MaxValue : _specificTokenCount;
			bool showsActionGhosts = currentPhase == TurnPhase.Recording && entity.IsAlliedTo(GameManager.Instance.PlayerID);
			List<ActionGhostGroup> ghostGroups = new();
			RecordedAction previousAction = null;

			foreach (RecordedAction recordedAction in m_recordedActionInput[entityID])
			{
				totalCost += recordedAction.action.TotalDuration;
				recordedAction.action.Display(recordedAction);

				int movementFacing = GetFacingAfterMovementOf(recordedAction, plannedOrientation);
				if (movementFacing != plannedOrientation)
					RotationActionDisplay.ShowMovementTurn(entityID, GridManager.Instance.Tiles[recordedAction.action.supposedPositionAtActionStartID], plannedOrientation, movementFacing);

				if (recordedAction.HasFreeAction)
					recordedAction.freeAction.Display(recordedAction);

				plannedOrientation = GetPlannedOrientationAfter(recordedAction, plannedOrientation);
				if (showsActionGhosts && HasActionGhost(recordedAction.action) && TryGetActionGhostPose(recordedAction.action, plannedOrientation, out Tile ghostTile, out int ghostOrientation))
					AddToActionGhostGroups(ghostGroups, recordedAction, previousAction, ghostTile, ghostOrientation);
				previousAction = recordedAction;

				if (ghostTokenCount != -1 && totalCost <= ghostTokenCount)
				{
					lastRecordedPosition = GridManager.Instance.Tiles[recordedAction.action.positionAtActionEndID];
					lastRecordedOrientation = plannedOrientation;
				}
			}

			for (int i = 0; i < ghostGroups.Count; i++)
			{
				ghostGroups[i].slotCount = ghostGroups.Count(_group => _group.tile == ghostGroups[i].tile);
				PlayerController.Instance.ShowActionGhost(entity, i, ghostGroups[i], entityID != _selectedEntityID || IsOutOfFocus(ghostGroups[i]));
			}

			if (_selectedEntityID.HasValue)
			{
				Tile ghostPosition = EntityActionDisplay.SelectedDisplay != null && entityID == _selectedEntityID.Value
					? GridManager.Instance.Tiles[EntityActionDisplay.SelectedDisplay.RecordedAction.action.positionAtActionEndID]
					: lastRecordedPosition;

				if (!ghostGroups.Exists(_group => _group.tile == ghostPosition))
					PlayerController.Instance.AddGhostEntityAt(entity, ghostPosition, lastRecordedOrientation);
			}
		}

		if (_selectedEntityID.HasValue && _specificTokenCount != -1 && currentSelectedAction != null)
		{
			currentSelectedAction.DisplayAoEPreviewOnHoveredTile();
			currentSelectedAction.GhostDisplay(CurrentStateTypeSelected);
		}

		PlayerController.Instance.RedrawTargetOutlines();
		PlayerController.Instance.RefreshTargetMarkers();
		PlayerController.Instance.RefreshAimedTargets(_selectedEntityID.HasValue && _specificTokenCount != -1 ? currentSelectedAction : null);
		DrawFacingPicker();
	}

	[Button]
	public void StartInputPhase ()
	{
		currentTick = 0;
		currentPhase = TurnPhase.Recording;
		FaceClosestEnemiesAfterRound();
		if (!GameManager.Instance.IsOnline)
			GameManager.Instance.RespawnDeadMatchUnits();
		LogConsole.AddLog("Start Input phase", LogConsole.LogEventType.DebugSys);

		m_remainingActionToken.Clear();
		m_recordedActionInput.Clear();
		GameManager.Instance.DiscardPendingItems();
		foreach (EntityAnchor anchor in GameManager.Instance.PlayersEntityAnchor)
		{
			anchor.DiscardPendingInvocations();
			foreach (Entity entity in anchor.Entities)
			{
				m_remainingActionToken.Add(entity.ID, GameConfig.current.game.actionTokenPerRound);
			}
		}

		foreach (TrackedEntityEvents trackedEvents in m_trackedEventsPerEntity.Values)
			trackedEvents.ResetAllValues();

		m_roundCount++;
		LogConsole.AddLog(string.Format(LocalizationManager.Instance.Get(LocalizationKey.log_round), m_roundCount), LogConsole.LogEventType.Round);
		GridManager.Instance.RefreshDetections();

		onStartInputPhase?.Invoke();

		if (GameManager.Instance.IsOnline && GameManager.Instance.Lobby.IsServer)
			NetworkTaskOrchestrator.Instance.LaunchClientTask("InputPhase", EndInputPhase);
	}

	private void FaceClosestEnemiesAfterRound ()
	{
		foreach (KeyValuePair<int, Entity.EntityState> lastState in m_stateOfLastPlayedAction)
		{
			if (lastState.Value != Entity.EntityState.Patroling && lastState.Value != Entity.EntityState.Fleeing)
				continue;

			if (m_entitiesHoldingFacingOrder.Contains(lastState.Key))
				continue;

			if (GameManager.Instance.GetEntityFromID(out Entity entity, lastState.Key))
				entity.AI.FaceClosestVisibleEnemy();
		}

		m_stateOfLastPlayedAction.Clear();
		m_entitiesHoldingFacingOrder.Clear();
	}

	private void TrackFacingOrder ( RecordedAction _recordedAction, bool _doesPlayFreeAction )
	{
		if (_doesPlayFreeAction && _recordedAction.freeAction is RotateEntityAction { isFacingOrder: true })
			m_entitiesHoldingFacingOrder.Add(_recordedAction.performingEntityID);
		else if (_recordedAction.action.Data.codeType != EntityActionData.ActionCodeType.Wait)
			m_entitiesHoldingFacingOrder.Remove(_recordedAction.performingEntityID);
	}

	public void ClosePlayerInput ()
	{
		CloseFacingPicker(false);
		m_currentEntityModAction = null;

		//A half picked action leaves its tiles here, and the next AddAction takes them for its own - which
		//would hand the bot's first action the tiles the player was still choosing.
		m_currentActionTargetTiles.Clear();
	}

	[Button]
	public void EndInputPhase ()
	{
		ClosePlayerInput();
		ApplyReceivedPlans();
		currentPhase = TurnPhase.Calculating;
		StartTurn();
	}

	public void ReceivePlan ( RecordedEntityActionsContainer[] _plan )
	{
		m_receivedPlan = _plan;
	}

	private static bool IsPlannedByOpponent ( int _entityID )
	{
		return GameManager.Instance.GetEntityFromID(out Entity entity, _entityID) && !entity.IsAlliedTo(GameManager.Instance.PlayerID);
	}

	private void ApplyReceivedPlans ()
	{
		foreach (RecordedAction recordedAction in m_receivedPlan.SelectMany(container => container.actions))
			if (IsPlannedByOpponent(recordedAction.performingEntityID))
				recordedAction.action.OnPlanReceived();

		foreach (RecordedEntityActionsContainer container in m_receivedPlan)
			if (IsPlannedByOpponent(container.entityId))
				m_recordedActionInput[container.entityId] = new(container.actions.Where(recordedAction => recordedAction.performingEntityID == container.entityId));

		m_receivedPlan = Array.Empty<RecordedEntityActionsContainer>();
	}

	#endregion

	#region Play phase

	[Button]
	public void StartTurn ()
	{
		LogConsole.AddLog("Start turn", LogConsole.LogEventType.DebugSys);
		m_actionsToPlay.Clear();
		m_actionsBeingDone.Clear();
		currentTick = 0;

		StartNextRoundTick();
	}

	private void StartNextRoundTick ()
	{
		m_currentTickStartTime = Time.time;
		LogConsole.AddLog("Start tick " + currentTick, LogConsole.LogEventType.DebugSys);
		GridManager.Instance.RefreshDetections();

		foreach (int entityID in new List<int>(m_recordedActionInput.Keys))
		{
			if (m_actionsToPlay.ContainsKey(entityID))
				continue;

			Queue<RecordedAction> recordedActions = m_recordedActionInput[entityID];
			Queue<RecordedAction> actionsPlayedThisRound = new();
			m_actionsToPlay.Add(entityID, actionsPlayedThisRound);
			int totalCost = 0;
			while (totalCost < 1 && recordedActions.Count > 0)
			{
				RecordedAction recordedAction = recordedActions.Dequeue();
				LogConsole.AddLog(GameManager.Instance.GetEntityFromID(entityID).Data.name + " will play new action this tick " + recordedAction.action.ToString(), LogConsole.LogEventType.ActionResolution);
				actionsPlayedThisRound.Enqueue(recordedAction);
				totalCost += Mathf.Max(1, recordedAction.action.TotalDuration);
			}

			if (recordedActions.Count == 0)
				m_recordedActionInput.Remove(entityID);
		}

		currentPhase = TurnPhase.Calculating;
		GridManager.Instance.StartNewPhase(currentTick);

		StartTickOfPlacedItems();

		foreach (int entityID in new List<int>(m_actionsToPlay.Keys))
		{
			if (!m_actionsToPlay.TryGetValue(entityID, out Queue<RecordedAction> actionsToCheck))
				continue;

			Entity entity = GameManager.Instance.GetEntityFromID(entityID);
			Queue<RecordedAction> returnActionToPlayThisRound = new();
			foreach (RecordedAction recordedAction in actionsToCheck)
			{
				EntityAIPlugin.CheckActionResultInfo resultInfo = entity.AI.CheckAction(recordedAction);

				if (entity.IsAlliedTo(GameManager.Instance.PlayerID) && resultInfo.isActionChanging && resultInfo.replacementReasonTxt != null)
					LogConsole.AddLog(resultInfo.replacementReasonTxt, LogConsole.LogEventType.AICheck);

				if (recordedAction.action.lifetime > 0 || !resultInfo.isActionChanging)
				{
					if (recordedAction.action.IsPerformingAtTick(currentTick))
						recordedAction.action.ConflictCheckPrewarm();

					returnActionToPlayThisRound.Enqueue(recordedAction);
				}
				else
				{
					if (resultInfo.replacedAction != recordedAction.action)
						recordedAction.action.CancelAction();
					if (recordedAction.freeAction != null && recordedAction.freeAction != resultInfo.replacedFreeAction)
						recordedAction.freeAction.CancelAction();
					if (resultInfo.replacedFreeAction != null)
						resultInfo.replacedFreeAction.OnModActionAdded(resultInfo.replacedAction);
					if (recordedAction.freeAction is SpecialAbilityAction && resultInfo.replacedFreeAction != recordedAction.freeAction && entity.IsAlliedTo(GameManager.Instance.PlayerID))
						LogConsole.AddLog(string.Format(LocalizationManager.Instance.Get(LocalizationKey.log_ability_not_activated), LogConsole.Unit(entity), LogConsole.ActionName(recordedAction.freeAction.Data.GetLocalizedName()))
							, LogConsole.LogEventType.ActionResolution, null, entity);

					resultInfo.replacedAction.wasReplacedByAI = true;

					if (resultInfo.replacedAction.IsPerformingAtTick(currentTick))
						resultInfo.replacedAction.ConflictCheckPrewarm();

					returnActionToPlayThisRound.Enqueue(new RecordedAction(resultInfo.replacedAction, recordedAction.entityState, resultInfo.replacedFreeAction));
				}
			}

			m_actionsToPlay[entityID] = returnActionToPlayThisRound;
		}

		StartActionsOfTick();

		IsResolvingConflicts = true;
		try
		{
			int currentIteration = 0;
			int maxIterations = 2 * m_actionsToPlay.Count + 2;
			m_recordedConflict = CheckForConflicts();
			while (m_recordedConflict.Count > 0 && currentIteration++ < maxIterations)
			{
				m_recordedConflict = ResolveConflicts();
				if (m_recordedConflict.Count == 0)
					m_recordedConflict = CheckForConflicts();
			}

			YieldClaimedTilesToMovers();
		}
		finally
		{
			IsResolvingConflicts = false;
		}

		foreach (RecordedAction actionInConflict in m_recordedConflict)
			Debug.LogError("This action conflict cannot be resolved: " + actionInConflict.type);

		foreach (int entityID in m_actionsToPlay.Keys)
		{
			foreach (RecordedAction recordedAction in m_actionsToPlay[entityID])
			{
				if (!recordedAction.action.IsPerformingAtTick(currentTick))
					continue;

				recordedAction.action.orientationAtPerform = GetOrientationAtPerformOf(recordedAction);
				recordedAction.action.PerformingEntity.ClaimStatusCharges(recordedAction.action);
				recordedAction.action.Prepare(recordedAction.entityState);
			}
		}

		List<RecordedAction> sentryShots = PrepareSentryShots();
		if (GameManager.Instance.IsOnline)
		{
			NetworkTaskOrchestrator.Instance.LaunchClientTask("PlayPhase", EndRoundTick);
			m_networkedTurnSystem.PlayTickClientRPC(GetTickResolution(sentryShots));
		}

		PlayThisRoundActions();
	}

	private static void StartTickOfPlacedItems ()
	{
		foreach (Item item in GameManager.Instance.Items.ToArray())
		{
			if (item != null && item.IsPlaced)
				item.Data.OnActionTickStart(currentTick, item.LinkedData, item);
		}
	}

	private static List<RecordedAction> PrepareSentryShots ()
	{
		List<RecordedAction> shots = new();
		foreach (EntityAnchor anchor in GameManager.Instance.PlayersEntityAnchor)
			foreach (Entity entity in anchor.Entities)
				foreach (Weapon weapon in entity.Equipment.Weapons.Values)
					if (weapon is DroneWeapon drone && drone.PrepareSentryShot() is AttackAction shot)
						shots.Add(new(shot, entity.State));

		return shots;
	}

	private TickResolution GetTickResolution ( List<RecordedAction> _sentryShots )
	{
		List<RecordedEntityActionsContainer> entityActions = new();
		foreach (KeyValuePair<int, Queue<RecordedAction>> pair in m_actionsToPlay)
			if (GameManager.Instance.GetEntityFromID(out Entity entity, pair.Key) && !entity.IsPendingInvocation)
				entityActions.Add(new() { entityId = pair.Key, actions = pair.Value.ToArray() });

		return new() { tick = currentTick, entityActions = entityActions.ToArray(), sentryShots = _sentryShots.ToArray(), entities = GetSnapshots() };
	}

	private static Entity.Snapshot[] GetSnapshots ()
	{
		return GameManager.Instance.PlayersEntityAnchor.SelectMany(anchor => anchor.Entities).Where(entity => entity != null).Select(entity => entity.GetSnapshot()).ToArray();
	}

	public void ReconcileWith ( Entity.Snapshot[] _hostEntities )
	{
		foreach (Entity.Snapshot hostEntity in _hostEntities)
			if (GameManager.Instance.GetEntityFromID(out Entity entity, hostEntity.entityID))
				entity.ReconcileWith(hostEntity);
	}

	public void PlayResolution ( TickResolution _resolution )
	{
		currentTick = _resolution.tick;
		currentPhase = TurnPhase.Calculating;
		m_actionsToPlay.Clear();
		m_actionsBeingDone.Clear();
		GridManager.Instance.RefreshDetections();
		GridManager.Instance.StartNewPhase(currentTick);
		StartTickOfPlacedItems();

		foreach (RecordedEntityActionsContainer container in _resolution.entityActions)
		{
			if (GameManager.Instance.GetEntityFromID(container.entityId) != null)
				m_actionsToPlay[container.entityId] = new(container.actions);
			else
				Debug.LogError("Desync: the host plays actions for unit " + container.entityId + ", unknown to this player.");
		}

		List<RecordedAction> tickActions = m_actionsToPlay.Values.SelectMany(actions => actions).ToList();
		foreach (RecordedAction recordedAction in tickActions)
			recordedAction.action.PerformingEntity.ReplayActionStart(recordedAction);

		ReconcileWith(_resolution.entities);
		GridManager.Instance.RegisterEntitiesOnTheirTiles();

		foreach (RecordedAction recordedAction in tickActions)
			if (recordedAction.action.IsPerformingAtTick(currentTick))
				recordedAction.action.ReplayPreparation();

		foreach (RecordedAction shot in _resolution.sentryShots)
			(shot.action.PerformingEntity.Equipment.Weapons[shot.action.linkedEquipmentId] as DroneWeapon).SetPreparedShot(shot.action as AttackAction);

		PlayThisRoundActions();
	}

	private void StartActionsOfTick ()
	{
		foreach (int entityID in new List<int>(m_actionsToPlay.Keys))
		{
			if (!m_actionsToPlay.TryGetValue(entityID, out Queue<RecordedAction> queue))
				continue;

			foreach (RecordedAction recordedAction in queue)
			{
				AEntityAction action = recordedAction.action;
				Entity performer = action.timeAtStart == currentTick && action.lifetime == 0 ? action.PerformingEntity : null;
				if (performer == null || performer.Equipment.IsDead)
					continue;

				performer.TryActivateSpecialAbility(recordedAction);
				performer.ClaimStatusCharges(action);
			}
		}
	}

	private List<RecordedAction> CheckForConflicts ()
	{
		List<RecordedAction> conflicts = new();
		foreach (int entity in m_actionsToPlay.Keys)
		{
			foreach (RecordedAction action in m_actionsToPlay[entity])
			{
				if (!action.action.IsPerformingAtTick(currentTick))
					continue;

				bool wasPairedWithAnotherAction = false;
				foreach (int otherEntity in m_actionsToPlay.Keys)
				{
					if (entity == otherEntity) continue;

					foreach (RecordedAction otherAction in m_actionsToPlay[otherEntity])
					{
						if (!otherAction.action.IsPerformingAtTick(currentTick))
							continue;

						wasPairedWithAnotherAction = true;
						AEntityAction.ActionConflictResultInfo resultInfo = action.action.CheckConflict(otherAction.action);
						if (resultInfo.isFirstActionConflicted)
							RecordConflict(conflicts, action);
						else if (resultInfo.isSecondActionConflicted)
							RecordConflict(conflicts, otherAction);
					}
				}

				if (!wasPairedWithAnotherAction && action.action.ConflictCheckAlone())
					RecordConflict(conflicts, action);
			}
		}

		return conflicts;
	}

	private static void RecordConflict ( List<RecordedAction> _conflicts, RecordedAction _conflict )
	{
		if (_conflicts.Contains(_conflict))
			return;

		LogConsole.AddLog("Conflict detected: [" + _conflict.action.ToString() + "]", LogConsole.LogEventType.ActionConflict);
		_conflicts.Add(_conflict);
	}

	private List<RecordedAction> ResolveConflicts ()
	{
		List<RecordedAction> remainingConflict = new();

		foreach (RecordedAction conflictedAction in m_recordedConflict)
		{
			bool wasPairedWithAnotherAction = false;
			foreach (int otherEntity in m_actionsToPlay.Keys)
			{
				if (conflictedAction.performingEntityID == otherEntity) continue;

				foreach (RecordedAction otherAction in m_actionsToPlay[otherEntity])
				{
					if (!otherAction.action.IsPerformingAtTick(currentTick))
						continue;

					wasPairedWithAnotherAction = true;
					AEntityAction.ActionConflictResultInfo resultInfo = conflictedAction.action.CheckConflict(otherAction.action, false);
					if (resultInfo.isFirstActionConflicted)
						RecordConflict(remainingConflict, conflictedAction);
					else if (resultInfo.isSecondActionConflicted)
						RecordConflict(remainingConflict, otherAction);
				}
			}

			if (!wasPairedWithAnotherAction && conflictedAction.action.ConflictCheckAlone(false))
				RecordConflict(remainingConflict, conflictedAction);
		}

		return remainingConflict;
	}

	private void YieldClaimedTilesToMovers ()
	{
		foreach (int claimerID in m_actionsToPlay.Keys)
		{
			if (GetActionPerformedAtTick(claimerID) is not SpecialAction claim)
				continue;

			foreach (int moverID in m_actionsToPlay.Keys)
			{
				if (moverID != claimerID && GetActionPerformedAtTick(moverID) is AEntityAction mover)
					claim.YieldTileIfEnteredBy(mover);
			}
		}
	}

	public void PlayThisRoundActions ()
	{
		m_tickPlayStartTime = Time.time;
		onNewRoundStart?.Invoke();
		currentPhase = TurnPhase.Playing;
		List<int> entityIDs = new(m_actionsToPlay.Keys);

		foreach (int entityID in entityIDs)
		{
			if (m_actionsToPlay.ContainsKey(entityID) && m_actionsToPlay[entityID] != null && m_actionsToPlay[entityID].Count > 0
				&& m_actionsToPlay[entityID].Peek().action.timeAtStart <= currentTick)
			{
				RecordedAction action = m_actionsToPlay[entityID].Dequeue();
				if (!m_actionsBeingDone.ContainsKey(entityID))
					m_actionsBeingDone.Add(entityID, new Tuple<RecordedAction, bool>(action, false));
				else
					m_actionsBeingDone[entityID] = new Tuple<RecordedAction, bool>(action, false);
			}
		}

		if (m_actionsBeingDone.Count == 0)
		{
			TryEndRoundTick();
			return;
		}

		foreach (Tuple<RecordedAction, bool> tuple in m_actionsBeingDone.Values.ToArray())
		{
			PlayActionTick(tuple.Item1);
		}
	}

	private bool DoesPlayFreeActionAtTick ( RecordedAction _recordedAction )
	{
		return _recordedAction.HasFreeAction && _recordedAction.freeAction is not SpecialAbilityAction
			&& _recordedAction.freeAction.lifetime < _recordedAction.freeAction.TotalDuration
			&& _recordedAction.action.IsPerformingAtTick(currentTick);
	}

	private int GetOrientationAtPerformOf ( RecordedAction _recordedAction )
	{
		Entity performingEntity = GameManager.Instance.GetEntityFromID(_recordedAction.performingEntityID);
		int currentOrientation = performingEntity == null ? -1 : performingEntity.Displacement.CurrentOrientation;

		if (!DoesPlayFreeActionAtTick(_recordedAction) || !_recordedAction.freeAction.IsPlayedFirst)
			return currentOrientation;

		return _recordedAction.freeAction is RotateEntityAction rotateAction
			&& rotateAction.targetedOrientationID != null
			&& rotateAction.targetedOrientationID.Length > rotateAction.lifetime
			? rotateAction.targetedOrientationID[rotateAction.lifetime]
			: currentOrientation;
	}

	private void PlayActionTick ( RecordedAction _recordedAction )
	{
		m_stateOfLastPlayedAction[_recordedAction.performingEntityID] = _recordedAction.entityState;
		if (GameManager.Instance.GetEntityFromID(out Entity performer, _recordedAction.performingEntityID))
			performer.EarnSpecialAbilityPoint(_recordedAction.action);
		bool doesPlayFreeAction = DoesPlayFreeActionAtTick(_recordedAction);
		bool isFreeActionPlayedFirst = doesPlayFreeAction && _recordedAction.freeAction.IsPlayedFirst;

		_recordedAction.action.doesFreeActionOwnFacing = isFreeActionPlayedFirst && EntityActionData.IsRotationAction(_recordedAction.freeAction.enumID);
		_recordedAction.action.tickTimeReserve = doesPlayFreeAction && !isFreeActionPlayedFirst
			? Mathf.Min(GameConfig.current.game.entityRotationDuration, TickDuration * .5f) : 0f;
		TrackFacingOrder(_recordedAction, doesPlayFreeAction);

		if (doesPlayFreeAction)
		{
			if (isFreeActionPlayedFirst)
			{
				_recordedAction.freeAction.onEndTick = ( performingEntity, didEndAction ) =>
				{
					_recordedAction.action.onEndTick = OnActionEndTick;
					_recordedAction.action.PerformTick(_recordedAction.entityState);
				};
				_recordedAction.freeAction.PerformTick(_recordedAction.entityState);
			}
			else
			{
				_recordedAction.action.onEndTick = ( performingEntityID, didEndMainAction ) =>
				{
					Entity performer = GameManager.Instance.GetEntityFromID(performingEntityID);
					if (performer == null || performer.Equipment.IsDead)
					{
						OnActionEndTick(performingEntityID, didEndMainAction);
						return;
					}

					_recordedAction.freeAction.onEndTick = ( entityID, _ ) => OnActionEndTick(entityID, didEndMainAction);
					_recordedAction.freeAction.PerformTick(_recordedAction.entityState);
				};
				_recordedAction.action.PerformTick(_recordedAction.entityState);
			}
		}
		else
		{
			_recordedAction.action.onEndTick = OnActionEndTick;
			_recordedAction.action.PerformTick(_recordedAction.entityState);
		}
	}

	private void OnActionEndTick ( int _performingEntityID, bool _didEndAction )
	{
		bool hasQueuedAction = _didEndAction && m_actionsToPlay.ContainsKey(_performingEntityID)
			&& m_actionsToPlay[_performingEntityID] != null && m_actionsToPlay[_performingEntityID].Count > 0;

		if (hasQueuedAction && m_actionsToPlay[_performingEntityID].Peek().action.timeAtStart <= currentTick)
		{
			RecordedAction action = m_actionsToPlay[_performingEntityID].Dequeue();
			m_actionsBeingDone[_performingEntityID] = new(action, false);
			PlayActionTick(action);
		}
		else if (hasQueuedAction)
		{
			Debug.LogWarning("entity " + _performingEntityID + " has " + m_actionsToPlay[_performingEntityID].Count
				+ " action(s) queued starting at tick " + m_actionsToPlay[_performingEntityID].Peek().action.timeAtStart
				+ " while current tick is " + currentTick);
			m_actionsBeingDone.Remove(_performingEntityID);
			TryEndRoundTick();
		}
		else
		{
			if (_didEndAction)
			{
				m_actionsToPlay.Remove(_performingEntityID);
				m_actionsBeingDone.Remove(_performingEntityID);
			}
			else
			{
				if (!m_actionsBeingDone.ContainsKey(_performingEntityID))
				{
					TryEndRoundTick();
					return;
				}

				if (!m_actionsToPlay.ContainsKey(_performingEntityID))
					m_actionsToPlay.Add(_performingEntityID, new());
				else
					m_actionsToPlay[_performingEntityID].Clear();

				RecordedAction action = m_actionsBeingDone[_performingEntityID].Item1;
				m_actionsToPlay[_performingEntityID].Enqueue(action);
				m_actionsBeingDone[_performingEntityID] = new(action, true);
			}

			TryEndRoundTick();
		}
	}

	private void TryEndRoundTick ()
	{
		bool areAllActionPerformed = true;
		foreach (int playerID in m_actionsBeingDone.Keys)
		{
			if (m_actionsBeingDone[playerID].Item2 == false)
				areAllActionPerformed = false;
		}

		if (areAllActionPerformed && m_inPlayEventBeingDone.Count == 0)
		{
			if (DelayTickEnd())
				return;

			if (!GameManager.Instance.IsOnline)
			{
				EndRoundTick();
			}
			else
			{
				LogConsole.AddLog("Client ended tick", LogConsole.LogEventType.DebugSys);
				NetworkTaskOrchestrator.Instance.NotifyTaskEndToServerRPC("PlayPhase");
			}
		}
	}

	private bool DelayTickEnd ()
	{
		if (m_tickEndDelay != null)
			return true;

		float remaining = TickDuration - (Time.time - m_tickPlayStartTime);
		if (remaining <= c_tickEndTolerance)
			return false;

		m_tickEndDelay = DOVirtual.DelayedCall(remaining, () =>
		{
			m_tickEndDelay = null;
			if (currentPhase == TurnPhase.Playing)
				TryEndRoundTick();
		});
		return true;
	}

	public void NotifyTickCompletionIfDone ()
	{
		if (currentPhase == TurnPhase.Playing)
			TryEndRoundTick();
	}

	public void AddGameEvent ( RecordedEvent _newGameEvent )
	{
		_newGameEvent.onEventFinished += OnGameEventEnded;
		m_inPlayEventBeingDone.Add(_newGameEvent);
	}

	private void OnGameEventEnded ( RecordedEvent _event )
	{
		m_inPlayEventBeingDone.Remove(_event);
		TryEndRoundTick();
	}

	private void EndRoundTick ()
	{
		if (currentPhase != TurnPhase.Playing)
			return;

		LogConsole.AddLog("Server ended tick " + currentTick, LogConsole.LogEventType.DebugSys);

		bool isRoundOver = m_recordedActionInput.Keys.Count == 0 || currentTick >= GameConfig.current.game.actionTokenPerRound - 1;
		if (isRoundOver)
			ScoreObjectivesAtRoundEnd();

		bool isGameFinished = IsGameFinished(out bool _playerOneWin, out bool _playerTwoWin);
		if (!isGameFinished && isRoundOver && HasReachedRoundLimit)
			isGameFinished = _playerTwoWin = true;
		if (!isGameFinished && isRoundOver && HasStalled)
		{
			isGameFinished = _playerOneWin = _playerTwoWin = true;
			LogConsole.AddLog(string.Format(LocalizationManager.Instance.Get(LocalizationKey.log_stalemate), GameConfig.current.game.stalemateRounds), LogConsole.LogEventType.Round);
		}

		if (isGameFinished)
			EndTurn(true, _playerOneWin, _playerTwoWin);
		else if (isRoundOver)
			EndTurn(false, _playerOneWin, _playerTwoWin);
		else
		{
			currentTick++;
			StartNextRoundTick();
		}
	}

	private void OnEntityDeath ( int _entityID )
	{
		Entity deadEntity = GameManager.Instance.GetEntityFromID(_entityID);
		deadEntity.Equipment.onDeath -= OnEntityDeath;
		foreach (AEntityPassiveEffect.PassiveEffectContainer effetID in deadEntity.AllPassiveEffects)
		{
			GameAssets.current.game.entityEffects[effetID.enumID].OnDeathTrigger(deadEntity);
		}
		LogConsole.AddLog(deadEntity.Data.name + " died", LogConsole.LogEventType.DebugSys);
		GameManager.Instance.DiscardPendingItems(deadEntity);
		DropQueuedActions(_entityID);
	}

	private void DropQueuedActions ( int _entityID )
	{
		m_recordedActionInput.Remove(_entityID);
		m_actionsToPlay.Remove(_entityID);
		m_actionsBeingDone.Remove(_entityID);
	}

	public void DiscardEntity ( int _entityID )
	{
		DropQueuedActions(_entityID);
		m_remainingActionToken.Remove(_entityID);
		m_trackedEventsPerEntity.Remove(_entityID);
		m_entireGameTrackedEventsPerEntity.Remove(_entityID);
	}

	public void ReservePendingTicks ( Entity _entity, int _spawnTick )
	{
		Queue<RecordedAction> reserved = new();
		Entity.EntityState state = GetDefaultStateOf(_entity);
		int lastTick = Mathf.Min(_spawnTick, GameConfig.current.game.actionTokenPerRound - 1);
		for (int tick = 0; tick <= lastTick; tick++)
			reserved.Enqueue(new RecordedAction(GetAction(EntityActionEnumID.Wait, _entity.ID, null, tick), state) { isLocked = true });

		m_recordedActionInput[_entity.ID] = reserved;
		m_remainingActionToken[_entity.ID] = GameConfig.current.game.actionTokenPerRound - reserved.Count;
		TrackedEventCheck();
	}

	public EndLevelPopup.GameResult GetLocalGameResult ( bool _playerOneWin, bool _playerTwoWin )
	{
		if (_playerOneWin && _playerTwoWin)
			return EndLevelPopup.GameResult.Draw;

		bool didLocalPlayerLoose = GameManager.Instance.PlayerID == 0 ? _playerTwoWin : _playerOneWin;

		return didLocalPlayerLoose ? EndLevelPopup.GameResult.Loose : EndLevelPopup.GameResult.Win;
	}

	private void EndTurn (bool _isGameFinished, bool _playerOneWin, bool _playerTwoWin)
	{
		onEndPlayPhase?.Invoke();
		LogConsole.AddLog("EndRound", LogConsole.LogEventType.DebugSys);

		if (!GameManager.Instance.IsOnline)
		{
			if (_isGameFinished)
				EndLevel(GetLocalGameResult(_playerOneWin, _playerTwoWin));
			else
				StartInputPhase();
		}
		else
		{
			if (m_networkedTurnSystem.IsServer && !m_networkedTurnSystem.IsHost)
			{
				if (_isGameFinished)
					EndLevel(GetLocalGameResult(_playerOneWin, _playerTwoWin));
				else
					StartInputPhase();
			}
			m_networkedTurnSystem.EndRoundClientRPC(_isGameFinished, _playerOneWin, _playerTwoWin, GetSnapshots());
		}

	}

	private bool HasReachedRoundLimit => GameManager.Instance.CurrentMission is { roundLimit: > 0 } mission && m_roundCount >= mission.roundLimit;

	private bool IsGameFinished ( out bool _playerOneWin, out bool _playerTwoWin )
	{
#if UNITY_EDITOR
		if (isMatchEndDisabled)
		{
			_playerOneWin = false;
			_playerTwoWin = false;
			return false;
		}
#endif
		bool isPlayerOneAlive = false;
		bool isPlayerTwolive = false;
		foreach (Entity ally in GameManager.Instance.PlayersEntityAnchor[0].Entities)
			if (!ally.Equipment.IsDead && !ally.Data.FrameData.isImmortal && !ally.IsIllusion && !ally.IsInvocation)
				isPlayerOneAlive = true;

		foreach (Entity enemy in GameManager.Instance.PlayersEntityAnchor[1].Entities)
			if (!enemy.Equipment.IsDead && !enemy.Data.FrameData.isImmortal && !enemy.IsIllusion && !enemy.IsInvocation)
				isPlayerTwolive = true;

		_playerOneWin = !isPlayerTwolive;
		_playerTwoWin = !isPlayerOneAlive;
		switch (GameManager.Instance.CurrentMission.type)
		{
			case MissionData.MissionType.Extermination:
				break;
			case MissionData.MissionType.DefenseDeZone:
				if (GameManager.Instance.GetPlayerPoints(0) >= GameConfig.current.game.zonePointsToWin)
					_playerOneWin = true;
				if (GameManager.Instance.GetPlayerPoints(1) >= GameConfig.current.game.zonePointsToWin)
					_playerTwoWin = true;
				break;
			case MissionData.MissionType.ControleDePoint:
				int controlPointCount = GridManager.Instance.ControlPoints.Count;
				if (controlPointCount > 0 && GameManager.Instance.GetPlayerPoints(0) == controlPointCount)
					_playerOneWin = true;
				if (controlPointCount > 0 && GameManager.Instance.GetPlayerPoints(1) == controlPointCount)
					_playerTwoWin = true;
				break;
			case MissionData.MissionType.Construction:
				if (GridManager.Instance.AreCommPointsLinked(0, CableItemData.GetPlacedCableTiles(0)))
					_playerOneWin = true;
				if (GridManager.Instance.AreCommPointsLinked(1, CableItemData.GetPlacedCableTiles(1)))
					_playerTwoWin = true;
				break;
			case MissionData.MissionType.Sabotage:
				if (GameManager.Instance.GetSabotagePointCount(0, false) > 0 && GameManager.Instance.GetSabotagePointCount(0, true) == 0)
					_playerTwoWin = true;
				if (GameManager.Instance.GetSabotagePointCount(1, false) > 0 && GameManager.Instance.GetSabotagePointCount(1, true) == 0)
					_playerOneWin = true;
				break;
			case MissionData.MissionType.Assassinat:
				if (GameManager.Instance.PlayersEntityAnchor[0].IsKingDead)
					_playerTwoWin = true;
				if (GameManager.Instance.PlayersEntityAnchor[1].IsKingDead)
					_playerOneWin = true;

				break;
		}

		return _playerOneWin || _playerTwoWin;
	}

	private void ScoreObjectivesAtRoundEnd ()
	{
		MissionData mission = GameManager.Instance.CurrentMission;
		if (mission == null)
			return;

		switch (mission.type)
		{
			case MissionData.MissionType.DefenseDeZone:
				int controllingPlayer = GetControllingPlayer(GameManager.Instance.PlayersEntityAnchor[0].Zones);
				if (controllingPlayer != -1)
					GameManager.Instance.AddPointsToPlayer(controllingPlayer, 1);
				LogZoneControl(controllingPlayer);
				break;
			case MissionData.MissionType.ControleDePoint:
				if (GridManager.Instance.ControlPoints.Count == 0)
					break;

				int[] heldControlPoints = new int[GameManager.Instance.PlayersEntityAnchor.Length];
				foreach (HashSet<Tile> controlPoint in GridManager.Instance.ControlPoints)
				{
					int owner = GetControllingPlayer(controlPoint);
					if (owner != -1)
						heldControlPoints[owner]++;
				}

				for (int i = 0; i < heldControlPoints.Length; i++)
					GameManager.Instance.SetPlayerPoints(i, heldControlPoints[i]);
				LogControlPoints();
				break;
		}

		ObjectiveOverlay.FlashHeldAreas();
	}

	private void LogControlPoints ()
	{
		int playerID = GameManager.Instance.PlayerID;
		LogConsole.AddLog(string.Format(LocalizationManager.Instance.Get(LocalizationKey.log_control_points)
			, GameManager.Instance.GetPlayerPoints(playerID), GameManager.Instance.GetPlayerPoints(1 - playerID), GridManager.Instance.ControlPoints.Count)
			, LogConsole.LogEventType.Round, null, null, LogConsole.LogWeight.Important);
	}

	private void LogZoneControl ( int _controllingPlayer )
	{
		int playerID = GameManager.Instance.PlayerID;
		LocalizationKey key = _controllingPlayer == -1 ? LocalizationKey.log_zone_point_none
			: _controllingPlayer == playerID ? LocalizationKey.log_zone_point_ally : LocalizationKey.log_zone_point_enemy;

		LogConsole.AddLog(string.Format(LocalizationManager.Instance.Get(key), GameManager.Instance.GetPlayerPoints(playerID), GameManager.Instance.GetPlayerPoints(1 - playerID))
			, LogConsole.LogEventType.Round, null, null, LogConsole.LogWeight.Important);
	}

	public int GetControllingPlayer ( HashSet<Tile> _tiles )
	{
		int controllingPlayer = -1;
		foreach (EntityAnchor anchor in GameManager.Instance.PlayersEntityAnchor)
		{
			foreach (Entity entity in anchor.Entities)
			{
				if (entity.Equipment.IsDead || !_tiles.Contains(entity.Displacement.Coordinates.GetTile()))
					continue;

				if (controllingPlayer == -1)
					controllingPlayer = entity.OwnerID;
				else if (controllingPlayer != entity.OwnerID)
					return -1;
			}
		}

		return controllingPlayer;
	}

	[Button]
	public void EndLevel ( EndLevelPopup.GameResult _gameResult )
	{
		if (currentPhase == TurnPhase.Off)
			return;

		m_recordedActionInput.Clear();
		m_actionsToPlay.Clear();
		m_actionsBeingDone.Clear();
		m_remainingActionToken.Clear();

		currentPhase = TurnPhase.Off;
		GameManager.Instance.EndGame(_gameResult);
		onLevelResult?.Invoke(_gameResult);
		onEndLevel?.Invoke();
	}

	public void AddEntityMidGame ( Entity _entity )
	{
		if (currentPhase == TurnPhase.Recording)
		{
			m_remainingActionToken[_entity.ID] = GameConfig.current.game.actionTokenPerRound;
			return;
		}

		int remainingActionTickThisTurn = GameConfig.current.game.actionTokenPerRound - currentTick;

		Entity.EntityState availableState = GetDefaultStateOf(_entity);
		if (!m_recordedActionInput.ContainsKey(_entity.ID))
			m_recordedActionInput.Add(_entity.ID, new());

		for (int i = 1; i < remainingActionTickThisTurn; i++)
			m_recordedActionInput[_entity.ID].Enqueue(new RecordedAction(GetAction(EntityActionEnumID.Wait, _entity.ID, null, currentTick + i), availableState));
	}

	#endregion

}
