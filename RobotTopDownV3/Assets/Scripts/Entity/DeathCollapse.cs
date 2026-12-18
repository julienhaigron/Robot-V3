using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public sealed class DeathCollapse : MonoBehaviour
{
	private const float c_malfunctionDuration = .75f;
	private const float c_slumpBlend = .45f;
	private const float c_bodyDrop = .12f;
	private const float c_twitchMinInterval = .05f;
	private const float c_twitchMaxInterval = .12f;
	private const float c_twitchSharpness = 30f;
	private const float c_twitchFade = .35f;
	private const float c_popKick = 1.8f;
	private const float c_popMinScale = .5f;
	private const float c_popMaxScale = .8f;
	private const float c_landingPopScale = 1f;
	private const float c_arcsLinger = .3f;
	private const float c_pushSpeed = 2.2f;
	private const float c_pushLift = .4f;
	private const float c_pushSpin = 1.5f;
	private const float c_landingFallSpeed = 1.2f;
	private const float c_landingStop = .35f;
	private const float c_minRagdollTime = .7f;
	private const float c_maxRagdollTime = 2f;
	private const float c_restDuration = .5f;
	private const float c_sinkDepth = 1.4f;
	private const float c_sinkDuration = 1f;
	private const float c_burnDuration = 1.6f;
	private static readonly float[] s_popTimes = { .06f, .3f, .55f };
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
	private static readonly (HumanBodyBones bone, float angle)[] s_twitches =
	{
		(HumanBodyBones.Spine, 8f), (HumanBodyBones.Chest, 14f), (HumanBodyBones.Neck, 20f), (HumanBodyBones.Head, 28f),
		(HumanBodyBones.LeftUpperArm, 30f), (HumanBodyBones.RightUpperArm, 30f),
		(HumanBodyBones.LeftLowerArm, 38f), (HumanBodyBones.RightLowerArm, 38f),
		(HumanBodyBones.LeftHand, 25f), (HumanBodyBones.RightHand, 25f),
		(HumanBodyBones.LeftUpperLeg, 6f), (HumanBodyBones.RightUpperLeg, 6f)
	};
	private static readonly HumanBodyBones[] s_popBones =
	{
		HumanBodyBones.Chest, HumanBodyBones.LeftUpperArm, HumanBodyBones.RightUpperArm,
		HumanBodyBones.LeftUpperLeg, HumanBodyBones.RightUpperLeg, HumanBodyBones.Head
	};
	private static Dictionary<string, int> s_muscleIndices;

	private sealed class Twitch
	{
		public Transform bone;
		public float angle;
		public Quaternion offset = Quaternion.identity;
		public Quaternion target = Quaternion.identity;
		public float timer;
	}

	private readonly RagdollRig m_rig = new();
	private readonly List<Twitch> m_twitches = new();
	private readonly List<Behaviour> m_stoppedDrivers = new();
	private readonly List<Collider> m_stoppedColliders = new();
	private readonly List<(Renderer renderer, bool wasEmpty, Color color)> m_tinted = new();
	private MaterialPropertyBlock m_block;
	private Animator m_animator;
	private Behaviour[] m_drivers;
	private HumanPoseHandler m_poseHandler;
	private HumanPose m_pose;
	private float[] m_startMuscles;
	private float[] m_slumpMuscles;
	private Vector3 m_startBodyPosition;
	private bool m_isHumanoid;
	private bool m_isMalfunctioning;
	private float m_malfunction;
	private bool m_hasRestPose;
	private Vector3 m_restLocalPosition;
	private Quaternion m_restLocalRotation;
	private PoolElement m_arcs;

	public void Init ( Animator _animator, params Behaviour[] _drivers )
	{
		m_animator = _animator;
		m_drivers = _drivers;
	}

	public void Play ( Vector3 _fallDirection, Vector3 _ground, System.Action _onDone )
	{
		Restore();
		StartCoroutine(Run(_fallDirection, _ground, _onDone));
	}

	public void Restore ()
	{
		StopAllCoroutines();
		m_isMalfunctioning = false;
		ReleaseArcs();
		m_rig.Dispose();
		if (m_hasRestPose)
		{
			transform.SetLocalPositionAndRotation(m_restLocalPosition, m_restLocalRotation);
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
		m_twitches.Clear();
	}

	private IEnumerator Run ( Vector3 _fallDirection, Vector3 _ground, System.Action _onDone )
	{
		m_hasRestPose = true;
		m_restLocalPosition = transform.localPosition;
		m_restLocalRotation = transform.localRotation;
		Vector3 fall = Vector3.ProjectOnPlane(_fallDirection, Vector3.up);
		fall = fall.sqrMagnitude > .0001f ? fall.normalized : -Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;

		StopDrivers();
		CollectTints();
		m_isHumanoid = RagdollRig.CanRig(m_animator) && PrepareSlump();
		PrepareTwitches();
		SpawnArcs();

		m_malfunction = 0f;
		m_isMalfunctioning = true;
		int nextPop = 0;
		while (m_malfunction < c_malfunctionDuration)
		{
			m_malfunction += Time.deltaTime;
			while (nextPop < s_popTimes.Length && m_malfunction >= s_popTimes[nextPop])
			{
				Pop(Random.Range(c_popMinScale, c_popMaxScale));
				nextPop++;
			}

			Burn(m_malfunction / c_burnDuration);
			yield return null;
		}
		m_isMalfunctioning = false;

		if (m_isHumanoid)
			m_rig.BuildHumanoid(m_animator, transform, _ground);
		else
			m_rig.BuildSingle(transform, _ground);
		m_rig.Push(fall * c_pushSpeed + Vector3.up * c_pushLift, Vector3.Cross(Vector3.up, fall) * c_pushSpin);
		StartCoroutine(ReleaseArcsLater());

		float ragdollTime = 0f;
		float peakFallSpeed = 0f;
		bool hasLanded = false;
		while (ragdollTime < c_maxRagdollTime && !(ragdollTime > c_minRagdollTime && m_rig.IsSettled))
		{
			ragdollTime += Time.deltaTime;
			Burn((c_malfunctionDuration + ragdollTime) / c_burnDuration);
			float fallSpeed = -m_rig.Core.linearVelocity.y;
			peakFallSpeed = Mathf.Max(peakFallSpeed, fallSpeed);
			if (!hasLanded && peakFallSpeed > c_landingFallSpeed && fallSpeed < peakFallSpeed * c_landingStop)
			{
				hasLanded = true;
				Land();
			}
			yield return null;
		}

		if (!hasLanded)
			Land();
		Burn(1f);
		m_rig.Freeze();
		yield return new WaitForSeconds(c_restDuration);

		Vector3 start = transform.position;
		for (float time = 0f; time < c_sinkDuration; time += Time.deltaTime)
		{
			float blend = time / c_sinkDuration;
			transform.position = start + Vector3.down * (c_sinkDepth * blend * blend);
			yield return null;
		}

		_onDone?.Invoke();
	}

	private void LateUpdate ()
	{
		if (!m_isMalfunctioning)
			return;

		if (m_isHumanoid)
			ApplySlump(Mathf.SmoothStep(0f, c_slumpBlend, m_malfunction / c_malfunctionDuration));
		ApplyTwitches(Time.deltaTime, Mathf.Lerp(1f, c_twitchFade, m_malfunction / c_malfunctionDuration));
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

		foreach (Collider collider in GetComponentsInChildren<Collider>())
		{
			if (!collider.enabled)
				continue;

			collider.enabled = false;
			m_stoppedColliders.Add(collider);
		}
	}

	private bool PrepareSlump ()
	{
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

	private void ApplySlump ( float _blend )
	{
		for (int i = 0; i < m_pose.muscles.Length; i++)
			m_pose.muscles[i] = Mathf.Lerp(m_startMuscles[i], m_slumpMuscles[i], _blend);

		m_pose.bodyPosition = m_startBodyPosition + Vector3.down * (c_bodyDrop * _blend);
		m_poseHandler.SetHumanPose(ref m_pose);
	}

	private void PrepareTwitches ()
	{
		m_twitches.Clear();
		if (!m_isHumanoid)
		{
			m_twitches.Add(new Twitch { bone = transform, angle = 4f });
			return;
		}

		foreach ((HumanBodyBones bone, float angle) in s_twitches)
		{
			Transform transformOf = m_animator.GetBoneTransform(bone);
			if (transformOf != null)
				m_twitches.Add(new Twitch { bone = transformOf, angle = angle });
		}
	}

	private void ApplyTwitches ( float _deltaTime, float _amplitude )
	{
		float follow = 1f - Mathf.Exp(-c_twitchSharpness * _deltaTime);
		foreach (Twitch twitch in m_twitches)
		{
			twitch.timer -= _deltaTime;
			if (twitch.timer <= 0f)
			{
				twitch.timer = Random.Range(c_twitchMinInterval, c_twitchMaxInterval);
				twitch.target = Quaternion.Euler(Random.insideUnitSphere * (twitch.angle * _amplitude));
			}

			twitch.offset = Quaternion.Slerp(twitch.offset, twitch.target, follow);
			twitch.bone.localRotation = (twitch.bone == transform ? m_restLocalRotation : twitch.bone.localRotation) * twitch.offset;
		}
	}

	private void Pop ( float _scale )
	{
		Transform bone = PopBone();
		Kick(bone);
		SpawnPop(bone != null ? bone.position : CenterOf(), _scale);
	}

	private Transform PopBone ()
	{
		if (!m_isHumanoid)
			return null;

		HumanBodyBones choice = s_popBones[Random.Range(0, s_popBones.Length)];
		Transform bone = m_animator.GetBoneTransform(choice);
		return bone != null ? bone : m_animator.GetBoneTransform(HumanBodyBones.Hips);
	}

	private void Kick ( Transform _bone )
	{
		foreach (Twitch twitch in m_twitches)
		{
			if (_bone != null && twitch.bone != _bone && twitch.bone.parent != _bone)
				continue;

			twitch.target = Quaternion.Euler(Random.onUnitSphere * (twitch.angle * c_popKick));
			twitch.timer = c_twitchMaxInterval;
		}
	}

	private void Land ()
	{
		Vector3 point = m_rig.Core != null ? m_rig.Core.worldCenterOfMass : CenterOf();
		SoundManager.PlayAtSafe(GameAssets.current.game.wreckFallSFXID, point);
		SpawnPop(point, c_landingPopScale);
		PoolData dust = GameAssets.current.game.shoveDustVFXPoolData;
		if (dust != null)
			dust.Get(new Vector3(point.x, transform.position.y, point.z), Quaternion.identity);
	}

	private static void SpawnPop ( Vector3 _position, float _scale )
	{
		PoolData pop = GameAssets.current.game.deathBurstVFXPoolData;
		if (pop == null)
			return;

		PoolElement element = pop.Get(_position, Quaternion.identity);
		element.transform.localScale = Vector3.one * _scale;
	}

	private void SpawnArcs ()
	{
		PoolData arcs = GameAssets.current.game.deathArcsVFXPoolData;
		if (arcs == null)
			return;

		Transform anchor = m_isHumanoid ? m_animator.GetBoneTransform(HumanBodyBones.Chest) ?? m_animator.GetBoneTransform(HumanBodyBones.Spine) : transform;
		m_arcs = arcs.Get(anchor != null ? anchor.position : CenterOf(), Quaternion.identity);
		if (anchor != null)
			m_arcs.transform.SetParent(anchor, true);
	}

	private IEnumerator ReleaseArcsLater ()
	{
		yield return new WaitForSeconds(c_arcsLinger);
		ReleaseArcs();
	}

	private void ReleaseArcs ()
	{
		PoolElement arcs = m_arcs;
		m_arcs = null;
		if (arcs != null)
			arcs.Discard();
	}

	private Vector3 CenterOf ()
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

		return hasBounds ? bounds.center : transform.position;
	}

	private void CollectTints ()
	{
		m_block ??= new MaterialPropertyBlock();
		foreach (Renderer renderer in GetComponentsInChildren<Renderer>())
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
		float blend = Mathf.Clamp01(_blend);
		foreach ((Renderer renderer, bool _, Color color) in m_tinted)
		{
			if (renderer == null)
				continue;

			renderer.GetPropertyBlock(m_block);
			m_block.SetColor(s_colorID, Color.Lerp(color, new Color(color.r * .2f, color.g * .19f, color.b * .18f, color.a), blend));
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
}
