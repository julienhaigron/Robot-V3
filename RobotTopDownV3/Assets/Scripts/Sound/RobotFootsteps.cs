using FIMSpace.FProceduralAnimation;
using UnityEngine;

public class RobotFootsteps : MonoBehaviour, LegsAnimator.ILegStepReceiver
{
	[SerializeField] private SfxId m_step = SfxId.None;

	private bool? m_isGhost;

	public void LegAnimatorStepEvent ( LegsAnimator.Leg _leg, float _power, bool _isRight, Vector3 _position, Quaternion _rotation, LegsAnimator.EStepType _type )
	{
		if (_type == LegsAnimator.EStepType.IdleGluing || m_step == SfxId.None)
			return;

		m_isGhost ??= GetComponentInParent<GhostEntity>(true) != null;
		if (m_isGhost.Value)
			return;

		SoundManager.PlayAtSafe(m_step, _position);
	}
}
