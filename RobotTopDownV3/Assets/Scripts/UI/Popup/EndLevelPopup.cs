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
	[SerializeField] private GameObject m_ladderResultRoot;
	[SerializeField] private TextMeshProUGUI m_ladderResultTMP;
	[SerializeField] private GameObject m_currenciesTitle;
	[SerializeField] private CurrencyTotal m_creditTotal;
	[SerializeField] private CurrencyTotal m_corpoTotal;
	[SerializeField] private GameObject m_componentsTitle;
	[SerializeField] private GameObject m_unitsTitle;
	[SerializeField] private ScrollRect m_rewardsScroll;
	[SerializeField] private BaseButton m_continueButton;
	[SerializeField] private CurrencyRewardDisplay[] m_rewardCurrencyDisplays;
	[SerializeField] private ComponentRewardDisplay[] m_rewardComponentDisplays;
	[SerializeField] private BlueprintRewardDisplay[] m_rewardBlueprintDisplays;
	[SerializeField] private UnitRewardDisplay[] m_rewardUnitsDisplays;
	[SerializeField] private EndLevelEntityDisplay[] m_unitDisplay;
	[SerializeField] private TextMeshProUGUI m_damagedUnitsTMP;
	[SerializeField] private PointerHoverRelay m_squadHover;
	[SerializeField] private CanvasGroup m_unitDetailsGroup;
	[SerializeField] private RepareUnitFullDisplay m_unitDetails;
	[SerializeField] private BaseButton m_shortenFolderToggleBtn;
	[SerializeField] private CollapsibleFolder m_structureFolder;

	public enum GameResult { Win, Draw, Loose }

	[System.Serializable]
	private class CurrencyTotal
	{
		public GameObject root;
		public TextMeshProUGUI amountTMP;
		public Image icon;

		public void Show ( bool _isShown, CurrencyType _type, ulong _amount )
		{
			root.SetActive(_isShown);
			if (!_isShown)
				return;

			amountTMP.text = "+" + _amount;
			icon.sprite = GameAssets.current.currencies[_type].icon;
		}
	}

	private int m_allocatedRewardPoint;
	private int m_blueprintPicks;
	private MissionData.RewardSet m_rewardSet;
	private Color? m_inventoryBaseColor;
	private readonly List<GameDatas.PlayerSave.Component> m_pendingDamagedComponents = new();

	private void Awake ()
	{
		m_continueButton.onClick += OnClickContinue;
		m_shortenFolderToggleBtn.onClick += OnClickShortenFolderToggle;
		m_squadHover.onHoverChanged += OnSquadHoverChanged;
		foreach (EndLevelEntityDisplay display in m_unitDisplay)
			display.onHovered += OnUnitHovered;
	}

	private void OnDestroy ()
	{
		m_continueButton.onClick -= OnClickContinue;
		m_squadHover.onHoverChanged -= OnSquadHoverChanged;
		foreach (EndLevelEntityDisplay display in m_unitDisplay)
			display.onHovered -= OnUnitHovered;
		LocalizationManager.onLanguageChanged -= RefreshLabels;
	}

	private GameResult m_gameResult;
	private MissionData m_missionData;
	private bool m_isStalemate;

	private void RefreshLabels ()
	{
		m_damagedUnitsTMP.text = string.Format(LocalizationManager.Instance.Get(LocalizationKey.hub_damaged_units),
			m_unitDisplay.Count(display => display.gameObject.activeSelf && display.Info.parts.Count > 0));
		m_texte.text = LocalizationManager.Instance.Get(m_gameResult == GameResult.Win ? LocalizationKey.endlevel_victory
			: m_gameResult == GameResult.Draw ? LocalizationKey.endlevel_draw : LocalizationKey.endlevel_defeat);
		if (m_isStalemate)
			m_texte.text += "\n<size=40%>" + string.Format(LocalizationManager.Instance.Get(LocalizationKey.endlevel_stalemate), GameConfig.current.game.stalemateRounds) + "</size>";

		string ladderResult = GameDatas.current.currentPlayerSave.ladder.GetResultText(m_gameResult == GameResult.Win);
		m_ladderResultRoot.SetActive(!string.IsNullOrEmpty(ladderResult));
		m_ladderResultTMP.text = ladderResult;
	}

	public void Init ( GameResult _gameResult, MissionData _missionData )
	{
		m_gameResult = _gameResult;
		m_missionData = _missionData;
		m_isStalemate = _gameResult == GameResult.Draw && TurnManager.Instance != null && TurnManager.Instance.HasStalled;
		InitSquad();
		LocalizationManager.onLanguageChanged -= RefreshLabels;
		LocalizationManager.onLanguageChanged += RefreshLabels;
		RefreshLabels();

		//rewards
		MissionData.RewardSet rewardSet = GetRewardSet(_gameResult, _missionData, out m_allocatedRewardPoint, out m_blueprintPicks);
		m_rewardSet = rewardSet;
		bool isWin = _gameResult == GameResult.Win;
		bool keepsEverything = isWin || GameDatas.current.currentPlayerSave.IsTutorialPhase;

		CurrencyRewardDisplay.InitAll(m_rewardCurrencyDisplays, rewardSet, OnInterractWithRewardBtn, keepsEverything);
		ComponentRewardDisplay.InitAll(m_rewardComponentDisplays, rewardSet.components, OnInterractWithRewardBtn, keepsEverything);
		ComponentRewardDisplay.InitAll(m_rewardBlueprintDisplays, rewardSet.blueprints, OnInterractWithRewardBtn, isWin && m_blueprintPicks == 0);
		for (int i = 0; i < m_blueprintPicks && i < m_rewardBlueprintDisplays.Length; i++)
			m_rewardBlueprintDisplays[i].SetIsSelected(true);
		m_currenciesTitle.SetActive(rewardSet.creditAmounts.Count > 0 || rewardSet.corpoCredits > 0);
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
				m_rewardUnitsDisplays[i].SetIsSelected(keepsEverything);
			}
			else
				m_rewardUnitsDisplays[i].Hide();
		}

		OnInterractWithRewardBtn();

	}

	private void InitSquad ()
	{
		GameDatas.PlayerSave save = GameDatas.current.currentPlayerSave;
		List<Entity> entities = GameManager.Instance.PlayersEntityAnchor[GameManager.Instance.PlayerID].Entities;
		m_pendingDamagedComponents.Clear();
		m_unitDetailsGroup.gameObject.SetActive(false);

		for (int i = 0; i < m_unitDisplay.Length; i++)
		{
			if (i >= entities.Count || i >= save.squadUnitsIndex.Count)
			{
				m_unitDisplay[i].Hide();
				continue;
			}

			EntitySavedData unit = save.allBuiltUnits[save.squadUnitsIndex[i]];
			EntityEquipmentPlugin equipment = entities[i].Equipment;
			float healthRatio = equipment.LastingHealthRatio;
			int damageCount = save.AreUnitsProtected || healthRatio > .75f ? 0 : healthRatio > .5f ? 1 : healthRatio > .25f ? 2 : 3;
			List<GameDatas.PlayerSave.Component> damagedComponents = PickRandomComponents(unit, damageCount);
			m_pendingDamagedComponents.AddRange(damagedComponents);

			bool isRepairOffered = save.AreUnitsProtected && healthRatio < 1f;
			m_unitDisplay[i].Init(new UnitRepairInfo(unit, damagedComponents, isRepairOffered), healthRatio, equipment.IsDead, damageCount);
			m_unitDisplay[i].Show();
		}
	}

	private void OnUnitHovered ( EndLevelEntityDisplay _display )
	{
		foreach (EndLevelEntityDisplay display in m_unitDisplay)
			display.SetHighlighted(display == _display);

		if (!m_unitDetailsGroup.gameObject.activeSelf)
		{
			m_unitDetailsGroup.gameObject.SetActive(true);
			UIMotion.Swap(m_unitDetailsGroup);
		}
		m_unitDetails.Show(_display.Info);
	}

	private void OnSquadHoverChanged ( bool _isHovered )
	{
		if (_isHovered)
			return;

		m_unitDetailsGroup.gameObject.SetActive(false);
		foreach (EndLevelEntityDisplay display in m_unitDisplay)
			display.SetHighlighted(false);
	}

	private static MissionData.RewardSet GetRewardSet ( GameResult _gameResult, MissionData _missionData, out int _allocatedRewardPoint, out int _blueprintPicks )
	{
		GameDatas.PlayerSave save = GameDatas.current.currentPlayerSave;
		bool isWin = _gameResult == GameResult.Win;
		_blueprintPicks = 0;

		MissionData.RewardSet rewardSet = isWin ? _missionData.GetVictoryRewardSet() : _missionData.GetRewardSet().Copy();
		_allocatedRewardPoint = isWin || save.IsTutorialPhase
			? rewardSet.GetTotalPoints()
			: _gameResult == GameResult.Draw ? MissionData.drawRewardPoints : MissionData.defeatRewardPoints;
		if (isWin && !save.IsTutorialPhase)
			AddBlueprintOffers(rewardSet, save, out _blueprintPicks);
		return rewardSet;
	}

	private static void AddBlueprintOffers ( MissionData.RewardSet _rewardSet, GameDatas.PlayerSave _save, out int _blueprintPicks )
	{
		DivisionLadder ladder = _save.Ladder;
		GameConfig.GameSettings settings = GameConfig.current.game;
		GameConfig.BlueprintChoice choice = ladder.isExhibitionLaunched ? settings.challengerWinBlueprints
			: !ladder.isChallengeLaunched ? settings.classicWinBlueprints
			: ladder.Opponent != null && ladder.Opponent.IsBoss ? settings.challengerWinBlueprints : settings.rankingWinBlueprints;
		_rewardSet.blueprints.AddRange(ProceduralMatchGenerator.RollBlueprintOffers(choice.offered, ladder.division));
		_blueprintPicks = Mathf.Min(choice.picked, _rewardSet.blueprints.Count);
	}

	private void OnInterractWithRewardBtn ()
	{
		int totalUsedRewardPoint = 0;
		ulong selectedCredits = 0;
		foreach (CurrencyRewardDisplay display in m_rewardCurrencyDisplays)
		{
			if (!display.IsSelected || !display.IsVisible || display.CurrencyType != CurrencyType.SoftCurrency)
				continue;

			totalUsedRewardPoint += MissionData.creditPointValue;
			selectedCredits += display.Value;
		}

		m_creditTotal.Show(m_rewardSet.creditAmounts.Count > 0, CurrencyType.SoftCurrency, selectedCredits);
		m_corpoTotal.Show(m_rewardSet.corpoCredits > 0, m_rewardSet.corpoCurrency, m_rewardSet.corpoCredits);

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
