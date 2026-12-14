using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using System.Linq;
using Sirenix.OdinInspector;
using TMPro;
using UnityEngine.UI;

public class TournamentPanel : AMatchSetupPanel
{
	[SerializeField] private BaseButton m_startMissionBtn;

	[Title("Squad")]
	[SerializeField] private List<UnitMissionDisplay> m_unitDisplays;
	[SerializeField] private HangarEntityDisplay m_hoveredUnitDisplay;
	[SerializeField] private UnitStatBlock m_hoveredUnitStatBlock;

	[Title("Other Squads")]
	[SerializeField] private Image[] m_cursors;
	[SerializeField] private UnitMissionDisplay[] m_round1SquadUnits;
	[SerializeField] private Image m_squadIcon;

	[Title("Enemy")]
	[SerializeField] private HangarEntityDisplay m_hoveredEnemyUnitDisplay;
	[SerializeField] private UnitStatBlock m_hoveredEnemyUnitStatBlock;
	[SerializeField] private ComponentFullDisplay m_hoveredEnemyComponentDisplay;

	[Title("Rewards")]
	[SerializeField] private ComponentRewardDisplay[] m_componentRewardDisplays;
	[SerializeField] private BlueprintRewardDisplay[] m_blueprintRewardDisplays;
	[SerializeField] private CurrencyRewardDisplay[] m_currencyRewardDisplays;
	[SerializeField] private UnitRewardDisplay[] m_unitRewardDisplays;

	private int CurrentRound => GameDatas.current.currentPlayerSave.dayCount - 4;

	private static MissionData GetRoundMission ( int _round )
	{
		return GameAssets.current.game.missions[GameDatas.current.currentPlayerSave.cycleData.roundsDatas[_round]];
	}

	private void Awake ()
	{
		UnitMissionDisplay.onAnyUnitHovered += OnAnyUnitHovered;
		UnitMissionDisplay.onAnySquadToggled += OnAnySquadToggled;
		m_startMissionBtn.onClick += OnClickStartMission;
		m_hoveredEnemyComponentDisplay.gameObject.SetActive(false);
	}

	protected override void OnShowStarted ()
	{
		base.OnShowStarted();

		RefreshSquads();

		SetRewardInfo(GameDatas.current.currentPlayerSave.cycleData.GetTournamentRewardSet());
	}

	private void RefreshSquads ()
	{
		GameDatas.PlayerSave.CycleData cycleData = GameDatas.current.currentPlayerSave.cycleData;
		if (!cycleData.hasInitTournament)
			cycleData.StartTournament();
		cycleData.EnsureTournamentReward();

		for (int i = 0; i < m_cursors.Length; i++)
			m_cursors[i].gameObject.SetActive(i == CurrentRound);

		HideSquadDisplays(m_round1SquadUnits);

		UnitMissionDisplay.RefreshPlayerUnits(m_unitDisplays);

		if (CurrentRound >= 0 && CurrentRound < 3)
		{
			MissionData missiondata = GetRoundMission(CurrentRound);
			for (int i = 0; i < m_round1SquadUnits.Length; i++)
			{
				if (missiondata.enemies.Length > i)
				{
					m_round1SquadUnits[i].Init(missiondata.enemies[i].GetSavedData(), -1, false, false);
					m_round1SquadUnits[i].Show();
				}
				else
					m_round1SquadUnits[i].Hide();
			}

			EntityEquipmentData.EntityFaction dominentCorpo = missiondata.GetDominantFaction();
			m_squadIcon.gameObject.SetActive(true);
			m_squadIcon.sprite = GameAssets.current.ui.corporationsIcons[dominentCorpo];
			m_squadIcon.color = GameAssets.current.ui.corporationsColors[dominentCorpo];
		}

		RefreshSquadState();

		UnitMissionDisplay firstUnit = m_unitDisplays.FirstOrDefault(display => display.gameObject.activeSelf && display.IsInSquad);
		if (firstUnit == null)
			firstUnit = m_unitDisplays.FirstOrDefault(display => display.gameObject.activeSelf);
		OnAnyUnitHovered(firstUnit);

		UnitMissionDisplay firstEnemy = m_round1SquadUnits.FirstOrDefault(display => display != null && display.gameObject.activeSelf);
		if (firstEnemy != null)
			OnAnyUnitHovered(firstEnemy);
	}

	private void RefreshSquadState ()
	{
		UnitMissionDisplay.RefreshSquadState(m_unitDisplays, m_startMissionBtn);
	}

	private void OnAnySquadToggled ( UnitMissionDisplay _display )
	{
		if (m_unitDisplays.Contains(_display))
			OnAnyUnitHovered(UnitMissionDisplay.RefreshAfterSquadToggle(m_unitDisplays, _display, m_startMissionBtn));
	}

	private void HideSquadDisplays ( UnitMissionDisplay[] _displays )
	{
		if (_displays == null)
			return;

		foreach (UnitMissionDisplay display in _displays)
			if (display != null)
				display.Hide();
	}

	private void SetRewardInfo ( MissionData.RewardSet _rewardSet )
	{
		ComponentRewardDisplay.InitAll(m_componentRewardDisplays, _rewardSet.components, null, false);
		ComponentRewardDisplay.InitAll(m_blueprintRewardDisplays, _rewardSet.blueprints, null, false);

		for (int i = 0; i < m_currencyRewardDisplays.Length; i++)
		{
			if (_rewardSet.creditAmounts.Count > i)
			{
				m_currencyRewardDisplays[i].Show();
				m_currencyRewardDisplays[i].Init(CurrencyType.SoftCurrency, _rewardSet.creditAmounts[i], true, null);
			}
			else
				m_currencyRewardDisplays[i].Hide();
		}

		UnitRewardDisplay.RefreshPreview(m_unitRewardDisplays, _rewardSet);
	}

	private void OnClickStartMission ()
	{
		GameDatas.PlayerSave save = GameDatas.current.currentPlayerSave;
		if (save.squadUnitsIndex.Count == 0)
			return;

		if (save.CanJoinTournament)
			save.cycleData.hasJoinedTournament = true;

		MissionData missionData = GetRoundMission(CurrentRound);
		if (missionData.preMissionDialogue != null)
			DialogueManager.Instance.PlayDialogue(missionData.preMissionDialogue, () => GameManager.Instance.SetupLevel(missionData));
		else
			GameManager.Instance.SetupLevel(missionData);
	}

	private void OnAnyUnitHovered ( UnitMissionDisplay _display )
	{
		if (_display == null || _display.Data == null)
			return;

		if (m_round1SquadUnits.Contains(_display))
		{
			m_hoveredEnemyUnitDisplay.Init(_display.Data, -1, true);
			m_hoveredEnemyUnitDisplay.HideComponents();
			m_hoveredEnemyUnitStatBlock.Init(_display.Data, true);
		}
		else if (m_unitDisplays.Contains(_display))
		{
			m_hoveredUnitDisplay.Init(_display.Data, _display.Index, _display.IsInSquad);
			m_hoveredUnitStatBlock.Init(_display.Data, true);
		}
	}
}
