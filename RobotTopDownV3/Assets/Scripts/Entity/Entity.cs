using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Unity.Netcode;
using Sirenix.OdinInspector;
using System;
using System.Linq;

public class Entity : MonoBehaviour
{
	public Action onSelect;
	public Action onDeselect;
	public Action<AEntityAction> onStartPerformAction;
	public Action onEndPerformAction;
	public Action<AEntityAction> onStartActionTick;
	public Action onEndTick;
	public Action onNewRoundBegin;
	public Action<EntityStatusEnumID> onStatusAdded;
	public Action<EntityStatusEnumID> onStatusRemoved;
	public Action<EntityEquipmentData.StatBonusBuff> onStatBonusAdded;
	public Action<EntityEquipmentData.StatBonusBuff> onStatBonusRemoved;

	[Title("Depedencies")]
	[SerializeField] private GameObject m_skinParent;
	public GameObject SkinParent => m_skinParent;

	[SerializeField] private EntityDisplacementPlugin m_displacement;
	public EntityDisplacementPlugin Displacement => m_displacement;

	[SerializeField] private EntityEquipmentPlugin m_equipment;
	public EntityEquipmentPlugin Equipment => m_equipment;

	[SerializeField] private EntityAIPlugin m_ai;
	public EntityAIPlugin AI => m_ai;
	[SerializeField] private EntitySkinPlugin m_skin;
	public EntitySkinPlugin Skin => m_skin;

	[SerializeField] private EntityUIPlugin m_ui;
	public EntityUIPlugin UI => m_ui;

	[SerializeField] private EntitySavedData m_data;

	public EntitySavedData Data => m_data;
	public bool IsImmortal => m_data != null && m_data.FrameData != null && m_data.FrameData.isImmortal;

	private List<EntityActionEnumID> m_knownedActions = new();
	public List<EntityActionEnumID> KnownedActions => m_knownedActions;

	private List<EntityActionEnumID> m_knowedModActions = new();
	public List<EntityActionEnumID> KnownedModActions => m_knowedModActions;

	private Dictionary<EntityActionEnumID, List<string>> m_componentLinkedToAction = new();
	public Dictionary<EntityActionEnumID, List<string>> ComponentLinkedToAction => m_componentLinkedToAction;

	private Dictionary<EntityActionEnumID, List<AEntityPassiveEffect.PassiveEffectContainer>> m_knownedPassiveEffectsPerAction = new();
	public Dictionary<EntityActionEnumID, List<AEntityPassiveEffect.PassiveEffectContainer>> KnownedPassiveEffectsPerAction => m_knownedPassiveEffectsPerAction;
	private List<AEntityPassiveEffect.PassiveEffectContainer> m_allPassiveEffects = new();
	public List<AEntityPassiveEffect.PassiveEffectContainer> AllPassiveEffects => m_allPassiveEffects;

	private List<EntityState> m_knownedStates = new();

	private EntityState m_state;
	public EntityState State => m_state;

	private EntityState m_defaultState = EntityState.NoAIChange;
	public EntityState DefaultState => m_defaultState;

	private List<EntityStatusEnumID> m_status = new();
	public List<EntityStatusEnumID> Status => m_status;
	private Dictionary<AEntityStatus, int> m_remainingDurationToActiveStatuses = new();
	private readonly Dictionary<EntityStatusEnumID, GameObject> m_statusVisuals = new();
	private const float c_aboveHeadHeight = 1.4f;
	private const float c_feetHeight = .03f;
	private Dictionary<AEntityStatus, int> m_appliedDurationToActiveStatuses = new();
	private readonly Dictionary<AEntityStatus, float> m_statusDamageFactors = new();
	private readonly Dictionary<EntityStatusEnumID, int> m_statusSourceIDs = new();
	private List<EntityEquipmentData.StatBonusBuff> m_statBuffs = new();
	private readonly List<EntityEquipmentPlugin.TakeDamageCallback> m_pendingEchoes = new();
	private Dictionary<EntityEquipmentData.SecondaryStat.StatType, float> m_activeStatBonusBuffs = new();

	private int m_ownerID;
	public int OwnerID => m_ownerID;

	public enum MatchRoleType { None, Demolisher, Technician }
	private MatchRoleType m_matchRole = MatchRoleType.None;
	public MatchRoleType MatchRole => m_matchRole;
	public void SetMatchRole ( MatchRoleType _matchRole ) => m_matchRole = _matchRole;

	[SerializeField, ReadOnly] private EntityActionData m_lastActionPerformed;
	public EntityActionData LastActionPerformedData => m_lastActionPerformed == null ? GameConfig.current.game.defaultStartAction : m_lastActionPerformed;
	public float PreviousActionAttackModificator => LastActionPerformedData != null ? LastActionPerformedData.previousActionAttackModificator : 0f;
	private AEntityAction m_lastPerformedAction;
	public AEntityAction LastPerformedAction => m_lastPerformedAction;

	public int ID;

	private bool m_isVisible = false;
	public bool IsVisible => m_isVisible;
	private bool m_isVisibilityApplied = false;
	private bool m_isInTheOpen = false;
	private bool m_isInCompendium = false;
	private int m_heatTick = -1;
	public bool IsHot => m_status.Contains(EntityStatusEnumID.Burn1)
		|| (TurnManager.Instance != null && TurnManager.Instance.IsWithinLastTicks(m_heatTick, GameConfig.current.game.heatDuration));
	private NeuronalMembraneEquipmentData.VisionTypes m_howIsUnitVisible = NeuronalMembraneEquipmentData.VisionTypes.Radar;
	public NeuronalMembraneEquipmentData.VisionTypes HowIsUnitVisible => m_howIsUnitVisible;
	public bool IsShownToLocalPlayer => IsAlliedTo(GameManager.Instance.PlayerID)
		|| (m_isVisible && m_howIsUnitVisible != NeuronalMembraneEquipmentData.VisionTypes.Radar);
	public bool AreStatsVisibleToLocalPlayer => IsAlliedTo(GameManager.Instance.PlayerID)
		|| (m_isVisible && m_howIsUnitVisible == NeuronalMembraneEquipmentData.VisionTypes.Thermic);


	[Serializable]
	public enum EntityState
	{
		NoAIChange,
		Patroling,
		Fleeing //to add
	}

	private void Awake ()
	{
		TurnManager.onNewRoundStart += OnRoundStart;
		TurnManager.onStartInputPhase += OnStartInputPhase;
	}

	private void OnDestroy ()
	{
		TurnManager.onNewRoundStart -= OnRoundStart;
		TurnManager.onStartInputPhase -= OnStartInputPhase;
	}

	private void OnStartInputPhase ()
	{
		m_equipment.RefillAblativeArmor();
	}

	public void Init ( EntitySavedData _data, EntityAnchor.Spawn _spawn, int _id, int _playerID, bool _isMaterialized = true )
	{
		ID = _id;
		m_ownerID = _playerID;
		m_data = _data;
		Displacement.SetSpawn(_spawn, _isMaterialized);

		m_equipment.Init(_data);
		m_ui.Init(_data);
		m_skin.Init(_data);

		m_componentLinkedToAction = GetAllActions();
		foreach (EntityActionEnumID actionID in m_componentLinkedToAction.Keys)
		{
			if (GameAssets.current.game.entityActionsData.TryGetValue(actionID, out EntityActionData actionData))
				(actionData.isModAction ? m_knowedModActions : m_knownedActions).Add(actionID);
		}

		EntityActionEnumID abilityID = m_knowedModActions.Find(_actionID => GameAssets.current.game.entityActionsData[_actionID].IsSpecialAbility);
		m_specialAbility = abilityID == EntityActionEnumID.Unknowned ? null : CreateSpecialAbilityState(abilityID);

		m_ai.Init(_data);
		foreach (EntityActionEnumID actionID in m_knownedActions)
		{
			m_knownedPassiveEffectsPerAction.Add(actionID, _data.GetPassiveEffects(actionID));
		}
		foreach (EntityActionEnumID actionID in m_knowedModActions)
		{
			if (!m_knownedPassiveEffectsPerAction.ContainsKey(actionID))
				m_knownedPassiveEffectsPerAction.Add(actionID, _data.GetPassiveEffects(actionID));
		}

		foreach (GameDatas.PlayerSave.Component eq in _data.GetAllEquipments())
		{
			m_allPassiveEffects.AddRange(eq.GetData<EntityEquipmentData>().passiveEffects);
		}

		m_knownedStates.AddRange(GameAssets.current.game.states);
		m_defaultState = EntityState.NoAIChange;
	}

	public void SetDefaultState ( EntityState _state )
	{
		if (!m_knownedStates.Contains(_state))
			return;

		m_defaultState = _state;
	}

	private Dictionary<EntityActionEnumID, List<string>> GetAllActions ()
	{
		Dictionary<EntityActionEnumID, List<string>> actionsPerComponents = new();
		AddActionsOf(actionsPerComponents, m_data.FrameData.knownedActions, m_data.FrameData.name, false);
		AddActionsOf(actionsPerComponents, m_data.ReactorData.knownedActions, m_data.ReactorData.name, false);
		AddActionsOf(actionsPerComponents, m_data.NeuronalMembraneData.knownedActions, m_data.NeuronalMembraneData.name, false);
		AddActionsOf(actionsPerComponents, m_data.BrainData.knownedActions, m_data.BrainData.name, false);
		AddActionsOf(actionsPerComponents, m_data.arms, true);
		AddActionsOf(actionsPerComponents, m_data.auxiliar, false);
		AddActionsOf(actionsPerComponents, m_data.chipsets, false);

		if (!actionsPerComponents.ContainsKey(EntityActionEnumID.Wait))
			actionsPerComponents.Add(EntityActionEnumID.Wait, new() { null });
		if (!actionsPerComponents.ContainsKey(EntityActionEnumID.RotateEntity))
			actionsPerComponents.Add(EntityActionEnumID.RotateEntity, new() { null });

		return actionsPerComponents;
	}

	private static void AddActionsOf ( Dictionary<EntityActionEnumID, List<string>> _actionsPerComponents, GameDatas.PlayerSave.Component[] _containers, bool _isNamedByContainerID )
	{
		foreach (GameDatas.PlayerSave.Component container in _containers ?? Array.Empty<GameDatas.PlayerSave.Component>())
		{
			if (container != null && !container.isDamaged && container.TryGetData(out EntityEquipmentData equipment))
				AddActionsOf(_actionsPerComponents, equipment.knownedActions, _isNamedByContainerID ? container.ID : equipment.name, true);
		}
	}

	private static void AddActionsOf ( Dictionary<EntityActionEnumID, List<string>> _actionsPerComponents, IEnumerable<EntityActionEnumID> _actionIDs, string _componentID, bool _isFirstComponentKept )
	{
		foreach (EntityActionEnumID actionID in _actionIDs)
		{
			if (actionID == EntityActionEnumID.Unknowned)
				continue;

			if (!_actionsPerComponents.TryGetValue(actionID, out List<string> components))
				_actionsPerComponents.Add(actionID, components = new());
			else if (_isFirstComponentKept)
				continue;

			components.Add(_componentID);
		}
	}

	public void InitHangarMode ( EntitySavedData _data )
	{
		m_data = _data;
		m_equipment.Init(_data);
		m_skin.Init(_data);
		m_ui.InitHangarMode(_data);
	}

	public void QueueEchoDamage ( Entity _attacker, int _damage )
	{
		m_pendingEchoes.Add(new EntityEquipmentPlugin.TakeDamageCallback()
		{
			entityAttacker = _attacker,
			entityTargeted = this,
			damage = _damage
		});
	}

	private void ApplyPendingEchoes ()
	{
		if (m_pendingEchoes.Count == 0)
			return;

		EntityEquipmentPlugin.TakeDamageCallback[] echoes = m_pendingEchoes.ToArray();
		m_pendingEchoes.Clear();
		foreach (EntityEquipmentPlugin.TakeDamageCallback echo in echoes)
		{
			if (m_equipment.IsDead)
				return;

			EntityEquipmentPlugin.TakeDamageCallback damageInfo = echo;
			if (damageInfo.entityAttacker == null || damageInfo.entityAttacker.Equipment.IsDead)
				damageInfo.entityAttacker = null;

			LogConsole.AddLog(string.Format(LocalizationManager.Instance.Get(LocalizationKey.log_echo_damage), LogConsole.Unit(this), LogConsole.Value(damageInfo.damage)), LogConsole.LogEventType.Status, null, this);
			m_equipment.TakeDamage(damageInfo);
		}
	}

	public struct Snapshot : INetworkSerializable
	{
		public int entityID;
		public int tileID;
		public int orientation;
		public int health;
		public int ablativeArmor;
		public bool isDead;

		public void NetworkSerialize<T> ( BufferSerializer<T> serializer ) where T : IReaderWriter
		{
			serializer.SerializeValue(ref entityID);
			serializer.SerializeValue(ref tileID);
			serializer.SerializeValue(ref orientation);
			serializer.SerializeValue(ref health);
			serializer.SerializeValue(ref ablativeArmor);
			serializer.SerializeValue(ref isDead);
		}

		public override string ToString ()
		{
			return isDead ? "dead" : "tile " + tileID + ", orientation " + orientation + ", health " + health + ", ablative armor " + ablativeArmor;
		}
	}

	public Snapshot GetSnapshot ()
	{
		return new()
		{
			entityID = ID,
			tileID = m_displacement.Coordinates.ID,
			orientation = m_displacement.CurrentOrientation,
			health = m_equipment.CurrentHealth,
			ablativeArmor = m_equipment.AblativeArmor,
			isDead = m_equipment.IsDead
		};
	}

	public void ReconcileWith ( Snapshot _host )
	{
		Snapshot local = GetSnapshot();
		if ((local.isDead && _host.isDead) || local.Equals(_host))
			return;

		Debug.LogWarning("Desync of " + m_data.name + " (" + ID + ") before tick " + TurnManager.currentTick + ": the host has " + _host + "; this player had " + local + ".");
		if (_host.isDead)
			m_equipment.InstantDeath();
		else if (!local.isDead)
		{
			m_displacement.SyncTo(_host.tileID, _host.orientation);
			m_equipment.SyncHealth(_host.health, _host.ablativeArmor);
		}
	}

	private void OnRoundStart ()
	{
		onNewRoundBegin?.Invoke();
		RecordPosition();
		ApplyPendingEchoes();

		foreach (EntityStatusEnumID statusID in m_status.ToArray())
		{
			AEntityStatus status = GameAssets.current.game.entityStatus[statusID];
			if ((m_remainingDurationToActiveStatuses.ContainsKey(status) && m_remainingDurationToActiveStatuses[status] <= 0)
				|| status.IsBroken(this))
			{
				RemoveStatus(statusID);
			}
			else
			{
				int remainingDuration = 0;
				if (m_remainingDurationToActiveStatuses.ContainsKey(status))
				{
					remainingDuration = m_remainingDurationToActiveStatuses[status];
					if (status.DoesConsumeDurationThisTick())
						m_remainingDurationToActiveStatuses[status]--;
				}

				status.ApplyStatusEffect(remainingDuration, this);

				if (!status.DoesConsumeDurationThisTick())
					continue;

				LogStatus(status, GetAppliedStatusDuration(status), remainingDuration);

				string tickEffect = status.GetTickEffectText(remainingDuration, this);
				if (!string.IsNullOrEmpty(tickEffect))
					LogConsole.AddLog(string.Format(LocalizationManager.Instance.Get(LocalizationKey.log_effect), tickEffect), LogConsole.LogEventType.Status, null, this
						, IsShownToLocalPlayer ? LogConsole.LogWeight.Normal : LogConsole.LogWeight.Detail);
			}
		}

		m_ui.RefreshStatusDurations();

		foreach (EntityEquipmentData.StatBonusBuff buff in m_statBuffs.ToArray())
		{
			buff.duration--;
			if (buff.duration <= 0)
				RemoveAdditionaryStatBonus(buff);
		}
	}

	public void StartPerformAction ( AEntityAction _action, EntityState _state )
	{
		TurnManager.Instance.TrackEntireGameAction(ID, _action.enumID);

		if (!_action.Data.isModAction)
			m_lastActionPerformed = _action.Data;

		m_state = _state;
		onStartPerformAction?.Invoke(_action);

		if (_action.Data.HeatsItsUnit && TurnManager.Instance != null && GridManager.Instance != null)
		{
			m_heatTick = TurnManager.Instance.CurrentAbsoluteTick;
			GridManager.Instance.RefreshDetections();
		}
	}

	public void StartActionTick ( AEntityAction _action )
	{
		if (!_action.Data.isModAction)
			m_lastPerformedAction = _action;

		onStartActionTick?.Invoke(_action);
	}

	public void EndTick ()
	{
		onEndTick?.Invoke();

		if (m_pendingIllusionTicks > 0)
		{
			SummonIllusion(m_pendingIllusionTicks, m_pendingIllusionTileID, m_pendingIllusionID);
			m_pendingIllusionTicks = 0;
		}
	}

	public void EndPerformAction ()
	{
		onEndPerformAction?.Invoke();
	}

	public bool IsAlliedTo ( int _playerOwnerId )
	{
		return m_ownerID == _playerOwnerId;
	}

	public bool IsAdjacentTo ( Entity _other )
	{
		return _other != null && _other != this && m_displacement.Coordinates.DistanceTo(_other.Displacement.Coordinates) == 1;
	}

	private int m_invokerID = -1;
	private string m_invokerComponentID;
	private bool m_isPendingInvocation;
	private readonly List<int> m_invocationIDs = new();
	public bool IsInvocation => m_invokerID >= 0;
	public bool IsPendingInvocation => m_isPendingInvocation;
	public Entity Invoker => m_invokerID >= 0 ? GameManager.Instance.GetEntityFromID(m_invokerID) : null;

	public void BecomeInvocationOf ( Entity _invoker, string _componentID, bool _isPending )
	{
		m_invokerID = _invoker.ID;
		m_invokerComponentID = _componentID;
		m_defaultState = _invoker.IsBotControlled ? EntityState.Patroling : EntityState.NoAIChange;
		if (_isPending)
			SetPendingLook(true);
		if (_isPending && !IsAlliedTo(GameManager.Instance.PlayerID))
			m_skin.Hide();
		_invoker.RegisterInvocation(this);
	}

	public void Materialize ()
	{
		SetPendingLook(false);
		m_displacement.Materialize();
	}

	private void SetPendingLook ( bool _isPending )
	{
		m_isPendingInvocation = _isPending;
		m_skin.SetForcedLook(_isPending ? GhostEntity.DefaultHologram : null);
		m_ui.gameObject.SetActive(!_isPending);
	}

	private void RegisterInvocation ( Entity _invocation )
	{
		if (m_invocationIDs.Count == 0)
			m_equipment.onDeath += OnInvokerDeath;
		m_invocationIDs.Add(_invocation.ID);
	}

	public int CountLivingInvocationsFrom ( string _componentID )
	{
		int count = 0;
		foreach (int invocationID in m_invocationIDs)
		{
			Entity invocation = GameManager.Instance.GetEntityFromID(invocationID);
			if (invocation != null && !invocation.Equipment.IsDead && invocation.m_invokerComponentID == _componentID)
				count++;
		}

		return count;
	}

	private void OnInvokerDeath ( int _invokerID )
	{
		foreach (int invocationID in m_invocationIDs.ToArray())
		{
			Entity invocation = GameManager.Instance.GetEntityFromID(invocationID);
			if (invocation == null || invocation.Equipment.IsDead)
				continue;

			if (invocation.IsPendingInvocation)
				GameManager.Instance.PlayersEntityAnchor[invocation.OwnerID].DiscardPendingInvocation(invocation);
			else
				invocation.Equipment.InstantDeath();
		}
	}

	private int m_escortedID = -1;
	public Entity Escorted => m_escortedID >= 0 ? GameManager.Instance.GetEntityFromID(m_escortedID) : null;

	public void Escort ( Entity _target )
	{
		m_escortedID = _target == null ? -1 : _target.ID;
	}

	public bool IsEscorting ( Entity _target )
	{
		return _target != null && m_escortedID == _target.ID && !m_equipment.IsDead && IsAdjacentTo(_target);
	}

	public void Select ()
	{
		onSelect?.Invoke();
	}

	public void Deselect ()
	{
		onDeselect?.Invoke();
	}

	public void SetVisibility ( bool _isVisible, NeuronalMembraneEquipmentData.VisionTypes _visionType, bool _isInTheOpen )
	{
		bool wasVisible = m_isVisible;
		bool isAnimated = m_isVisibilityApplied && !IsAlliedTo(GameManager.Instance.PlayerID) && !MatchIntro.IsPlaying;
		if (!m_isVisibilityApplied || _isVisible != m_isVisible || _isInTheOpen != m_isInTheOpen || (_isVisible && _visionType != m_howIsUnitVisible))
		{
			m_isVisibilityApplied = true;
			m_isVisible = _isVisible;
			m_isInTheOpen = _isInTheOpen;
			if (_isVisible)
				m_howIsUnitVisible = _visionType;
			m_ui.ShowDetection(m_isVisible, m_howIsUnitVisible);
			if (m_isVisible)
				m_skin.Show(m_howIsUnitVisible, m_isInTheOpen, isAnimated);
			else
				m_skin.Hide(isAnimated);
		}

		LastSeenMarkers.Instance.OnVisibilityChanged(this, wasVisible);
		if (IsShownToLocalPlayer)
			DiscoverInCompendium();
	}

	private void DiscoverInCompendium ()
	{
		if (m_isInCompendium)
			return;

		m_isInCompendium = true;
		Compendium.DiscoverUnit(m_data);
	}

	public int GetRemainingStatusDuration ( EntityStatusEnumID _statusID )
	{
		return m_remainingDurationToActiveStatuses.TryGetValue(GameAssets.current.game.entityStatus[_statusID], out int duration) ? duration : 0;
	}

	private int GetAppliedStatusDuration ( AEntityStatus _status )
	{
		return m_appliedDurationToActiveStatuses.TryGetValue(_status, out int duration) ? duration : 0;
	}

	public void AddStatus ( EntityStatusEnumID _statusID, int _baseDuration, Entity _source = null, bool _isScaled = true )
	{
		AEntityStatus status = GameAssets.current.game.entityStatus[_statusID];
		bool isCharged = status.durationType == AEntityStatus.DurationType.Charges;
		int duration = isCharged || !_isScaled ? _baseDuration : GetStatusDuration(_baseDuration, _source);
		if (duration <= 0 && _baseDuration > 0)
			return;

		bool wasAlreadyActive = m_status.Contains(_statusID);
		if (!wasAlreadyActive)
			m_status.Add(_statusID);
		else if (isCharged && status.doesStackCharges)
			duration += GetRemainingStatusDuration(_statusID);

		m_remainingDurationToActiveStatuses[status] = duration;
		m_appliedDurationToActiveStatuses[status] = duration;
		if (_source != null || !m_statusDamageFactors.ContainsKey(status))
			m_statusDamageFactors[status] = 1f + (_source == null ? 0f : _source.GetStatBonus(EntityEquipmentData.SecondaryStat.StatType.StatusDamageBonus));
		if (_source != null)
			m_statusSourceIDs[_statusID] = _source.ID;
		if (_source != null && _source != this)
			NotifyStatusInflicted(_source, _statusID);

		if (wasAlreadyActive)
		{
			m_ui.RefreshStatusDurations();
			return;
		}

		if (IsAlliedTo(GameManager.Instance.PlayerID))
			Compendium.DiscoverStatus(_statusID);
		ShowStatusVisual(_statusID, status);

		LogStatus(status, duration, duration);

		onStatusAdded?.Invoke(_statusID);
	}

	private void NotifyStatusInflicted ( Entity _source, EntityStatusEnumID _statusID )
	{
		foreach (AEntityPassiveEffect.PassiveEffectContainer container in _source.AllPassiveEffects)
		{
			if (GameAssets.current.game.entityEffects.TryGetValue(container.enumID, out AEntityPassiveEffect effect))
				effect.OnStatusInflicted(_source, this, _statusID);
		}
	}

	public bool CanExploit ( EntityStatusEnumID _statusID )
	{
		foreach (AEntityPassiveEffect.PassiveEffectContainer container in m_allPassiveEffects)
		{
			if (Condition.ReadsTargetStatus(container.conditionType, _statusID))
				return true;
		}

		foreach (EntityActionEnumID actionID in m_componentLinkedToAction.Keys)
		{
			if (GameAssets.current.game.entityActionsData.TryGetValue(actionID, out EntityActionData data) && data != null && data.ReadsTargetStatus(_statusID))
				return true;
		}

		return false;
	}

	private int GetStatusDuration ( int _baseDuration, Entity _source )
	{
		float raise = _source == null ? 0f : _source.GetStatBonus(EntityEquipmentData.SecondaryStat.StatType.StatusAppliedDurationRaise);
		float reduction = _source == this ? 0f : Mathf.Min(GetStatBonus(EntityEquipmentData.SecondaryStat.StatType.StatusDurationReduction)
			, GameConfig.current.game.maxStatusDurationReduction);
		return Mathf.Max(0, Mathf.FloorToInt(_baseDuration * (1f + raise - reduction) + .5f));
	}

	public Entity GetStatusSource ( EntityStatusEnumID _statusID )
	{
		return m_statusSourceIDs.TryGetValue(_statusID, out int sourceID) ? GameManager.Instance.GetEntityFromID(sourceID) : null;
	}

	public float GetStatusDamageFactor ( EntityStatusEnumID _statusID )
	{
		return m_statusDamageFactors.TryGetValue(GameAssets.current.game.entityStatus[_statusID], out float factor) ? factor : 1f;
	}

	public void ClaimStatusCharges ( AEntityAction _action )
	{
		if (_action.HasClaimedStatusCharges)
			return;

		_action.statusClaimTick = TurnManager.currentTick;
		List<short> boostingStatusIDs = new();
		foreach (EntityStatusEnumID statusID in m_status.ToArray())
		{
			AEntityStatus status = GameAssets.current.game.entityStatus[statusID];
			if (!status.Boosts(_action) || GetRemainingStatusDuration(statusID) <= 0 || (status.isBoundAtPlanning && !_action.IsPlannedWith(statusID)))
				continue;

			boostingStatusIDs.Add((short)statusID);
			if (status.durationType == AEntityStatus.DurationType.Charges)
				ConsumeStatusCharge(statusID);
		}

		_action.boostingStatusIDs = boostingStatusIDs.ToArray();
	}

	public void ReplayActionStart ( TurnManager.RecordedAction _recordedAction )
	{
		AEntityAction action = _recordedAction.action;
		if (action.timeAtStart == TurnManager.currentTick && action.lifetime == 0
			&& _recordedAction.freeAction is SpecialAbilityAction { chargesSpent: > 0 } ability)
			ActivateSpecialAbility(ability);

		if (action.statusClaimTick != TurnManager.currentTick)
			return;

		foreach (short statusID in action.boostingStatusIDs)
			if (GameAssets.current.game.entityStatus[(EntityStatusEnumID)statusID].durationType == AEntityStatus.DurationType.Charges)
				ConsumeStatusCharge((EntityStatusEnumID)statusID);
	}

	private void ConsumeStatusCharge ( EntityStatusEnumID _statusID )
	{
		AEntityStatus status = GameAssets.current.game.entityStatus[_statusID];
		if (!m_remainingDurationToActiveStatuses.TryGetValue(status, out int charges))
			return;

		if (charges <= 1)
		{
			RemoveStatus(_statusID);
			return;
		}

		m_remainingDurationToActiveStatuses[status] = charges - 1;
		m_ui.RefreshStatusDurations();
	}

	public bool HasChargeFor ( EntityStatusEnumID _statusID, AEntityAction _action )
	{
		if (_action == null)
			return false;
		if (_action.HasClaimedStatusCharges)
			return _action.IsBoostedBy(_statusID);

		AEntityStatus status = GameAssets.current.game.entityStatus[_statusID];
		return status.isBoundAtPlanning && _action.plannedStatusIDs != null ? _action.IsPlannedWith(_statusID) : IsBoostAvailableFor(status, _action);
	}

	public short[] GetPlanningBoundCharges ( AEntityAction _action )
	{
		List<short> plannedStatusIDs = new();
		foreach (EntityStatusEnumID statusID in m_status)
			AddIfPlanningBound(plannedStatusIDs, statusID, _action);

		if (m_specialAbility != null && m_specialAbility.data.abilityEffect == EntityActionData.SpecialAbilityEffect.Status && !m_status.Contains(m_specialAbility.data.abilityStatus))
			AddIfPlanningBound(plannedStatusIDs, m_specialAbility.data.abilityStatus, _action);

		return plannedStatusIDs.ToArray();
	}

	private void AddIfPlanningBound ( List<short> _plannedStatusIDs, EntityStatusEnumID _statusID, AEntityAction _action )
	{
		AEntityStatus status = GameAssets.current.game.entityStatus[_statusID];
		if (status.isBoundAtPlanning && IsBoostAvailableFor(status, _action))
			_plannedStatusIDs.Add((short)_statusID);
	}

	public void RefreshPlannedAbilityStatus ( AEntityAction _action )
	{
		if (m_specialAbility == null || m_specialAbility.data.abilityEffect != EntityActionData.SpecialAbilityEffect.Status)
			return;

		EntityStatusEnumID statusID = m_specialAbility.data.abilityStatus;
		AEntityStatus status = GameAssets.current.game.entityStatus[statusID];
		if (!status.isBoundAtPlanning || _action.HasClaimedStatusCharges)
			return;

		List<short> plannedStatusIDs = new(_action.plannedStatusIDs ?? Array.Empty<short>());
		plannedStatusIDs.Remove((short)statusID);
		if (IsBoostAvailableFor(status, _action))
			plannedStatusIDs.Add((short)statusID);
		_action.plannedStatusIDs = plannedStatusIDs.ToArray();
	}

	private bool IsBoostAvailableFor ( AEntityStatus _status, AEntityAction _action )
	{
		if (!_status.Boosts(_action))
			return false;

		if (_status.durationType != AEntityStatus.DurationType.Charges)
			return TurnManager.Instance.IsStatusPlannedAt(this, _status.enumID, _action.timeAtStart);

		return m_status.Contains(_status.enumID)
			&& GetRemainingStatusDuration(_status.enumID) > TurnManager.Instance.CountUnclaimedQueuedActionsBefore(ID, _action, _queued => DoesReserveCharge(_status, _queued));
	}

	private static bool DoesReserveCharge ( AEntityStatus _status, AEntityAction _queued )
	{
		return _status.IsConsumedBy(_queued) && (!_status.isBoundAtPlanning || _queued.IsPlannedWith(_status.enumID));
	}

	private void LogStatus ( AEntityStatus _status, int _duration, int _remaining )
	{
		LocalizationKey key = _status.durationType switch
		{
			AEntityStatus.DurationType.Tick => LocalizationKey.log_status_affected_ticks,
			AEntityStatus.DurationType.Round => LocalizationKey.log_status_affected_rounds,
			_ => LocalizationKey.log_status_affected_charges
		};
		LogConsole.AddLog(string.Format(LocalizationManager.Instance.Get(key), LogConsole.Unit(this), LogConsole.Status(_status), _remaining)
			, LogConsole.LogEventType.Status
			, new LogConsole.LogDetails(LogCard.Status(_status, LogConsole.Unit(this), _duration, _remaining)), this, LogConsole.LogWeight.Detail);
	}

	public void RemoveStatus ( EntityStatusEnumID _statusID )
	{
		GameAssets.current.game.entityStatus[_statusID].OnRemoveStatusEffect(this);
		m_status.Remove(_statusID);
		m_remainingDurationToActiveStatuses.Remove(GameAssets.current.game.entityStatus[_statusID]);
		m_appliedDurationToActiveStatuses.Remove(GameAssets.current.game.entityStatus[_statusID]);
		m_statusDamageFactors.Remove(GameAssets.current.game.entityStatus[_statusID]);
		m_statusSourceIDs.Remove(_statusID);
		HideStatusVisual(_statusID);

		onStatusRemoved?.Invoke(_statusID);
	}

	private void ShowStatusVisual ( EntityStatusEnumID _statusID, AEntityStatus _status )
	{
		if (_status.entityPrefab == null || m_skin == null || m_statusVisuals.ContainsKey(_statusID))
			return;

		GameObject visual = Instantiate(_status.entityPrefab, m_skin.StatusVisualParent);
		visual.transform.position = GetStatusVisualPosition(_status.entityVisualAnchor);
		m_statusVisuals.Add(_statusID, visual);
	}

	private void HideStatusVisual ( EntityStatusEnumID _statusID )
	{
		if (!m_statusVisuals.TryGetValue(_statusID, out GameObject visual))
			return;

		if (visual != null)
			Destroy(visual);
		m_statusVisuals.Remove(_statusID);
	}

	private Vector3 GetStatusVisualPosition ( AEntityStatus.EntityVisualAnchor _anchor )
	{
		Vector3 center = m_skin != null && m_skin.Center != null ? m_skin.Center.position : transform.position;
		switch (_anchor)
		{
			case AEntityStatus.EntityVisualAnchor.AboveHead:
				return center + Vector3.up * c_aboveHeadHeight;

			case AEntityStatus.EntityVisualAnchor.Feet:
				int tileID = m_displacement != null ? m_displacement.Coordinates.ID : -1;
				bool hasTile = GridManager.Instance != null && GridManager.Instance.Tiles != null && tileID >= 0 && tileID < GridManager.Instance.Tiles.Length;
				float groundHeight = hasTile ? GridManager.Instance.Tiles[tileID].transform.position.y : transform.position.y;
				return new Vector3(center.x, groundHeight + c_feetHeight, center.z);

			default:
				return center;
		}
	}

	public void AddAdditionaryStatBonus ( EntityEquipmentData.StatBonusBuff _statBuff )
	{
		m_statBuffs.Add(_statBuff);
		if (m_activeStatBonusBuffs.ContainsKey(_statBuff.statBonus.type))
			m_activeStatBonusBuffs[_statBuff.statBonus.type] += _statBuff.statBonus.value;
		else
			m_activeStatBonusBuffs.Add(_statBuff.statBonus.type, _statBuff.statBonus.value);

		onStatBonusAdded?.Invoke(_statBuff);
	}

	public void RemoveAdditionaryStatBonus ( EntityEquipmentData.StatBonusBuff _statBuff )
	{
		m_statBuffs.Remove(_statBuff);
		m_activeStatBonusBuffs[_statBuff.statBonus.type] -= _statBuff.statBonus.value;

		onStatBonusRemoved?.Invoke(_statBuff);
	}

	public float GetStatBonus ( EntityEquipmentData.SecondaryStat.StatType _type )
	{
		return GetStatBonus(_type, TurnManager.Instance.GetActionInProgressOf(ID));
	}

	public float GetStatBonus ( EntityEquipmentData.SecondaryStat.StatType _type, AEntityAction _relatedAction )
	{
		return m_data.GetStatBonusFromAll(_type) + GetAdditionaryStatBonus(_type, _relatedAction);
	}

	public float GetAdditionaryStatBonus ( EntityEquipmentData.SecondaryStat.StatType _type, AEntityAction _relatedAction )
	{
		float bonus = 0f;

		if (m_activeStatBonusBuffs.ContainsKey(_type))
			bonus += m_activeStatBonusBuffs[_type];

		foreach (ChipsetEquipmentData.ConditionalStatBonus conditionalStatBonus in m_data.GetChipsetBonuses())
		{
			if (conditionalStatBonus.bonus.type == _type && Condition.UseConditionPredicate(_relatedAction, this, null, conditionalStatBonus.conditionType))
				bonus += conditionalStatBonus.bonus.value;
		}

		return bonus;
	}

	#region Special abilities

	private const int c_positionHistoryLength = 64;
	private readonly List<(int tick, int tileID)> m_positionHistory = new();
	private int m_illusionSourceID = -1;
	private int m_illusionID = -1;
	public bool IsIllusion => m_illusionSourceID >= 0;
	public Entity Illusion => m_illusionID >= 0 ? GameManager.Instance.GetEntityFromID(m_illusionID) : null;
	public bool IsBotControlled => !GameManager.Instance.IsOnline && !IsAlliedTo(GameManager.Instance.PlayerID);

	private SpecialAbilityState m_specialAbility;
	public SpecialAbilityState SpecialAbility => m_specialAbility;
	private int m_pendingIllusionTicks;
	private int m_pendingIllusionID = -1;
	private int m_pendingIllusionTileID = -1;

	private void RecordPosition ()
	{
		m_positionHistory.Add((TurnManager.Instance.AbsoluteTick(TurnManager.currentTick), m_displacement.Coordinates.ID));
		if (m_positionHistory.Count > c_positionHistoryLength)
			m_positionHistory.RemoveAt(0);
	}

	public int GetTileAtTickStart ( int _absoluteTick )
	{
		for (int i = m_positionHistory.Count - 1; i >= 0; i--)
		{
			if (m_positionHistory[i].tick <= _absoluteTick)
				return m_positionHistory[i].tileID;
		}

		return m_positionHistory.Count > 0 ? m_positionHistory[0].tileID : m_displacement.Coordinates.ID;
	}

	public int GetTileAtCurrentTickStart ()
	{
		int tick = TurnManager.Instance.AbsoluteTick(TurnManager.currentTick);
		return m_positionHistory.Count > 0 && m_positionHistory[^1].tick == tick ? m_positionHistory[^1].tileID : m_displacement.Coordinates.ID;
	}

	private SpecialAbilityState CreateSpecialAbilityState ( EntityActionEnumID _abilityID )
	{
		EntityActionData ability = GameAssets.current.game.entityActionsData[_abilityID];
		ReactorEquipmentData reactor = m_data.ReactorData;
		return new SpecialAbilityState(ability, m_componentLinkedToAction[_abilityID][0], SpecialAbilityState.GetChargeMax(ability, reactor), SpecialAbilityState.GetRatio(ability, reactor));
	}

	public void EarnSpecialAbilityPoint ( AEntityAction _action )
	{
		m_specialAbility?.Earn(_action.Data, TurnManager.Instance.AbsoluteTick(TurnManager.currentTick));
	}

	public void TryActivateSpecialAbility ( TurnManager.RecordedAction _recordedAction )
	{
		if (m_specialAbility == null)
			return;

		if (IsBotControlled)
			m_ai.TryAttachSpecialAbility(_recordedAction);

		if (_recordedAction.freeAction is not SpecialAbilityAction ability)
			return;

		int charges = m_specialAbility.Charges;
		bool canActivate = charges > 0 && _recordedAction.action.Data.CanCarrySpecialAbility(m_specialAbility.data)
			&& !m_specialAbility.IsActiveAt(TurnManager.Instance.AbsoluteTick(TurnManager.currentTick));
		ability.chargesSpent = canActivate ? charges : 0;
		if (canActivate && ability.Data.abilityEffect == EntityActionData.SpecialAbilityEffect.Illusion)
			ability.illusionID = GameManager.Instance.PlayersEntityAnchor[m_ownerID].ReserveResolutionID(m_ownerID);

		if (canActivate)
		{
			ActivateSpecialAbility(ability);
			RefreshPlannedAbilityStatus(_recordedAction.action);
			if (IsBotControlled)
				m_ai.RefillTargetsAfterBoost(_recordedAction.action);
		}
		else if (IsAlliedTo(GameManager.Instance.PlayerID))
			LogConsole.AddLog(string.Format(LocalizationManager.Instance.Get(LocalizationKey.log_ability_not_activated), LogConsole.Unit(this), LogConsole.ActionName(m_specialAbility.data.GetLocalizedName()))
				, LogConsole.LogEventType.ActionResolution, null, this);
	}

	private void ActivateSpecialAbility ( SpecialAbilityAction _ability )
	{
		int charges = _ability.chargesSpent;
		EntityActionData data = m_specialAbility.data;
		m_specialAbility.Activate(charges, TurnManager.Instance.AbsoluteTick(TurnManager.currentTick));
		string duration = string.Format(LocalizationManager.Instance.Get(charges > 1 ? LocalizationKey.tooltip_duration_ticks : LocalizationKey.tooltip_duration_tick), charges);
		if (data.abilityEffect == EntityActionData.SpecialAbilityEffect.Retreat)
			duration += " " + LocalizationManager.Instance.Get(LocalizationKey.log_ability_back);
		if (IsShownToLocalPlayer)
		{
			LogConsole.AddLog(string.Format(LocalizationManager.Instance.Get(LocalizationKey.log_ability_activated), LogConsole.Unit(this), LogConsole.ActionName(data.GetLocalizedName()), LogConsole.Value(duration))
				, LogConsole.LogEventType.ActionResolution, null, this, LogConsole.LogWeight.Important);
			m_ui.ShowAbilityText(data.GetLocalizedName(), IsAlliedTo(GameManager.Instance.PlayerID));
			PlayAbilityFeedback(data, data.onPerformVFXPool, data.onPerformSingleAttackSFXID, transform.position);
		}

		switch (data.abilityEffect)
		{
			case EntityActionData.SpecialAbilityEffect.Status:
				AddStatus(data.abilityStatus, charges, null, false);
				break;
			case EntityActionData.SpecialAbilityEffect.Retreat:
				Retreat(charges);
				if (IsShownToLocalPlayer)
					PlayAbilityFeedback(data, data.onSingleAttackHitVFXPool, data.onSingleAttackHitSFXID, transform.position);
				break;
			case EntityActionData.SpecialAbilityEffect.Illusion:
				m_pendingIllusionTicks = charges;
				m_pendingIllusionID = _ability.illusionID;
				m_pendingIllusionTileID = m_displacement.Coordinates.ID;
				break;
		}
	}

	private void PlayAbilityFeedback ( EntityActionData _data, PoolData _pool, SfxId _sound, Vector3 _position )
	{
		Weapon.PlayOrientedVFX(_pool, _position, transform.forward, _data);
		SoundManager.PlayAtSafe(_sound, _position, _data.FindSoundTweak(_sound));
	}

	public void Retreat ( int _ticksBack )
	{
		if (m_equipment.IsDead)
			return;

		Tile formerTile = GridManager.Instance.Tiles[GetTileAtTickStart(TurnManager.Instance.AbsoluteTick(TurnManager.currentTick) - _ticksBack)];
		Tile destination = GridManager.Instance.GetNearestFreeTile(formerTile, this);
		if (destination == null || destination == m_displacement.Coordinates.GetTile())
			return;

		LogConsole.AddLog(string.Format(LocalizationManager.Instance.Get(LocalizationKey.log_retreat), LogConsole.Unit(this)), LogConsole.LogEventType.ActionResolution, null, this);
		m_displacement.TeleportToTile(destination.coordinates.ID, null, true);
		m_displacement.RegisterOnCurrentTile();
	}

	public void SummonIllusion ( int _ticks, int _originTileID, int _illusionID )
	{
		Entity current = Illusion;
		if (current != null && !current.Equipment.IsDead)
			current.Equipment.InstantDeath(EntityEquipmentPlugin.DeathCause.Vanish);

		Tile tile = GridManager.Instance.GetNearestFreeTile(GridManager.Instance.Tiles[_originTileID], null);
		if (tile == null || m_equipment.IsDead)
			return;

		EntitySavedData copy = m_data.ShallowCopy();
		copy.currentHp = 1;
		EntityAnchor anchor = GameManager.Instance.PlayersEntityAnchor[m_ownerID];
		anchor.SpawnEntityDuringPlay(copy, _illusionID, m_ownerID, tile.coordinates.ID);

		Entity illusion = GameManager.Instance.GetEntityFromID(_illusionID);
		if (IsShownToLocalPlayer && m_specialAbility != null)
			PlayAbilityFeedback(m_specialAbility.data, m_specialAbility.data.onSingleAttackHitVFXPool, m_specialAbility.data.onSingleAttackHitSFXID, illusion.transform.position);
		illusion.BecomeIllusionOf(this, _ticks);
		m_illusionID = _illusionID;
		illusion.Equipment.onDeath += OnIllusionDeath;
		m_equipment.onDeath += OnIllusionSourceDeath;
		LearnAction(EntityActionEnumID.SwapWithIllusion, m_data.reactor != null ? m_data.reactor.ID : string.Empty);
		LogConsole.AddLog(string.Format(LocalizationManager.Instance.Get(LocalizationKey.log_illusion_summoned), LogConsole.Unit(this)), LogConsole.LogEventType.ActionResolution, null, this);
	}

	private void BecomeIllusionOf ( Entity _source, int _ticks )
	{
		m_illusionSourceID = _source.ID;
		m_knownedActions.RemoveAll(actionID => GameAssets.current.game.entityActionsData[actionID].GetMainActionType() == EntityActionData.MainActionType.Attack);
		m_knowedModActions.RemoveAll(actionID => GameAssets.current.game.entityActionsData[actionID].IsSpecialAbility);
		m_specialAbility = null;
		AddStatus(EntityStatusEnumID.Illusion, _ticks, null, false);
	}

	private void OnIllusionDeath ( int _illusionID )
	{
		if (_illusionID != m_illusionID)
			return;

		GameManager.Instance.GetEntityFromID(_illusionID).Equipment.onDeath -= OnIllusionDeath;
		m_equipment.onDeath -= OnIllusionSourceDeath;
		m_illusionID = -1;
		ForgetAction(EntityActionEnumID.SwapWithIllusion);
	}

	private void OnIllusionSourceDeath ( int _sourceID )
	{
		Entity illusion = Illusion;
		if (illusion != null && !illusion.Equipment.IsDead)
			illusion.Equipment.InstantDeath(EntityEquipmentPlugin.DeathCause.Vanish);
	}

	private void LearnAction ( EntityActionEnumID _actionID, string _componentID )
	{
		if (!m_knownedActions.Contains(_actionID))
			m_knownedActions.Add(_actionID);
		m_componentLinkedToAction[_actionID] = new List<string>() { _componentID };
	}

	private void ForgetAction ( EntityActionEnumID _actionID )
	{
		m_knownedActions.Remove(_actionID);
		m_componentLinkedToAction.Remove(_actionID);
	}

#if UNITY_EDITOR
	[FoldoutGroup("Special abilities (debug)"), ShowIf("@UnityEngine.Application.isPlaying"), Button]
	private void DebugGrantStatus ( EntityStatusEnumID _status = EntityStatusEnumID.Echo, int _chargesOrTicks = 3 )
	{
		AddStatus(_status, _chargesOrTicks);
	}

	[FoldoutGroup("Special abilities (debug)"), ShowIf("@UnityEngine.Application.isPlaying"), Button]
	private void DebugRetreat ( int _ticksBack = 3 )
	{
		Retreat(_ticksBack);
	}

	[FoldoutGroup("Special abilities (debug)"), ShowIf("@UnityEngine.Application.isPlaying"), Button]
	private void DebugSummonIllusion ( int _ticks = 5 )
	{
		SummonIllusion(_ticks, m_displacement.Coordinates.ID, GameManager.Instance.PlayersEntityAnchor[m_ownerID].ReserveResolutionID(m_ownerID));
	}

	[FoldoutGroup("Special abilities (debug)"), ShowIf("@UnityEngine.Application.isPlaying"), Button]
	private void DebugFillSpecialAbility ()
	{
		m_specialAbility?.DebugFill();
	}
#endif

	#endregion

}
