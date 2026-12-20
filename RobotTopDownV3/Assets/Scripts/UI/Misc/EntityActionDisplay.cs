using System.Linq;
using UnityEngine;
using TMPro;
using UnityEngine.UI;
using Sirenix.OdinInspector;
using UnityEngine.EventSystems;

public class EntityActionDisplay :
	MonoBehaviour,
	IPointerClickHandler,
	IPointerEnterHandler,
	IPointerExitHandler
{
	public static System.Action<EntityActionDisplay, bool> onSelect;
	private static readonly System.Collections.Generic.List<EntityActionDisplay> s_activeDisplays = new();
	private static EntityActionDisplay m_selectedDisplay;
	public static EntityActionDisplay SelectedDisplay => m_selectedDisplay;

	[Title("Dependencies")]
	[SerializeField] private Image m_backgroundImg;
	[SerializeField] private Transform m_actionIconParent;
	[SerializeField] private Transform m_actionIconPivot;
	[SerializeField] private Image m_actionIconImg;
	[SerializeField] private GameObject m_actionIconSelectionOutlineGO;
	[SerializeField] private GameObject m_missingTargetIconGO;
	[SerializeField] private GameObject m_missingTargetModIconGO;
	[SerializeField] private GameObject m_modActionGO;
	[SerializeField] private Image m_modActionIconImg;
	[SerializeField] private GameObject m_modActionIconSelectionOutlineGO;
	[SerializeField] private Image m_mainHachureLeft;
	[SerializeField] private Image m_mainHachureRight;
	[SerializeField] private Image m_preparationHachure;
	[SerializeField] private Image m_cooldownHachure;
	[SerializeField] private GameObject m_leftGreenOutline;
	[SerializeField] private GameObject m_leftRedOutline;
	[SerializeField] private Sprite m_hexagoneSprite;
	[SerializeField] private Sprite m_hexagoneAndRectangleSprite;
	[SerializeField] private Image m_targetBadgeImg;
	[SerializeField] private Sprite m_autoTargetSprite;
	[SerializeField] private Sprite m_designatedTargetSprite;
	[SerializeField] private Image m_targetRuleImg;
	[SerializeField] private Sprite m_strictTargetSprite;
	[SerializeField] private Sprite m_fallbackTargetSprite;
	[SerializeField] private Color m_autoTargetColor = new(.78f, .8f, .84f);
	[SerializeField] private Color m_designatedTargetColor = new(1f, .66f, .23f);
	[SerializeField] private Color m_lockedFacingColor = new(.55f, .57f, .6f, .75f);
	[SerializeField] private float m_linkedIconScale = 1.25f;

	private TurnManager.RecordedAction m_recordedAction;
	public TurnManager.RecordedAction RecordedAction => m_recordedAction;

	[Title("Background Parameters")]
	[SerializeField] private float m_unitLenght = 135.4f;
	[SerializeField] private float m_offsetLenght = 2.2f;
	[SerializeField] private float m_firstUnitStartOffset = 15f;
	[SerializeField] private float m_firstUnitStartRectangleShapeOffset = 20f;

	[Title("Icon Parameters")]
	[SerializeField] private float m_iconBaseXPosition = 74.5f;
	[SerializeField] private float m_iconOffsetBaseXPosition = -11f;
	[SerializeField] private float m_iconFirstORLastElemOffset = 7.5f;
	[SerializeField] private float m_iconTimeFactorWidth = 136.87f;

	[Title("Hatched Parameters")]
	[SerializeField] private float m_baseGreenHatchedWidth = 69f;
	[SerializeField] private float m_greenHatchedOneTickWidth = 134.2f;
	[SerializeField] private float m_redHatchedOneTickWidth = 134.2f;
	[SerializeField] private float m_greenHatchedOneActivationAndHasCooldownOrPreparationOffset = 9.4f;

	private bool m_hasModActionSelected = false;
	private bool m_isLeftAngleRectangle;

	private Color m_actionIconBaseColor;
	private Color m_modActionIconBaseColor;
	private bool m_didCacheIconColors;

	private void OnEnable ()
	{
		s_activeDisplays.Add(this);
		TurnManager.onDesignatedTargetsChanged += OnDesignatedTargetsChanged;
		TurnManager.onActionModChanged += OnActionModChanged;
	}

	private void OnDisable ()
	{
		s_activeDisplays.Remove(this);
		SetLinked(false);
		TurnManager.onDesignatedTargetsChanged -= OnDesignatedTargetsChanged;
		TurnManager.onActionModChanged -= OnActionModChanged;
	}

	public static void LinkTo ( Entity _target )
	{
		foreach (EntityActionDisplay display in s_activeDisplays)
			display.SetLinked(display.Targets(_target));
	}

	private bool Targets ( Entity _target )
	{
		AEntityAction action = m_recordedAction == null ? null : m_recordedAction.action;
		if (_target == null || action == null || action.Data.GetMainActionType() == EntityActionData.MainActionType.Movement)
			return false;

		return action.IsDesignated(_target.ID) || (action.targetTileIDs != null && System.Array.IndexOf(action.targetTileIDs, _target.Displacement.Coordinates.ID) >= 0);
	}

	private void SetLinked ( bool _isLinked )
	{
		m_actionIconPivot.localScale = Vector3.one * (_isLinked ? m_linkedIconScale : 1f);
	}

	private void OnActionModChanged ( TurnManager.RecordedAction _host )
	{
		if (m_recordedAction != null && m_recordedAction == _host)
			Init(m_recordedAction, m_isLeftAngleRectangle);
	}

	private void OnDesignatedTargetsChanged ( AEntityAction _action )
	{
		if (m_recordedAction != null && m_recordedAction.action == _action)
			RefreshTargetBadge();
	}

	public void Init ( TurnManager.RecordedAction _recordedAction, bool _isLeftAngleRectangle )
	{
		m_hasModActionSelected = false;
		m_recordedAction = _recordedAction;
		m_isLeftAngleRectangle = _isLeftAngleRectangle;

		m_actionIconImg.sprite = _recordedAction.action.Data.icon;
		AEntityAction displayedFreeAction = GetDisplayedFreeAction();
		m_modActionGO.SetActive(displayedFreeAction != null);
		if (displayedFreeAction != null)
			m_modActionIconImg.sprite = displayedFreeAction.Data.icon;
		RefreshVisual(m_recordedAction.action.timeAtStart, m_recordedAction.action.TotalDuration, m_recordedAction.action.preparationDuration, m_recordedAction.action.cooldownDuration, _isLeftAngleRectangle);
		SetLinked(PlayerController.Instance != null && Targets(PlayerController.Instance.HoveredEntity));

		Show(false);
	}


	#region Interractions

	public void OnPointerClick ( PointerEventData eventData )
	{
		if (m_recordedAction == null || m_recordedAction.isLocked || TurnManager.Instance.currentPhase != TurnManager.TurnPhase.Recording || !gameObject.activeInHierarchy)
			return;

		bool clickedModAction = eventData.pointerPressRaycast.gameObject == m_modActionIconImg.gameObject;
		bool selectModAction = clickedModAction && GetDisplayedFreeAction() != null && GetDisplayedFreeAction() is not SpecialAbilityAction;

		if (clickedModAction && IsLockedFacing())
			return;

		if (eventData.button == PointerEventData.InputButton.Right)
		{
			if (clickedModAction && GetDisplayedFreeAction() is RotateEntityAction)
				TurnManager.Instance.RemoveFacingOrderOf(m_recordedAction);
			else if (clickedModAction && GetDisplayedFreeAction() is SpecialAbilityAction)
			{
				m_recordedAction.freeAction = null;
				m_recordedAction.freeActionType = EntityActionEnumID.Wait;
				TurnManager.Instance.OnSpecialAbilityPlanChanged(m_recordedAction.action.PerformingEntity, m_recordedAction);
			}
			else if (clickedModAction)
			{
				m_recordedAction.freeAction = null;
				m_recordedAction.freeActionType = EntityActionEnumID.Wait;

				RefreshVisual(m_recordedAction.action.timeAtStart, m_recordedAction.action.TotalDuration, m_recordedAction.action.preparationDuration, m_recordedAction.action.cooldownDuration, m_isLeftAngleRectangle);
				TurnManager.onActionTargetsChanged?.Invoke();
				//TurnManager.Instance.RefreshActionDisplay(m_recordedAction.action.performingEntityID, true);
			}
			else
			{
				Deselect();

				//TODO: confirmation window?
				int posInQueue = 0;
				foreach (TurnManager.RecordedAction recordedAction in TurnManager.Instance.RecordedActions[m_recordedAction.action.performingEntityID])
				{
					if (m_recordedAction == recordedAction)
						TurnManager.Instance.RemoveActionFrom(recordedAction, posInQueue);
					else
						posInQueue++;
				}
				return;
			}
		}

		if (eventData.button != PointerEventData.InputButton.Left)
			return;

		if (m_selectedDisplay == this && (selectModAction == m_hasModActionSelected))
		{
			Deselect();
			return;
		}

		if (selectModAction)
			SelectModAction();
		else
			SelectAction();
	}

	public void OnPointerEnter ( PointerEventData eventData )
	{
		if (m_recordedAction == null || !gameObject.activeInHierarchy)
			return;

		AEntityAction action = m_recordedAction.action;
		ToolTipManager.Instance.ShowAction(new ActionTooltipContent(action.Data, action.PerformingEntity != null ? action.PerformingEntity.Data : null), gameObject, GetTooltipNotes());

		if (m_selectedDisplay == this || TurnManager.Instance.currentPhase != TurnManager.TurnPhase.Recording)
			return;

		PlayerController.Instance.FocusOrder(m_recordedAction);
		TurnManager.Instance.RefreshActionDisplay(m_recordedAction.action.performingEntityID, false, m_recordedAction.action.TimeAtEnd);

		if (!TurnManager.Instance.IsFacingPickerOpen && GetDisplayedFreeAction() is RotateEntityAction rotation && rotation.FacingOrientation >= 0)
			PlayerController.Instance.ShowWeaponReachPreview(m_recordedAction.action.PerformingEntity, rotation.GetPivotOn(m_recordedAction));
	}

	public void OnPointerExit ( PointerEventData eventData )
	{
		ToolTipManager.Instance.Hide();
		if (m_recordedAction != null && PlayerController.Instance.FocusedOrder == m_recordedAction)
			PlayerController.Instance.FocusOrder(null);

		if (!TurnManager.Instance.IsFacingPickerOpen && m_recordedAction != null && GetDisplayedFreeAction() is RotateEntityAction)
			PlayerController.Instance.ClearRangePreviewOutlines();

		if (m_selectedDisplay == this || m_recordedAction == null || TurnManager.Instance.currentPhase != TurnManager.TurnPhase.Recording || !gameObject.activeInHierarchy)
			return;
		else if (m_selectedDisplay == null)
			TurnManager.Instance.RefreshActionDisplay(m_recordedAction.action.performingEntityID, false, TurnManager.Instance.RecordedActions[m_recordedAction.action.performingEntityID].ToArray()[^1].action.TimeAtEnd);
		else if (m_selectedDisplay != this)
			TurnManager.Instance.RefreshActionDisplay(m_selectedDisplay.RecordedAction.action.performingEntityID, false, m_selectedDisplay.RecordedAction.action.TimeAtEnd);
	}

	#endregion

	public void SelectAction ()
	{
		PlayerController.Instance.FocusOrder(null);
		if (m_selectedDisplay != null)
			m_selectedDisplay.Deselect();

		m_hasModActionSelected = false;
		m_selectedDisplay = this;
		onSelect?.Invoke(this, false);
		RefreshSelectionOutlines();
	}

	public void SelectModAction ()
	{
		PlayerController.Instance.FocusOrder(null);
		if (m_selectedDisplay != null)
			m_selectedDisplay.Deselect();

		m_hasModActionSelected = true;
		m_selectedDisplay = this;
		onSelect?.Invoke(this, true);
		RefreshSelectionOutlines();
	}

	public void Deselect ()
	{
		if (m_selectedDisplay != this)
			return;

		if (m_selectedDisplay == this)
			m_selectedDisplay = null;

		m_hasModActionSelected = false;
		onSelect?.Invoke(null, false);
		RefreshSelectionOutlines();
	}

	[Button]
	public void RefreshVisual ( int _timeAtStart, int _totalDuration, int _preparationTime, int _cooldownTime, bool _isLeftAngleRectangle )
	{
		m_backgroundImg.sprite = _isLeftAngleRectangle ? m_hexagoneAndRectangleSprite : m_hexagoneSprite;
		m_leftGreenOutline.SetActive(!_isLeftAngleRectangle || _preparationTime > 0);
		m_leftRedOutline.SetActive(!_isLeftAngleRectangle);

		//background
		Vector2 newSize = (m_backgroundImg.transform as RectTransform).sizeDelta;
		newSize.x = (m_unitLenght * _totalDuration)
			+ (_totalDuration > 1 ? (m_offsetLenght * (_totalDuration - 1)) : 0f)
			+ (_timeAtStart == 0 || (_timeAtStart + _totalDuration == 10) ? m_firstUnitStartOffset : 0f)
			- (_isLeftAngleRectangle && _timeAtStart == 0 ? m_firstUnitStartRectangleShapeOffset : 0f);
		(m_backgroundImg.transform as RectTransform).sizeDelta = newSize;
		Vector2 newPos = (m_backgroundImg.transform as RectTransform).anchoredPosition;
		newPos.x = (m_unitLenght * _timeAtStart)
			+ m_offsetLenght * _timeAtStart
			+ (_timeAtStart > 0 ? m_firstUnitStartOffset : 0f)
			+ (_isLeftAngleRectangle && _timeAtStart == 0 ? m_firstUnitStartRectangleShapeOffset : 0f);
		(m_backgroundImg.transform as RectTransform).anchoredPosition = newPos;

		float activeDuration = _totalDuration - _preparationTime - _cooldownTime;

		//icon pos
		float timeFactor = _preparationTime + ((activeDuration / 2f));
		Vector2 newIconPos = (m_actionIconParent.transform as RectTransform).anchoredPosition;
		newIconPos.x = (activeDuration > 1 || _preparationTime > 0 ? m_iconTimeFactorWidth * timeFactor : m_iconBaseXPosition)
			- (_isLeftAngleRectangle && _timeAtStart == 0 ? m_firstUnitStartRectangleShapeOffset / 2f : 0f);
		(m_actionIconParent as RectTransform).anchoredPosition = newIconPos;

		//icon offset
		Vector2 newIconPos2 = (m_actionIconPivot.transform as RectTransform).anchoredPosition;
		newIconPos2.x = m_iconOffsetBaseXPosition
			- (_timeAtStart != 0 && (_timeAtStart + _totalDuration != 10) ? m_iconFirstORLastElemOffset : 0f);
		(m_actionIconPivot as RectTransform).anchoredPosition = newIconPos2;

		//hachur�
		float greenHatchedWidth = (activeDuration > 1 ? (m_greenHatchedOneTickWidth * ((float)activeDuration / 2f)) : m_baseGreenHatchedWidth);

		Vector2 leftGreenHatchedWidth = (m_mainHachureLeft.transform as RectTransform).sizeDelta;
		leftGreenHatchedWidth.x = greenHatchedWidth
			- (_isLeftAngleRectangle && _preparationTime == 0 && _timeAtStart == 0 ? m_firstUnitStartRectangleShapeOffset / 2f : 0f);
		/*+ (activeDuration == 1 && _preparationTime > 0 ? m_greenHatchedOneActivationAndHasCooldownOrPreparationOffset : 0f);*/
		(m_mainHachureLeft.transform as RectTransform).sizeDelta = leftGreenHatchedWidth;

		if (_preparationTime > 0)
		{
			m_preparationHachure.gameObject.SetActive(true);
			Vector2 leftRedHatchedWidth = (m_preparationHachure.transform as RectTransform).sizeDelta;
			leftRedHatchedWidth.x = m_redHatchedOneTickWidth * _preparationTime
				- (_isLeftAngleRectangle && _timeAtStart == 0 ? m_firstUnitStartRectangleShapeOffset / 2f : 0f)
				/*- (activeDuration == 1 && _preparationTime > 0 ? m_greenHatchedOneActivationAndHasCooldownOrPreparationOffset : 0f)*/;
			(m_preparationHachure.transform as RectTransform).sizeDelta = leftRedHatchedWidth;
		}
		else
			m_preparationHachure.gameObject.SetActive(false);

		m_mainHachureRight.gameObject.SetActive(true);
		Vector2 rightGreenHatchedWidth = (m_mainHachureRight.transform as RectTransform).sizeDelta;
		rightGreenHatchedWidth.x = greenHatchedWidth
			- (_timeAtStart != 0 && (_timeAtStart + _totalDuration != 10) && activeDuration == 1 && _cooldownTime == 0 ? m_firstUnitStartOffset : 0f)
			- (_isLeftAngleRectangle && _cooldownTime == 0 && _timeAtStart == 0 ? m_firstUnitStartRectangleShapeOffset / 2f : 0f);
		//+ (activeDuration == 1 && _cooldownTime > 0 ? m_greenHatchedOneActivationAndHasCooldownOrPreparationOffset : 0f);
		(m_mainHachureRight.transform as RectTransform).sizeDelta = rightGreenHatchedWidth;

		if (_cooldownTime > 0)
		{
			m_cooldownHachure.gameObject.SetActive(true);
			Vector2 rightRedHatchedWidth = (m_cooldownHachure.transform as RectTransform).sizeDelta;
			rightRedHatchedWidth.x = m_redHatchedOneTickWidth * _cooldownTime
				+ (activeDuration == 1 && _cooldownTime > 0 ? m_greenHatchedOneActivationAndHasCooldownOrPreparationOffset : 0f)
				- (_timeAtStart != 0 && (_timeAtStart + _totalDuration != 10) && activeDuration == 1 && _cooldownTime > 0 ? m_firstUnitStartOffset : 0f)
				- (_isLeftAngleRectangle && _timeAtStart == 0 ? m_firstUnitStartRectangleShapeOffset / 2f : 0f);
			(m_cooldownHachure.transform as RectTransform).sizeDelta = rightRedHatchedWidth;
		}
		else
			m_cooldownHachure.gameObject.SetActive(false);


		RefreshSelectionOutlines();
		RefreshMissingTargetWarning();
	}

	public void RefreshMissingTargetWarning ()
	{
		if (m_recordedAction == null)
			return;

		CacheIconBaseColors();

		RefreshMissingTargetOn(m_actionIconImg, m_recordedAction.action, m_missingTargetIconGO, m_actionIconBaseColor);
		RefreshMissingTargetOn(m_modActionIconImg, GetDisplayedFreeAction(), m_missingTargetModIconGO
			, IsLockedFacing() ? m_lockedFacingColor : m_modActionIconBaseColor);
		RefreshTargetBadge();
	}

	private void RefreshTargetBadge ()
	{
		if (m_targetBadgeImg == null)
			return;

		AEntityAction action = m_recordedAction == null ? null : m_recordedAction.action;
		bool isShown = TurnManager.CanDesignateTargetsOf(action);
		m_targetBadgeImg.gameObject.SetActive(isShown);
		if (!isShown)
			return;

		m_targetBadgeImg.sprite = action.HasDesignatedTargets ? m_designatedTargetSprite : m_autoTargetSprite;
		m_targetBadgeImg.color = action.HasDesignatedTargets ? m_designatedTargetColor : m_autoTargetColor;
		m_targetRuleImg.gameObject.SetActive(action.HasDesignatedTargets);
		m_targetRuleImg.sprite = TurnManager.HoldsDesignatedTarget(m_recordedAction.entityState) ? m_strictTargetSprite : m_fallbackTargetSprite;
		m_targetRuleImg.color = m_designatedTargetColor;
	}

	private bool IsLockedFacing ()
	{
		return m_recordedAction != null && GetDisplayedFreeAction() is RotateEntityAction { isFacingOrder: false };
	}

	private string GetTooltipNotes ()
	{
		AEntityAction action = m_recordedAction.action;
		string notes = GetDisplayedFreeAction() switch
		{
			RotateEntityAction rotation => LocalizationManager.Instance.Get(rotation.isFacingOrder ? LocalizationKey.action_desc_facing_order : LocalizationKey.action_desc_facing_locked),
			SpecialAbilityAction ability => string.Format(LocalizationManager.Instance.Get(LocalizationKey.action_desc_special_ability), ability.Data.GetLocalizedName()),
			_ => null
		};

		if (!TurnManager.CanDesignateTargetsOf(action) || !action.HasDesignatedTargets)
			return notes;

		string targetNames = string.Join(", ", action.GetDesignatedTargetNames());
		string designation = string.Format(LocalizationManager.Instance.Get(LocalizationKey.action_desc_designated_target), targetNames);
		return notes == null ? designation : notes + "\n" + designation;
	}

	private AEntityAction GetDisplayedFreeAction ()
	{
		return m_recordedAction.HasFreeAction ? m_recordedAction.freeAction : null;
	}

	private void RefreshMissingTargetOn ( Image _icon, AEntityAction _action, GameObject _warningGO, Color _baseColor )
	{
		bool isMissingTarget = _action != null && _action.IsMissingTarget();

		if (_warningGO != null)
			_warningGO.SetActive(isMissingTarget);

		_icon.color = isMissingTarget ? GameAssets.current.ui.missingTargetColor : _baseColor;

		if (_action == null)
			return;

		Sprite warningIcon = GameAssets.current.ui.missingTargetIcon;
		_icon.sprite = isMissingTarget && warningIcon != null ? warningIcon : _action.Data.icon;
	}

	private void CacheIconBaseColors ()
	{
		if (m_didCacheIconColors)
			return;

		m_actionIconBaseColor = m_actionIconImg.color;
		m_modActionIconBaseColor = m_modActionIconImg.color;
		m_didCacheIconColors = true;
	}

	private void RefreshSelectionOutlines ()
	{
		//m_actionBackgroundSelectionOutlineGO.SetActive(m_isSelected);
		m_actionIconSelectionOutlineGO.SetActive(m_selectedDisplay == this && !TurnManager.Instance.hasModActionSelected);
		m_modActionIconSelectionOutlineGO.SetActive(m_selectedDisplay == this && TurnManager.Instance.hasModActionSelected);
	}

	public void Show ( bool _isInstant )
	{
		gameObject.SetActive(true);
	}

	public void Hide ( bool _isInstant )
	{
		gameObject.SetActive(false);
	}
}
