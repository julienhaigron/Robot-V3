using System.Collections.Generic;
using Sirenix.OdinInspector;
using UnityEngine;

public class HumanoidEntityIK : MonoBehaviour
{
	[System.Serializable]
	public class BodyPartsTransforms : SerializableDictionary<CharacterBodyPart, Transform> { };

	public enum CharacterBodyPart
	{
		RightHand,
		LeftHand,
		Spine,
		RightFoot,
		LeftFoot,
		ArmStack,
	}

	public const string LeftGripLayerName = "LeftHandGrip";
	public const string RightGripLayerName = "RightHandGrip";
	private const float c_gripSpeed = 8f;
	public const float PreparedAimRaise = .35f;
	private const float c_quickAimRaise = .2f;
	private const float c_aimReleaseSpeed = 2.5f;
	private const float c_aimTargetSharpness = 14f;
	private const float c_recoilImpulse = 1.75f;
	private const float c_recoilStep = 1f / 120f;
	private const float c_holdBlendSpeed = 5f;
	private const float c_palmFollow = 6f;
	private static readonly Vector3 s_elbowPole = new(.75f, -.6f, -.35f);

	public BodyPartsTransforms bodypartsTransform = new BodyPartsTransforms();
	public Animator animator;

	public Transform handGrabSocket;
	public Transform offHandGrabSocket;

	[Title("Shot Recoil")]
	[SerializeField] private float m_recoilBodyPitch = 6f;
	[SerializeField] private float m_recoilBodyTwist = 4f;
	[SerializeField] private float m_recoilArmLift = 10f;
	[SerializeField, Min(.5f)] private float m_recoilFrequency = 4.5f;
	[SerializeField, Range(.05f, 1f)] private float m_recoilDamping = .45f;
	[SerializeField, Min(0f)] private float m_maxRecoil = 3f;

	[Title("Shove Sway")]
	[SerializeField] private float m_swayMaxAngle = 18f;
	[SerializeField, Min(.5f)] private float m_swayFrequency = 2.2f;
	[SerializeField, Range(.05f, 1f)] private float m_swayDamping = .5f;

	public float GripAmount { get; set; } = 1f;

	private readonly List<Socket> m_sockets = new();
	private bool m_hasRenderedSockets;

	private Transform m_aimingSocket;
	private Transform m_aimingHeld;
	private AvatarIKGoal m_aimGoal = AvatarIKGoal.RightHand;
	private Vector3 m_aimTarget;
	private Vector3 m_aimDestination;
	private float m_aimWeight;
	private float m_aimRaiseSpeed = 1f / c_quickAimRaise;
	private bool m_isAiming;

	[SerializeField, HideInInspector] private EquipmentView m_held;
	[SerializeField, HideInInspector] private Transform m_holdSocket;
	[SerializeField, HideInInspector] private float m_armLength;
	[SerializeField, HideInInspector] private Vector3 m_restShoulders;
	[SerializeField, HideInInspector] private Vector3 m_restChest;
	private float m_holdWeight;
	private float m_gripWeight;
	private Vector3 m_holdPoint;
	private Vector3 m_gripPoint;
	private Vector3 m_holdPalm;
	private Vector3 m_gripPalm;
	private bool m_hasPalms;
	public bool IsStriking { get; set; }

	private float m_recoil;
	private float m_recoilSpeed;
	private float m_recoilSide;
	private Transform m_recoilArm;
	private Transform m_recoilChest;
	private readonly RecoilPose m_chestPose = new();
	private readonly RecoilPose m_armPose = new();
	private readonly RecoilPose m_spinePose = new();
	private Vector3 m_sway;
	private Vector3 m_swaySpeed;
	private Transform m_swaySpine;

	private int m_leftGripLayer = -2;
	private int m_rightGripLayer = -2;
	private float m_leftGrip;
	private float m_rightGrip;

	private sealed class Socket
	{
		public Transform transform;
		public Quaternion rest;
		public Pose rendered;
	}

	private class RecoilPose
	{
		public Transform bone;
		public Quaternion animated;
		public Quaternion written;
	}

	private void Awake ()
	{
		if (offHandGrabSocket == null)
			CreateOffHandSocket();

		Track(handGrabSocket);
		Track(offHandGrabSocket);
		if (m_armLength <= 0f)
			MeasureArms();
	}

	private void Reset ()
	{
		SetupBodyparts();
		CreateHandSocket();
	}

	private void Update ()
	{
		UpdateGrip(Time.deltaTime);
		UpdateAimWeight(Time.deltaTime);
		UpdateAimTarget(Time.deltaTime);
		UpdateHoldWeight(Time.deltaTime);
	}

	private void LateUpdate ()
	{
		OrientHeldSocket();
		AimSocket();
		MeasureHold();
		UpdateRecoil(Time.deltaTime);
		UpdateSway(Time.deltaTime);
		CaptureRenderedSockets();
	}

	private void OnDisable ()
	{
		m_hasRenderedSockets = false;
	}

	private void OnAnimatorIK ( int _layerIndex )
	{
		SetHandGoal(AvatarIKGoal.RightHand);
		SetHandGoal(AvatarIKGoal.LeftHand);
	}

	#region Sockets

	public Transform GetTransform ( CharacterBodyPart _characterBodyPart )
	{
		return bodypartsTransform.TryGetValue(_characterBodyPart, out Transform part) ? part : null;
	}

	public void Track ( Transform _socket )
	{
		if (_socket != null && FindSocket(_socket) == null)
			m_sockets.Add(new Socket { transform = _socket, rest = _socket.localRotation });
	}

	private Socket FindSocket ( Transform _socket )
	{
		return m_sockets.Find(socket => socket.transform == _socket);
	}

	public Transform GetGrabSocket ( int _armIndex )
	{
		return _armIndex % 2 == 1 && offHandGrabSocket != null ? offHandGrabSocket : handGrabSocket;
	}

	public bool IsHeldInLeftHand ( Transform _item )
	{
		return GetIKGoalOf(_item) == AvatarIKGoal.LeftHand;
	}

	public Pose RenderedPoseOf ( Transform _point )
	{
		Socket socket = m_hasRenderedSockets ? HoldingSocketOf(_point) : null;
		if (socket == null)
			return new Pose(_point.position, _point.rotation);

		Quaternion toRendered = socket.rendered.rotation * Quaternion.Inverse(socket.transform.rotation);
		return new Pose(socket.rendered.position + toRendered * (_point.position - socket.transform.position), toRendered * _point.rotation);
	}

	private Socket HoldingSocketOf ( Transform _point )
	{
		for (Transform current = _point; current != null; current = current.parent)
		{
			Socket socket = FindSocket(current);
			if (socket != null)
				return socket;
		}

		return null;
	}

	private void CaptureRenderedSockets ()
	{
		foreach (Socket socket in m_sockets)
			socket.rendered = new Pose(socket.transform.position, socket.transform.rotation);
		m_hasRenderedSockets = true;
	}

	public void FitInHand ( Transform _held )
	{
		if (_held == null || offHandGrabSocket == null || offHandGrabSocket == handGrabSocket || _held.parent != offHandGrabSocket)
			return;

		Vector3 position = _held.localPosition;
		Quaternion rotation = _held.localRotation;
		MirrorPose(ref position, ref rotation);
		_held.SetLocalPositionAndRotation(position, rotation);
	}

	public static void MirrorPose ( ref Vector3 _position, ref Quaternion _rotation )
	{
		_position = new Vector3(-_position.x, _position.y, _position.z);
		_rotation = new Quaternion(_rotation.x, -_rotation.y, -_rotation.z, _rotation.w);
	}

	private AvatarIKGoal GetIKGoalOf ( Transform _socket )
	{
		Transform leftArm = GetHumanBone(HumanBodyBones.LeftUpperArm) ?? GetTransform(CharacterBodyPart.LeftHand);
		return _socket != null && leftArm != null && _socket.IsChildOf(leftArm) ? AvatarIKGoal.LeftHand : AvatarIKGoal.RightHand;
	}

	[Button, HideIf("offHandGrabSocket")]
	public void CreateOffHandSocket ()
	{
		if (offHandGrabSocket != null || handGrabSocket == null || handGrabSocket.parent == null)
			return;

		Transform mainHand = handGrabSocket.parent;
		Transform leftHand = GetTransform(CharacterBodyPart.LeftHand);
		Transform rightHand = GetTransform(CharacterBodyPart.RightHand);
		Transform offHand = mainHand == leftHand ? rightHand : leftHand;
		if (offHand == null || offHand == mainHand)
			return;

		Vector3 mirrorNormal = GetMirrorNormal(mainHand, offHand);
		GameObject socket = new() { name = "OffHandGrabSocket" };
		socket.transform.SetParent(offHand, false);
		socket.transform.localScale = handGrabSocket.localScale;
		socket.transform.position = offHand.position + Vector3.Reflect(handGrabSocket.position - mainHand.position, mirrorNormal);
		socket.transform.rotation = Quaternion.LookRotation(Vector3.Reflect(handGrabSocket.forward, mirrorNormal), Vector3.Reflect(handGrabSocket.up, mirrorNormal));
		offHandGrabSocket = socket.transform;
	}

	private Vector3 GetMirrorNormal ( Transform _mainHand, Transform _offHand )
	{
		Transform leftArm = GetHumanBone(HumanBodyBones.LeftUpperArm);
		Transform rightArm = GetHumanBone(HumanBodyBones.RightUpperArm);
		if (leftArm != null && rightArm != null && (rightArm.position - leftArm.position).sqrMagnitude > .0001f)
			return (rightArm.position - leftArm.position).normalized;

		Vector3 betweenHands = _offHand.position - _mainHand.position;
		return betweenHands.sqrMagnitude > .0001f ? betweenHands.normalized : transform.right;
	}

	[Button, HideIf("handGrabSocket")]
	public void CreateHandSocket ()
	{
		if (handGrabSocket)
			return;

		GameObject socket = new() { name = "GrabSocket" };
		socket.transform.parent = GetTransform(CharacterBodyPart.RightHand);
		socket.transform.localScale = Vector3.one;
		socket.transform.localPosition = Vector3.zero;
		socket.transform.localRotation = Quaternion.Euler(-90, 0, 90);
		handGrabSocket = socket.transform;
	}

	[Button]
	private void SetupBodyparts ()
	{
		animator = GetComponent<Animator>();
		bodypartsTransform.Add(CharacterBodyPart.RightHand, FindObjectContainingName("hand.right", transform));
		bodypartsTransform.Add(CharacterBodyPart.LeftHand, FindObjectContainingName("hand.left", transform));
		bodypartsTransform.Add(CharacterBodyPart.Spine, FindObjectContainingName("spine1", transform));
		bodypartsTransform.Add(CharacterBodyPart.RightFoot, FindObjectContainingName("foot.right", transform));
		bodypartsTransform.Add(CharacterBodyPart.LeftFoot, FindObjectContainingName("foot.left", transform));
	}

	private static Transform FindObjectContainingName ( string _name, Transform _from )
	{
		_name = _name.ToLower();
		foreach (Transform child in _from)
		{
			if (child.name.ToLower().Contains(_name))
				return child;

			Transform found = FindObjectContainingName(_name, child);
			if (found != null)
				return found;
		}

		return null;
	}

	private Transform GetChest ()
	{
		return GetHumanBone(HumanBodyBones.Chest) ?? GetHumanBone(HumanBodyBones.Spine) ?? GetTransform(CharacterBodyPart.Spine);
	}

	private Transform GetHumanBone ( HumanBodyBones _bone )
	{
		return animator != null && animator.isHuman ? animator.GetBoneTransform(_bone) : null;
	}

	#endregion

	#region Aim

	public void Aim ( Transform _socket, Vector3 _position, Transform _held = null, bool _isPrepared = false )
	{
		if (!isActiveAndEnabled)
			return;

		Transform socket = _socket != null ? _socket : handGrabSocket;
		if (m_aimingSocket != null && m_aimingSocket != socket)
			ResetSocketRotation(m_aimingSocket);

		m_aimingSocket = socket;
		m_aimingHeld = _held;
		m_aimGoal = GetIKGoalOf(socket);
		if (m_aimWeight <= 0f)
			m_aimTarget = _position;
		m_aimDestination = _position;
		m_aimRaiseSpeed = 1f / (_isPrepared ? PreparedAimRaise : c_quickAimRaise);
		m_isAiming = true;
	}

	public void Retarget ( Vector3 _position )
	{
		if (m_isAiming)
			m_aimDestination = _position;
	}

	public void ReleaseAim ()
	{
		m_isAiming = false;
		if (m_aimWeight > 0f && isActiveAndEnabled)
			return;

		m_aimWeight = 0f;
		FinishRelease();
	}

	private void UpdateAimWeight ( float _deltaTime )
	{
		if (!m_isAiming && m_aimWeight <= 0f)
			return;

		m_aimWeight = Mathf.MoveTowards(m_aimWeight, m_isAiming ? 1f : 0f, (m_isAiming ? m_aimRaiseSpeed : c_aimReleaseSpeed) * _deltaTime);
		if (!m_isAiming && m_aimWeight <= 0f)
			FinishRelease();
	}

	private void SetHandGoal ( AvatarIKGoal _goal )
	{
		float aimWeight = m_aimWeight > 0f && _goal == m_aimGoal ? AimBlend : 0f;
		Vector3 position = m_aimTarget;
		float weight = aimWeight;
		if (TryGetHoldGoal(_goal, out Vector3 hold, out float holdWeight))
		{
			SetElbowHint(_goal, holdWeight);
			weight = 1f - (1f - aimWeight) * (1f - holdWeight);
			position = (m_aimTarget * (aimWeight * (1f - holdWeight)) + hold * holdWeight) / weight;
		}

		animator.SetIKPositionWeight(_goal, weight);
		if (weight > 0f)
			animator.SetIKPosition(_goal, position);
	}

	private void AimSocket ()
	{
		if (m_aimingSocket == null)
			return;

		Vector3 direction = m_aimTarget - m_aimingSocket.position;
		if (direction.sqrMagnitude < .000001f)
			return;

		Quaternion look = Quaternion.LookRotation(direction);
		Quaternion aimed = m_aimingHeld != null && m_aimingHeld.parent == m_aimingSocket ? look * Quaternion.Inverse(m_aimingHeld.localRotation) : look;
		Quaternion rest = m_aimingSocket.parent != null ? RestRotationOf(m_aimingSocket) : aimed;
		m_aimingSocket.rotation = Quaternion.Slerp(rest, aimed, AimBlend);
	}

	private float AimBlend => Mathf.SmoothStep(0f, 1f, m_aimWeight);

	private void UpdateAimTarget ( float _deltaTime )
	{
		if (m_aimWeight > 0f)
			m_aimTarget = Vector3.Lerp(m_aimTarget, m_aimDestination, 1f - Mathf.Exp(-c_aimTargetSharpness * _deltaTime));
	}

	private void FinishRelease ()
	{
		m_aimingSocket = null;
		m_aimingHeld = null;
		foreach (Socket socket in m_sockets)
			socket.transform.localRotation = socket.rest;
	}

	private void ResetSocketRotation ( Transform _socket )
	{
		Socket socket = FindSocket(_socket);
		if (socket != null)
			_socket.localRotation = socket.rest;
	}

	private Quaternion RestRotationOf ( Transform _socket )
	{
		Socket socket = FindSocket(_socket);
		Quaternion rest = _socket.parent.rotation * (socket != null ? socket.rest : _socket.localRotation);
		return _socket == m_holdSocket && m_held != null && m_holdWeight > 0f ? Quaternion.Slerp(rest, GetHoldRotation(), m_holdWeight) : rest;
	}

	#endregion

	#region Two hands

	public void Hold ( EquipmentView _view )
	{
		if (m_held == _view)
			return;

		ResetSocketRotation(m_holdSocket);
		m_held = _view;
		m_hasPalms = false;
		m_holdSocket = _view != null ? _view.transform.parent : m_holdSocket;
	}

	private void MeasureArms ()
	{
		Transform chest = GetChest();
		Transform leftArm = GetHumanBone(HumanBodyBones.LeftUpperArm);
		Transform rightArm = GetHumanBone(HumanBodyBones.RightUpperArm);
		if (chest == null || leftArm == null || rightArm == null)
			return;

		Vector3 elbow = GetHumanBone(HumanBodyBones.RightLowerArm).position;
		m_armLength = Vector3.Distance(rightArm.position, elbow) + Vector3.Distance(elbow, GetHumanBone(HumanBodyBones.RightHand).position);
		m_restShoulders = transform.InverseTransformPoint((leftArm.position + rightArm.position) * .5f);
		m_restChest = transform.InverseTransformPoint(chest.position);
	}

	private void UpdateHoldWeight ( float _deltaTime )
	{
		bool isHeld = m_held != null && m_held.IsPresented;
		m_holdWeight = Mathf.MoveTowards(m_holdWeight, isHeld && !IsStriking ? 1f : 0f, c_holdBlendSpeed * _deltaTime);
		m_gripWeight = Mathf.MoveTowards(m_gripWeight, isHeld && m_held.SecondGrip != null && (!IsStriking || m_held.Motion.IsWorking) ? 1f : 0f, c_holdBlendSpeed * _deltaTime);
	}

	private bool IsHeldInMirroredHand => GetIKGoalOf(m_holdSocket) != GetIKGoalOf(handGrabSocket);

	private Quaternion GetHoldRotation ()
	{
		Vector3 position = default;
		Quaternion rotation = m_held.HoldRotation;
		if (IsHeldInMirroredHand)
			MirrorPose(ref position, ref rotation);
		return transform.rotation * rotation * Quaternion.Inverse(m_held.transform.localRotation);
	}

	private void OrientHeldSocket ()
	{
		if (m_holdSocket != null && m_held != null)
			m_holdSocket.rotation = RestRotationOf(m_holdSocket);
	}

	private void MeasureHold ()
	{
		if (m_held == null)
			return;

		Vector3 position = m_held.HoldPosition;
		if (IsHeldInMirroredHand)
			position.x = -position.x;
		Vector3 crouch = transform.InverseTransformPoint(GetChest().position) - m_restChest;
		float follow = m_hasPalms ? 1f - Mathf.Exp(-c_palmFollow * Time.deltaTime) : 1f;
		m_holdPalm = Vector3.Lerp(m_holdPalm, GetPalmOffset(m_holdSocket), follow);
		m_holdPoint = m_restShoulders + crouch + position * m_armLength - m_holdPalm;
		if (m_held.SecondGrip != null)
		{
			m_gripPalm = Vector3.Lerp(m_gripPalm, GetPalmOffset(IsHeldInMirroredHand ? handGrabSocket : offHandGrabSocket), follow);
			m_gripPoint = transform.InverseTransformPoint(m_held.SecondGrip.position) - m_gripPalm;
		}
		m_hasPalms = true;
	}

	private Vector3 GetPalmOffset ( Transform _socket )
	{
		return _socket == handGrabSocket || _socket == offHandGrabSocket ? transform.InverseTransformVector(_socket.position - _socket.parent.position) : Vector3.zero;
	}

	private bool TryGetHoldGoal ( AvatarIKGoal _goal, out Vector3 _position, out float _weight )
	{
		bool isHolding = _goal == GetIKGoalOf(m_holdSocket);
		_position = transform.TransformPoint(isHolding ? m_holdPoint : m_gripPoint);
		_weight = m_holdSocket == null ? 0f : isHolding ? m_holdWeight : m_gripWeight * GetReach(_goal, _position);
		return _weight > 0f;
	}

	private float GetReach ( AvatarIKGoal _goal, Vector3 _position )
	{
		Transform arm = GetHumanBone(_goal == AvatarIKGoal.LeftHand ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
		return arm == null ? 0f : Mathf.InverseLerp(1.2f, 1.02f, Vector3.Distance(arm.position, _position) / m_armLength);
	}

	private void SetElbowHint ( AvatarIKGoal _goal, float _weight )
	{
		bool isLeft = _goal == AvatarIKGoal.LeftHand;
		Transform arm = GetHumanBone(isLeft ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
		AvatarIKHint hint = isLeft ? AvatarIKHint.LeftElbow : AvatarIKHint.RightElbow;
		animator.SetIKHintPositionWeight(hint, _weight);
		animator.SetIKHintPosition(hint, arm.position + transform.TransformVector(new Vector3(isLeft ? -s_elbowPole.x : s_elbowPole.x, s_elbowPole.y, s_elbowPole.z) * m_armLength));
	}

	#endregion

	#region Grip

	private void UpdateGrip ( float _deltaTime )
	{
		if (animator == null || animator.runtimeAnimatorController == null)
			return;

		if (m_leftGripLayer == -2)
		{
			m_leftGripLayer = animator.GetLayerIndex(LeftGripLayerName);
			m_rightGripLayer = animator.GetLayerIndex(RightGripLayerName);
		}

		if (m_leftGripLayer < 0 && m_rightGripLayer < 0)
			return;

		bool isLeftHolding = false;
		bool isRightHolding = false;
		MarkHolding(handGrabSocket, ref isLeftHolding, ref isRightHolding);
		if (offHandGrabSocket != handGrabSocket)
			MarkHolding(offHandGrabSocket, ref isLeftHolding, ref isRightHolding);
		isLeftHolding |= m_gripWeight > .5f;
		isRightHolding |= m_gripWeight > .5f;

		float step = c_gripSpeed * _deltaTime;
		m_leftGrip = Mathf.MoveTowards(m_leftGrip, isLeftHolding ? GripAmount : 0f, step);
		m_rightGrip = Mathf.MoveTowards(m_rightGrip, isRightHolding ? GripAmount : 0f, step);
		if (m_leftGripLayer >= 0)
			animator.SetLayerWeight(m_leftGripLayer, m_leftGrip);
		if (m_rightGripLayer >= 0)
			animator.SetLayerWeight(m_rightGripLayer, m_rightGrip);
	}

	private void MarkHolding ( Transform _socket, ref bool _isLeftHolding, ref bool _isRightHolding )
	{
		if (_socket == null || !IsGripping(_socket))
			return;

		if (GetIKGoalOf(_socket) == AvatarIKGoal.LeftHand)
			_isLeftHolding = true;
		else
			_isRightHolding = true;
	}

	private static bool IsGripping ( Transform _socket )
	{
		for (int i = 0; i < _socket.childCount; i++)
		{
			Transform child = _socket.GetChild(i);
			if (child.gameObject.activeSelf && (!child.TryGetComponent(out EquipmentView view) || view.IsGripped))
				return true;
		}

		return false;
	}

	#endregion

	#region Recoil

	public void Recoil ( float _strength, Transform _weapon, bool _isTwoHanded )
	{
		if (_strength <= 0f || !isActiveAndEnabled)
			return;

		bool isLeftHand = IsHeldInLeftHand(_weapon);
		m_recoilSide = _isTwoHanded ? 0f : isLeftHand ? -1f : 1f;
		m_recoilArm = _isTwoHanded ? null : GetHumanBone(isLeftHand ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
		m_recoilSpeed += _strength * c_recoilImpulse * 2f * Mathf.PI * m_recoilFrequency;
	}

	private void UpdateRecoil ( float _deltaTime )
	{
		if (m_recoil == 0f && m_recoilSpeed == 0f)
			return;

		float omega = 2f * Mathf.PI * m_recoilFrequency;
		for (float remaining = Mathf.Min(_deltaTime, .1f); remaining > 0f; remaining -= c_recoilStep)
		{
			float step = Mathf.Min(c_recoilStep, remaining);
			m_recoilSpeed += (-omega * omega * m_recoil - 2f * m_recoilDamping * omega * m_recoilSpeed) * step;
			m_recoil = Mathf.Clamp(m_recoil + m_recoilSpeed * step, -m_maxRecoil, m_maxRecoil);
		}

		if (Mathf.Abs(m_recoil) < .001f && Mathf.Abs(m_recoilSpeed) < .01f)
		{
			m_recoil = 0f;
			m_recoilSpeed = 0f;
			return;
		}

		if (m_recoilChest == null)
			m_recoilChest = GetChest();

		Vector3 side = transform.right;
		ApplyRecoil(m_chestPose, m_recoilChest, Quaternion.AngleAxis(m_recoilSide * m_recoilBodyTwist * m_recoil, transform.up) * Quaternion.AngleAxis(-m_recoilBodyPitch * m_recoil, side));
		ApplyRecoil(m_armPose, m_recoilArm, Quaternion.AngleAxis(-m_recoilArmLift * m_recoil, side));
	}

	public void Sway ( Vector3 _impulse )
	{
		if (isActiveAndEnabled)
			m_swaySpeed += Vector3.ProjectOnPlane(_impulse, Vector3.up) * (2f * Mathf.PI * m_swayFrequency);
	}

	private void UpdateSway ( float _deltaTime )
	{
		if (m_sway == Vector3.zero && m_swaySpeed == Vector3.zero)
			return;

		float omega = 2f * Mathf.PI * m_swayFrequency;
		for (float remaining = Mathf.Min(_deltaTime, .1f); remaining > 0f; remaining -= c_recoilStep)
		{
			float step = Mathf.Min(c_recoilStep, remaining);
			m_swaySpeed += (-omega * omega * m_sway - 2f * m_swayDamping * omega * m_swaySpeed) * step;
			m_sway = Vector3.ClampMagnitude(m_sway + m_swaySpeed * step, 1f);
		}

		if (m_sway.sqrMagnitude < .000001f && m_swaySpeed.sqrMagnitude < .0001f)
		{
			m_sway = Vector3.zero;
			m_swaySpeed = Vector3.zero;
			return;
		}

		if (m_swaySpine == null)
			m_swaySpine = GetHumanBone(HumanBodyBones.Spine);

		Vector3 axis = Vector3.Cross(Vector3.up, m_sway);
		if (axis.sqrMagnitude > .000001f)
			ApplyRecoil(m_spinePose, m_swaySpine, Quaternion.AngleAxis(m_sway.magnitude * m_swayMaxAngle, axis.normalized));
	}

	private static void ApplyRecoil ( RecoilPose _pose, Transform _bone, Quaternion _delta )
	{
		if (_bone == null)
			return;

		if (_pose.bone == _bone && _bone.localRotation == _pose.written)
			_bone.localRotation = _pose.animated;

		_pose.bone = _bone;
		_pose.animated = _bone.localRotation;
		_bone.rotation = _delta * _bone.rotation;
		_pose.written = _bone.localRotation;
	}

	#endregion
}
