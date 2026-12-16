using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using TMPro;

public class SkipConfirmationPopup : AUIPopup
{

	[Header("General")]
	[SerializeField] private BaseButton m_cancelBtn;
	[SerializeField] private BaseButton m_confirmBtn;
	[SerializeField] private TextMeshProUGUI m_descriptionTMP;

	private static GameDatas.PlayerSave Save => GameDatas.current.currentPlayerSave;
	public static bool SkipsTutorials => Save.IsTutorialPhase;
	private static int SkippedDayCount => (Save.IsRankingDay ? GameConfig.current.game.nbOfDayInCycle : GameConfig.current.game.rankingFirstDay) - Save.dayCount;

	private void Awake ()
	{
		m_cancelBtn.onClick += OnClickClose;
		m_confirmBtn.onClick += OnClickConfirm;
	}

	private void OnDestroy ()
	{
		m_cancelBtn.onClick -= OnClickClose;
		m_confirmBtn.onClick -= OnClickConfirm;
	}

	public void Init ()
	{
		LocalizationKey description = SkipsTutorials ? LocalizationKey.hub_skip_tutorials_text
			: Save.IsRankingDay ? LocalizationKey.hub_skip_to_cycle_text : LocalizationKey.hub_skip_to_ranking_text;
		m_descriptionTMP.text = string.Format(LocalizationManager.Instance.Get(description), SkippedDayCount);
	}

	private void OnClickConfirm ()
	{
		List<GameDatas.PlayerSave.DayData.RecyclingComponentData> recycledComponents = new();
		string dayReport = SkipsTutorials ? FTUEManager.Instance.SkipTutorials(recycledComponents) : Save.PassDays(SkippedDayCount, recycledComponents);

		ApplicationManager.Instance.SaveApplication();

		Close(_instant: true);

		UIManager.Instance.OpenPopup<ReturnToHubPopup>().Init(dayReport, recycledComponents);
	}

	private void OnClickClose ()
	{
		Close();
	}
}
