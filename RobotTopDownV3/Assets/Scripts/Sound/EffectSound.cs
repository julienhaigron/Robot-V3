using UnityEngine;

public class EffectSound : MonoBehaviour
{
	[SerializeField] private SfxId m_sound = SfxId.None;
	[SerializeField] private bool m_loop;

	private bool m_isPending;
	private int m_loopId;
	private EntityActionData m_action;

	public SfxId Sound => m_sound;
	public bool IsLoop => m_loop;

	public static void Bind ( Component _effect, EntityActionData _action )
	{
		if (_effect != null)
			Bind(_effect.gameObject, _action);
	}

	public static void Bind ( GameObject _effect, EntityActionData _action )
	{
		if (_effect == null)
			return;

		foreach (EffectSound sound in _effect.GetComponentsInChildren<EffectSound>(true))
			sound.m_action = _action;
	}

	private void OnEnable ()
	{
		m_isPending = m_sound != SfxId.None;
	}

	private void LateUpdate ()
	{
		if (!m_isPending)
			return;

		m_isPending = false;

		SoundManager manager = SoundManager.Instance;
		if (manager == null)
			return;

		ActionSoundTweak tweak = m_action != null ? m_action.FindSoundTweak(m_sound) : null;
		if (m_loop)
			m_loopId = manager.StartLoop(m_sound, transform, tweak);
		else
			manager.PlayAt(m_sound, transform.position, tweak);
	}

	private void OnDisable ()
	{
		m_isPending = false;
		m_action = null;

		if (m_loopId != 0 && SoundManager.Instance != null)
			SoundManager.Instance.StopLoop(m_loopId);

		m_loopId = 0;
	}
}
