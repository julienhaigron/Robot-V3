using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using System.Linq;

public class EndLevelPopup : AUIPopup
{
	[SerializeField] private TextMeshProUGUI m_texte;
	[SerializeField] private TextMeshProUGUI m_rewardPointsTMP;
	[SerializeField] private TextMeshProUGUI m_inventoryTMP;
	[SerializeField] private TextMeshProUGUI m_blueprintPicksTMP;
	[SerializeField] private TextMeshProUGUI m_ladderResultTMP;
	[SerializeField] private GameObject m_componentsTitle;
	[SerializeField] private GameObject m_unitsTitle;
	[SerializeField] private ScrollRect m_rewardsScroll;
	[SerializeField] private BaseButton m_continueButton;
	[SerializeField] private CurrencyRewardDisplay[] m_rewardCurrencyDisplays;
	[SerializeField] private ComponentRewardDisplay[] m_rewardComponentDisplays;
	[SerializeField] private BlueprintRewardDisplay[] m_rewardBlueprintDisplays;
	[SerializeField] private UnitRewardDisplay[] m_rewardUnitsDisplays;
	[SerializeField] private EndLevelEntityDisplay[] m_unitDisplay;
	[SerializeField] private BaseButton m_shortenFolderToggleBtn;
	[SerializeField] private CollapsibleFolder m_structureFolder;

	public enum GameResult { Win, Draw, Loose }

	private int m_allocatedRewardPoint;
	private int m_blueprintPicks;
	private MissionData.RewardSet m_rewardSet;
	private Color? m_inventoryBaseColor;
	private readonly List<GameDatas.PlayerSave.Component> m_pendingDamagedComponents = new();

	private void Awake ()
	{
		m_continueButton.onClick += OnClickContinue;
		m_shortenFolderToggleBtn.onClick += OnClickShortenFolderToggle;
	}

	private void OnDestroy ()
	{
		m_continueButton.onClick -= OnClickContinue;
		LocalizationManager.onLanguageChanged -= RefreshResultLabel;
	}

	private GameResult m_gameResult;
	private MissionData m_missionData;

	private void RefreshResultLabel ()
	{
		m_texte.text = LocalizationManager.Instance.Get(m_gameResult == GameResult.Win ? LocalizationKey.endlevel_victory
			: m_gameResult == GameResult.Draw ? LocalizationKey.endlevel_draw : LocalizationKey.endlevel_defeat);

		if (m_ladderResultTMP == null)
			return;

		string ladderResult = GameDatas.current.currentPlayerSave.ladder.GetResultText(m_gameResult == GameResult.Win);
		m_ladderResultTMP.gameObject.SetActive(!string.IsNullOrEmpty(ladderResult));
		m_ladderResultTMP.text = ladderResult;
	}

	public void Init ( GameResult _gameResult, MissionData _missionData )
	{
		m_gameResult = _gameResult;
		m_missionData = _missionData;
		LocalizationManager.onLanguageChanged -= RefreshResultLabel;
		LocalizationManager.onLanguageChanged += RefreshResultLabel;
		RefreshResultLabel();

		//damaged units
		m_pendingDamagedComponents.Clear();
		for (int i = 0; i < m_unitDisplay.Length; i++)
		{
			if (i >= GameManager.Instance.PlayersEntityAnchor[GameManager.Instance.PlayerID].Entities.Count
				|| i >= GameDatas.current.currentPlayerSave.squadUnitsIndex.Count)
				m_unitDisplay[i].Hide();
			else
			{
				Entity entity = GameManager.Instance.PlayersEntityAnchor[GameManager.Instance.PlayerID].Entities[i];

				float remainingHealthPercentage = entity.Equipment.LastingHealthRatio;
				int destroiedComponentAmount = remainingHealthPercentage > .75f ? 0 : remainingHealthPercentage > .5f ? 1 : remainingHealthPercentage > .25f ? 2 : 3;

				List<GameDatas.PlayerSave.Component> damagedComponent = new();
				if (destroiedComponentAmount > 0)
					damagedComponent = PickRandomComponents(GameDatas.current.currentPlayerSave.allBuiltUnits[GameDatas.current.currentPlayerSave.squadUnitsIndex[i]], destroiedComponentAmount);
				m_pendingDamagedComponents.AddRange(damagedComponent);

				m_unitDisplay[i].Init(GameDatas.current.currentPlayerSave.allBuiltUnits[GameDatas.current.currentPlayerSave.squadUnitsIndex[i]], damagedComponent);
				m_unitDisplay[i].Show();
			}
		}

		//rewards
		MissionData.RewardSet rewardSet = GetRewardSet(_gameResult, _missionData, out m_allocatedRewardPoint, out m_blueprintPicks);
		m_rewardSet = rewardSet;
		bool isWin = _gameResult == GameResult.Win;

		for (int i = 0; i < m_rewardCurrencyDisplays.Length; i++)
		{
			if (rewardSet.creditAmounts.Count > i)
			{
				m_rewardCurrencyDisplays[i].Show();
				m_rewardCurrencyDisplays[i].Init(CurrencyType.SoftCurrency, rewardSet.creditAmounts[i], true, OnInterractWithRewardBtn);
				m_rewardCurrencyDisplays[i].SetIsSelected(isWin);
			}
			else if (rewardSet.creditAmounts.Count == i && rewardSet.corpoCredits > 0)
			{
				m_rewardCurrencyDisplays[i].Show();
				m_rewardCurrencyDisplays[i].Init(rewardSet.corpoCurrency, rewardSet.corpoCredits, true, OnInterractWithRewardBtn, true);
			}
			else
				m_rewardCurrencyDisplays[i].Hide();
		}

		ComponentRewardDisplay.InitAll(m_rewardComponentDisplays, rewardSet.components, OnInterractWithRewardBtn, isWin);
		ComponentRewardDisplay.InitAll(m_rewardBlueprintDisplays, rewardSet.blueprints, OnInterractWithRewardBtn, isWin && m_blueprintPicks == 0);
		for (int i = 0; i < m_blueprintPicks && i < m_rewardBlueprintDisplays.Length; i++)
			m_rewardBlueprintDisplays[i].SetIsSelected(true);
		m_componentsTitle.SetActive(rewardSet.components.Count > 0 || rewardSet.blueprints.Count > 0);
		m_unitsTitle.SetActive(rewardSet.units.Count > 0);
		m_rewardsScroll.StopMovement();
		m_rewardsScroll.content.anchoredPosition = Vector2.zero;

		int freeInventorySlots = GameDatas.current.currentPlayerSave.FreeInventorySlots;
		foreach (ComponentRewardDisplay display in m_rewardComponentDisplays.Where(display => display.IsSelected && display.IsVisible))
		{
			if (freeInventorySlots > 0)
				freeInventorySlots--;
			else
				display.SetIsSelected(false);
		}

		for (int i = 0; i < m_rewardUnitsDisplays.Length; i++)
		{
			if (rewardSet.units.Count > i)
			{
				m_rewardUnitsDisplays[i].Show();
				m_rewardUnitsDisplays[i].Init(rewardSet.units[i], OnInterractWithRewardBtn);
				m_rewardUnitsDisplays[i].SetIsSelected(isWin);
			}
			else
				m_rewardUnitsDisplays[i].Hide();
		}

		OnInterractWithRewardBtn();

	}

	private static MissionData.RewardSet GetRewardSet ( GameResult _gameResult, MissionData _missionData, out int _allocatedRewardPoint, out int _blueprintPicks )
	{
		GameDatas.PlayerSave save = GameDatas.current.currentPlayerSave;
		bool isWin = _gameResult == GameResult.Win;
		_blueprintPicks = 0;

		if (!save.IsInTournament)
		{
			MissionData.RewardSet rewardSet = _missionData.GetRewardSet().Copy();
			_allocatedRewardPoint = isWin
				? rewardSet.GetTotalPoints()
				: _gameResult == GameResult.Draw ? MissionData.drawRewardPoints : MissionData.defeatRewardPoints;
			if (isWin && !save.IsTutorialCycle)
				AddDivisionRewards(rewardSet, _missionData, save, out _blueprintPicks);
			return rewardSet;
		}

		int round = save.TournamentRound;
		bool isFinal = round >= 2;
		MissionData.RewardSet tournamentReward = save.cycleData.GetTournamentRewardSet();
		if (isWin)
			_allocatedRewardPoint = isFinal ? tournamentReward.GetTotalPoints() : 0;
		else
			_allocatedRewardPoint = isFinal ? MissionData.tournamentFinalLossRewardPoints
				: round == 1 ? MissionData.tournamentSecondMatchLossRewardPoints : 0;

		return _allocatedRewardPoint > 0 ? tournamentReward : new MissionData.RewardSet();
	}

	private static void AddDivisionRewards ( MissionData.RewardSet _rewardSet, MissionData _missionData, GameDatas.PlayerSave _save, out int _blueprintPicks )
	{
		DivisionLadder ladder = _save.Ladder;
		GameConfig.GameSettings settings = GameConfig.current.game;
		GameConfig.BlueprintChoice choice = !ladder.isChallengeLaunched ? settings.classicWinBlueprints
			: ladder.Opponent != null && ladder.Opponent.IsChallenger ? settings.challengerWinBlueprints : settings.rankingWinBlueprints;
		_rewardSet.blueprints.AddRange(ProceduralMatchGenerator.RollBlueprintOffers(choice.offered, ladder.division));
		_blueprintPicks = Mathf.Min(choice.picked, _rewardSet.blueprints.Count);

		EntityEquipmentData.EntityFaction faction = _missionData.GetDominantFaction();
		GameConfig.DivisionRules rules = DivisionLadder.GetRulesOrFirst(ladder.division);
		if (rules != null && System.Array.IndexOf(GameDatas.PlayerSave.DayData.ShopFactions, faction) >= 0)
		{
			_rewardSet.corpoCurrency = EntityEquipmentData.GetFactionCurrency(faction);
			_rewardSet.corpoCredits = (ulong)rules.corpoCreditsPerWin;
		}
	}

	private void OnInterractWithRewardBtn ()
	{
		int totalUsedRewardPoint = 0;
		foreach (CurrencyRewardDisplay display in m_rewardCurrencyDisplays)
			if (display.IsSelected && display.IsVisible && display.CurrencyType == CurrencyType.SoftCurrency)
				totalUsedRewardPoint += MissionData.creditPointValue;

		foreach (ComponentRewardDisplay display in m_rewardComponentDisplays)
			if (display.IsSelected && display.IsVisible)
				totalUsedRewardPoint += MissionData.GetPointValueOf(display.Component);

		int pickedBlueprints = 0;
		foreach (ComponentRewardDisplay display in m_rewardBlueprintDisplays)
		{
			if (!display.IsSelected || !display.IsVisible)
				continue;
			if (m_blueprintPicks > 0)
				pickedBlueprints++;
			else
				totalUsedRewardPoint += MissionData.GetPointValueOf(display.Component);
		}

		if (m_blueprintPicksTMP != null)
		{
			m_blueprintPicksTMP.gameObject.SetActive(m_blueprintPicks > 0);
			m_blueprintPicksTMP.text = string.Format(LocalizationManager.Instance.Get(LocalizationKey.endlevel_blueprint_picks), pickedBlueprints, m_blueprintPicks);
		}

		foreach (UnitRewardDisplay display in m_rewardUnitsDisplays)
			if (display.IsSelected && display.IsVisible)
				totalUsedRewardPoint += MissionData.unitPointValue;

		//m_rewardPointsTMP.text = string.Format(LocalizationManager.Instance.Get(LocalizationKey.endlevel_reward_points), m_allocatedRewardPoint - totalUsedRewardPoint);
		m_rewardPointsTMP.text = (m_allocatedRewardPoint - totalUsedRewardPoint).ToString();

		bool fitsInventory = RefreshInventoryLimits();
		m_continueButton.SetInteractability((m_allocatedRewardPoint == 5 || totalUsedRewardPoint <= m_allocatedRewardPoint) && pickedBlueprints <= m_blueprintPicks && fitsInventory);
	}

	private bool RefreshInventoryLimits ()
	{
		GameDatas.PlayerSave save = GameDatas.current.currentPlayerSave;

		int freeHangarSlots = save.FreeHangarSlots;
		foreach (UnitRewardDisplay display in m_rewardUnitsDisplays.Where(display => display.IsVisible))
		{
			bool isDismantled = freeHangarSlots == 0;
			display.SetDismantled(isDismantled);
			if (display.IsSelected && !isDismantled)
				freeHangarSlots--;
		}

		bool hasComponentRewards = m_rewardComponentDisplays.Any(display => display.IsVisible);
		int selectedComponents = m_rewardComponentDisplays.Count(display => display.IsSelected && display.IsVisible);
		bool fitsInventory = selectedComponents <= save.FreeInventorySlots;

		m_inventoryTMP.gameObject.SetActive(hasComponentRewards);
		m_inventoryBaseColor ??= m_inventoryTMP.color;
		m_inventoryTMP.text = string.Format(LocalizationManager.Instance.Get(LocalizationKey.endlevel_inventory), save.equipmentInventory.Count + selectedComponents, save.InventoryCapacity);
		m_inventoryTMP.color = fitsInventory ? m_inventoryBaseColor.Value : GestureFeedback.RefusalColor;

		return fitsInventory;
	}

	public List<GameDatas.PlayerSave.Component> PickRandomComponents ( EntitySavedData _entity, int _count )
	{
		List<GameDatas.PlayerSave.Component> available = _entity.GetAllEquipments();
		List<GameDatas.PlayerSave.Component> pickedComponents = new();
		_count = Mathf.Min(_count, available.Count);

		for (int i = 0; i < _count; i++)
		{
			int index = UnityEngine.Random.Range(0, available.Count);
			pickedComponents.Add(available[index]);
			available.RemoveAt(index);
		}

		return pickedComponents;
	}

	private void OnClickContinue ()
	{
		foreach (GameDatas.PlayerSave.Component component in m_pendingDamagedComponents)
			component.isDamaged = true;
		m_pendingDamagedComponents.Clear();

		GameManager.Instance.ApplyMatchProgression(m_gameResult);

		//give rewards
		foreach (CurrencyRewardDisplay display in m_rewardCurrencyDisplays)
			if (display.IsSelected && display.IsVisible && display.CurrencyType == CurrencyType.SoftCurrency)
				GameDatas.current.currentPlayerSave.AddCurrency(display.CurrencyType, display.Value);

		if (m_rewardSet != null && m_rewardSet.corpoCredits > 0)
			GameDatas.current.currentPlayerSave.AddCurrency(m_rewardSet.corpoCurrency, m_rewardSet.corpoCredits);

		foreach (ComponentRewardDisplay display in m_rewardComponentDisplays)
		{
			if (display.IsSelected && display.IsVisible)
				GameDatas.current.currentPlayerSave.AddComponentToInventory(display.Component);
		}

		foreach (BlueprintRewardDisplay display in m_rewardBlueprintDisplays)
		{
			if (display.IsSelected && display.IsVisible)
				GameDatas.current.currentPlayerSave.AddOwnedBlueprint(display.Component.name);
		}

		foreach (UnitRewardDisplay display in m_rewardUnitsDisplays)
			if (display.IsSelected && display.IsVisible)
				display.UnitPreset.AddToUnits(false);

		if (m_missionData != null)
		{
			m_missionData.ClearRewardSet();
			m_missionData = null;
		}

		GameManager.Instance.GoBackToHub();
		Close();
	}

	private void OnClickShortenFolderToggle ()
	{
		m_structureFolder.Toggle();
	}

}
