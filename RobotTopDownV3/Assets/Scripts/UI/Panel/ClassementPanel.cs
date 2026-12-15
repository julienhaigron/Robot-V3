using System.Collections.Generic;
using System.Linq;
using Sirenix.OdinInspector;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class ClassementPanel : AMatchSetupPanel
{
	[SerializeField] private BaseButton m_startBtn;
	[SerializeField] private TextMeshProUGUI m_startLabelTMP;
	[SerializeField] private TextMeshProUGUI m_divisionTMP;
	[SerializeField] private TextMeshProUGUI m_promotionTMP;

	[Title("Ladder")]
	[SerializeField] private LadderRowDisplay[] m_rows;

	[Title("Selected stable")]
	[SerializeField] private TextMeshProUGUI m_stableNameTMP;
	[SerializeField] private TextMeshProUGUI m_stableInfoTMP;
	[SerializeField] private Image m_squadIcon;
	[SerializeField] private GameObject m_stableDetails;
	[SerializeField] private TextMeshProUGUI m_modeTMP;
	[SerializeField] private TextMeshProUGUI m_mapTMP;
	[SerializeField] private TextMeshProUGUI m_recordTMP;
	[SerializeField] private TextMeshProUGUI m_enemyEnergyTMP;

	[Title("Rewards")]
	[SerializeField] private TextMeshProUGUI m_blueprintChoiceTMP;
	[SerializeField] private CurrencyRewardDisplay[] m_currencyRewardDisplays;
	[SerializeField] private ComponentRewardDisplay[] m_componentRewardDisplays;
	[SerializeField] private BlueprintRewardDisplay[] m_signatureDisplays;
	[SerializeField] private TextMeshProUGUI m_hintTMP;

	[Title("Squad")]
	[SerializeField] private List<UnitMissionDisplay> m_unitDisplays;
	[SerializeField] private HangarEntityDisplay m_hoveredUnitDisplay;
	[SerializeField] private UnitStatBlock m_hoveredUnitStatBlock;

	private LadderStable m_selectedStable;
	private int m_sceneDayStamp = -1;

	private static GameDatas.PlayerSave Save => GameDatas.current.currentPlayerSave;

	private void Awake ()
	{
		UnitMissionDisplay.onAnyUnitHovered += OnAnyUnitHovered;
		UnitMissionDisplay.onAnySquadToggled += OnAnySquadToggled;
		m_startBtn.onClick += OnClickStart;
	}

	private void OnDestroy ()
	{
		UnitMissionDisplay.onAnyUnitHovered -= OnAnyUnitHovered;
		UnitMissionDisplay.onAnySquadToggled -= OnAnySquadToggled;
	}

	private void OnEnable ()
	{
		LocalizationManager.onLanguageChanged += Refresh;
	}

	private void OnDisable ()
	{
		LocalizationManager.onLanguageChanged -= Refresh;
	}

	protected override void OnShowStarted ()
	{
		base.OnShowStarted();
		DivisionLadder ladder = Save.Ladder;
		m_selectedStable = ladder.Opponent ?? ladder.stables.FirstOrDefault();
		UnitMissionDisplay.RefreshPlayerUnits(m_unitDisplays);
		Refresh();

		UnitMissionDisplay firstUnit = m_unitDisplays.FirstOrDefault(display => display.gameObject.activeSelf && display.IsInSquad)
			?? m_unitDisplays.FirstOrDefault(display => display.gameObject.activeSelf);
		OnAnyUnitHovered(firstUnit);
		PlayOpponentScene(ladder);
	}

	private void PlayOpponentScene ( DivisionLadder _ladder )
	{
		GameDatas.PlayerSave save = Save;
		LadderStable opponent = _ladder.Opponent;
		int dayStamp = save.cycleCount * 100 + save.dayCount;
		if (!save.CanChallenge || opponent == null || string.IsNullOrEmpty(opponent.sceneName) || dayStamp == m_sceneDayStamp)
			return;

		m_sceneDayStamp = dayStamp;
		DialogueManager.Instance.PlayDialogue(GameConfig.current.game.FindStoryScene(opponent.sceneName), null);
	}

	private void Refresh ()
	{
		DivisionLadder ladder = Save.Ladder;
		RefreshHeader(ladder);
		RefreshRows(ladder);
		RefreshSelectedStable(ladder);
		RefreshStartButton();
	}

	private void RefreshHeader ( DivisionLadder _ladder )
	{
		LocalizationManager localization = LocalizationManager.Instance;
		GameConfig.DivisionRules rules = _ladder.Rules;
		if (rules == null)
		{
			m_divisionTMP.text = localization.Get(LocalizationKey.ladder_complete);
			m_promotionTMP.text = "";
			return;
		}

		if (rules.IsDescent)
		{
			m_divisionTMP.text = localization.Get(rules.nameKey);
			m_promotionTMP.text = localization.Get(LocalizationKey.descent_goal);
			return;
		}

		m_divisionTMP.text = string.Format(localization.Get(LocalizationKey.ladder_division), rules.numeral, localization.Get(rules.nameKey));
		LadderStable leader = _ladder.stables.FirstOrDefault();
		m_promotionTMP.text = leader == null ? "" : string.Format(localization.Get(LocalizationKey.ladder_promotion_goal),
			leader.GetLocalizedName(), DivisionLadder.FormatRank(1), DivisionLadder.GetDivisionName(_ladder.division + 1));
	}

	private void RefreshRows ( DivisionLadder _ladder )
	{
		LocalizationManager localization = LocalizationManager.Instance;
		LadderStable opponent = _ladder.Opponent;
		bool canChallenge = Save.CanChallenge;
		for (int rank = 1; rank <= m_rows.Length; rank++)
		{
			LadderRowDisplay row = m_rows[rank - 1];
			if (rank > _ladder.StableCount || !_ladder.IsStarted || _ladder.IsFinished)
			{
				row.Hide();
				continue;
			}

			if (rank == _ladder.playerRank)
			{
				row.Init(null, rank, LadderRowDisplay.State.Player, localization.Get(LocalizationKey.ladder_you), OnClickRow);
				continue;
			}

			LadderStable stable = _ladder.stables[rank < _ladder.playerRank ? rank - 1 : rank - 2];
			bool isBeaten = _ladder.IsBeaten(stable);
			LadderRowDisplay.State state = isBeaten ? LadderRowDisplay.State.Beaten : stable.IsBoss ? LadderRowDisplay.State.Challenger : LadderRowDisplay.State.Rival;
			string status = isBeaten ? localization.Get(LocalizationKey.ladder_beaten)
				: stable == opponent ? localization.Get(canChallenge ? LocalizationKey.ladder_challenge_today : LocalizationKey.ladder_next_challenge) : "";
			row.Init(stable, rank, state, status, OnClickRow);
			row.SetSelected(stable == m_selectedStable);
		}
	}

	private void RefreshSelectedStable ( DivisionLadder _ladder )
	{
		LocalizationManager localization = LocalizationManager.Instance;
		LadderStable stable = m_selectedStable;
		if (stable == null)
		{
			m_stableNameTMP.text = "";
			m_stableInfoTMP.text = "";
			m_stableDetails.SetActive(false);
			m_squadIcon.gameObject.SetActive(false);
			ComponentRewardDisplay.InitAll(m_componentRewardDisplays, new List<EntityEquipmentData>(), null, false);
			ComponentRewardDisplay.InitAll(m_signatureDisplays, new List<EntityEquipmentData>(), null, false);
			foreach (CurrencyRewardDisplay display in m_currencyRewardDisplays)
				display.Hide();
			m_blueprintChoiceTMP.text = "";
			return;
		}

		MissionData mission = stable.Mission;
		m_stableNameTMP.text = stable.GetLocalizedName();
		m_stableInfoTMP.text = DivisionLadder.FormatRank(_ladder.GetRank(stable)) + " \u00B7 " + stable.GetIdentityText();
		m_stableDetails.SetActive(true);
		m_squadIcon.gameObject.SetActive(true);
		m_squadIcon.sprite = GameAssets.current.ui.corporationsIcons[stable.faction];
		m_squadIcon.color = GameAssets.current.ui.corporationsColors[stable.faction];
		m_modeTMP.text = "<b>" + mission.type.GetLocalizedTitle() + "</b>\n<size=80%>" + mission.type.GetLocalizedGoal() + "</size>";
		m_mapTMP.text = ProceduralMatchGenerator.GetMapDisplayName(stable.match.mapName);
		m_recordTMP.text = stable.losses > 0 ? string.Format(localization.Get(LocalizationKey.ladder_record), stable.losses) : localization.Get(LocalizationKey.ladder_record_never);
		m_enemyEnergyTMP.text = string.Format(localization.Get(LocalizationKey.briefing_enemy_energy), mission.EnemyEnergyCap);

		MissionData.RewardSet rewardSet = mission.GetRewardSet();
		for (int i = 0; i < m_currencyRewardDisplays.Length; i++)
		{
			if (i < rewardSet.creditAmounts.Count)
			{
				m_currencyRewardDisplays[i].Show();
				m_currencyRewardDisplays[i].Init(CurrencyType.SoftCurrency, rewardSet.creditAmounts[i], true, null);
			}
			else
				m_currencyRewardDisplays[i].Hide();
		}

		ComponentRewardDisplay.InitAll(m_componentRewardDisplays, rewardSet.components, null, false);
		List<EntityEquipmentData> signatures = stable.IsChallenger && stable.Challenger != null
			? stable.Challenger.signatureComponents.Where(component => component != null).ToList()
			: new List<EntityEquipmentData>();
		ComponentRewardDisplay.InitAll(m_signatureDisplays, signatures, null, false);
		int usedSlots = Mathf.Min(rewardSet.components.Count, m_componentRewardDisplays.Length);
		for (int i = 0; i < m_signatureDisplays.Length && usedSlots + i < m_componentRewardDisplays.Length; i++)
			((RectTransform)m_signatureDisplays[i].transform).anchoredPosition = ((RectTransform)m_componentRewardDisplays[usedSlots + i].transform).anchoredPosition;

		GameConfig.BlueprintChoice choice = stable.IsBoss ? GameConfig.current.game.challengerWinBlueprints : GameConfig.current.game.rankingWinBlueprints;
		m_blueprintChoiceTMP.text = string.Format(localization.Get(LocalizationKey.ladder_blueprint_choice), choice.picked, choice.offered);
		m_hintTMP.text = stable != _ladder.Opponent ? localization.Get(LocalizationKey.ladder_same_squad)
			: _ladder.IsDescent ? localization.Get(LocalizationKey.descent_loss_hint)
			: string.Format(localization.Get(LocalizationKey.ladder_stay_hint), DivisionLadder.FormatRank(_ladder.playerRank));
	}

	private void RefreshStartButton ()
	{
		LocalizationManager localization = LocalizationManager.Instance;
		GameDatas.PlayerSave save = Save;
		LadderStable opponent = save.Ladder.Opponent;
		DivisionLadder ladder = save.ladder;
		if (save.CanChallenge && ladder.IsDescent)
			m_startLabelTMP.text = string.IsNullOrEmpty(opponent.launchLabelKey)
				? string.Format(localization.Get(LocalizationKey.descent_launch), opponent.GetLocalizedName())
				: localization.Get(opponent.launchLabelKey);
		else if (save.CanChallenge)
			m_startLabelTMP.text = string.Format(localization.Get(LocalizationKey.ladder_launch), DivisionLadder.FormatRank(ladder.playerRank - 1), opponent.GetLocalizedName());
		else if (opponent != null)
			m_startLabelTMP.text = string.Format(localization.Get(LocalizationKey.ladder_next_challenge_day), GameConfig.current.game.rankingFirstDay + 1);
		else
			m_startLabelTMP.text = localization.Get(LocalizationKey.ladder_complete);

		UnitMissionDisplay.RefreshSquadState(m_unitDisplays, m_startBtn);
		if (!save.CanChallenge)
			m_startBtn.SetInteractability(false);
	}

	private void OnClickRow ( LadderRowDisplay _row )
	{
		if (_row.Stable == null)
			return;

		m_selectedStable = _row.Stable;
		DivisionLadder ladder = Save.Ladder;
		foreach (LadderRowDisplay row in m_rows)
			row.SetSelected(row.Stable != null && row.Stable == m_selectedStable);
		RefreshSelectedStable(ladder);
	}

	private void OnAnySquadToggled ( UnitMissionDisplay _display )
	{
		if (!m_unitDisplays.Contains(_display))
			return;

		OnAnyUnitHovered(UnitMissionDisplay.RefreshAfterSquadToggle(m_unitDisplays, _display, m_startBtn));
		RefreshStartButton();
		RefreshRows(Save.Ladder);
	}

	private void OnAnyUnitHovered ( UnitMissionDisplay _display )
	{
		if (_display == null || _display.Data == null)
			return;

		if (!m_unitDisplays.Contains(_display))
			return;

		m_hoveredUnitDisplay.Init(_display.Data, _display.Index, _display.IsInSquad);
		m_hoveredUnitStatBlock.Init(_display.Data, true);
	}

	private void OnClickStart ()
	{
		GameDatas.PlayerSave save = Save;
		if (!save.CanChallenge || save.squadUnitsIndex.Count == 0)
			return;

		save.ladder.isChallengeLaunched = true;
		MissionData mission = save.ladder.Opponent.Mission;
		if (mission.preMissionDialogue != null)
			DialogueManager.Instance.PlayDialogue(mission.preMissionDialogue, () => GameManager.Instance.SetupLevel(mission));
		else
			GameManager.Instance.SetupLevel(mission);
	}
}
