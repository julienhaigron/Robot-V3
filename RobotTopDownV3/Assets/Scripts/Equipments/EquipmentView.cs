using System;
using Sirenix.OdinInspector;
using UnityEngine;

public enum EquipmentMount { Hand, Glove, Forearm, Shoulder, AboveShoulder, Back }

[Flags]
public enum EquipmentSpots
{
	None = 0,
	MainHand = 1, OffHand = MainHand << 1,
	MainForearm = 4, OffForearm = MainForearm << 1,
	MainShoulder = 16, OffShoulder = MainShoulder << 1,
	AboveMainShoulder = 64, AboveOffShoulder = AboveMainShoulder << 1,
	Back = 256,
	BothHands = MainHand | OffHand
}

public class EquipmentView : MonoBehaviour
{
	private const float c_swapStepDuration = .125f;

	[SerializeField] private EquipmentMotion m_motion;
	public EquipmentMotion Motion => m_motion;

	[Title("Where it is carried")]
	[SerializeField] private EquipmentMount m_mount;
	public EquipmentMount Mount => m_mount;
	[SerializeField, Tooltip("Left on the ground or sent away when used: the body carries it again at the next round.")]
	private bool m_isLeftBehind;
	[SerializeField, Tooltip("Flies on its own: no other piece hides it.")] private bool m_isFreeFlying;

	[Title("How it is held at rest")]
	[SerializeField, Tooltip("The arm brings it to a place in front of the body, instead of hanging with it.")] private bool m_hasHoldPose;
	public bool HasHoldPose => m_hasHoldPose;
	[SerializeField, ShowIf("m_hasHoldPose"), Tooltip("In arm lengths from the middle of the shoulders.")] private Vector3 m_holdPosition;
	public Vector3 HoldPosition => m_holdPosition;
	[SerializeField, ShowIf("m_hasHoldPose")] private Vector3 m_holdDirection = Vector3.forward;
	[SerializeField, ShowIf("m_hasHoldPose")] private Vector3 m_holdUp = Vector3.up;
	public Quaternion HoldRotation => Quaternion.LookRotation(m_holdDirection, m_holdUp);
	[SerializeField, Tooltip("Where the other hand goes, for a two-handed piece.")] private Transform m_secondGrip;
	public Transform SecondGrip => m_secondGrip;

	private EntitySkinPlugin m_skin;
	private Material[] m_materials;
	private bool m_isShown = true;
	private bool m_isAway;
	private bool m_isSwapping;
	private float m_swapTime;
	private bool m_isHologram;

	public bool IsShown => m_isShown;
	public bool IsHeld => m_mount is EquipmentMount.Hand or EquipmentMount.Glove;
	public bool IsGripped => m_isShown && !m_motion.IsFloating;
	public bool IsPresented { get; set; } = true;
	private bool IsVisible => m_isShown && !m_isAway;

	private void Awake ()
	{
		m_materials = Array.ConvertAll(m_motion.Renderers, renderer => renderer.sharedMaterial);
	}

	private void OnDestroy ()
	{
		TurnManager.onStartInputPhase -= Return;
		if (m_skin != null)
			m_skin.onLookChanging -= FinishSwap;
	}

	public void Bind ( EntitySkinPlugin _skin )
	{
		m_skin = _skin;
		m_skin.onLookChanging += FinishSwap;
	}

	public EquipmentSpots GetSpots ( bool _isOffSide )
	{
		if (m_isFreeFlying)
			return EquipmentSpots.None;

		EquipmentSpots spots = m_mount switch
		{
			EquipmentMount.Hand => EquipmentSpots.MainHand,
			EquipmentMount.Glove => EquipmentSpots.MainHand | EquipmentSpots.MainForearm,
			EquipmentMount.Forearm => EquipmentSpots.MainForearm,
			EquipmentMount.Shoulder => EquipmentSpots.MainShoulder,
			EquipmentMount.AboveShoulder => EquipmentSpots.AboveMainShoulder,
			_ => EquipmentSpots.Back
		};
		if (_isOffSide && m_mount != EquipmentMount.Back)
			spots = (EquipmentSpots)((int)spots << 1);
		return m_secondGrip != null ? spots | EquipmentSpots.BothHands : spots;
	}

	public void SetShown ( bool _isShown, bool _isInstant = false )
	{
		if (m_isShown == _isShown)
			return;

		m_isShown = _isShown;
		StartSwap(_isInstant);
	}

	public void SetWorking ( bool _isWorking )
	{
		if (m_motion.IsWorking && !_isWorking && m_isLeftBehind)
			Leave();
		m_motion.SetWorking(_isWorking);
	}

	private void Leave ()
	{
		if (m_isAway)
			return;

		m_isAway = true;
		StartSwap(false);
		TurnManager.onStartInputPhase += Return;
	}

	private void Return ()
	{
		TurnManager.onStartInputPhase -= Return;
		m_isAway = false;
		StartSwap(false);
	}

	public void SetThrown ( bool _isThrown )
	{
		m_motion.Model.gameObject.SetActive(!_isThrown && IsVisible);
	}

	private void Update ()
	{
		if (m_isSwapping)
			UpdateSwap();
	}

	#region Swap

	private void StartSwap ( bool _isInstant )
	{
		m_isSwapping = true;
		m_swapTime = 0f;
		if (_isInstant || !isActiveAndEnabled || (m_skin != null && m_skin.HasLook))
			FinishSwap();
		else
			UpdateSwap();
	}

	private void UpdateSwap ()
	{
		bool isHologramShown = m_swapTime < c_swapStepDuration != IsVisible;
		m_motion.Model.gameObject.SetActive(isHologramShown);
		SetHologram(isHologramShown);
		m_swapTime += Time.deltaTime;
		if (m_swapTime >= c_swapStepDuration * 2f)
			FinishSwap();
	}

	private void FinishSwap ()
	{
		if (!m_isSwapping)
			return;

		m_isSwapping = false;
		SetHologram(false);
		m_motion.Model.gameObject.SetActive(IsVisible);
	}

	private void SetHologram ( bool _isHologram )
	{
		if (m_isHologram == _isHologram)
			return;

		m_isHologram = _isHologram;
		for (int i = 0; i < m_materials.Length; i++)
			m_motion.Renderers[i].sharedMaterial = _isHologram ? GhostEntity.DefaultHologram : m_materials[i];
	}

	#endregion
}
