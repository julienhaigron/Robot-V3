using System;
using Sirenix.OdinInspector;
using UnityEngine;

public class EquipmentMotion : MonoBehaviour
{
	[Serializable]
	private struct Rotor
	{
		public Transform part;
		public Vector3 axis;
		public float restingSpeed;
		public float workingSpeed;
	}

	private static readonly int s_glowID = Shader.PropertyToID("_Glow");
	private static readonly int s_effectColorID = Shader.PropertyToID("_EffectColor");
	private const float c_kickRecovery = 9f;
	private const float c_turnSpeed = 540f;

	[SerializeField] private Transform m_model;
	public Transform Model => m_model;
	[SerializeField] private Renderer[] m_renderers;
	public Renderer[] Renderers => m_renderers;
	[SerializeField, Tooltip("Where its shots leave from. The middle of the model if empty.")] private Transform m_muzzle;
	public Transform Muzzle => m_muzzle != null ? m_muzzle : m_model;

	[Title("Working")]
	[SerializeField, Tooltip("Its first blend shape opens the piece.")] private SkinnedMeshRenderer m_opening;
	[SerializeField] private float m_openDuration = .25f;
	[SerializeField] private float m_closeDuration = .45f;
	[SerializeField] private Rotor[] m_rotors;
	[SerializeField] private float m_kickDistance = .07f;
	[SerializeField, Tooltip("Jets, sparks: they play while the piece works.")] private ParticleSystem[] m_workingEffects;

	[Title("Lights")]
	[SerializeField, ColorUsage(false, true)] private Color m_effectColor = Color.white;
	[SerializeField] private float m_restingGlow = .8f;
	[SerializeField] private float m_workingGlow = 2.2f;
	[SerializeField, Tooltip("Blinks per second, 0 for a steady light.")] private float m_blinkRate;

	[Title("Floating")]
	[SerializeField] private float m_floatHeight;
	public bool IsFloating => m_floatHeight > 0f;
	[SerializeField] private float m_floatSpeed = 1.8f;

	private MaterialPropertyBlock m_block;
	private Vector3 m_modelPosition;
	private float m_openness;
	private float m_kick;
	private Vector3? m_pointed;

	public bool IsWorking { get; private set; }

	private void Awake ()
	{
		m_modelPosition = m_model.localPosition;
		RefreshOpenness();
		RefreshLights();
	}

	public void SetWorking ( bool _isWorking )
	{
		if (IsWorking == _isWorking)
			return;

		IsWorking = _isWorking;
		foreach (ParticleSystem effect in m_workingEffects)
		{
			if (_isWorking)
				effect.Play(true);
			else
				effect.Stop(true, ParticleSystemStopBehavior.StopEmitting);
		}
	}

	public void PointAt ( Vector3 _target )
	{
		m_pointed = _target;
	}

	public void Kick ( float _strength )
	{
		m_kick = Mathf.Max(m_kick, _strength);
	}

	private void Update ()
	{
		float openness = Mathf.MoveTowards(m_openness, IsWorking ? 1f : 0f, Time.deltaTime / (IsWorking ? m_openDuration : m_closeDuration));
		bool isMoving = openness != m_openness;
		m_openness = openness;
		if (isMoving)
			RefreshOpenness();
		if (isMoving || m_blinkRate > 0f)
			RefreshLights();

		foreach (Rotor rotor in m_rotors)
			rotor.part.Rotate(rotor.axis, Mathf.Lerp(rotor.restingSpeed, rotor.workingSpeed, m_openness) * Time.deltaTime, Space.Self);

		if (m_pointed.HasValue)
			Turn();
		if (IsFloating || m_kick > 0f)
			Move();
	}

	private void RefreshOpenness ()
	{
		if (m_opening != null)
			m_opening.SetBlendShapeWeight(0, Mathf.SmoothStep(0f, 100f, m_openness));
	}

	private void RefreshLights ()
	{
		float glow = Mathf.Lerp(m_restingGlow, m_workingGlow, Mathf.SmoothStep(0f, 1f, m_openness));
		if (m_blinkRate > 0f)
			glow *= Mathf.SmoothStep(.15f, 1.6f, Mathf.PingPong(Time.time * m_blinkRate * 2f, 1f));

		m_block ??= new MaterialPropertyBlock();
		m_block.SetFloat(s_glowID, glow);
		m_block.SetVector(s_effectColorID, m_effectColor);
		foreach (Renderer renderer in m_renderers)
			renderer.SetPropertyBlock(m_block);
	}

	private void Turn ()
	{
		Vector3 direction = m_pointed.Value - m_model.position;
		direction.y = 0f;
		Quaternion target = IsWorking && direction.sqrMagnitude > .01f ? Quaternion.LookRotation(direction) : transform.rotation;
		m_model.rotation = Quaternion.RotateTowards(m_model.rotation, target, c_turnSpeed * Time.deltaTime);
		if (!IsWorking && m_model.localRotation == Quaternion.identity)
			m_pointed = null;
	}

	private void Move ()
	{
		m_kick = Mathf.MoveTowards(m_kick, 0f, (m_kick + .1f) * c_kickRecovery * Time.deltaTime);
		float height = Mathf.Sin(Time.time * m_floatSpeed + GetInstanceID()) * m_floatHeight * (1f - m_openness);
		m_model.localPosition = m_modelPosition + Vector3.up * height + Vector3.back * (m_kick * m_kickDistance);
	}
}
