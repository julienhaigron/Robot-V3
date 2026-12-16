using System;

public sealed class TutorialTip
{
	public readonly string id;
	public readonly Func<bool> isTriggered;
	public readonly LocalizationKey? rule;
	private readonly MissionData.MissionType? m_missionType;
	private readonly Func<float> m_getRatio;

	public string Title => m_missionType != null ? m_missionType.Value.GetLocalizedTitle() : LocalizationManager.Instance.Get(id + "_title");
	public string Sentence => m_missionType != null ? m_missionType.Value.GetLocalizedGoal() : string.Format(LocalizationManager.Instance.Get(id), m_getRatio?.Invoke().ToPercentText());

	public TutorialTip ( string _id, Func<bool> _isTriggered, LocalizationKey? _rule, MissionData.MissionType? _missionType = null, Func<float> _getRatio = null )
	{
		id = "tip/" + _id;
		isTriggered = _isTriggered;
		rule = _rule;
		m_missionType = _missionType;
		m_getRatio = _getRatio;
	}
}
