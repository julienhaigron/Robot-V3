using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Sirenix.OdinInspector;
using System.Linq;


[CreateAssetMenu(fileName = "EntityActionData", menuName = "ScriptableObject/ActionData")]
public class EntityActionData : AParsableScriptableObject
{
	[Parsing("Nom")]
	public string displayName;
	[ReadOnly]
	public EntityActionEnumID enumID = EntityActionEnumID.Unknowned;

	public Sprite icon;
	[SerializeField, Parsing("Préparation")] private int m_tokenPreparationDuration;
	[SerializeField, Parsing("Refroidissement")] private int m_tokenCooldown;
	[Parsing("Durée")]
	public int tokenDuration = 1;
	[Parsing("Is Mod Action")]
	public bool isModAction = false;
	[ShowIf("@isModAction")]
	public bool isPlayedFirst = true;

	[Title("Animation")]
	public string preparationAnimationKey;
	public string afterPerformAnimationKey;
	public string performAnimationKey;
	[ShowIf("@type == ActionType.MeleeAttack || !string.IsNullOrEmpty(performAnimationKey)"), Min(0f)] public float performAnimationHitDelay = .3f;

	public enum PreparationAnimationMode
	{
		None,
		WindUp,
		Trigger
	}

	public enum RecoveryAnimationMode
	{
		None,
		Hold,
		Trigger
	}

	[ShowIf("@m_tokenPreparationDuration > 0"), Tooltip("Ticks de préparation. WindUp : la frappe s'arme lentement jusqu'à la pose armée et la tient, puis repart de là au tick d'action ; un tir vise sa cible dès la préparation. Trigger : joue preparationAnimationKey.")]
	public PreparationAnimationMode preparationAnimationMode;
	[ShowIf("@m_tokenPreparationDuration > 0 && preparationAnimationMode == PreparationAnimationMode.WindUp && type != ActionType.DistanceAttack"), Min(0f), Tooltip("Pose armée : secondes après le déclenchement de la frappe, à la vitesse du contrôleur, avant le délai d'impact.")]
	public float preparationHoldDelay = .2f;
	[ShowIf("@m_tokenPreparationDuration > 0 && preparationAnimationMode == PreparationAnimationMode.WindUp && type != ActionType.DistanceAttack"), Range(.1f, 1f), Tooltip("Part de la préparation passée à armer ; le reste tient la pose.")]
	public float preparationWindUpRatio = .8f;
	[ShowIf("@m_tokenCooldown > 0"), Tooltip("Ticks de refroidissement, après la dernière frappe. Hold : le geste ralentit et se fige à la pose de tenue, puis repart à la fin de l'action ; un tir garde la visée jusqu'à la fin de l'action. Trigger : joue afterPerformAnimationKey à ce moment-là.")]
	public RecoveryAnimationMode recoveryAnimationMode;
	[ShowIf("@m_tokenCooldown > 0 && recoveryAnimationMode != RecoveryAnimationMode.None && type != ActionType.DistanceAttack"), Min(0f), Tooltip("Secondes après le déclenchement de la frappe, à la vitesse du contrôleur, après le délai d'impact.")]
	public float recoveryHoldDelay = .6f;

	public bool IsShot => type == ActionType.DistanceAttack;
	public bool IsProjectileSpecial => type == ActionType.Special && visualEffectType == VisualEffectType.Projectile && projectilePool != null;
	public bool AimsDuringPreparation => (IsShot || IsProjectileSpecial) && preparationAnimationMode == PreparationAnimationMode.WindUp;
	public bool HoldsAimDuringCooldown => IsShot && recoveryAnimationMode == RecoveryAnimationMode.Hold;

	public bool KeepsAimAfterVolley ( bool _isLastPerformTick, int _cooldownTicks )
	{
		return KeepsAimAfterVolley(_isLastPerformTick, _cooldownTicks, HoldsAimDuringCooldown);
	}

	public static bool KeepsAimAfterVolley ( bool _isLastPerformTick, int _cooldownTicks, bool _holdsAimDuringCooldown )
	{
		return !_isLastPerformTick || _cooldownTicks > 0 && _holdsAimDuringCooldown;
	}
	[HideIf("@type == ActionType.MeleeAttack || type == ActionType.Movement"), Min(0f)] public float shotRecoilStrength = 1f;
	public SfxId onPerformSingleAttackSFXID;
	public SfxId onSingleAttackHitSFXID;
	[Tooltip("Joué au début de la préparation : montée de l'arme, mise en route.")]
	public SfxId onPreparationSFXID;
	[Tooltip("Charge : calée pour finir au moment du tir ou de la frappe.")]
	public SfxId onChargeSFXID;
	[Tooltip("Joué au début du refroidissement.")]
	public SfxId onCooldownSFXID;
	public PoolData onSingleAttackHitVFXPool;
	public PoolData onPerformVFXPool;
	[Tooltip("Effet de charge accroché à la bouche de l'arme pendant la préparation. Il grossit jusqu'au tir, puis s'éteint.")]
	public PoolData onPreparationVFXPool;
	public PoolData movementTrailPool;
	[Tooltip("Réglages de son propres à cette action : décalage, début et durée dans le fichier, volume, hauteur. Ils s'appliquent à ses sons et à ceux de ses effets. Réglables au labo d'animation, section Sons.")]
	public List<ActionSoundTweak> soundTweaks = new();

	public ActionSoundTweak FindSoundTweak ( SfxId _sound )
	{
		if (_sound == SfxId.None || soundTweaks == null)
			return null;

		foreach (ActionSoundTweak tweak in soundTweaks)
		{
			if (tweak != null && tweak.sound == _sound)
				return tweak;
		}

		return null;
	}

	public enum VisualEffectType
	{
		Projectile,
		Spell,
		OnlyCharacterAnimation
	}
	[Title("Visual Effect")]
	[Parsing("VisuelEffectType")]
	public VisualEffectType visualEffectType = VisualEffectType.OnlyCharacterAnimation;
	public float visualEffectDuration = .3f;

	[ShowIf("@visualEffectType == VisualEffectType.Projectile")] public PoolData projectilePool;
	[ShowIf("@visualEffectType == VisualEffectType.Projectile")] public float projectileSpeed = 40f;
	[ShowIf("@visualEffectType == VisualEffectType.Spell")] public GameObject spellVfxPrefab;
	[ShowIf("@visualEffectType == VisualEffectType.Spell")] public float spellVfxLifetime = 2f;

	public enum AttackProjectileMode
	{
		None,
		Single,
		Chain,
		Spray
	}
	[Title("Attack Projectile")]
	public AttackProjectileMode attackProjectileMode = AttackProjectileMode.None;
	[ShowIf("@attackProjectileMode != AttackProjectileMode.None")] public PoolData attackProjectilePool;
	[ShowIf("@attackProjectileMode != AttackProjectileMode.None")] public float attackProjectileSpeed = 20f;
	[ShowIf("@attackProjectileMode != AttackProjectileMode.None")] public bool doesAttackProjectileReturn;
	[ShowIf("@attackProjectileMode != AttackProjectileMode.None"), Tooltip("The projectile is the weapon itself: the hand is empty while it flies.")] public bool doesThrowWeapon;
	[ShowIf("@attackProjectileMode == AttackProjectileMode.Spray")] public int attackProjectileSprayCount = 10;
	[ShowIf("@attackProjectileMode == AttackProjectileMode.Spray")] public float attackProjectileSprayInterval = .04f;
	[ShowIf("@attackProjectileMode == AttackProjectileMode.Spray")] public bool doesSprayRepeatPerformVFX = true;

	[Title("Condition")]
	[Parsing("Condition")]
	public Condition.ConditionType conditionType = Condition.ConditionType.Noone;

	[Title("Stats")]
	public float previousActionAttackModificator = 0;

	public enum ActionType
	{
		DistanceAttack,
		MeleeAttack,
		Movement,
		Special
	}
	[Parsing("Type")]
	public ActionType type;

	public static bool IsRotationAction ( EntityActionEnumID _enumID )
	{
		return _enumID == EntityActionEnumID.RotateEntity || _enumID == EntityActionEnumID.RotateToEntity;
	}

	public bool IsRotation => IsRotationAction(enumID);

	public enum Interception
	{
		None,
		Moves,
		Rushes
	}
	[ShowIf("@type == ActionType.DistanceAttack || type == ActionType.MeleeAttack"), Parsing("Intercepte")]
	[Tooltip("Une cible qui se déplace pendant le tick de l'attaque est touchée sur la case qu'elle quitte si son action est interceptée (Moves : un déplacement, Rushes : une attaque de mêlée), sinon sur sa case d'arrivée.")]
	public Interception interception;

	public bool Intercepts ( EntityActionData _targetAction )
	{
		return _targetAction != null && Intercepts(_targetAction.type);
	}

	public bool Intercepts ( ActionType _moverType )
	{
		return interception switch
		{
			Interception.Moves => _moverType == ActionType.Movement,
			Interception.Rushes => _moverType == ActionType.MeleeAttack,
			_ => false
		};
	}

	[Parsing("CodeType")]
	public ActionCodeType codeType = ActionCodeType.Attack;
	public enum ActionCodeType
	{
		//NeighborMove,
		TargetTileMove,
		Attack,
		MoveThenAttack,
		Special,
		AddEffectToAction,
		ApplyEffect,
		InvokeEntity,
		TurnShield,
		TurnEntity,
		Wait,
		InvokeItem,
		JumpMove,
		MoveItem,
		SwapWithIllusion,
		SpecialAbility,
		DeployDrone,
		Escort
	}

	public enum SpecialAbilityEffect { Status, Retreat, Illusion }
	[ShowIf("@codeType == ActionCodeType.SpecialAbility"), Min(1)] public int abilityChargeMax = 5;
	[ShowIf("@codeType == ActionCodeType.SpecialAbility"), Min(1)] public int abilityRatio = 3;
	[ShowIf("@codeType == ActionCodeType.SpecialAbility")] public SpecialAbilityEffect abilityEffect;
	[ShowIf("@codeType == ActionCodeType.SpecialAbility && abilityEffect == SpecialAbilityEffect.Status")] public EntityStatusEnumID abilityStatus;

	public bool IsSpecialAbility => codeType == ActionCodeType.SpecialAbility;

	public bool CanCarrySpecialAbility ( EntityActionData _ability )
	{
		return _ability != null && !isModAction && codeType != ActionCodeType.Wait && type == _ability.type
			&& (_ability.abilityEffect != SpecialAbilityEffect.Retreat || codeType == ActionCodeType.TargetTileMove);
	}

	public int GetAbilityWindowLength ( int _charges )
	{
		return abilityEffect == SpecialAbilityEffect.Retreat ? 1 : _charges;
	}

	#region Target Vars
	[Title("Target")] //TODO: see this later https://odininspector.com/attributes/hide-if-group-attribute
	public enum TargetType
	{
		Self,
		OtherEntity,
		Tile
	}
	[Parsing("Target Type")]
	public TargetType targetType = TargetType.OtherEntity;
	public enum TrajectoryType
	{
		Direct,
		Mortar,
		Grenade,
		Underground,
		Throw
	}
	[Parsing("Trajectory Type")]
	public TrajectoryType trajectoryType = TrajectoryType.Direct;
	public bool FiresOverWalls => trajectoryType == TrajectoryType.Mortar || trajectoryType == TrajectoryType.Grenade;
	[ShowIf("@targetType != TargetType.Self"), Parsing("Min Distance")]
	public int minDistance;
	[ShowIf("@targetType != TargetType.Self"), Parsing("Max Distance")]
	public int maxDistance;

	[Parsing("Target Amount")]
	public int maxTargetAmount = 1;
	[ShowIf("@targetType == TargetType.OtherEntity"), Tooltip("Vise un allié choisi à la planification, au lieu d'un ennemi résolu au tick.")]
	public bool targetsAllies;
	#endregion

	#region AOE Vars
	public enum AOEType { Noone, Circle, Ray, LargeCone, ThinCone, LargeArc, ThinArc, Chain }

	[Parsing("AoE Type")]
	public AOEType aoeType = AOEType.Noone;
	[ShowIf("@aoeType != AOEType.Noone"), Parsing("Does Affect Tile")]
	public bool doesAffectTile = false;
	public enum AOECenterType
	{
		Self,
		Target
	}
	[ShowIf("@aoeType != AOEType.Noone"), Parsing("AoE Center Type")]
	public AOECenterType aoECenterType = AOECenterType.Self;
	[ShowIf("@aoeType != AOEType.Noone"), Parsing("Min AoE Effect Range")]
	public int aoeMinEffectRange = 0;
	[ShowIf("@aoeType != AOEType.Noone"), Parsing("Max AoE Effect Range")]
	public int aoeMaxEffectRange = 0;
	[ShowIf("@aoeType == AOEType.Chain"), Min(1)]
	public int maxChainedTarget = 1;
	[ShowIf("@aoeType == AOEType.Chain"), Min(1)]
	public float damageReductionOnChain = .1f;

	#endregion

	[Title("Damage"), Parsing("Hit Amount")]
	public int hitAmount = 1;
	public float damageFactor = 1f;
	[Parsing("Base damages")]
	public int baseDamage;

	/*[Title("Effect"), Parsing("Appliable Status")]
	public AEntityStatus[] appliableStatus;*/
	[Parsing("Status Hit Probability")]
	public float statusHitProbability;
	[Parsing("Passif")]
	public AEntityPassiveEffect.PassiveEffectContainer[] passiveEffects;

	[Title("Misc")]
	[ShowIf("@codeType == ActionCodeType.InvokeEntity")] public UnitPreset invocatedEntity;
	[ShowIf("@codeType == ActionCodeType.InvokeItem || codeType == ActionCodeType.MoveItem")] public AItemData invocatedItem;
	[ShowIf("@codeType == ActionCodeType.InvokeEntity || codeType == ActionCodeType.InvokeItem")] public int invocationCountLimit = 1;
	[ShowIf("@codeType == ActionCodeType.DeployDrone"), Min(1), Tooltip("Ticks pendant lesquels le drone posé tire avant de revenir seul. Son rayon de garde est le rayon max de la zone (AoE Circle, centrée sur la cible).")] public int deployDuration = 3;
	[ShowIf("@type == ActionType.Movement || codeType == ActionCodeType.MoveThenAttack ")] public int movementSpeed = 1;
	[ShowIf("@type == ActionType.Movement || codeType == ActionCodeType.MoveThenAttack "), Tooltip("Style de déplacement : l'état « Move <nom> » du calque Locomotion (Walk, Run, Dash…). Vide = Walk. En vol, l'état « Move Fly » passe devant.")]
	public string movementAnimation = "";


	public enum MainActionType
	{
		Attack,
		Movement,
		Special
	}

	public bool DoesResolveItsOwnTarget ()
	{
		MainActionType mainType = GetMainActionType();
		return targetType == TargetType.OtherEntity && !targetsAllies
			&& (mainType == MainActionType.Attack || mainType == MainActionType.Special);
	}

	public bool NeedsDetectedTarget => aoeType == AOEType.Noone || aoECenterType == AOECenterType.Target;

	public bool HeatsItsUnit => !IsRotation && codeType != ActionCodeType.Wait
		&& (type != ActionType.Movement || codeType == ActionCodeType.SpecialAbility);

	public bool FiresProjectileAtTarget ()
	{
		return type == ActionType.DistanceAttack
			&& (aoeType == AOEType.Noone || (aoeType == AOEType.Circle && aoECenterType == AOECenterType.Target && targetType != TargetType.Self));
	}

	public bool MovesItsUnit => codeType == ActionCodeType.TargetTileMove || codeType == ActionCodeType.JumpMove || codeType == ActionCodeType.MoveThenAttack;

	public bool ClaimsTargetTiles => codeType == ActionCodeType.InvokeItem || codeType == ActionCodeType.InvokeEntity;

	public bool DoesNeedATargetTile ()
	{
		return targetType != TargetType.Self
			&& codeType != ActionCodeType.Wait
			&& !DoesResolveItsOwnTarget();
	}

	public bool TryGetInvocationTool ( Entity _entity, string _linkedEquipmentID, out ToolEquipment _tool )
	{
		_tool = null;
		return codeType == ActionCodeType.InvokeItem && invocatedItem != null && _entity != null && !string.IsNullOrEmpty(_linkedEquipmentID)
			&& _entity.Equipment.Tools.TryGetValue(_linkedEquipmentID, out _tool) && _tool != null;
	}

	public bool CanInvokeMore ( Entity _entity, string _linkedEquipmentID )
	{
		if (codeType == ActionCodeType.InvokeEntity)
			return _entity == null || _entity.CountLivingInvocationsFrom(_linkedEquipmentID) < invocationCountLimit;

		return !TryGetInvocationTool(_entity, _linkedEquipmentID, out ToolEquipment tool) || invocatedItem.InvokeItemPredicate(tool, this);
	}

	public MainActionType GetMainActionType ()
	{
		if (IsRotation)
			return MainActionType.Special;

		switch (type)
		{
			case ActionType.DistanceAttack:
			case ActionType.MeleeAttack:
				return MainActionType.Attack;
			case ActionType.Movement:
				return MainActionType.Movement;
			case ActionType.Special:
				return MainActionType.Special;
		}

		return MainActionType.Special;
	}

	#region Getters

	public bool ContainsEffect (Entity _user, EntityPassiveEffectEnumID _enumID, out AEntityPassiveEffect.PassiveEffectContainer _passiveEffect )
	{
		foreach (AEntityPassiveEffect.PassiveEffectContainer effectContainer in passiveEffects)
		{
			if (effectContainer.enumID == _enumID)
			{
				_passiveEffect = effectContainer;
				return true;
			}
		}

		foreach(AEntityPassiveEffect.PassiveEffectContainer effectContainer in _user.AllPassiveEffects)
		{
			if (effectContainer.enumID == _enumID)
			{
				_passiveEffect = effectContainer;
				return true;
			}
		}

		_passiveEffect = new AEntityPassiveEffect.PassiveEffectContainer() { enumID = EntityPassiveEffectEnumID.Unknown, conditionType = Condition.ConditionType.Noone };
		return false;
	}

	public int GetTokenTotalCost ( AEntityAction _action, Entity _performingEntity, Entity _targetEntity )
	{
		return GetTokenPreparationCost(_action, _performingEntity, _targetEntity) + GetTokenCooldownCost(_action, _performingEntity, _targetEntity) + tokenDuration;
	}

	public int GetTokenPreparationCost ( AEntityAction _action, Entity _performingEntity, Entity _targetEntity )
	{
		int totalTokenCooldown = m_tokenPreparationDuration;
		if (_action != null && _performingEntity != null && ContainsEffect(_performingEntity, EntityPassiveEffectEnumID.PreparationCostReduction, out AEntityPassiveEffect.PassiveEffectContainer effectContainer)
			&& Condition.UseConditionPredicate(_action, _performingEntity, _targetEntity, effectContainer.conditionType))
		{
			totalTokenCooldown -= (GameAssets.current.game.entityEffects[EntityPassiveEffectEnumID.PreparationCostReduction] as PreparationCostReductionPassiveEffect).reductionAmount;
		}

		if (_action != null && _performingEntity != null && ContainsEffect(_performingEntity, EntityPassiveEffectEnumID.QuickDraw, out AEntityPassiveEffect.PassiveEffectContainer effectContainer2)
			&& Condition.UseConditionPredicate(_action, _performingEntity, _targetEntity, effectContainer2.conditionType))
		{
			totalTokenCooldown -= (GameAssets.current.game.entityEffects[EntityPassiveEffectEnumID.QuickDraw] as QuickDrawPassiveEffect).reductionAmount;
		}

		if (_performingEntity != null && _performingEntity.HasChargeFor(EntityStatusEnumID.Sabotaged, _action))
			totalTokenCooldown += (GameAssets.current.game.entityStatus[EntityStatusEnumID.Sabotaged] as SabotagedStatus).extraPreparation;

		return Mathf.Max(0, totalTokenCooldown);
	}

	public int GetTokenCooldownCost ( AEntityAction _action, Entity _performingEntity, Entity _targetEntity )
	{
		int totalTokenCooldown = m_tokenCooldown;
		if (_action != null && _performingEntity != null && ContainsEffect(_performingEntity, EntityPassiveEffectEnumID.CooldownCostReduction, out AEntityPassiveEffect.PassiveEffectContainer effectContainer)
			&& Condition.UseConditionPredicate(_action, _performingEntity, _targetEntity, effectContainer.conditionType))
		{
			totalTokenCooldown -= (GameAssets.current.game.entityEffects[EntityPassiveEffectEnumID.CooldownCostReduction] as CooldownCostReductionPassiveEffect).reductionAmount;
		}

		if (_action != null && _performingEntity != null && ContainsEffect(_performingEntity, EntityPassiveEffectEnumID.QuickDraw, out AEntityPassiveEffect.PassiveEffectContainer effectContainer2)
			&& Condition.UseConditionPredicate(_action, _performingEntity, _targetEntity, effectContainer2.conditionType))
		{
			totalTokenCooldown -= (GameAssets.current.game.entityEffects[EntityPassiveEffectEnumID.QuickDraw] as QuickDrawPassiveEffect).reductionAmount;
		}

		return Mathf.Max(0, totalTokenCooldown);
	}

	public int GetMaxRange ( AEntityAction _action, Entity _performingEntity, Entity _targetEntity )
	{
		int range = maxDistance;
		if (_action != null && _performingEntity != null && ContainsEffect(_performingEntity, EntityPassiveEffectEnumID.MaxRangeUp, out AEntityPassiveEffect.PassiveEffectContainer effectContainer)
			&& Condition.UseConditionPredicate(_action, _performingEntity, _targetEntity, effectContainer.conditionType))
		{
			range += (GameAssets.current.game.entityEffects[EntityPassiveEffectEnumID.MaxRangeUp] as MaxRangeUpPassiveEffect).rangeBoostAmount;
		}

		if (aoECenterType == AOECenterType.Self)
			range += GetOverdriveZoneBonus(_action, _performingEntity);

		return range;
	}

	public int GetAoEMaxRange ( AEntityAction _action, Entity _performingEntity, Entity _targetEntity )
	{
		int range = aoeMaxEffectRange;
		if (_action != null && _performingEntity != null && ContainsEffect(_performingEntity, EntityPassiveEffectEnumID.MaxAoERangeUp, out AEntityPassiveEffect.PassiveEffectContainer effectContainer)
			&& Condition.UseConditionPredicate(_action, _performingEntity, _targetEntity, effectContainer.conditionType))
		{
			range += (GameAssets.current.game.entityEffects[EntityPassiveEffectEnumID.MaxAoERangeUp] as MaxAoERangeUpPassiveEffect).rangeBoostAmount;
		}

		if (aoECenterType == AOECenterType.Target)
			range += GetOverdriveZoneBonus(_action, _performingEntity);

		return range;
	}

	public int GetZoneMaxRange ( AEntityAction _action, Entity _performingEntity, Entity _targetEntity )
	{
		return aoECenterType == AOECenterType.Self ? GetMaxRange(_action, _performingEntity, _targetEntity) : GetAoEMaxRange(_action, _performingEntity, _targetEntity);
	}

	private bool IsMultiTarget => maxTargetAmount > 1;

	public int GetOverdriveZoneBonus ( AEntityAction _action, Entity _performingEntity )
	{
		return aoeType != AOEType.Noone && !IsMultiTarget && _performingEntity != null && _performingEntity.HasChargeFor(EntityStatusEnumID.Overdrive, _action)
			? (GameAssets.current.game.entityStatus[EntityStatusEnumID.Overdrive] as OverdriveStatus).bonusZoneRange
			: 0;
	}

	public int GetMaxTargetAmount ( AEntityAction _action, Entity _performingEntity, Entity _targetEntity )
	{
		int amount = maxTargetAmount;
		if (_action != null && _performingEntity != null && ContainsEffect(_performingEntity, EntityPassiveEffectEnumID.MaxTargetUp, out AEntityPassiveEffect.PassiveEffectContainer effectContainer)
			&& Condition.UseConditionPredicate(_action, _performingEntity, _targetEntity, effectContainer.conditionType))
		{
			amount += (GameAssets.current.game.entityEffects[EntityPassiveEffectEnumID.MaxTargetUp] as MaxTargetUpPassiveEffect).targetBoostAmount;
		}

		if (IsMultiTarget && _performingEntity != null && _performingEntity.HasChargeFor(EntityStatusEnumID.Overdrive, _action))
			amount += (GameAssets.current.game.entityStatus[EntityStatusEnumID.Overdrive] as OverdriveStatus).bonusTargets;

		return amount;
	}

	public float GetDamageFactor ( AEntityAction _action, Entity _performingEntity, Entity _targetEntity )
	{
		float totalDamageFactor = damageFactor;
		if (_action != null && _performingEntity != null)
			totalDamageFactor += GetConditionalDamageBonus(_action, _performingEntity, _targetEntity);

		if (_performingEntity != null && _performingEntity.HasChargeFor(EntityStatusEnumID.Assault, _action))
			totalDamageFactor += (GameAssets.current.game.entityStatus[EntityStatusEnumID.Assault] as AssaultStatus).GetDamageBonus(_action, _performingEntity);

		if (_action != null && _performingEntity != null && ContainsEffect(_performingEntity, EntityPassiveEffectEnumID.Horde, out AEntityPassiveEffect.PassiveEffectContainer hordeEffect)
			&& Condition.UseConditionPredicate(_action, _performingEntity, _targetEntity, hordeEffect.conditionType))
			totalDamageFactor += (GameAssets.current.game.entityEffects[EntityPassiveEffectEnumID.Horde] as HordePassiveEffect).GetDamageBonus(_performingEntity);

		return totalDamageFactor;
	}

	private float GetConditionalDamageBonus ( AEntityAction _action, Entity _performingEntity, Entity _targetEntity )
	{
		float bonus = 0f;
		HashSet<EntityPassiveEffectEnumID> counted = new();
		foreach (AEntityPassiveEffect.PassiveEffectContainer container in passiveEffects.Concat(_performingEntity.AllPassiveEffects))
		{
			if (GameAssets.current.game.entityEffects.TryGetValue(container.enumID, out AEntityPassiveEffect effect) && effect is DamageUpPassiveEffect damageUp
				&& counted.Add(container.enumID) && Condition.UseConditionPredicate(_action, _performingEntity, _targetEntity, container.conditionType))
				bonus += damageUp.damageBoostAmount;
		}

		return bonus;
	}

	public bool HasTargetBonusAgainst ( AEntityAction _action, Entity _performingEntity, Entity _targetEntity )
	{
		foreach (AEntityPassiveEffect.PassiveEffectContainer container in passiveEffects.Concat(_performingEntity.AllPassiveEffects))
		{
			if (Condition.IsTargetState(container.conditionType) && Condition.UseConditionPredicate(_action, _performingEntity, _targetEntity, container.conditionType))
				return true;
		}

		return false;
	}

	public void ApplyTileEffects ( IEnumerable<int> _tileIDs, Entity _performingEntity )
	{
		if (!doesAffectTile || _tileIDs == null)
			return;

		Tile[] tiles = GridManager.Instance.Tiles;
		foreach (int tileID in _tileIDs)
		{
			foreach (AEntityPassiveEffect.PassiveEffectContainer effect in passiveEffects)
			{
				if (effect.targetType != TargetType.Self)
					GameAssets.current.game.entityEffects[effect.enumID].ApplyEffect(tiles[tileID], _performingEntity);
			}
		}
	}

	public bool ReadsTargetStatus ( EntityStatusEnumID _statusID )
	{
		return passiveEffects.Any(_container => Condition.ReadsTargetStatus(_container.conditionType, _statusID));
	}

	public int GetHitAmount ( AEntityAction _action, Entity _performingEntity, Entity _targetEntity )
	{
		int amount = hitAmount;

		if (_action != null && _performingEntity != null && ContainsEffect(_performingEntity, EntityPassiveEffectEnumID.HitAmountBoost, out AEntityPassiveEffect.PassiveEffectContainer effectContainer)
			&& Condition.UseConditionPredicate(_action, _performingEntity, _targetEntity, effectContainer.conditionType))
		{
			amount += (GameAssets.current.game.entityEffects[EntityPassiveEffectEnumID.HitAmountBoost] as HitAmountBoostPassiveEffect).hitAmountBoost;
		}

		return Mathf.Max(1, amount);
	}

	public List<ApplyStatusPassiveEffect> GetAppliedStatusEffects ( AEntityAction _action, Entity _performingEntity, Entity _targetEntity )
	{
		List<ApplyStatusPassiveEffect> appliedStatusEffects = new();

		foreach(AEntityPassiveEffect.PassiveEffectContainer pe in passiveEffects)
		{
			if(Condition.UseConditionPredicate(_action, _performingEntity, _targetEntity, pe.conditionType)
				&& GameAssets.current.game.entityEffects[pe.enumID] is ApplyStatusPassiveEffect applyStatusPassiveEffect
				&& GameAssets.current.game.entityStatus[applyStatusPassiveEffect.statusApplied])
				appliedStatusEffects.Add(applyStatusPassiveEffect);
		}

		return appliedStatusEffects;
	}

	#endregion

	protected override string GetSheetID ()
	{
		return GameConfig.current.parsing.actionGUIDPerPage[type];
	}

	public override void OnParse ( ImportedData _data )
	{
#if UNITY_EDITOR
		/*if(enumID == EntityActionEnumID.Unknowned)
		{
			if (System.Enum.TryParse(typeof(EntityActionEnumID), _data.id, out object result))
				enumID = (EntityActionEnumID)result;
			else
			{
				ScriptableEnumAutoEditor.GenerateEnum(typeof(EntityActionData), typeof(EntityActionEnumID));
				enumID = (EntityActionEnumID)System.Enum.Parse(typeof(EntityActionEnumID), _data.id);
			}
		}*/

		if (aoeType != AOEType.Noone)
		{
			switch (aoeType)
			{
				case AOEType.Chain:
					maxChainedTarget = _data.GetValue<int>("AoE Extra Values");
					break;
					/*case AOEType.Cone:
						coneType = _data.GetValue<ConeType>("AoE Extra Values");
						break;*/
			}

			if (aoECenterType == AOECenterType.Self)
			{
				aoeMinEffectRange = minDistance;
				aoeMaxEffectRange = maxDistance;
			}
		}

		if (codeType == ActionCodeType.InvokeItem || codeType == ActionCodeType.MoveItem)
			invocatedItem = _data.GetValue<AItemData>("Special Extra Values");
#endif
	}
}
