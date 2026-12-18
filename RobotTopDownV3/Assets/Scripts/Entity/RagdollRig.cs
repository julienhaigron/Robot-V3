using System.Collections.Generic;
using UnityEngine;

public sealed class RagdollRig
{
	public const int Layer = 31;
	private const float c_totalMass = 320f;
	private const float c_groundThickness = .5f;
	private const float c_groundSize = 12f;
	private const float c_settleSpeed = .35f;
	private const float c_settleSpin = .9f;

	private enum Shape { Box, Sphere, Capsule }

	private readonly struct Part
	{
		public readonly HumanBodyBones bone;
		public readonly HumanBodyBones parent;
		public readonly HumanBodyBones end;
		public readonly Shape shape;
		public readonly float mass;
		public readonly float thickness;
		public readonly bool isHinge;
		public readonly float hingeRange;
		public readonly float twist;
		public readonly float swing1;
		public readonly float swing2;

		public Part ( HumanBodyBones _bone, HumanBodyBones _parent, HumanBodyBones _end, Shape _shape, float _mass, float _thickness, bool _isHinge, float _hingeRange, float _twist, float _swing1, float _swing2 )
		{
			bone = _bone;
			parent = _parent;
			end = _end;
			shape = _shape;
			mass = _mass;
			thickness = _thickness;
			isHinge = _isHinge;
			hingeRange = _hingeRange;
			twist = _twist;
			swing1 = _swing1;
			swing2 = _swing2;
		}
	}

	private static readonly Part[] s_parts =
	{
		new(HumanBodyBones.Hips, HumanBodyBones.LastBone, HumanBodyBones.Spine, Shape.Box, .24f, 0f, false, 0f, 0f, 0f, 0f),
		new(HumanBodyBones.Chest, HumanBodyBones.Hips, HumanBodyBones.Neck, Shape.Box, .26f, 0f, false, 0f, 15f, 25f, 15f),
		new(HumanBodyBones.Head, HumanBodyBones.Chest, HumanBodyBones.LastBone, Shape.Sphere, .06f, 0f, false, 0f, 30f, 30f, 20f),
		new(HumanBodyBones.LeftUpperArm, HumanBodyBones.Chest, HumanBodyBones.LeftLowerArm, Shape.Capsule, .05f, .22f, false, 0f, 40f, 70f, 45f),
		new(HumanBodyBones.RightUpperArm, HumanBodyBones.Chest, HumanBodyBones.RightLowerArm, Shape.Capsule, .05f, .22f, false, 0f, 40f, 70f, 45f),
		new(HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftHand, Shape.Capsule, .04f, .2f, true, 130f, 0f, 3f, 3f),
		new(HumanBodyBones.RightLowerArm, HumanBodyBones.RightUpperArm, HumanBodyBones.RightHand, Shape.Capsule, .04f, .2f, true, 130f, 0f, 3f, 3f),
		new(HumanBodyBones.LeftUpperLeg, HumanBodyBones.Hips, HumanBodyBones.LeftLowerLeg, Shape.Capsule, .1f, .22f, false, 0f, 20f, 55f, 25f),
		new(HumanBodyBones.RightUpperLeg, HumanBodyBones.Hips, HumanBodyBones.RightLowerLeg, Shape.Capsule, .1f, .22f, false, 0f, 20f, 55f, 25f),
		new(HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftFoot, Shape.Capsule, .07f, .18f, true, 120f, 0f, 3f, 3f),
		new(HumanBodyBones.RightLowerLeg, HumanBodyBones.RightUpperLeg, HumanBodyBones.RightFoot, Shape.Capsule, .07f, .18f, true, 120f, 0f, 3f, 3f)
	};

	private static PhysicsMaterial s_material;
	private static bool s_isLayerReady;

	private readonly List<Rigidbody> m_bodies = new();
	private readonly List<Joint> m_joints = new();
	private readonly List<Collider> m_colliders = new();
	private readonly List<(Transform bone, Vector3 position, Quaternion rotation)> m_rest = new();
	private GameObject m_ground;

	public Rigidbody Core { get; private set; }
	public bool IsBuilt => m_bodies.Count > 0;

	public static bool CanRig ( Animator _animator )
	{
		if (_animator == null || _animator.avatar == null || !_animator.avatar.isHuman)
			return false;

		foreach (Part part in s_parts)
		{
			if (BoneOf(_animator, part.bone) == null)
				return false;
		}

		return true;
	}

	public void BuildHumanoid ( Animator _animator, Transform _character, Vector3 _ground )
	{
		Dispose();
		PrepareLayer();
		float totalShare = 0f;
		foreach (Part part in s_parts)
			totalShare += part.mass;

		var bodies = new Dictionary<HumanBodyBones, Rigidbody>();
		float shoulders = Vector3.Distance(BoneOf(_animator, HumanBodyBones.LeftUpperArm).position, BoneOf(_animator, HumanBodyBones.RightUpperArm).position);
		float hips = Vector3.Distance(BoneOf(_animator, HumanBodyBones.LeftUpperLeg).position, BoneOf(_animator, HumanBodyBones.RightUpperLeg).position);
		foreach (Part part in s_parts)
		{
			Transform bone = BoneOf(_animator, part.bone);
			m_rest.Add((bone, bone.localPosition, bone.localRotation));
			Rigidbody body = AddBody(bone, c_totalMass * part.mass / totalShare);
			bodies[part.bone] = body;
			AddShape(part, bone, _animator, _character, shoulders, hips);
			if (part.parent != HumanBodyBones.LastBone)
				AddJoint(part, bone, bodies[part.parent], _animator, _character);
		}

		Core = bodies[HumanBodyBones.Chest];
		FinishBuild(_ground);
	}

	public void BuildSingle ( Transform _root, Vector3 _ground )
	{
		Dispose();
		PrepareLayer();
		m_rest.Add((_root, _root.localPosition, _root.localRotation));
		Bounds bounds = WorldBoundsOf(_root);
		GameObject holder = new("Ragdoll Part") { layer = Layer };
		holder.transform.SetParent(_root, false);
		holder.transform.SetPositionAndRotation(bounds.center, _root.rotation);
		BoxCollider box = holder.AddComponent<BoxCollider>();
		box.size = holder.transform.InverseTransformVector(bounds.size);
		Abs(box);
		box.sharedMaterial = Material;
		m_colliders.Add(box);
		Core = AddBody(_root, c_totalMass);
		FinishBuild(_ground);
	}

	public void Push ( Vector3 _velocity, Vector3 _spin )
	{
		foreach (Rigidbody body in m_bodies)
			body.AddForce(body == Core ? _velocity : _velocity * .4f, ForceMode.VelocityChange);
		if (Core != null)
			Core.AddTorque(_spin, ForceMode.VelocityChange);
	}

	public bool IsSettled
	{
		get
		{
			foreach (Rigidbody body in m_bodies)
			{
				if (body.linearVelocity.sqrMagnitude > c_settleSpeed * c_settleSpeed || body.angularVelocity.sqrMagnitude > c_settleSpin * c_settleSpin)
					return false;
			}

			return true;
		}
	}

	public void Freeze ()
	{
		foreach (Rigidbody body in m_bodies)
		{
			body.isKinematic = true;
			body.detectCollisions = false;
		}
	}

	public void Dispose ()
	{
		foreach (Rigidbody body in m_bodies)
		{
			if (body != null)
				body.isKinematic = true;
		}

		foreach (Joint joint in m_joints)
		{
			if (joint != null)
				Object.DestroyImmediate(joint);
		}

		foreach (Rigidbody body in m_bodies)
		{
			if (body != null)
				Object.DestroyImmediate(body);
		}

		foreach (Collider collider in m_colliders)
		{
			if (collider != null)
				Object.DestroyImmediate(collider.gameObject);
		}

		foreach ((Transform bone, Vector3 position, Quaternion rotation) in m_rest)
		{
			if (bone != null)
				bone.SetLocalPositionAndRotation(position, rotation);
		}

		if (m_ground != null)
			Object.Destroy(m_ground);

		m_joints.Clear();
		m_bodies.Clear();
		m_colliders.Clear();
		m_rest.Clear();
		m_ground = null;
		Core = null;
	}

	private void FinishBuild ( Vector3 _ground )
	{
		for (int i = 0; i < m_colliders.Count; i++)
		{
			for (int j = i + 1; j < m_colliders.Count; j++)
				Physics.IgnoreCollision(m_colliders[i], m_colliders[j]);
		}

		m_ground = new GameObject("Ragdoll Ground") { layer = Layer };
		m_ground.transform.position = _ground + Vector3.down * (c_groundThickness * .5f + .02f);
		BoxCollider ground = m_ground.AddComponent<BoxCollider>();
		ground.size = new Vector3(c_groundSize, c_groundThickness, c_groundSize);
		ground.sharedMaterial = Material;
	}

	private Rigidbody AddBody ( Transform _bone, float _mass )
	{
		Rigidbody body = _bone.gameObject.AddComponent<Rigidbody>();
		body.mass = _mass;
		body.linearDamping = .05f;
		body.angularDamping = 1.5f;
		body.interpolation = RigidbodyInterpolation.Interpolate;
		body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
		body.solverIterations = 12;
		body.solverVelocityIterations = 4;
		body.maxDepenetrationVelocity = 2f;
		m_bodies.Add(body);
		return body;
	}

	private void AddShape ( Part _part, Transform _bone, Animator _animator, Transform _character, float _shoulders, float _hips )
	{
		GameObject holder = new("Ragdoll Part") { layer = Layer };
		holder.transform.SetParent(_bone, false);
		float scale = Mathf.Max(.0001f, holder.transform.lossyScale.x);
		Collider collider;
		switch (_part.shape)
		{
			case Shape.Box:
			{
				Vector3 top = _part.end != HumanBodyBones.LastBone && BoneOf(_animator, _part.end) != null ? BoneOf(_animator, _part.end).position : _bone.position + _character.up * _hips;
				float height = Mathf.Max(Vector3.Distance(_bone.position, top), _hips * .6f) * 1.15f;
				float width = _part.bone == HumanBodyBones.Hips ? _hips * 1.7f : _shoulders * 1.05f;
				holder.transform.SetPositionAndRotation(Vector3.Lerp(_bone.position, top, .5f), _character.rotation);
				BoxCollider box = holder.AddComponent<BoxCollider>();
				box.size = new Vector3(width, height, width * .65f) / scale;
				collider = box;
				break;
			}
			case Shape.Sphere:
			{
				float radius = _shoulders * .24f;
				holder.transform.SetPositionAndRotation(_bone.position + _character.up * radius * .7f, _character.rotation);
				SphereCollider sphere = holder.AddComponent<SphereCollider>();
				sphere.radius = radius / scale;
				collider = sphere;
				break;
			}
			default:
			{
				Vector3 end = BoneOf(_animator, _part.end).position;
				Vector3 direction = end - _bone.position;
				float length = Mathf.Max(direction.magnitude, .05f);
				float radius = length * _part.thickness;
				holder.transform.SetPositionAndRotation(_bone.position + direction * .5f, Quaternion.FromToRotation(Vector3.up, direction.normalized));
				CapsuleCollider capsule = holder.AddComponent<CapsuleCollider>();
				capsule.direction = 1;
				capsule.radius = radius / scale;
				capsule.height = (length + radius) / scale;
				collider = capsule;
				break;
			}
		}

		collider.sharedMaterial = Material;
		m_colliders.Add(collider);
	}

	private void AddJoint ( Part _part, Transform _bone, Rigidbody _parentBody, Animator _animator, Transform _character )
	{
		Vector3 boneDirection = _part.end != HumanBodyBones.LastBone && BoneOf(_animator, _part.end) != null
			? (BoneOf(_animator, _part.end).position - _bone.position).normalized
			: _character.up;
		Vector3 parentDirection = (_bone.position - _parentBody.position).normalized;

		Vector3 twistAxis;
		Vector3 swingAxis;
		float low;
		float high;
		if (_part.isHinge)
		{
			Vector3 flexion = Vector3.Cross(parentDirection, boneDirection);
			float bend = Vector3.Angle(parentDirection, boneDirection);
			bool isElbow = _part.bone == HumanBodyBones.LeftLowerArm || _part.bone == HumanBodyBones.RightLowerArm;
			twistAxis = flexion.sqrMagnitude > .0004f ? flexion.normalized : isElbow ? -_character.right : _character.right;
			swingAxis = boneDirection;
			low = -Mathf.Clamp(bend, 5f, 170f);
			high = Mathf.Clamp(_part.hingeRange - bend, 5f, 170f);
		}
		else
		{
			twistAxis = boneDirection;
			Vector3 side = Vector3.Cross(boneDirection, _character.forward);
			swingAxis = side.sqrMagnitude > .0004f ? side.normalized : _character.right;
			low = -_part.twist;
			high = _part.twist;
		}

		CharacterJoint joint = _bone.gameObject.AddComponent<CharacterJoint>();
		joint.connectedBody = _parentBody;
		joint.axis = _bone.InverseTransformDirection(twistAxis);
		joint.swingAxis = _bone.InverseTransformDirection(swingAxis);
		joint.lowTwistLimit = new SoftJointLimit { limit = low };
		joint.highTwistLimit = new SoftJointLimit { limit = high };
		joint.swing1Limit = new SoftJointLimit { limit = _part.swing1 };
		joint.swing2Limit = new SoftJointLimit { limit = _part.swing2 };
		joint.enableProjection = true;
		joint.projectionDistance = .05f;
		joint.projectionAngle = 15f;
		joint.enablePreprocessing = false;
		m_joints.Add(joint);
	}

	private static Transform BoneOf ( Animator _animator, HumanBodyBones _bone )
	{
		if (_bone == HumanBodyBones.Chest)
			return _animator.GetBoneTransform(HumanBodyBones.Chest) ?? _animator.GetBoneTransform(HumanBodyBones.Spine);
		if (_bone == HumanBodyBones.Neck)
			return _animator.GetBoneTransform(HumanBodyBones.Neck) ?? _animator.GetBoneTransform(HumanBodyBones.Head);
		return _animator.GetBoneTransform(_bone);
	}

	private static Bounds WorldBoundsOf ( Transform _root )
	{
		bool hasBounds = false;
		Bounds bounds = new(_root.position, Vector3.one);
		foreach (Renderer renderer in _root.GetComponentsInChildren<Renderer>())
		{
			if (!(renderer is MeshRenderer || renderer is SkinnedMeshRenderer))
				continue;

			if (hasBounds)
				bounds.Encapsulate(renderer.bounds);
			else
				bounds = renderer.bounds;
			hasBounds = true;
		}

		return bounds;
	}

	private static void Abs ( BoxCollider _box )
	{
		_box.size = new Vector3(Mathf.Abs(_box.size.x), Mathf.Abs(_box.size.y), Mathf.Abs(_box.size.z));
	}

	private static PhysicsMaterial Material
	{
		get
		{
			if (s_material == null)
			{
				s_material = new PhysicsMaterial("Ragdoll")
				{
					dynamicFriction = .8f,
					staticFriction = .9f,
					bounciness = 0f,
					frictionCombine = PhysicsMaterialCombine.Maximum,
					bounceCombine = PhysicsMaterialCombine.Minimum
				};
			}

			return s_material;
		}
	}

	private static void PrepareLayer ()
	{
		if (s_isLayerReady)
			return;

		s_isLayerReady = true;
		int wall = LayerMask.NameToLayer("Wall");
		for (int i = 0; i < 32; i++)
			Physics.IgnoreLayerCollision(Layer, i, i != Layer && i != wall);
	}
}
