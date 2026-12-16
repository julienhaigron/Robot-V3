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

	public static bool SkipsTutorials => GameDatas.current.currentPlayerSave.cycleCount < 1;

	private static bool SkipsToRankingDays => !SkipsTutorials && GameDatas.current.currentPlayerSave.dayCount < GameConfig.current.game.rankingFirstDay;

	private static int SkippedDayCount => (SkipsToRankingDays ? GameConfig.current.game.rankingFirstDay : GameConfig.current.game.nbOfDayInCycle) - GameDatas.current.currentPlayerSave.dayCount;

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
			: SkipsToRankingDays ? LocalizationKey.hub_skip_to_ranking_text : LocalizationKey.hub_skip_to_cycle_text;
		m_descriptionTMP.text = string.Format(LocalizationManager.Instance.Get(description), SkippedDayCount);
	}

	private void OnClickConfirm ()
	{
		int currentDay = GameDatas.current.currentPlayerSave.dayCount;
		int skippedDays = SkippedDayCount;
		bool doGiveReward = SkipsTutorials;
		if (doGiveReward)
			FTUEManager.Instance.ForceFinishFTUE();

		string dayReport = "";
		List<GameDatas.PlayerSave.DayData.RecyclingComponentData> recycledComponent = new();
		for (int i = 0; i < skippedDays; i++)
		{
			if (doGiveReward)
			{
				int skippedDay = currentDay + i;
				if(skippedDay == -1)
					FTUEManager.Instance.Day0MissionData.GiveAllRewards();
				else if(skippedDay < FTUEManager.Instance.Cycle1MatchMissions.Length)
					FTUEManager.Instance.Cycle1MatchMissions[skippedDay].GiveAllRewards();
			}
			GameDatas.current.currentPlayerSave.NewDay();

			string finishedThisDay = GameDatas.current.currentPlayerSave.ProcessRecycledComponents(out List<GameDatas.PlayerSave.DayData.RecyclingComponentData> recycledThisDay);
			recycledComponent.AddRange(recycledThisDay);
			if (!string.IsNullOrEmpty(finishedThisDay))
				dayReport += string.Format(LocalizationManager.Instance.Get(LocalizationKey.return_hub_day_header), GameDatas.current.currentPlayerSave.dayCount + 1) + "\n" + finishedThisDay;
		}
		
		ApplicationManager.Instance.SaveApplication();

		Close(_instant: true);

		UIManager.Instance.OpenPopup<ReturnToHubPopup>().Init(dayReport, recycledComponent);
	}

	private void OnClickClose ()
	{
		Close();
	}
}
