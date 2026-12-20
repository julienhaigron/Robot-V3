using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using DG.Tweening;
using UnityEngine.EventSystems;

public class ActionButton : BaseButton, IPointerExitHandler
{
	protected static ActionButton m_selectedBtn;

	[SerializeField] protected Image m_icon;
	[SerializeField] protected GameObject m_selectionOutline;
	[SerializeField] private TutorialHighlightZone m_zone;
	[SerializeField] private GameObject m_costRoot;
	[SerializeField] private GameObject[] m_costPips = System.Array.Empty<GameObject>();
	[SerializeField] private GameObject m_invocationCountRoot;
	[SerializeField] private TextMeshProUGUI m_invocationCountTMP;
	[SerializeField] private Color m_invocationCountColor = Color.white;
	[SerializeField] private Color m_invocationPlannedColor = new(.45f, .82f, 1f, 1f);
	[SerializeField] private Color m_invocationFullColor = new(1f, .42f, .35f, 1f);
	[SerializeField] private GameObject m_autoHint;
	[SerializeField] private GameObject m_keyHint;
	[SerializeField] private TextMeshProUGUI m_keyHintTMP;
	[SerializeField] private Image m_groupMark;
	[SerializeField] private GameObject m_firstChoiceMark;

	protected EntityActionEnumID m_actionType;
	public EntityActionEnumID ActionEnumID => m_actionType;
	public string HighlightZoneID => m_zone == null ? null : m_zone.ID;

	protected string m_linkedEquipmentData;
	private bool m_isOnlyVisual = false;
	private EntitySavedData m_unitData;
	private int m_aiRank;

	protected void Awake ()
	{
		TurnManager.onActionAdded += OnActionAdded;
		TurnManager.onActionRemoved += OnActionRemoved;
		TurnManager.onActionTargetsChanged += OnActionTargetsChanged;
		TurnManager.onActionSelected += OnSelectAction;
		EntityActionDisplay.onSelect += OnEntityActionDisplaySelected;
	}

	protected void OnDestroy ()
	{
		TurnManager.onActionAdded -= OnActionAdded;
		TurnManager.onActionRemoved -= OnActionRemoved;
		TurnManager.onActionTargetsChanged -= OnActionTargetsChanged;
		TurnManager.onActionSelected -= OnSelectAction;
		EntityActionDisplay.onSelect -= OnEntityActionDisplaySelected;
	}

	public void Init( EntityActionEnumID _action, string _linkedEquipmentData )
	{
		m_actionType = _action;
		m_linkedEquipmentData = _linkedEquipmentData;
		EntityActionData data = GameAssets.current.game.entityActionsData[_action];
		m_icon.sprite = data.icon;
		if (m_zone != null)
			m_zone.SetId(gameObject.name + "_" + _action);
		m_isOnlyVisual = false;
		SyncSelectionWithTurnManager();
		RefreshVisual();
	}

	public void InitEntityConfigPanelMode( EntityActionEnumID _action, EntitySavedData _unitData )
	{
		m_actionType = _action;
		m_unitData = _unitData;
		EntityActionData data = GameAssets.current.game.entityActionsData[_action];
		m_icon.sprite = data.icon;
		m_isOnlyVisual = true;
		if (m_selectedBtn == this)
			m_selectedBtn = null;
		m_selectionOutline.SetActive(false);
		SetKeyHint(null);
		SetGroupLayout(null, false, 0);
		if (m_autoHint != null)
			m_autoHint.SetActive(false);
		SetInvocationCountVisible(false);
		if (m_costRoot != null)
			m_costRoot.SetActive(false);
		SetInteractability(true);
	}

	private void SyncSelectionWithTurnManager ()
	{
		AEntityAction currentAction = TurnManager.Instance == null ? null : TurnManager.Instance.CurrentActionSelected;
		bool isCurrentAction = currentAction != null && currentAction.enumID == m_actionType && EntityActionDisplay.SelectedDisplay == null;

		if (isCurrentAction)
		{
			if (m_selectedBtn != null && m_selectedBtn != this)
				m_selectedBtn.Deselect();
			m_selectedBtn = this;
		}
		else if (m_selectedBtn == this)
			m_selectedBtn = null;
	}

	protected void RefreshInteractability ()
	{
		if (PlayerController.Instance.SelectedEntity == null || m_actionType == EntityActionEnumID.Unknowned)
			return;

		int entityID = PlayerController.Instance.SelectedEntity.ID;
		int timeAtStart = TurnManager.Instance.RecordedActions.ContainsKey(entityID) && TurnManager.Instance.RecordedActions[entityID].Count > 0
			? TurnManager.Instance.RecordedActions[entityID].ToArray()[^1].action.TimeAtEnd : TurnManager.currentTick;

		AEntityAction action = TurnManager.Instance.GetAction(m_actionType, PlayerController.Instance.SelectedEntity.ID, m_linkedEquipmentData, timeAtStart);

		int tickCost = action.Data.GetTokenTotalCost(action, PlayerController.Instance.SelectedEntity, null);
		bool hasEnoughToken = TurnManager.Instance.RemainingActionToken.TryGetValue(entityID, out int remainingToken) && remainingToken >= tickCost;
		bool canInvoke = action.Data.CanInvokeMore(PlayerController.Instance.SelectedEntity, m_linkedEquipmentData);

		for (int i = 0; i < m_costPips.Length; i++)
			m_costPips[i].SetActive(i < tickCost);
		RefreshInvocationCount(action.Data, PlayerController.Instance.SelectedEntity);
		SetInteractability(hasEnoughToken && canInvoke && Condition.UseConditionPredicate(action, PlayerController.Instance.SelectedEntity, null, action.Data.conditionType));
	}

	private void RefreshInvocationCount ( EntityActionData _data, Entity _entity )
	{
		int max = _data.invocationCountLimit;
		if (m_invocationCountTMP == null || max <= 0 || !_data.TryGetInvocationTool(_entity, m_linkedEquipmentData, out ToolEquipment tool))
		{
			SetInvocationCountVisible(false);
			return;
		}

		int placed = 0;
		int planned = 0;
		if (_entity.Equipment.ItemsLinkedDataDictionary.TryGetValue(tool.ID, out AItemLinkedData linkedData))
		{
			placed = linkedData.PlacedInvocationCount;
			planned = linkedData.plannedInvocationCount;
		}

		string plannedText = planned > 0 ? "<color=#" + ColorUtility.ToHtmlStringRGB(m_invocationPlannedColor) + ">+" + planned + "</color>" : string.Empty;
		m_invocationCountTMP.text = placed + plannedText + "/" + max;
		m_invocationCountTMP.color = placed + planned >= max ? m_invocationFullColor : m_invocationCountColor;
		SetInvocationCountVisible(true);
	}

	private void SetInvocationCountVisible ( bool _isVisible )
	{
		if (m_invocationCountRoot != null && m_invocationCountRoot.activeSelf != _isVisible)
			m_invocationCountRoot.SetActive(_isVisible);
	}

	protected virtual void RefreshVisual ()
	{
		RefreshInteractability();

		m_selectionOutline.SetActive(m_selectedBtn == this);
		if (m_autoHint != null)
			m_autoHint.SetActive(m_selectedBtn == this && TurnManager.Instance != null && TurnManager.Instance.IsAimingWith(m_actionType, m_linkedEquipmentData));
	}

	public void SetGroupLayout ( Sprite _groupIcon, bool _isFirstChoice, int _aiRank )
	{
		if (m_groupMark != null)
		{
			m_groupMark.sprite = _groupIcon;
			m_groupMark.gameObject.SetActive(_groupIcon != null);
		}

		if (m_firstChoiceMark != null)
			m_firstChoiceMark.SetActive(_isFirstChoice);
		m_aiRank = _aiRank;
	}

	public void SetKeyHint ( string _key )
	{
		if (m_keyHint == null)
			return;

		m_keyHint.SetActive(!string.IsNullOrEmpty(_key));
		m_keyHintTMP.text = _key;
	}

	public override void SetInteractability ( bool _isInteractable )
	{
		base.SetInteractability(_isInteractable);
		m_icon.color = _isInteractable ? Color.white : Color.black;
	}

	private void OnActionAdded (TurnManager.RecordedAction _addedAction)
	{
		//refresh if is available
		RefreshVisual();
	}

	private void OnActionRemoved ( TurnManager.RecordedAction _removedAction )
	{
		RefreshVisual();
	}

	private void OnActionTargetsChanged ()
	{
		if (isActiveAndEnabled)
			RefreshVisual();
	}

	private void OnSelectAction (AEntityAction _action)
	{
		if (m_isOnlyVisual || !gameObject.activeInHierarchy || _action == null)
			return;

		if (m_actionType == _action.enumID)
			Select();
	}

	private void OnEntityActionDisplaySelected ( EntityActionDisplay _display, bool _isModAction)
	{
		if (_display != null)
			Deselect();
	}

	protected override void OnClick ()
	{
		if (m_isOnlyVisual)
			return;

		Activate();
		base.OnClick();
	}

	protected virtual void Activate ()
	{
		bool isConfirmingAuto = TurnManager.Instance.IsAimingWith(m_actionType, m_linkedEquipmentData);
		Select();
		if (!isConfirmingAuto)
			SelectActionInTurnManager();

		if ((isConfirmingAuto || !TurnManager.Instance.IsAiming) && TurnManager.Instance.TryRegisterActionWithoutTarget())
			DisplayRangePreview(GameAssets.current.game.entityActionsData[m_actionType]);
	}

	protected virtual void SelectActionInTurnManager ()
	{
		if (EntityActionDisplay.SelectedDisplay != null)
			EntityActionDisplay.SelectedDisplay.Deselect();

		TurnManager.Instance.SetCurrentActionSelected(m_actionType, m_linkedEquipmentData, true);
	}

	public void Select ()
	{
		if (m_selectedBtn != null)
			m_selectedBtn.Deselect();

		m_selectedBtn = this;
		RefreshVisual();
	}

	public void Deselect ()
	{
		if (m_selectedBtn != this)
			return;

		if (m_selectedBtn == this)
			m_selectedBtn = null;

		RefreshVisual();
	}

	public override void OnPointerEnter ( PointerEventData eventData )
	{
		base.OnPointerEnter(eventData);

		EntityActionData data = GameAssets.current.game.entityActionsData[m_actionType];
		ActionTooltipContent content = new(data, TooltipUnit, m_isOnlyVisual ? null : TooltipAbility);
		ToolTipManager.Instance.ShowAction(content, gameObject, m_isOnlyVisual ? null : GetTooltipHint(content));

		if (PlayerController.Instance != null)
		{
			PlayerController.Instance.ClearHoverPreviews();
			PlayerController.Instance.SetInteractableOutlinesHidden(true);
		}

		DisplayRangePreview(data);
	}

	public override void OnPointerExit ( PointerEventData eventData )
	{
		if (RectTransformUtility.RectangleContainsScreenPoint(transform as RectTransform, eventData.position, eventData.enterEventCamera))
			return;

		base.OnPointerExit(eventData);

		ToolTipManager.Instance.Hide();

		if (PlayerController.Instance != null)
		{
			PlayerController.Instance.ClearRangePreviewOutlines();
			PlayerController.Instance.SetInteractableOutlinesHidden(false);
		}
	}

	private EntitySavedData TooltipUnit => m_isOnlyVisual ? m_unitData
		: PlayerController.Instance != null && PlayerController.Instance.SelectedEntity != null ? PlayerController.Instance.SelectedEntity.Data : null;

	protected virtual SpecialAbilityState TooltipAbility => null;

	protected virtual string GetTooltipHint ( ActionTooltipContent _content )
	{
		return m_aiRank <= 0 ? _content.Hint : _content.Hint + "\n" + string.Format(LocalizationManager.Instance.Get(LocalizationKey.tooltip_ai_rank), m_aiRank);
	}

	private void DisplayRangePreview ( EntityActionData _data )
	{
		if (m_isOnlyVisual || _data.IsSpecialAbility || PlayerController.Instance == null || PlayerController.Instance.SelectedEntity == null)
			return;

		Entity entity = PlayerController.Instance.SelectedEntity;
		int timeAtStart = TurnManager.Instance.RecordedActions.ContainsKey(entity.ID) && TurnManager.Instance.RecordedActions[entity.ID].Count > 0
			? TurnManager.Instance.RecordedActions[entity.ID].ToArray()[^1].action.TimeAtEnd : TurnManager.currentTick;

		AEntityAction action = TurnManager.Instance.GetAction(m_actionType, entity.ID, m_linkedEquipmentData, timeAtStart);
		if (action == null)
			return;

		Tile from = GridManager.Instance.Tiles[TurnManager.Instance.GetLastRegisteredPositionOfEntity(entity.ID)];
		PlayerController.Instance.SetRangePreviewOutlines(GetTilesInRangeOf(action, entity, from), _data.GetMainActionType());
	}

	private IEnumerable<Tile> GetTilesInRangeOf ( AEntityAction _action, Entity _entity, Tile _from )
	{
		if (_action.Data.GetMainActionType() != EntityActionData.MainActionType.Movement)
			return _entity.Equipment.GetTilesInReach(_action, _from, true, true);

		List<Tile> tilesInRange = new();
		_action.OnSelectActionTileInteractPredicatePrewarm();

		foreach (Tile tile in GridManager.Instance.Tiles)
			if (_action.TileInteractPredicate(tile))
				tilesInRange.Add(tile);

		return tilesInRange;
	}
}
