using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Unity.Netcode;
using System.Linq;

public class AttackAction : AEntityAction
{
	public SingleAttackInfo[] attacksInfos; //reset at each active tick
	public bool isRiposte;
	public int originTileID = -1;
	public TurnManager.RecordedAction[] reactions;
	private readonly HashSet<int> m_hitEntityIDs = new();
	private int m_attacksPerTick = 1;
	private int[] m_reboundTargetIDs = System.Array.Empty<int>();
	private LogCard m_pendingEntry;

	//for client only
	private HashSet<Tile> m_tilesInRange;
	private List<int> m_orientations = new();

	public struct AreaHit : INetworkSerializable
	{
		public int entityID;
		public int tileID;
		public int damage;
		public float evadeChance;
		public bool didEvade;

		public Entity Victim => GameManager.Instance.GetEntityFromID(entityID);

		public void NetworkSerialize<T> ( BufferSerializer<T> serializer ) where T : IReaderWriter
		{
			serializer.SerializeValue(ref entityID);
			serializer.SerializeValue(ref tileID);
			serializer.SerializeValue(ref damage);
			serializer.SerializeValue(ref evadeChance);
			serializer.SerializeValue(ref didEvade);
		}
	}

	public struct EffectHit : INetworkSerializable
	{
		public int effectIndex;
		public int entityID;

		public Entity Victim => GameManager.Instance.GetEntityFromID(entityID);

		public void NetworkSerialize<T> ( BufferSerializer<T> serializer ) where T : IReaderWriter
		{
			serializer.SerializeValue(ref effectIndex);
			serializer.SerializeValue(ref entityID);
		}
	}

	public class SingleAttackInfo : INetworkSerializable
	{
		public bool isAttackSuccessfull;
		public bool didTargetDodge;
		public bool[] areStatusesSuccess;
		public short[] statusIds;
		public short[] statusDurations;
		public int damage;
		public int hittedTileID;
		public int curveTileID = -1;
		public int strikeTileID = -1;
		public int[] areaTileIDs = System.Array.Empty<int>();
		public AreaHit[] areaHits = System.Array.Empty<AreaHit>();
		public EffectHit[] effectHits = System.Array.Empty<EffectHit>();

		public Tile CurveTile => TileAt(curveTileID);
		public Tile StrikeTile => TileAt(strikeTileID);
		public Tile ShotOrigin => curveTileID >= 0 ? CurveTile : StrikeTile;

		private static Tile TileAt ( int _tileID ) => _tileID >= 0 && _tileID < GridManager.Instance.Tiles.Length ? GridManager.Instance.Tiles[_tileID] : null;

		public void NetworkSerialize<T> ( BufferSerializer<T> serializer ) where T : IReaderWriter
		{
			serializer.SerializeValue(ref isAttackSuccessfull);
			serializer.SerializeValue(ref didTargetDodge);
			serializer.SerializeNullable(ref areStatusesSuccess);
			serializer.SerializeNullable(ref statusIds);
			serializer.SerializeNullable(ref statusDurations);
			serializer.SerializeValue(ref damage);
			serializer.SerializeValue(ref hittedTileID);
			serializer.SerializeValue(ref curveTileID);
			serializer.SerializeValue(ref strikeTileID);
			serializer.SerializeValue(ref areaTileIDs);
			serializer.SerializeValue(ref areaHits);
			serializer.SerializeValue(ref effectHits);
		}
	}

	public override void NetworkSerialize<T> ( BufferSerializer<T> serializer )
	{
		base.NetworkSerialize(serializer);
		serializer.SerializeValue(ref isRiposte);
		serializer.SerializeValue(ref originTileID);
		serializer.SerializeValue(ref m_attacksPerTick);
		serializer.SerializeValue(ref m_reboundTargetIDs);
		serializer.SerializeNullableObjects(ref attacksInfos);
		serializer.SerializeNullableObjects(ref reactions);
	}

	private int GetTargetIndex ( int _attackIndex )
	{
		return Mathf.Max(0, ActiveLifetime) * m_attacksPerTick + _attackIndex;
	}

	private bool IsReboundAttack ( int _attackIndex, out Entity _target )
	{
		int reboundIndex = _attackIndex - m_attacksPerTick;
		_target = reboundIndex >= 0 && reboundIndex < m_reboundTargetIDs.Length ? GameManager.Instance.GetEntityFromID(m_reboundTargetIDs[reboundIndex]) : null;
		return reboundIndex >= 0;
	}

	public Entity GetTargetEntityAt ( int _attackIndex )
	{
		if (IsReboundAttack(_attackIndex, out Entity reboundTarget))
			return reboundTarget;

		int index = GetTargetIndex(_attackIndex);

		return targetedEntityIDs != null && index >= 0 && index < targetedEntityIDs.Length
			? GameManager.Instance.GetEntityFromID(targetedEntityIDs[index])
			: null;
	}

	public Tile GetTargetTileAt ( int _attackIndex )
	{
		if (IsReboundAttack(_attackIndex, out Entity reboundTarget))
			return reboundTarget == null ? null : reboundTarget.Displacement.Coordinates.GetTile();

		int index = GetTargetIndex(_attackIndex);

		return targetTileIDs != null && index >= 0 && index < targetTileIDs.Length
			? GridManager.Instance.Tiles[targetTileIDs[index]]
			: null;
	}

	public bool Intercepts ( Entity _entity )
	{
		AEntityAction otherAction = _entity == null || TurnManager.Instance == null ? null : TurnManager.Instance.GetActionPerformedAtTick(_entity.ID);

		return otherAction != null && Data.Intercepts(otherAction.Data);
	}

	public Tile GetDepartureTileOf ( Entity _entity )
	{
		return _entity == null ? null : GridManager.Instance.Tiles[_entity.GetTileAtCurrentTickStart()];
	}

	public Tile GetExchangeTileOf ( Entity _entity )
	{
		if (_entity == null)
			return null;

		if (Intercepts(_entity))
			return GetDepartureTileOf(_entity);

		return GridManager.Instance.Tiles[TurnManager.Instance.GetEntityPositionAtEndOfTick(_entity)];
	}

	public Entity GetEntityCaughtOn ( Tile _tile )
	{
		if (_tile == null)
			return null;

		foreach (EntityAnchor anchor in GameManager.Instance.PlayersEntityAnchor)
		{
			foreach (Entity entity in anchor.Entities)
			{
				if (!entity.Equipment.IsDead && GetExchangeTileOf(entity) == _tile)
					return entity;
			}
		}

		return null;
	}

	public bool DidDesignatedTargetEscapeReach ( int _attackIndex )
	{
		Entity targetEntity = GetTargetEntityAt(_attackIndex);
		if (targetEntity == null || PerformingEntity == null)
			return false;

		Tile exchangeTile = GetExchangeTileOf(targetEntity);
		if (exchangeTile == null || exchangeTile == GetTargetTileAt(_attackIndex))
			return false;

		Tile from = GetAttackOriginTile();

		return from != null && !PerformingEntity.Equipment.IsTileInWeaponRange(this, true, from, OrientationAtPerform, exchangeTile, true);
	}

	public virtual Tile GetAttackOriginTile ()
	{
		return originTileID >= 0 ? GridManager.Instance.Tiles[originTileID] : PerformingEntity.Displacement.Coordinates.GetTile();
	}

	public virtual int GetOwnMovementLength ()
	{
		return 0;
	}

	public bool HasHit ( Entity _entity )
	{
		return m_hitEntityIDs.Contains(_entity.ID);
	}

	public bool RegisterHitOn ( Entity _entity )
	{
		return m_hitEntityIDs.Add(_entity.ID);
	}

	public bool TryGetReactionOf ( Entity _entity, out AttackAction _reaction )
	{
		TurnManager.RecordedAction recorded = reactions == null ? null : System.Array.Find(reactions, reaction => reaction.performingEntityID == _entity.ID);
		_reaction = recorded?.action as AttackAction;
		return _reaction != null;
	}

	public virtual Tile GetPlannedStrikeTile ( Tile _from, Tile _target )
	{
		return _from;
	}

	public override void ConflictCheckPrewarm ()
	{
		base.ConflictCheckPrewarm();

		int maxTarget = targetTileIDs == null || actualDuration <= 0 ? 0 : targetTileIDs.Length / actualDuration;
		m_attacksPerTick = Mathf.Max(1, maxTarget);
		m_reboundTargetIDs = System.Array.Empty<int>();
		attacksInfos = new SingleAttackInfo[maxTarget];
		for (int i = 0; i < attacksInfos.Length; i++)
			attacksInfos[i] = new();
	}

	private string GetTargetLabel ()
	{
		List<string> targetNames = GetTargetedEntityNames();
		return targetNames.Count > 0 ? string.Join(", ", targetNames)
			: GetStructureName(GetTargetTileAt(0)) ?? LocalizationManager.Instance.Get(LocalizationKey.log_use_weapon_ground);
	}

	public static string GetStructureName ( Tile _tile )
	{
		return SabotagePoints.TryGetLivingPoint(_tile, out int sabotagePointOwnerID) ? SabotagePoints.GetLocalizedName(sabotagePointOwnerID)
			: Item.TryGetTargetableOn(_tile, out Item item) ? item.Data.GetLocalizedName()
			: null;
	}

	public void LogPendingEntry ()
	{
		if (m_pendingEntry != null)
			LogEntry(m_pendingEntry);

		m_pendingEntry = null;
	}

	private void LogEntry ( LogCard _entry )
	{
		string line = _entry.Finish(LogConsole.Unit(PerformingEntity), LogConsole.ActionName(Data.GetLocalizedName()));
		LogConsole.AddLog(TagLogMessage(line), LogConsole.LogEventType.UseWeapon, _entry.HasDetails ? new LogConsole.LogDetails(_entry) : null, PerformingEntity);
	}

	private void AddDamageStep ( LogCard _entry, LogCard _damage, int _attackIndex )
	{
		if (Data.aoeType != EntityActionData.AOEType.Noone)
		{
			List<string> caughtNames = new();
			foreach (AreaHit hit in attacksInfos[_attackIndex].areaHits)
				caughtNames.Add(LogConsole.Unit(hit.Victim));
			if (caughtNames.Count == 0)
				return;

			_damage.target = string.Join(", ", caughtNames);
		}

		_entry.steps.Add(_damage);
	}

	private List<Entity> GetEntitiesCaughtIn ( List<Tile> _zone )
	{
		List<Entity> caught = new();
		foreach (EntityAnchor anchor in GameManager.Instance.PlayersEntityAnchor)
		{
			foreach (Entity entity in anchor.Entities)
			{
				if (!entity.Equipment.IsDead && _zone.Contains(GetExchangeTileOf(entity)))
					caught.Add(entity);
			}
		}

		return caught;
	}

	public override void Prepare ( Entity.EntityState _state )
	{
		m_hitEntityIDs.Clear();
		if (targetedEntityIDs != null || (Data.aoeType != EntityActionData.AOEType.Noone && targetTileIDs != null))
		{
			LogCard entry = LogCard.Action(Data, LogConsole.Unit(PerformingEntity), GetTargetLabel());

			for (int attackCount = 0; attackCount < attacksInfos.Length; attackCount++)
				PrepareSingleAttack(attackCount, entry, null);

			if (IsBoostedBy(EntityStatusEnumID.Rebound) && Data.type == EntityActionData.ActionType.DistanceAttack && Data.aoeType == EntityActionData.AOEType.Noone)
				AddRebounds(entry);

			if (isRiposte)
				m_pendingEntry = entry;
			else
				LogEntry(entry);
		}

		PrepareReactions();
	}

	private void PrepareReactions ()
	{
		List<TurnManager.RecordedAction> prepared = new();
		foreach (Entity struck in GetStruckEntities())
		{
			foreach (EntityStatusEnumID statusID in struck.Status)
			{
				if (struck.GetRemainingStatusDuration(statusID) > 0
					&& GameAssets.current.game.entityStatus[statusID].PrepareReaction(this, struck) is AttackAction reaction)
					prepared.Add(new(reaction, struck.State));
			}
		}

		reactions = prepared.ToArray();
	}

	private HashSet<Entity> GetStruckEntities ()
	{
		HashSet<Entity> struck = new();
		for (int i = 0; attacksInfos != null && i < attacksInfos.Length; i++)
		{
			if (!attacksInfos[i].isAttackSuccessfull)
				continue;

			foreach (AreaHit hit in attacksInfos[i].areaHits)
				struck.Add(hit.Victim);
			if (Data.aoeType == EntityActionData.AOEType.Noone && GetTargetEntityAt(i) is Entity target)
				struck.Add(target);
		}

		return struck;
	}

	private int OrientationAtPerform => orientationAtPerform < 0 ? PerformingEntity.Displacement.CurrentOrientation : orientationAtPerform;

	private void PrepareArea ( SingleAttackInfo _info, Tile _center )
	{
		Entity performer = PerformingEntity;
		List<Tile> zone = performer.Equipment.GetTilesInAoERangeFrom(this, GetAttackOriginTile(), _center, OrientationAtPerform, _entityOnTile: GetEntityCaughtOn);
		Tile blastOrigin = Data.aoECenterType == EntityActionData.AOECenterType.Self ? _info.StrikeTile : _center;

		List<AreaHit> hits = new();
		foreach (Entity victim in GetEntitiesCaughtIn(zone))
		{
			Tile tile = GetExchangeTileOf(victim);
			float evadeChance = victim.Equipment.GetAreaEvadeChance(this, blastOrigin, tile, true);
			bool didEvade = Random.value < evadeChance;
			int damage = performer.Equipment.Weapons[linkedEquipmentId].GetDamage(performer, victim, this, tile, out _, _info.ShotOrigin);
			hits.Add(new()
			{
				entityID = victim.ID,
				tileID = tile.coordinates.ID,
				damage = didEvade ? Mathf.RoundToInt(damage * GameConfig.current.game.aoeEvadedDamageRatio) : damage,
				evadeChance = evadeChance,
				didEvade = didEvade
			});
		}

		_info.areaTileIDs = zone.Select(tile => tile.coordinates.ID).ToArray();
		_info.areaHits = hits.ToArray();
	}

	private void PrepareEffectHits ( int _attackIndex )
	{
		List<EffectHit> hits = new();
		for (int i = 0; effects != null && i < effects.Length; i++)
			foreach (Entity victim in GetPassiveEffectTargets(effects[i], _attackIndex))
				hits.Add(new() { effectIndex = i, entityID = victim.ID });

		attacksInfos[_attackIndex].effectHits = hits.ToArray();
	}

	private List<Entity> GetPassiveEffectTargets ( AEntityPassiveEffect.PassiveEffectContainer _effect, int _attackIndex )
	{
		if (_effect.aoeType == EntityActionData.AOEType.Noone)
			return GetTargetEntityAt(_attackIndex) is Entity target ? new() { target } : new();

		Tile center = GetTargetTileAt(_attackIndex);
		if (center == null)
			return new();

		Tile from = _effect.centerType == EntityActionData.AOECenterType.Self ? GetAttackOriginTile() : center;
		int minDistance = _effect.effectRange.x != -1 ? _effect.effectRange.x : Data.aoeMinEffectRange;
		bool coversWholeZone = _effect.effectRange.y == -1 || _effect.effectRange.y == Data.aoeMaxEffectRange;
		int maxDistance = (_effect.effectRange.y != -1 ? _effect.effectRange.y : Data.aoeMaxEffectRange)
			+ (coversWholeZone ? Data.GetOverdriveZoneBonus(this, PerformingEntity) : 0);
		return GetEntitiesCaughtIn(GridManager.Instance.GetTilesInAoERange(_effect.aoeType, PerformingEntity, from, center, minDistance, maxDistance
			, Data.maxChainedTarget, true, OrientationAtPerform, GetEntityCaughtOn));
	}

	private void PrepareSingleAttack ( int attackCount, LogCard entry, Tile _forcedBend )
	{
		SingleAttackInfo attackInfo = attacksInfos[attackCount];
		attackInfo.curveTileID = -1;
		attackInfo.strikeTileID = GetAttackOriginTile().coordinates.ID;

		Entity targetEntity = GetTargetEntityAt(attackCount);
		Tile coverHitted = null;
		if (Data.aoeType != EntityActionData.AOEType.Noone)
		{
			attackInfo.isAttackSuccessfull = true;

			Tile strikeTile = attackInfo.StrikeTile;
			Tile aoeCenter = GridManager.Instance.Tiles[targetTileIDs[GetTargetIndex(attackCount)]];
			bool isBlockedByWall = GridManager.Instance.IsThereBlockingWallBetween(strikeTile, aoeCenter, true, out coverHitted);

			if (isBlockedByWall && PerformingEntity.Equipment.TryCurveShot(this, strikeTile, aoeCenter, out Tile curveTile))
			{
				attackInfo.curveTileID = curveTile.coordinates.ID;
				coverHitted = null;
			}
			else if (isBlockedByWall)
				targetTileIDs[GetTargetIndex(attackCount)] = coverHitted.coordinates.ID;

			PrepareArea(attackInfo, GetTargetTileAt(attackCount));
		}
		else if (targetEntity == null)
		{
			Tile targetTile = GetTargetTileAt(attackCount);
			attackInfo.isAttackSuccessfull = SabotagePoints.TryGetLivingPoint(targetTile, out _) || Item.TryGetTargetableOn(targetTile, out _)
				? PerformingEntity.Equipment.StructureAttackRoll(this, attackInfo, targetTile, entry, out coverHitted)
				: true;
		}
		else if (!isRiposte && !GridManager.Instance.IsDetectedBy(PerformingEntity.OwnerID, targetEntity))
		{
			attackInfo.isAttackSuccessfull = false;
			entry.steps.Add(LogCard.Note(LocalizationKey.log_card_not_detected, LogConsole.Unit(targetEntity)));
		}
		else if (_forcedBend == null && DidDesignatedTargetEscapeReach(attackCount))
		{
			attackInfo.isAttackSuccessfull = false;
			attackInfo.didTargetDodge = true;
			entry.steps.Add(LogCard.Miss(LogConsole.Unit(PerformingEntity), LogConsole.Unit(targetEntity)));
		}
		else
			attackInfo.isAttackSuccessfull = PerformingEntity.Equipment.AttackRoll(this, attackInfo, targetEntity, entry, out coverHitted, _forcedBend);

		attackInfo.hittedTileID = coverHitted == null ? -1 : coverHitted.coordinates.ID;

		if (attackInfo.isAttackSuccessfull && targetEntity != null)
		{
			List<ApplyStatusPassiveEffect> appliedStatusEffects = Data.GetAppliedStatusEffects(this, PerformingEntity, targetEntity);
			attackInfo.statusIds = new short[appliedStatusEffects.Count];
			attackInfo.statusDurations = new short[appliedStatusEffects.Count];
			for (int i = 0; i < appliedStatusEffects.Count; i++)
			{
				attackInfo.statusIds[i] = (short)appliedStatusEffects[i].statusApplied;
				attackInfo.statusDurations[i] = (short)appliedStatusEffects[i].duration;
			}
			attackInfo.areStatusesSuccess = new bool[attackInfo.statusIds.Length];
			for (int i = 0; i < attackInfo.statusIds.Length; i++)
			{
				if (!appliedStatusEffects[i].Status.doesNeedRoll)
					attackInfo.areStatusesSuccess[i] = true;
				else
					attackInfo.areStatusesSuccess[i] = PerformingEntity.Equipment.StatusRoll(targetEntity, GameAssets.current.game.entityStatus[(EntityStatusEnumID)attackInfo.statusIds[i]]
					, this, entry);
			}

		}

		attackInfo.damage = PerformingEntity.Equipment.Weapons[linkedEquipmentId].GetDamage(PerformingEntity, targetEntity, this
			, GetExchangeTileOf(targetEntity), out LogCard damageCard, attackInfo.ShotOrigin);

		if (targetEntity == null && Data.aoeType == EntityActionData.AOEType.Noone)
			damageCard.target = GetStructureName(GetTargetTileAt(attackCount)) ?? damageCard.target;

		if (attackInfo.isAttackSuccessfull)
		{
			AddDamageStep(entry, damageCard, attackCount);
			PrepareEffectHits(attackCount);
		}

		if (coverHitted != null)
			RegisterCoverDamage(coverHitted, attackInfo.damage);
		else if (attackInfo.isAttackSuccessfull && targetEntity == null && Data.aoeType == EntityActionData.AOEType.Noone
			&& Item.TryGetTargetableOn(GetTargetTileAt(attackCount), out Item targetItem))
			targetItem.RegisterDamage(attackInfo.damage);
	}

	private static void RegisterCoverDamage ( Tile _cover, int _damage )
	{
		if (_cover.Wall != null)
			_cover.Wall.RegisterDamage(_damage);
		else if (Item.TryGetTargetableOn(_cover, out Item coverItem))
			coverItem.RegisterDamage(_damage);
	}

	private void AddRebounds ( LogCard _entry )
	{
		int baseCount = attacksInfos.Length;
		for (int i = 0; i < baseCount; i++)
		{
			Entity firstTarget = GetTargetEntityAt(i);
			if (!attacksInfos[i].isAttackSuccessfull || firstTarget == null || firstTarget.Equipment.IsDead)
				continue;

			Tile bounceTile = GetExchangeTileOf(firstTarget);
			Entity reboundTarget = PickReboundTarget(firstTarget, bounceTile);
			if (reboundTarget == null)
				continue;

			m_reboundTargetIDs = m_reboundTargetIDs.Append(reboundTarget.ID).ToArray();
			SingleAttackInfo[] infos = new SingleAttackInfo[attacksInfos.Length + 1];
			attacksInfos.CopyTo(infos, 0);
			infos[^1] = new();
			attacksInfos = infos;

			LogConsole.AddLog(string.Format(LocalizationManager.Instance.Get(LocalizationKey.log_rebound), LogConsole.Unit(PerformingEntity), LogConsole.Unit(reboundTarget)), LogConsole.LogEventType.ActionResolution, null, PerformingEntity);
			PrepareSingleAttack(attacksInfos.Length - 1, _entry, bounceTile);
		}
	}

	private bool IsTargetOfThisAttack ( Entity _entity )
	{
		return (targetedEntityIDs != null && System.Array.IndexOf(targetedEntityIDs, _entity.ID) >= 0) || m_reboundTargetIDs.Contains(_entity.ID);
	}

	private Entity PickReboundTarget ( Entity _firstTarget, Tile _bounceTile )
	{
		int remainingRange = Data.GetMaxRange(this, PerformingEntity, _firstTarget) - GetAttackOriginTile().coordinates.DistanceTo(_bounceTile.coordinates);
		List<Entity> candidates = new();
		foreach (EntityAnchor anchor in GameManager.Instance.PlayersEntityAnchor)
		{
			foreach (Entity entity in anchor.Entities)
			{
				if (entity.Equipment.IsDead || entity.IsAlliedTo(PerformingEntity.OwnerID) || IsTargetOfThisAttack(entity)
					|| !GridManager.Instance.IsDetectedBy(PerformingEntity.OwnerID, entity))
					continue;

				Tile tile = GetExchangeTileOf(entity);
				if (_bounceTile.coordinates.DistanceTo(tile.coordinates) <= remainingRange && !GridManager.Instance.IsThereBlockingWallBetween(_bounceTile, tile, true, out _))
					candidates.Add(entity);
			}
		}

		return candidates.Count == 0 ? null : candidates[Random.Range(0, candidates.Count)];
	}

	protected override void Perform ( Entity.EntityState _state )
	{
		PerformingEntity.AI.DOAllPrewarmCheck(this);
		if (targetedEntityIDs == null && Data.targetType != EntityActionData.TargetType.Tile)
		{
			Debug.LogError("No target error");
			base.Perform(_state);
			EndTick();
			return;
		}

		if (PerformingEntity.Equipment.IsDead)
		{
			base.Perform(_state);
			EndTick();
			return;
		}

		PerformingEntity.Equipment.Weapons[linkedEquipmentId].PerformAttack(this, () =>
		{
			base.Perform(_state);
			EndTick();
		});
	}

	#region Input

	public override void OnSelectActionTileInteractPredicatePrewarm ()
	{
		base.OnSelectActionTileInteractPredicatePrewarm();
		Entity user = GameManager.Instance.GetEntityFromID(performingEntityID);
		Tile from = GridManager.Instance.Tiles[TurnManager.Instance.GetLastRegisteredPositionOfEntity(performingEntityID)];
		int currentOrientation = TurnManager.Instance.GetLastRegisteredOrientationOfEntity(performingEntityID);
		int maxTargetAmount = Data.GetMaxTargetAmount(this, PerformingEntity, null);
		m_tilesInRange = null;

		if (TurnManager.Instance.IsRotationLockedFor(this))
			m_tilesInRange = user.Equipment.GetTilesInWeaponRange(this, false, from, currentOrientation, true).ToHashSet();
		else if (TurnManager.Instance.CurrentActionTargetTiles.Count % maxTargetAmount != 0)
			m_tilesInRange = user.Equipment.GetTilesInWeaponRange(this, false, from, m_orientations.Count == 0 ? currentOrientation : m_orientations[^1], true).ToHashSet();
		else
		{
			m_tilesInRange = new();
			for (int i = 0; i < 6; i++)
			{
				foreach (Tile tile in user.Equipment.GetTilesInWeaponRange(this, false, from, i, true))
					m_tilesInRange.Add(tile);
			}
		}
	}

	public override bool TileInteractPredicate ( Tile _tile )
	{
		return m_tilesInRange.Contains(_tile) && (Data.targetType == EntityActionData.TargetType.Tile || _tile.TryGetEntity(true, out _));
	}

	public override void RegisterInteraction ( Tile _tile )
	{
		Tile from = GridManager.Instance.Tiles[TurnManager.Instance.GetLastRegisteredPositionOfEntity(performingEntityID)];
		int currentOrientation = TurnManager.Instance.GetLastRegisteredOrientationOfEntity(performingEntityID);
		int targetOrientation = GridManager.Instance.GetClosestOrientation(from, _tile);
		if ((currentOrientation == targetOrientation && m_orientations.Count == 0) || TurnManager.Instance.IsRotationLockedFor(this))
		{
			base.RegisterInteraction(_tile);
			return;
		}

		int maxTargetAmount = Data.GetMaxTargetAmount(this, PerformingEntity, _tile.GetEntity(true));
		if (TurnManager.Instance.CurrentActionTargetTiles == null || TurnManager.Instance.CurrentActionTargetTiles.Count % maxTargetAmount == 0)
			m_orientations.Add(targetOrientation);

		TurnManager.Instance.AddTargetTileInCurrentAction(_tile, this);

		if (_tile.TryGetPlannedItemAt(TimeAtStartPerform, out Item item))
			item.Data.OnRegisterInteraction(this, item);

		if (TurnManager.Instance.CurrentActionTargetTiles.Count == maxTargetAmount * Data.tokenDuration)
		{
			RotateEntityAction modAction = TurnManager.Instance.GetAction(EntityActionEnumID.RotateEntity, performingEntityID, null, timeAtStart) as RotateEntityAction;
			modAction.targetTileIDs = new int[1];
			modAction.targetTileIDs[0] = _tile.coordinates.ID;
			modAction.targetedOrientationID = m_orientations.ToArray();
			TurnManager.Instance.RegisterActionAndMod(performingEntityID, TurnManager.Instance.CurrentActionSelected, modAction, TurnManager.Instance.GetDefaultStateOf(performingEntityID));
			TurnManager.Instance.RefreshActionDisplay(performingEntityID, true);
		}
	}

	#endregion
}
