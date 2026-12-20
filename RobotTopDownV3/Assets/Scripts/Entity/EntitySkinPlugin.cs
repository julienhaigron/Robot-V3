using System.Collections.Generic;
using DG.Tweening;
using FIMSpace.FProceduralAnimation;
using UnityEngine;
using UnityEngine.Rendering;

public class EntitySkinPlugin : EntityPlugin
{
	public const int OverFogSortingOrder = 10;
	private const string c_toolAimAnimation = "Cannon";
	private const float c_shoveSway = 1.1f;
	private const float c_shoveStopSway = .5f;
	private const float c_shoveLanding = .4f;
	private const float c_hitSway = 1.4f;
	private const float c_hitSwayFloor = .35f;
	private const float c_hitDamageScale = 4f;
	private const float c_hitHipsDip = .25f;

	[SerializeField] private GameObject m_visualRoot;
	[SerializeField] private GameObject m_radarRoot;
	[SerializeField] private GameObject m_thermicRoot;
	[SerializeField] private Material m_thermicMaterial;
	[SerializeField] private Material m_radarMaterial;
	[SerializeField] private Material m_revealMaterial;
	[SerializeField] private float m_revealDuration = .75f;
	[SerializeField] private float m_concealDuration = .6f;
	[SerializeField] private float m_revealHeight = 2.6f;
	public float RevealDuration => m_revealDuration;
	public float ConcealDuration => m_concealDuration;
	public float RevealHeight => m_revealHeight;
	[SerializeField] private Transform m_center;
	public Transform Center => m_center;
	public Transform StatusVisualParent => m_visualRoot != null ? m_visualRoot.transform : transform;

	[SerializeField] private Animator m_animator;
	[SerializeField] private HumanoidEntityIK m_humanoidEntityIK;
	public HumanoidEntityIK IK => m_humanoidEntityIK;
	[SerializeField] private EquipmentMounts m_equipmentMounts;
	public GameObject GhostSource => m_humanoidEntityIK != null ? m_humanoidEntityIK.gameObject : m_visualRoot;

	[SerializeField] private SerializableDictionary<EntityActionData.ActionType, string> m_animationKeyPerActionDictionary;
	[SerializeField] private EntityAnimationProfile m_animationProfile;
	public EntityAnimationProfile AnimationProfile => m_animationProfile;

	private AttackAnimationPlayer m_attackPlayer;
	public AttackAnimationPlayer AttackPlayer => m_attackPlayer ??= new AttackAnimationPlayer(m_animator, TuningFor);
	private GuardAnimationPlayer m_guardPlayer;
	private GuardAnimationPlayer GuardPlayer => m_guardPlayer ??= new GuardAnimationPlayer(m_animator);
	private LocomotionAnimationPlayer m_locomotionPlayer;
	private LocomotionAnimationPlayer LocomotionPlayer => m_locomotionPlayer ??= new LocomotionAnimationPlayer(m_animator);
	private StandbyAnimationPlayer m_standbyPlayer;
	private StandbyAnimationPlayer StandbyPlayer => m_standbyPlayer ??= new StandbyAnimationPlayer(m_animator);

	private static readonly HumanBodyBones[] s_poseBones =
	{
		HumanBodyBones.Hips, HumanBodyBones.Neck, HumanBodyBones.Head,
		HumanBodyBones.LeftShoulder, HumanBodyBones.RightShoulder, HumanBodyBones.LeftUpperArm, HumanBodyBones.RightUpperArm,
		HumanBodyBones.LeftLowerArm, HumanBodyBones.RightLowerArm, HumanBodyBones.LeftHand, HumanBodyBones.RightHand,
		HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot, HumanBodyBones.LeftToes, HumanBodyBones.RightToes
	};

	private DeathCollapse m_deathCollapse;
	private LegsAnimator m_legs;
	private const float c_flightHeight = .9f;
	private const float c_flightRiseSpeed = 1.5f;
	private const float c_flightBob = .06f;
	private const float c_flightBobSpeed = 4f;
	private float m_flightHeight;
	private float m_visualRootBaseY;
	private bool m_isAirborne;
	private bool m_hasLookedForLegs;
	private Tween m_shoveEnd;

	private bool m_isGuardHeld;
	private bool m_isAiming;
	private bool m_isMoving;
	private string m_moveStyle;
	private AEntityAction m_performedAction;
	private Weapon m_guardWeapon;

	public System.Action onLookChanging;
	private Material m_visionLook;
	private Material m_forcedLook;
	private Material m_revealLook;
	private RevealSweep m_revealSweep;
	private bool IsConcealing => m_revealSweep != null && m_revealSweep.IsConcealing;
	private bool IsBodyShown => m_visualRoot != null && m_visualRoot.activeInHierarchy && !IsConcealing;
	private Material m_appliedLook;
	public bool HasLook => m_appliedLook != null;
	private readonly List<Renderer> m_lookRenderers = new();
	public IReadOnlyList<Renderer> LookRenderers => m_lookRenderers;
	private readonly List<Material[]> m_lookOriginalMaterials = new();
	private readonly List<int> m_lookOriginalSortingOrders = new();
	private readonly List<ShadowCastingMode> m_lookOriginalShadowModes = new();

	private bool IsFlying => m_linkedEntity != null && m_linkedEntity.Status.Contains(EntityStatusEnumID.Flying);

	public override void Init ( EntitySavedData _entityData )
	{
		base.Init(_entityData);

		m_linkedEntity.onStartPerformAction += OnStartActionPerform;
		m_linkedEntity.onEndPerformAction += OnEndActionPerform;
		m_linkedEntity.Equipment.onDeath += OnEntityDeath;
		m_linkedEntity.Equipment.onHealthChangeDamage += OnDamaged;
		TurnManager.onStartInputPhase += OnStartInputPhase;
		if (m_humanoidEntityIK != null)
			m_humanoidEntityIK.GripAmount = m_animationProfile != null ? m_animationProfile.gripAmount : 1f;

		MoveSkinToEntityLayer();
	}

	private void MoveSkinToEntityLayer ()
	{
		int entityLayer = LayerMask.NameToLayer("Entity");
		List<Renderer> renderers = new();
		CollectSkinRenderers(renderers);
		foreach (Renderer renderer in renderers)
		{
			if (!renderer.TryGetComponent(out Collider _))
				renderer.gameObject.layer = entityLayer;
		}
	}

	private void Update ()
	{
		if (m_animator == null || m_linkedEntity == null || m_linkedEntity.Equipment == null)
			return;

		Weapon weapon = m_isMoving || m_isGuardHeld ? null : GuardWeapon();
		bool isLeftHand = weapon != null && m_humanoidEntityIK != null && m_humanoidEntityIK.IsHeldInLeftHand(weapon.transform);
		GuardPlayer.Set(weapon != null ? weapon.Data.guardAnimation : null, isLeftHand, weapon != null ? weapon.Data.guardTorsoYaw : 0f);
		GuardPlayer.Update(Time.deltaTime);
		LocomotionPlayer.Set(m_isMoving, m_moveStyle, IsFlying);
		LocomotionPlayer.Update();
		StandbyPlayer.Update();
		UpdateFlight(Time.deltaTime);
		if (m_humanoidEntityIK != null)
			m_humanoidEntityIK.IsStriking = !m_isAiming && m_attackPlayer != null && m_attackPlayer.IsTopStriking();
	}

	private void UpdateFlight ( float _deltaTime )
	{
		if (m_visualRoot == null || m_linkedEntity.Equipment.IsDead)
			return;

		bool isFlying = IsFlying;
		if (isFlying != m_isAirborne)
		{
			m_isAirborne = isFlying;
			if (Legs != null)
				Legs.User_SetIsGrounded(!isFlying);
		}

		if (!isFlying && m_flightHeight <= 0f)
			return;

		Transform root = m_visualRoot.transform;
		if (m_flightHeight <= 0f)
			m_visualRootBaseY = root.localPosition.y;
		m_flightHeight = Mathf.MoveTowards(m_flightHeight, isFlying ? c_flightHeight : 0f, c_flightRiseSpeed * _deltaTime);
		float bob = Mathf.Sin(Time.time * c_flightBobSpeed) * c_flightBob * m_flightHeight / c_flightHeight;
		root.localPosition = new Vector3(root.localPosition.x, m_visualRootBaseY + m_flightHeight + bob, root.localPosition.z);
	}

	public Transform GetEquipmentMount ( Component _equipment, int _armIndex )
	{
		if (m_humanoidEntityIK == null)
			return StatusVisualParent;

		Transform mount = m_equipmentMounts != null && _equipment.TryGetComponent(out EquipmentView view) && view.Mount != EquipmentMount.Hand
			? m_equipmentMounts.Get(view.Mount, _armIndex % 2 == 1) : null;
		if (mount == null)
			return m_humanoidEntityIK.GetGrabSocket(_armIndex);

		m_humanoidEntityIK.Track(mount);
		return mount;
	}

	public void SetPresentation ( bool _isGuardHeld, float _standby )
	{
		m_isGuardHeld = _isGuardHeld;
		StandbyPlayer.Weight = Mathf.Clamp01(_standby);
		StandbyPlayer.Update();
	}

	public Bounds GetPoseBounds ( float _margin )
	{
		Vector3 origin = m_linkedEntity != null ? m_linkedEntity.transform.position : transform.position;
		Bounds bounds = new(origin, Vector3.zero);
		bool isHuman = m_animator != null && m_animator.isHuman && m_animator.isActiveAndEnabled;
		if (isHuman)
		{
			m_animator.Update(0f);
			foreach (HumanBodyBones bone in s_poseBones)
			{
				Transform boneTransform = m_animator.GetBoneTransform(bone);
				if (boneTransform != null)
					bounds.Encapsulate(boneTransform.position);
			}

			Transform head = m_animator.GetBoneTransform(HumanBodyBones.Head);
			if (head != null)
			{
				foreach (Transform child in head.GetComponentsInChildren<Transform>())
					bounds.Encapsulate(child.position);
			}
		}

		bounds.Expand(new Vector3(_margin, _margin, _margin) * 2f);
		bounds.SetMinMax(new Vector3(bounds.min.x, origin.y, bounds.min.z), bounds.max);

		List<Renderer> renderers = new();
		CollectSkinRenderers(renderers);
		foreach (Renderer renderer in renderers)
		{
			if ((renderer is MeshRenderer || !isHuman) && renderer.enabled && renderer.gameObject.activeInHierarchy)
				bounds.Encapsulate(renderer.bounds);
		}

		return bounds;
	}

	private Weapon GuardWeapon ()
	{
		if (m_guardWeapon != null && m_guardWeapon.Data != null)
			return m_guardWeapon;

		Weapon found = null;
		foreach (Weapon weapon in m_linkedEntity.Equipment.Weapons.Values)
		{
			if (weapon == null || weapon.Data == null || string.IsNullOrEmpty(weapon.Data.guardAnimation))
				continue;
			if (found == null || m_humanoidEntityIK != null && !m_humanoidEntityIK.IsHeldInLeftHand(weapon.transform))
				found = weapon;
		}

		return found;
	}

	private bool TryGetLinkedWeapon ( AEntityAction _action, out Weapon _weapon )
	{
		_weapon = null;
		return !string.IsNullOrEmpty(_action.linkedEquipmentId) && m_linkedEntity.Equipment.Weapons.TryGetValue(_action.linkedEquipmentId, out _weapon) && _weapon != null;
	}

	private void OnDestroy ()
	{
		TurnManager.onStartInputPhase -= OnStartInputPhase;
		m_attackPlayer?.Stop();
	}

	private AttackAnimationPlayer.Tuning TuningFor ( EntityActionData _data, string _key )
	{
		return m_animationProfile != null ? m_animationProfile.TuningFor(_data, _key) : new AttackAnimationPlayer.Tuning(1f, 1f);
	}

	public void OnStartActionPerform ( AEntityAction _action )
	{
		if (m_animator != null)
			m_animator.speed = 1;
		m_performedAction = _action;
		if (!_action.Data.isModAction)
			AttackPlayer.OnActionStarted(_action);
		if (_action is AttackAction attackAction)
		{
			StartPreparation(attackAction);
			return;
		}

		if (_action.enumID == EntityActionEnumID.Wait)
			return;

		if (_action is SpecialAction special && _action.preparationDuration > 0 && _action.Data.AimsDuringPreparation && special.AimDuringPreparation())
			return;

		PlayActionAnimation(_action.Data, null, IsLinkedItemInLeftHand(_action));
	}

	private bool IsLinkedItemInLeftHand ( AEntityAction _action )
	{
		if (m_humanoidEntityIK == null || string.IsNullOrEmpty(_action.linkedEquipmentId) || m_linkedEntity == null || m_linkedEntity.Equipment == null)
			return false;

		if (TryGetLinkedWeapon(_action, out Weapon weapon))
			return m_humanoidEntityIK.IsHeldInLeftHand(weapon.transform);

		return m_linkedEntity.Equipment.Tools.TryGetValue(_action.linkedEquipmentId, out ToolEquipment tool) && tool != null && m_humanoidEntityIK.IsHeldInLeftHand(tool.transform);
	}

	private void StartPreparation ( AttackAction _action )
	{
		EntityActionData data = _action.Data;
		if (m_animator == null || _action.preparationDuration <= 0 || data.preparationAnimationMode == EntityActionData.PreparationAnimationMode.None
			|| _action.IsPerformingAtTick(TurnManager.currentTick) || !TryGetLinkedWeapon(_action, out Weapon weapon))
			return;

		if (data.AimsDuringPreparation)
		{
			VisualyAimAt(_action.linkedEquipmentId, weapon.GetAimPoint(_action, 0), data, true);
			return;
		}

		if (!weapon.DrivesUserPose)
			return;

		m_guardWeapon = weapon;

		bool isLeftHand = m_humanoidEntityIK != null && m_humanoidEntityIK.IsHeldInLeftHand(weapon.transform);
		float seconds = Mathf.Max(1, _action.TimeAtStartPerform - TurnManager.currentTick) * GameConfig.current.game.actionDuration;
		AttackPlayer.StartPreparation(_action, data, ResolveAnimationKey(data, weapon.Data.attackAnimationSuccessId), isLeftHand, AttackAnimationPlayer.Timing.From(data), seconds);
	}

	public bool PlayActionAnimation ( EntityActionData _data, string _fallbackKey = null, bool _isLeftHand = false )
	{
		return m_animator != null && _data != null && AttackPlayer.Play(_data, ResolveAnimationKey(_data, _fallbackKey), _isLeftHand);
	}

	public bool PlayAttackAnimation ( AttackAction _action, string _fallbackKey, bool _isLeftHand, bool _isFinalStrike, out float _impactDelay )
	{
		_impactDelay = 0f;
		if (m_animator == null || _action == null || _action.Data == null)
			return false;

		EntityActionData data = _action.Data;
		if (TryGetLinkedWeapon(_action, out Weapon weapon))
			m_guardWeapon = weapon;
		return AttackPlayer.Strike(_action, data, ResolveAnimationKey(data, _fallbackKey), _isLeftHand, AttackAnimationPlayer.Timing.From(data), _isFinalStrike && _action.cooldownDuration > 0, out _impactDelay);
	}

	private string ResolveAnimationKey ( EntityActionData _data, string _fallbackKey )
	{
		return !string.IsNullOrEmpty(_data.performAnimationKey) ? _data.performAnimationKey
			: !string.IsNullOrEmpty(_fallbackKey) ? _fallbackKey
			: m_animationKeyPerActionDictionary.TryGetValue(_data.type, out string key) ? key : null;
	}

	public void OnEndActionPerform ()
	{
		if (m_attackPlayer != null && m_attackPlayer.Owner is AEntityAction action && !action.IsPerforming)
			m_attackPlayer.EndAction(action);

		m_performedAction = null;
		ReleaseCurrentAim();
	}

	private void OnStartInputPhase ()
	{
		m_attackPlayer?.Cancel();
	}

	public void ReleaseCurrentAim ()
	{
		if (m_isAiming)
			ReleaseAim();
	}

	public void VisualyAimAt ( string _weaponID, Vector3 _aimedPosition, EntityActionData _action, bool _isPrepared = false )
	{
		if (m_humanoidEntityIK == null || !m_linkedEntity.Equipment.Weapons.TryGetValue(_weaponID, out Weapon weapon) || weapon == null)
			return;

		if (!weapon.DrivesUserPose)
		{
			weapon.PointAt(_aimedPosition);
			return;
		}

		m_isAiming = true;
		m_guardWeapon = weapon;
		m_humanoidEntityIK.Aim(weapon.transform.parent, _aimedPosition, weapon.transform, _isPrepared);
		if (m_animator != null)
			AttackPlayer.PlayAim(_action, weapon.Data.aimAnimation, m_humanoidEntityIK.IsHeldInLeftHand(weapon.transform), _isPrepared);
	}

	public bool VisualyAimAt ( ToolEquipment _tool, Vector3 _aimedPosition, EntityActionData _action, bool _isPrepared = false )
	{
		if (m_humanoidEntityIK == null || _tool.View == null || (!_tool.View.IsHeld && _tool.View.Mount != EquipmentMount.Forearm))
			return false;

		m_isAiming = true;
		m_humanoidEntityIK.Aim(_tool.transform.parent, _aimedPosition, _tool.transform, _isPrepared);
		if (m_animator != null)
			AttackPlayer.PlayAim(_action, c_toolAimAnimation, m_humanoidEntityIK.IsHeldInLeftHand(_tool.transform), _isPrepared);
		return true;
	}

	public void RetargetAim ( Vector3 _aimedPosition )
	{
		if (m_isAiming && m_humanoidEntityIK != null)
			m_humanoidEntityIK.Retarget(_aimedPosition);
	}

	public void ReleaseAim ()
	{
		m_isAiming = false;
		m_attackPlayer?.ReleaseAim();
		if (m_humanoidEntityIK != null)
			m_humanoidEntityIK.ReleaseAim();
	}

	public void SetIsMoving ( bool _isMoving )
	{
		m_isMoving = _isMoving;
		if (_isMoving)
			m_moveStyle = m_performedAction != null ? m_performedAction.Data.movementAnimation : null;
		if (m_animator != null)
			LocomotionPlayer.Set(_isMoving, m_moveStyle, IsFlying);
	}

	private void OnEntityDeath ( int _entityID )
	{
		m_attackPlayer?.Stop();
		EndShove();
		EntityEquipmentPlugin equipment = m_linkedEntity.Equipment;
		if (equipment.LastDeathCause == EntityEquipmentPlugin.DeathCause.Vanish)
		{
			Hide();
			return;
		}

		Vector3 center = m_center != null ? m_center.position : transform.position;
		if (m_visualRoot == null || !m_visualRoot.activeInHierarchy || HasLook)
		{
			equipment.PlayDeathVFX(center);
			Hide();
			return;
		}

		if (m_deathCollapse == null)
		{
			m_deathCollapse = m_visualRoot.AddComponent<DeathCollapse>();
			m_deathCollapse.Init(m_animator, m_animator, m_humanoidEntityIK, Legs);
		}

		Tile tile = m_linkedEntity.Displacement.Coordinates.GetTile();
		Vector3 ground = tile != null ? tile.transform.position : m_visualRoot.transform.position;
		m_deathCollapse.Play(equipment.DeathFallDirection, ground, Hide);
	}

	private void RestoreFromDeath ()
	{
		if (m_deathCollapse != null)
			m_deathCollapse.Restore();
	}

	private void OnDamaged ( EntityEquipmentPlugin.TakeDamageCallback _damageInfo )
	{
		EntityEquipmentPlugin equipment = m_linkedEntity.Equipment;
		if (_damageInfo.damage <= 0 || equipment.CurrentHealth <= 0 || m_humanoidEntityIK == null || !IsBodyShown)
			return;

		float share = Mathf.Clamp01(_damageInfo.damage * c_hitDamageScale / Mathf.Max(1, equipment.MaxHealth));
		m_humanoidEntityIK.Sway(equipment.HitDirectionOf(_damageInfo) * (c_hitSway * Mathf.Lerp(c_hitSwayFloor, 1f, share)));
		if (Legs != null)
			Legs.User_HipsPushDown(c_hitHipsDip * share);
	}

	private LegsAnimator Legs
	{
		get
		{
			if (!m_hasLookedForLegs)
			{
				m_hasLookedForLegs = true;
				m_legs = m_animator != null ? m_animator.GetComponent<LegsAnimator>() : null;
			}

			return m_legs;
		}
	}

	public void PlayShove ( Vector3 _displacement, float _duration )
	{
		Vector3 direction = Vector3.ProjectOnPlane(_displacement, Vector3.up);
		if (direction.sqrMagnitude < .0001f)
			return;

		direction.Normalize();
		EndShove();
		if (m_humanoidEntityIK != null)
			m_humanoidEntityIK.Sway(direction * c_shoveSway);
		if (Legs != null)
			Legs.User_SetIsSliding(true);
		PlayShoveDust(GameAssets.current.game.shoveDustVFXPoolData, direction);
		m_shoveEnd = DOVirtual.DelayedCall(_duration, () => StopShove(direction), false);
	}

	private void StopShove ( Vector3 _direction )
	{
		m_shoveEnd = null;
		if (m_humanoidEntityIK != null)
			m_humanoidEntityIK.Sway(_direction * c_shoveStopSway);
		if (Legs != null)
		{
			Legs.User_SetIsSliding(false);
			Legs.User_HipsPushDown(c_shoveLanding);
		}
		PlayShoveDust(GameAssets.current.game.shoveStopVFXPoolData, _direction);
	}

	private void EndShove ()
	{
		if (m_shoveEnd == null)
			return;

		m_shoveEnd.Kill();
		m_shoveEnd = null;
		if (Legs != null)
			Legs.User_SetIsSliding(false);
	}

	private void PlayShoveDust ( PoolData _dust, Vector3 _direction )
	{
		if (_dust != null && IsBodyShown)
			_dust.Get(m_linkedEntity.Displacement.FeetPosition, Quaternion.LookRotation(-_direction));
	}

	public void Show ( NeuronalMembraneEquipmentData.VisionTypes _type, bool _isInTheOpen, bool _isAnimated )
	{
		RestoreFromDeath();
		bool isThermic = _type == NeuronalMembraneEquipmentData.VisionTypes.Thermic;
		bool isRadar = _type == NeuronalMembraneEquipmentData.VisionTypes.Radar;

		m_visionLook = m_visualRoot == null ? null : isThermic ? m_thermicMaterial : isRadar && _isInTheOpen ? m_radarMaterial : null;
		RefreshLook();
		SetBodyShown(_type == NeuronalMembraneEquipmentData.VisionTypes.Optic || m_visionLook != null, _isAnimated);
		SetRootActive(m_thermicRoot, isThermic && m_visionLook == null);
		SetRootActive(m_radarRoot, isRadar);
	}

	public void Hide ()
	{
		Hide(false);
	}

	public void Hide ( bool _isAnimated )
	{
		RestoreFromDeath();
		SetBodyShown(false, _isAnimated);
		SetRootActive(m_thermicRoot, false);
		SetRootActive(m_radarRoot, false);
	}

	private void SetBodyShown ( bool _isShown, bool _isAnimated )
	{
		if (m_visualRoot == null)
			return;

		if (!_isAnimated || m_revealMaterial == null)
		{
			m_revealSweep?.Stop();
			ClearRevealLook();
			m_visualRoot.SetActive(_isShown);
			return;
		}

		if (_isShown == (m_visualRoot.activeSelf && !IsConcealing))
			return;

		m_visualRoot.SetActive(true);
		m_revealLook = m_revealMaterial;
		RefreshLook();
		m_revealSweep ??= new RevealSweep(m_lookRenderers, transform, EndSweep);
		m_revealSweep.Play(_isShown, _isShown ? m_revealDuration : m_concealDuration, m_revealHeight);
	}

	private void EndSweep ( bool _isShown )
	{
		ClearRevealLook();
		m_visualRoot.SetActive(_isShown);
	}

	private void ClearRevealLook ()
	{
		if (m_revealLook == null)
			return;

		m_revealLook = null;
		RefreshLook();
	}

	private static void SetRootActive ( GameObject _root, bool _isActive )
	{
		if (_root != null)
			_root.SetActive(_isActive);
	}

	public void SetForcedLook ( Material _material )
	{
		m_forcedLook = _material;
		RefreshLook();
	}

	private void RefreshLook ()
	{
		Material wantedLook = m_revealLook != null ? m_revealLook : m_forcedLook != null ? m_forcedLook : m_visionLook;
		if (wantedLook == m_appliedLook)
			return;

		onLookChanging?.Invoke();
		RestoreLook();
		m_appliedLook = wantedLook;
		if (wantedLook == null)
			return;

		CollectSkinRenderers(m_lookRenderers);
		foreach (Renderer renderer in m_lookRenderers)
		{
			m_lookOriginalMaterials.Add(renderer.sharedMaterials);
			m_lookOriginalSortingOrders.Add(renderer.sortingOrder);
			m_lookOriginalShadowModes.Add(renderer.shadowCastingMode);
			OverrideMaterials(renderer, wantedLook);
		}
	}

	private void RestoreLook ()
	{
		for (int i = 0; i < m_lookRenderers.Count; i++)
		{
			Renderer renderer = m_lookRenderers[i];
			if (renderer == null)
				continue;

			renderer.sharedMaterials = m_lookOriginalMaterials[i];
			renderer.sortingOrder = m_lookOriginalSortingOrders[i];
			renderer.shadowCastingMode = m_lookOriginalShadowModes[i];
		}

		m_lookRenderers.Clear();
		m_lookOriginalMaterials.Clear();
		m_lookOriginalSortingOrders.Clear();
		m_lookOriginalShadowModes.Clear();
	}

	public void CollectSkinRenderers ( List<Renderer> _renderers )
	{
		if (m_visualRoot == null)
			return;

		foreach (Renderer renderer in m_visualRoot.GetComponentsInChildren<Renderer>(true))
		{
			if (IsSkinRenderer(renderer))
				_renderers.Add(renderer);
		}
	}

	private bool IsSkinRenderer ( Renderer _renderer )
	{
		if (_renderer is not MeshRenderer && _renderer is not SkinnedMeshRenderer)
			return false;

		return !IsUnder(_renderer, m_radarRoot) && !IsUnder(_renderer, m_thermicRoot);
	}

	private static bool IsUnder ( Renderer _renderer, GameObject _root )
	{
		return _root != null && _renderer.transform.IsChildOf(_root.transform);
	}

	public static void OverrideMaterials ( Renderer _renderer, Material _material )
	{
		Material[] materials = new Material[Mathf.Max(1, _renderer.sharedMaterials.Length)];
		for (int i = 0; i < materials.Length; i++)
			materials[i] = _material;

		_renderer.sharedMaterials = materials;
		_renderer.sortingOrder = OverFogSortingOrder;
		_renderer.shadowCastingMode = ShadowCastingMode.Off;
	}
}
