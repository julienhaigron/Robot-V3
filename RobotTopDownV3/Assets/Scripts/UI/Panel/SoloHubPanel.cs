using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Sirenix.OdinInspector;
using TMPro;

public class SoloHubPanel : AUIPanel
{
	[SerializeField] private BaseButton m_missionBtn;
	[SerializeField] private BaseButton m_skipDayBtn;
	[SerializeField] private TextMeshProUGUI m_skipDayBtnTMP;
	[SerializeField] private TextMeshProUGUI m_missionBtnTMP;
	[SerializeField] private BaseButton m_classicMatchBtn;
	[SerializeField] private TextMeshProUGUI m_classicMatchBtnTMP;
	[SerializeField] private BaseButton m_compendiumBtn;


	private void Awake ()
	{
		m_missionBtn.onClick += OnClickMissionBtn;
		m_skipDayBtn.onClick += OnClickSkipDay;
		if (m_classicMatchBtn != null)
			m_classicMatchBtn.onClick += OnClickClassicMatchBtn;
		m_compendiumBtn.onClick += OnClickCompendiumBtn;
	}

	private void OnClickCompendiumBtn ()
	{
		UIManager.Instance.OpenPopup<CompendiumPopup>();
	}

	private void OnEnable ()
	{
		LocalizationManager.onLanguageChanged += RefreshButtonLabels;
	}

	private void OnDisable ()
	{
		LocalizationManager.onLanguageChanged -= RefreshButtonLabels;
	}

	protected override void OnShowStarted ()
	{
		base.OnShowStarted();
		RefreshVisual();
	}

	public void RefreshVisual ()
	{
		bool isSquadValid = GameManager.Instance.SquadValidityPredicate();

		RefreshButtonLabels();

		m_missionBtn.SetInteractability(isSquadValid);

		if (m_classicMatchBtn != null)
		{
			m_classicMatchBtn.gameObject.SetActive(GameDatas.current.currentPlayerSave.CanChallenge);
			m_classicMatchBtn.SetInteractability(isSquadValid);
		}
	}

	private void RefreshButtonLabels ()
	{
		GameDatas.PlayerSave save = GameDatas.current.currentPlayerSave;
		LocalizationManager localization = LocalizationManager.Instance;
		if (save.CanChallenge && save.ladder.IsDescent)
			m_missionBtnTMP.text = localization.Get(LocalizationKey.hub_descent) + "\n<size=55%>" + save.ladder.Opponent.GetLocalizedName() + "</size>";
		else if (save.CanChallenge)
			m_missionBtnTMP.text = localization.Get(LocalizationKey.hub_challenge) + "\n<size=55%>" + DivisionLadder.FormatRank(save.ladder.playerRank - 1) + " \u00B7 " + save.ladder.Opponent.GetLocalizedName() + "</size>";
		else
			m_missionBtnTMP.text = localization.Get(LocalizationKey.hub_mission);
		m_skipDayBtnTMP.text = LocalizationManager.Instance.Get(SkipConfirmationPopup.SkipsTutorials ? LocalizationKey.hub_skip_tutorials : LocalizationKey.hub_skip_day);
		if (m_classicMatchBtnTMP != null)
			m_classicMatchBtnTMP.text = LocalizationManager.Instance.Get(LocalizationKey.hub_mission);
	}

	#region Callbacks

	private void OnClickMissionBtn ()
	{
		OpenMatchPanel();
	}

	public static void OpenMatchPanel ()
	{
		GameDatas.PlayerSave save = GameDatas.current.currentPlayerSave;
		if (save.CanChallenge)
			UIManager.Instance.OpenPanel<ClassementPanel>();
		else
			UIManager.Instance.OpenPanel<MissionPanel>();
	}

	private void OnClickClassicMatchBtn ()
	{
		UIManager.Instance.OpenPanel<MissionPanel>();
	}

	private void OnClickSkipDay ()
	{
		UIManager.Instance.OpenPopup<SkipConfirmationPopup>().Init();
	}

	#endregion

}
