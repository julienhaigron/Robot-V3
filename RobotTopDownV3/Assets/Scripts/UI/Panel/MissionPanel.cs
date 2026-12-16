using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using System.Linq;
using Sirenix.OdinInspector;
using TMPro;
using UnityEngine.UI;

public class MissionPanel : AMatchSetupPanel
{
	[Title("Missions")]
	[SerializeField] private MissionButton[] m_missionBtns;
	[SerializeField] private MissionButton m_tutoBtn;
	[SerializeField] private BaseButton m_startMissionBtn;
	[SerializeField] private TextMeshProUGUI m_startLabelTMP;
	[SerializeField] private BaseButton m_challengeReminder;
	[SerializeField] private TextMeshProUGUI m_challengeReminderTMP;

	[Title("Squad")]
	[SerializeField] private List<UnitMissionDisplay> m_unitDisplays;
	[SerializeField] private HangarEntityDisplay m_hoveredUnitDisplay;
	[SerializeField] private UnitStatBlock m_hoveredUnitStatBlock;

	[Title("SingleMissionDetails")]
	[SerializeField] private TextMeshProUGUI m_currentMissionNameTMP;
	[SerializeField] private TextMeshProUGUI m_currentMissionDescriptionTMP;
	[SerializeField] private Color m_nextDayEventColor = new(.91f, .7f, .23f, 1f);
	[SerializeField] private ContentSwap m_detailsSwap;
	[SerializeField] private ComponentRewardDisplay[] m_componentRewardDisplays;
	[SerializeField] private CurrencyRewardDisplay[] m_currencyRewardDisplays;
	[SerializeField] private UnitRewardDisplay[] m_unitRewardDisplays;

	private MissionButton m_currentMissionHovered;
	private MissionButton DefaultMission => m_missionBtns.FirstOrDefault(button => button.IsVisible && !button.IsExhibition) ?? m_missionBtns[0];
	private MissionButton m_currentMissionSelected;

	private void Awake ()
	{
		m_tutoBtn.Init(MissionDataEnumID.Tuto);
		MissionButton.onAnyMissionHovered += OnAnyMissionHovered;
		MissionButton.onAnyMissionSelected += OnAnyMissionSelected;
		UnitMissionDisplay.onAnyUnitHovered += OnAnyUnitHovered;
		UnitMissionDisplay.onAnySquadToggled += OnAnySquadToggled;
		m_startMissionBtn.onClick += OnClickStartMission;
		m_challengeReminder.onClick += OnClickChallengeReminder;
	}

	protected override void OnShowStarted ()
	{
		base.OnShowStarted();

		RefreshMissionBtns();

		m_currentMissionSelected = DefaultMission;
		m_currentMissionSelected.SetHasSelected();
	}

	private void OnClickChallengeReminder ()
	{
		UIManager.Instance.OpenPanel<ClassementPanel>();
	}

	private void OnClickStartMission ()
	{
		if (m_currentMissionSelected == null || GameDatas.current.currentPlayerSave.squadUnitsIndex.Count == 0)
			return;

		GameDatas.current.currentPlayerSave.ladder.isChallengeLaunched = false;
		GameDatas.current.currentPlayerSave.ladder.isExhibitionLaunched = m_currentMissionSelected.IsExhibition;

		if (m_currentMissionSelected.MissionData.preMissionDialogue != null)
			DialogueManager.Instance.PlayDialogue(m_currentMissionSelected.MissionData.preMissionDialogue, () => GameManager.Instance.SetupLevel(m_currentMissionSelected.MissionData));
		else
			GameManager.Instance.SetupLevel(m_currentMissionSelected.MissionData);
	}

	private void RefreshMissionBtns ()
	{
		m_currentMissionHovered = null;
		m_currentMissionSelected = null;

		bool doTutoMission = FTUEManager.Instance.IsFTUERunning
			&& GameDatas.current.currentPlayerSave.dayCount >= 0
			&& GameDatas.current.currentPlayerSave.cycleData.selectedMissionsIds.Count > GameDatas.current.currentPlayerSave.dayCount;
		List<GameDatas.ProceduralMatchData> dayMatches = doTutoMission ? new() : GameDatas.current.currentPlayerSave.GetDayMatches();
		bool showChallengeReminder = !doTutoMission && GameDatas.current.currentPlayerSave.CanChallenge;
		m_challengeReminder.gameObject.SetActive(showChallengeReminder);
		if (showChallengeReminder)
			m_challengeReminderTMP.text = GameDatas.current.currentPlayerSave.ladder.GetNextChallengeText(GameDatas.current.currentPlayerSave);
		for (int i = 0; i < m_missionBtns.Length; i++)
		{
			if (doTutoMission)
			{
				if (i == 0)
				{
					m_missionBtns[i].SetVisible(true, true);
					m_missionBtns[i].Init(GameDatas.current.currentPlayerSave.cycleData.selectedMissionsIds[GameDatas.current.currentPlayerSave.dayCount]);
				}
				else
					m_missionBtns[i].SetVisible(false, true);
			}
			else if (dayMatches.Count > i)
			{
				m_missionBtns[i].SetVisible(true, true);
				m_missionBtns[i].Init(dayMatches[i]);
			}
			else
				m_missionBtns[i].SetVisible(false, true);
		}

		UnitMissionDisplay.RefreshPlayerUnits(m_unitDisplays);
		RefreshStartButton();

		OnAnyMissionHovered(DefaultMission);

		UnitMissionDisplay firstUnit = m_unitDisplays.FirstOrDefault(display => display.gameObject.activeSelf && display.IsInSquad);
		if (firstUnit == null)
			firstUnit = m_unitDisplays.FirstOrDefault(display => display.gameObject.activeSelf);
		OnAnyUnitHovered(firstUnit);
	}

	private void RefreshStartButton ()
	{
		m_startLabelTMP.text = LocalizationManager.Instance.Get(LocalizationKey.mission_start);
		RefreshStartButton(m_startMissionBtn, m_startLabelTMP);
	}

	private void OnAnySquadToggled ( UnitMissionDisplay _display )
	{
		if (!m_unitDisplays.Contains(_display))
			return;

		RefreshHoveredUnit(UnitMissionDisplay.RefreshAfterSquadToggle(m_unitDisplays, _display));
		RefreshStartButton();
	}

	private void OnAnyMissionHovered ( MissionButton _missionBtn )
	{
		if(_missionBtn == null)
		{
			if (m_currentMissionSelected != null)
				OnAnyMissionHovered(m_currentMissionSelected);
			return;
		}
		if (!gameObject.activeInHierarchy || _missionBtn == m_currentMissionHovered)
			return;

		if (m_currentMissionHovered != null)
			m_detailsSwap.Play();
		m_currentMissionHovered = _missionBtn;

		MissionData missionData = _missionBtn.MissionData;
		m_currentMissionNameTMP.text = _missionBtn.Title;
		string facts = string.Format(LocalizationManager.Instance.Get(LocalizationKey.briefing_enemy_energy), missionData.EnemyEnergyCap);
		if (!string.IsNullOrEmpty(_missionBtn.MapName))
			facts = string.Format(LocalizationManager.Instance.Get(LocalizationKey.mission_map), _missionBtn.MapName) + "\n" + facts;
		string description = missionData.type.GetLocalizedGoal() + "\n\n" + facts;
		DayEventData nextDayEvent = missionData.NextDayEvent;
		if (nextDayEvent != null)
			description += "\n\n<color=#" + ColorUtility.ToHtmlStringRGB(m_nextDayEventColor) + ">"
				+ string.Format(LocalizationManager.Instance.Get(LocalizationKey.mission_next_day_event), nextDayEvent.GetLocalizedName()) + "</color>";
		m_currentMissionDescriptionTMP.text = description;

		MissionData.RewardSet rewardSet = missionData.GetRewardSet();

		for (int i = 0; i < m_componentRewardDisplays.Length; i++)
		{
			if (rewardSet.components.Count > i)
			{
				m_componentRewardDisplays[i].Show();
				m_componentRewardDisplays[i].Init(rewardSet.components[i], null);
				m_componentRewardDisplays[i].SetInteractable(false);
			}
			else
				m_componentRewardDisplays[i].Hide();
		}

		for (int i = 0; i < m_currencyRewardDisplays.Length; i++)
		{
			if (rewardSet.creditAmounts.Count > i)
			{
				m_currencyRewardDisplays[i].Show();
				m_currencyRewardDisplays[i].Init(CurrencyType.SoftCurrency, rewardSet.creditAmounts[i], true, null);
				m_currencyRewardDisplays[i].SetInteractable(false);
			}
			else
				m_currencyRewardDisplays[i].Hide();
		}

		UnitRewardDisplay.RefreshPreview(m_unitRewardDisplays, rewardSet);
	}

	private void OnAnyMissionSelected ( MissionButton _missionButton )
	{
		if (!gameObject.activeInHierarchy)
			return;

		if (_missionButton == m_currentMissionSelected)
		{
			_missionButton.SetHasSelected();
			return;
		}

		if (m_currentMissionSelected != null)
			m_currentMissionSelected.SetHasUnselected();

		m_currentMissionSelected = _missionButton;
		m_currentMissionSelected.SetHasSelected();
	}

	private void OnAnyUnitHovered ( UnitMissionDisplay _display )
	{
		if (_display == null || _display.Data == null || !m_unitDisplays.Contains(_display))
			return;

		RefreshHoveredUnit(_display);
	}

	private void RefreshHoveredUnit ( UnitMissionDisplay _display )
	{
		m_hoveredUnitDisplay.Init(_display.Data, _display.Index, _display.IsInSquad);
		m_hoveredUnitStatBlock.Init(_display.Data, true);
	}
}
