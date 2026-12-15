using TMPro;
using UnityEngine;

public class EndingPopup : AUIPopup
{
	[SerializeField] private TextMeshProUGUI m_titleTMP;
	[SerializeField] private TextMeshProUGUI m_bodyTMP;
	[SerializeField] private BaseButton m_actionBtn;
	[SerializeField] private TextMeshProUGUI m_actionLabelTMP;

	private bool m_isCrusherStep;

	private void Awake ()
	{
		m_actionBtn.onClick += OnClickAction;
	}

	private void OnDestroy ()
	{
		m_actionBtn.onClick -= OnClickAction;
	}

	public void ShowCrusher ()
	{
		SetStep(true, LocalizationKey.ending_crusher_title, LocalizationKey.event_story_champion_lore, LocalizationKey.ending_stop_crusher);
	}

	public void ShowCredits ()
	{
		SetStep(false, LocalizationKey.credits_title, LocalizationKey.credits_body, LocalizationKey.credits_continue);
	}

	private void SetStep ( bool _isCrusherStep, LocalizationKey _title, LocalizationKey _body, LocalizationKey _action )
	{
		LocalizationManager localization = LocalizationManager.Instance;
		m_isCrusherStep = _isCrusherStep;
		m_titleTMP.text = localization.Get(_title);
		m_bodyTMP.text = localization.Get(_body);
		m_actionLabelTMP.text = localization.Get(_action);
	}

	private void OnClickAction ()
	{
		Close();
		if (!m_isCrusherStep)
			return;

		GameDatas.current.currentPlayerSave.pendingEnding = false;
		GameConfig.GameSettings settings = GameConfig.current.game;
		DialogueManager.Instance.PlayDialogue(settings.endingScene,
			() => DialogueManager.Instance.PlayDialogue(settings.endCards, () => UIManager.Instance.OpenPopup<EndingPopup>().ShowCredits()));
	}
}
