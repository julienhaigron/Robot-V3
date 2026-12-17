using System;
using System.Collections.Generic;
using System.Linq;
using Sirenix.OdinInspector;
using UnityEngine;

public class EquipmentMounts : MonoBehaviour
{
	[Serializable]
	private class Point
	{
		public EquipmentMount mount;
		public bool isOffSide;
		public Transform transform;
	}

	private const float c_armLength = .97f;
	private const float c_forearmRadius = .17f;
	private const float c_shoulderTop = .3f;
	private const float c_backDepth = .38f;

	[SerializeField] private HumanoidEntityIK m_ik;
	[SerializeField] private SkinnedMeshRenderer m_skin;
	[SerializeField] private List<Point> m_points = new();

	private void Awake ()
	{
		if (m_points.Count == 0)
			Place();
	}

	public Transform Get ( EquipmentMount _mount, bool _isOffSide )
	{
		bool isOffSide = _isOffSide && _mount != EquipmentMount.Back;
		return m_points.Find(point => point.mount == _mount && point.isOffSide == isOffSide)?.transform;
	}

	[Button("Place the points from the body")]
	private void Place ()
	{
		foreach (Point point in m_points.Where(point => point.transform != null))
		{
			if (Application.isPlaying)
				Destroy(point.transform.gameObject);
			else
				DestroyImmediate(point.transform.gameObject);
		}
		m_points.Clear();

		Animator animator = m_ik.animator;
		Vector3[] skin = GetSkinVertices();
		Transform chest = animator.GetBoneTransform(HumanBodyBones.UpperChest) ?? animator.GetBoneTransform(HumanBodyBones.Chest) ?? animator.GetBoneTransform(HumanBodyBones.Spine);
		bool isMainRight = m_ik.handGrabSocket == null || m_ik.handGrabSocket.IsChildOf(animator.GetBoneTransform(HumanBodyBones.RightHand));
		float scale = PlaceArm(animator, skin, chest, isMainRight, false);
		PlaceArm(animator, skin, chest, !isMainRight, true);

		Vector3 chestPosition = ToBody(chest);
		float backHeight = chestPosition.y + .1f * scale;
		float depth = skin.Where(vertex => Mathf.Abs(vertex.x) < .15f * scale && Mathf.Abs(vertex.y - backHeight) < .15f * scale)
			.Select(vertex => -vertex.z).DefaultIfEmpty(c_backDepth * scale - chestPosition.z).Max();
		Add(EquipmentMount.Back, false, chest, new Vector3(0f, backHeight, -depth), new Vector3(0f, .12f, 1f), Vector3.up, BulkOf(scale), false);
	}

	private float PlaceArm ( Animator _animator, Vector3[] _skin, Transform _chest, bool _isRight, bool _isOffSide )
	{
		Transform shoulderBone = _animator.GetBoneTransform(_isRight ? HumanBodyBones.RightShoulder : HumanBodyBones.LeftShoulder) ?? _chest;
		Transform elbowBone = _animator.GetBoneTransform(_isRight ? HumanBodyBones.RightLowerArm : HumanBodyBones.LeftLowerArm);
		Transform handBone = _animator.GetBoneTransform(_isRight ? HumanBodyBones.RightHand : HumanBodyBones.LeftHand);
		Vector3 shoulder = ToBody(_animator.GetBoneTransform(_isRight ? HumanBodyBones.RightUpperArm : HumanBodyBones.LeftUpperArm));
		Vector3 elbow = ToBody(elbowBone);
		Vector3 hand = ToBody(handBone);
		Vector3 grip = ToBody(m_ik.GetGrabSocket(_isOffSide ? 1 : 0));
		Vector3 forearm = (hand - elbow).normalized;
		Vector3 thumbSide = Vector3.ProjectOnPlane(Vector3.forward, forearm);
		float scale = ((elbow - shoulder).magnitude + (hand - elbow).magnitude) / c_armLength;
		float outward = Mathf.Sign(shoulder.x);

		float radius = GetForearmRadius(_skin, elbow, hand, c_forearmRadius * scale);
		Add(EquipmentMount.Forearm, _isOffSide, elbowBone, Vector3.Lerp(elbow, hand, .42f), forearm, thumbSide, Mathf.Clamp(radius / c_forearmRadius, .62f, 1.8f), _isOffSide);
		Add(EquipmentMount.Glove, _isOffSide, handBone, grip, forearm, thumbSide, scale, _isOffSide);

		float top = _skin.Where(vertex => new Vector2(vertex.x - shoulder.x, vertex.z - shoulder.z).magnitude < .14f * scale)
			.Select(vertex => vertex.y - shoulder.y).DefaultIfEmpty(c_shoulderTop * scale).Max();
		Add(EquipmentMount.Shoulder, _isOffSide, shoulderBone, shoulder + new Vector3(outward * .06f * scale, top * .62f, 0f), Vector3.forward, Vector3.up, BulkOf(scale), _isOffSide);
		Add(EquipmentMount.AboveShoulder, _isOffSide, _chest, shoulder + new Vector3(outward * .38f * scale, top + .2f * scale, .05f - shoulder.z), Vector3.forward, Vector3.up, 1f, _isOffSide);
		return scale;
	}

	private static float GetForearmRadius ( Vector3[] _skin, Vector3 _elbow, Vector3 _hand, float _default )
	{
		Vector3 forearm = _hand - _elbow;
		List<float> distances = new();
		foreach (Vector3 vertex in _skin)
		{
			float along = Vector3.Dot(vertex - _elbow, forearm) / forearm.sqrMagnitude;
			if (along is > .3f and < .55f)
				distances.Add((vertex - _elbow - forearm * along).magnitude);
		}

		distances.Sort();
		return distances.Count > 0 ? distances[distances.Count / 2] : _default;
	}

	private static float BulkOf ( float _scale )
	{
		return _scale < 1f ? .5f + .5f * _scale : _scale * .92f + .08f;
	}

	private Vector3 ToBody ( Transform _bone )
	{
		return transform.InverseTransformPoint(_bone.position);
	}

	private void Add ( EquipmentMount _mount, bool _isOffSide, Transform _bone, Vector3 _position, Vector3 _forward, Vector3 _up, float _size, bool _isMirrored )
	{
		Transform point = new GameObject("Mount " + _mount + (_isOffSide ? " Off" : "")).transform;
		point.SetParent(_bone, false);
		point.SetPositionAndRotation(transform.TransformPoint(_position), transform.rotation * Quaternion.LookRotation(_forward, _up));
		Vector3 boneScale = _bone.lossyScale;
		point.localScale = new Vector3((_isMirrored ? -_size : _size) / boneScale.x, _size / boneScale.y, _size / boneScale.z);
		m_points.Add(new Point { mount = _mount, isOffSide = _isOffSide, transform = point });
	}

	private Vector3[] GetSkinVertices ()
	{
		if (m_skin == null || (!m_skin.sharedMesh.isReadable && !Application.isEditor))
			return Array.Empty<Vector3>();

		Mesh baked = new();
		m_skin.BakeMesh(baked, true);
		Matrix4x4 toBody = transform.worldToLocalMatrix * m_skin.transform.localToWorldMatrix;
		Vector3[] vertices = Array.ConvertAll(baked.vertices, vertex => toBody.MultiplyPoint3x4(vertex));
		DestroyImmediate(baked);
		return vertices;
	}
}
