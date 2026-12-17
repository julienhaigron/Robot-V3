using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;

public sealed class DeathCollapse
{
	private const float c_slumpDuration = .5f;
	private const float c_bodyDrop = .22f;
	private const float c_fallStart = .3f;
	private const float c_fallDuration = .55f;
	private const float c_fallAngle = 84f;
	private const float c_flyingFallAngle = 55f;
	private const float c_bounceAngle = 7f;
	private const float c_bounceDuration = .16f;
	private const float c_pivotOffset = .35f;
	private const float c_restDuration = .9f;
	private const float c_sinkDepth = 1.4f;
	private const float c_sinkDuration = 1.2f;
	private const float c_burnDuration = 1.1f;
	private static readonly int s_colorID = Shader.PropertyToID("_Color");
	private static readonly (string muscle, float delta)[] s_slump =
	{
		("Spine Front-Back", .5f), ("Chest Front-Back", .4f), ("UpperChest Front-Back", .3f),
		("Neck Nod Down-Up", -.4f), ("Head Nod Down-Up", -.5f),
		("Left Arm Down-Up", -.6f), ("Right Arm Down-Up", -.6f),
		("Left Forearm Stretch", .4f), ("Right Forearm Stretch", .4f),
		("Left Upper Leg Front-Back", .45f), ("Right Upper Leg Front-Back", .35f),
		("Left Lower Leg Stretch", -.6f), ("Right Lower Leg Stretch", -.5f)
	};
	private static Dictionary<string, int> s_muscleIndices;

	private readonly Transform m_root;
	private readonly Animator m_animator;
	private readonly Behaviour[] m_drivers;
	private readonly List<Behaviour> m_stoppedDrivers = new();
	private readonly List<Collider> m_stoppedColliders = new();
	private readonly List<(Renderer renderer, bool wasEmpty, Color color)> m_tinted = new();
	private readonly MaterialPropertyBlock m_block = new();
	private Sequence m_sequence;
	private HumanPoseHandler m_poseHandler;
	private HumanPose m_pose;
	private float[] m_startMuscles;
	private float[] m_slumpMuscles;
	private Vector3 m_startBodyPosition;
	private bool m_hasRestPose;
	private Vector3 m_restLocalPosition;
	private Quaternion m_restLocalRotation;
	private Vector3 m_startPosition;
	private Quaternion m_startRotation;
	private Vector3 m_pivot;
	private Vector3 m_axis;
	private float m_angle;
	private float m_drop;
	private float m_sink;

	public DeathCollapse ( Transform _root, Animator _animator, params Behaviour[] _drivers )
	{
		m_root = _root;
		m_animator = _animator;
		m_drivers = _drivers;
	}

	public void Play ( Vector3 _fallDirection, Vector3 _ground, bool _isFlying, SfxId _landingSound, System.Action<Vector3> _onLanded, System.Action _onDone )
	{
		Restore();
		m_hasRestPose = true;
		m_restLocalPosition = m_root.localPosition;
		m_restLocalRotation = m_root.localRotation;
		m_startPosition = m_root.position;
		m_startRotation = m_root.rotation;
		m_angle = 0f;
		m_drop = 0f;
		m_sink = 0f;

		Vector3 fall = Vector3.ProjectOnPlane(_fallDirection, Vector3.up);
		fall = fall.sqrMagnitude > .0001f ? fall.normalized : -Vector3.ProjectOnPlane(m_root.forward, Vector3.up).normalized;
		m_axis = Vector3.Cross(Vector3.up, fall);
		m_pivot = _isFlying ? m_startPosition : new Vector3(m_startPosition.x, _ground.y, m_startPosition.z) + fall * c_pivotOffset;

		StopDrivers();
		CollectTints();
		bool slumps = !_isFlying && PrepareSlump();

		float landed = c_fallStart + c_fallDuration;
		float fallAngle = _isFlying ? c_flyingFallAngle : c_fallAngle;
		m_sequence = DOTween.Sequence();
		if (slumps)
			m_sequence.Insert(0f, DOVirtual.Float(0f, 1f, c_slumpDuration, ApplySlump).SetEase(Ease.InOutSine));
		m_sequence.Insert(c_fallStart, DOTween.To(() => m_angle, SetAngle, fallAngle, c_fallDuration).SetEase(Ease.InQuad));
		if (_isFlying)
			m_sequence.Insert(c_fallStart, DOTween.To(() => m_drop, SetDrop, Mathf.Max(0f, m_startPosition.y - _ground.y), c_fallDuration).SetEase(Ease.InQuad));
		m_sequence.InsertCallback(landed, () =>
		{
			Vector3 wreck = WreckCenter;
			SoundManager.PlayAtSafe(_landingSound, wreck);
			_onLanded?.Invoke(wreck);
		});
		m_sequence.Insert(landed, DOTween.To(() => m_angle, SetAngle, fallAngle - c_bounceAngle, c_bounceDuration * .5f).SetEase(Ease.OutQuad));
		m_sequence.Insert(landed + c_bounceDuration * .5f, DOTween.To(() => m_angle, SetAngle, fallAngle, c_bounceDuration * .5f).SetEase(Ease.InQuad));
		m_sequence.Insert(0f, DOVirtual.Float(0f, 1f, c_burnDuration, Burn));
		m_sequence.Insert(landed + c_bounceDuration + c_restDuration, DOTween.To(() => m_sink, SetSink, c_sinkDepth, c_sinkDuration).SetEase(Ease.InQuad));
		m_sequence.OnComplete(() =>
		{
			m_sequence = null;
			_onDone?.Invoke();
		});
	}

	public void Restore ()
	{
		if (m_sequence != null)
		{
			m_sequence.Kill();
			m_sequence = null;
		}

		if (m_hasRestPose)
		{
			m_root.localPosition = m_restLocalPosition;
			m_root.localRotation = m_restLocalRotation;
			m_hasRestPose = false;
		}

		foreach (Behaviour driver in m_stoppedDrivers)
		{
			if (driver != null)
				driver.enabled = true;
		}
		m_stoppedDrivers.Clear();

		foreach (Collider collider in m_stoppedColliders)
		{
			if (collider != null)
				collider.enabled = true;
		}
		m_stoppedColliders.Clear();

		RestoreTints();
	}

	private void StopDrivers ()
	{
		foreach (Behaviour driver in m_drivers)
		{
			if (driver == null || !driver.enabled)
				continue;

			driver.enabled = false;
			m_stoppedDrivers.Add(driver);
		}

		foreach (Collider collider in m_root.GetComponentsInChildren<Collider>())
		{
			if (!collider.enabled)
				continue;

			collider.enabled = false;
			m_stoppedColliders.Add(collider);
		}
	}

	private bool PrepareSlump ()
	{
		if (m_animator == null || m_animator.avatar == null || !m_animator.avatar.isHuman)
			return false;

		m_poseHandler ??= new HumanPoseHandler(m_animator.avatar, m_animator.transform);
		m_poseHandler.GetHumanPose(ref m_pose);
		m_startMuscles = (float[])m_pose.muscles.Clone();
		m_slumpMuscles = (float[])m_pose.muscles.Clone();
		m_startBodyPosition = m_pose.bodyPosition;
		foreach ((string muscle, float delta) in s_slump)
		{
			if (MuscleIndices.TryGetValue(muscle, out int index))
				m_slumpMuscles[index] = Mathf.Clamp(m_slumpMuscles[index] + delta, -1f, 1f);
		}

		return true;
	}

	private static Dictionary<string, int> MuscleIndices
	{
		get
		{
			if (s_muscleIndices != null)
				return s_muscleIndices;

			s_muscleIndices = new Dictionary<string, int>();
			for (int i = 0; i < HumanTrait.MuscleName.Length; i++)
				s_muscleIndices[HumanTrait.MuscleName[i]] = i;
			return s_muscleIndices;
		}
	}

	private void ApplySlump ( float _blend )
	{
		for (int i = 0; i < m_pose.muscles.Length; i++)
			m_pose.muscles[i] = Mathf.Lerp(m_startMuscles[i], m_slumpMuscles[i], _blend);

		m_pose.bodyPosition = m_startBodyPosition + Vector3.down * (c_bodyDrop * _blend);
		m_poseHandler.SetHumanPose(ref m_pose);
	}

	private void SetAngle ( float _angle )
	{
		m_angle = _angle;
		ApplyTransform();
	}

	private void SetDrop ( float _drop )
	{
		m_drop = _drop;
		ApplyTransform();
	}

	private void SetSink ( float _sink )
	{
		m_sink = _sink;
		ApplyTransform();
	}

	private void ApplyTransform ()
	{
		Quaternion tilt = Quaternion.AngleAxis(m_angle, m_axis);
		m_root.SetPositionAndRotation(m_pivot + tilt * (m_startPosition - m_pivot) + Vector3.down * (m_drop + m_sink), tilt * m_startRotation);
	}

	private Vector3 WreckCenter
	{
		get
		{
			bool hasBounds = false;
			Bounds bounds = default;
			foreach ((Renderer renderer, bool _, Color _) in m_tinted)
			{
				if (renderer == null || !renderer.enabled)
					continue;

				if (hasBounds)
					bounds.Encapsulate(renderer.bounds);
				else
					bounds = renderer.bounds;
				hasBounds = true;
			}

			return hasBounds ? bounds.center : m_root.position;
		}
	}

	private void CollectTints ()
	{
		foreach (Renderer renderer in m_root.GetComponentsInChildren<Renderer>())
		{
			if (!(renderer is MeshRenderer || renderer is SkinnedMeshRenderer) || renderer.sharedMaterial == null || !renderer.sharedMaterial.HasProperty(s_colorID))
				continue;

			renderer.GetPropertyBlock(m_block);
			bool wasEmpty = m_block.isEmpty;
			Color color = !wasEmpty && m_block.HasColor(s_colorID) ? m_block.GetColor(s_colorID) : renderer.sharedMaterial.GetColor(s_colorID);
			m_tinted.Add((renderer, wasEmpty, color));
		}
	}

	private void Burn ( float _blend )
	{
		foreach ((Renderer renderer, bool _, Color color) in m_tinted)
		{
			if (renderer == null)
				continue;

			renderer.GetPropertyBlock(m_block);
			m_block.SetColor(s_colorID, Color.Lerp(color, new Color(color.r * .2f, color.g * .19f, color.b * .18f, color.a), _blend));
			renderer.SetPropertyBlock(m_block);
		}
	}

	private void RestoreTints ()
	{
		foreach ((Renderer renderer, bool wasEmpty, Color color) in m_tinted)
		{
			if (renderer == null)
				continue;

			if (wasEmpty)
			{
				renderer.SetPropertyBlock(null);
				continue;
			}

			renderer.GetPropertyBlock(m_block);
			m_block.SetColor(s_colorID, color);
			renderer.SetPropertyBlock(m_block);
		}
		m_tinted.Clear();
	}
}
