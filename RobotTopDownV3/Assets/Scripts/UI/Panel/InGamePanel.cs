using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using System.Linq;
using TMPro;
using UnityEngine.UI;
using DG.Tweening;
using System;
using Sirenix.OdinInspector;
using UnityEngine.InputSystem;

public sealed class InGamePanel : AUIPanel
{
	[Title("Actions")]
	[SerializeField] private EntityActionQueue m_actionQueue;

	[SerializeField] private SquadUnitDisplayList m_squadUnitDisplayList;
	[SerializeField] private UIEntityActionList m_entityActionList;
	public UIEntityActionList EntityActionList => m_entityActionList;

	[SerializeField] private BaseButton m_endPhaseButton;
	private InputAction m_endTurnAction;
	[SerializeField] private BaseButton m_followUnitsButton;
	[SerializeField] private BaseButton m_optionsButton;
	[SerializeField] private BaseButton m_visionLayersButton;
	[SerializeField] private Image m_visionLayersIcon;
	[SerializeField] private ToolTipTrigger m_visionLayersTooltip;
	[SerializeField] private BaseButton m_compendiumButton;
	[SerializeField] private ToolTipTrigger m_compendiumTooltip;
	[SerializeField] private Color m_visionLayersOnColor = new(0.35f, 0.85f, 1f, 1f);
	[SerializeField] private Color m_visionLayersOffColor = new(1f, 1f, 1f, 0.45f);
	[SerializeField] private TextMeshProUGUI m_phaseTitleTmp;
	[SerializeField] private GameObject m_objectiveDisplay;
	[SerializeField] private TextMeshProUGUI m_objectiveTmp;
	private bool m_isInInputPhase = true;

	[Title("Console")]
	[SerializeField] private InGameLogConsole m_logConsole;
	public InGameLogConsole LogConsole => m_logConsole;

	[Title("Sounds")]
	[SerializeField] private SfxId m_onActionAddedSfxID = SfxId.None;

	[Title("Animations")]
	[SerializeField] private SerializableDictionary<RectTransform, AnchoredPositions> m_sectionPlacementsDictionary;
	[SerializeField] private float m_animationDuration = .5f;

	private int m_lastActionAddedSfxFrame = -1;

	[Serializable]
	public class AnchoredPositions
	{
		public Vector2[] positions;
	}

	#region MonoBehaviour & Init

	private void Awake ()
	{
		TurnManager.onStartInputPhase += OnStartInputPhase;
		TurnManager.onEndInputPhase += OnEndInputPhase;
		LocalizationManager.onLanguageChanged += RefreshPhaseLabel;
		LocalizationManager.onLanguageChanged += RefreshObjectiveDisplay;
		LocalizationManager.onLanguageChanged += RefreshVisionLayersTooltip;
		LocalizationManager.onLanguageChanged += RefreshCompendiumTooltip;
		GameManager.onPlayersPointsChanged += RefreshObjectiveDisplay;
		SabotagePoints.onAnyChanged += RefreshObjectiveDisplay;
		Item.onAnyItemPlaced += OnAnyItemPlaced;
		GameManager.onMatchUnitRespawned += OnMatchUnitRespawned;
		TurnManager.onActionAdded += OnActionAdded;
		PlayerController.onEntitySelected += OnEntitySelected;
		PlayerController.onEntityHovered += OnEntityHovered;
		CameraManager.onFollowUnitsChanged += OnFollowUnitsChanged;
		m_endPhaseButton.onClick += OnClickEndPhaseBtn;
		m_followUnitsButton.onClick += OnClickFollowUnitsBtn;
		m_optionsButton.onClick += OnClickOptionsBtn;
		m_visionLayersButton.onClick += OnClickVisionLayersBtn;
		m_compendiumButton.onClick += OnClickCompendiumBtn;
		RefreshCompendiumTooltip();
	}

	private void OnActionAdded ( TurnManager.RecordedAction _recordedAction )
	{
		if (m_onActionAddedSfxID == SfxId.None || TurnManager.Instance.currentPhase != TurnManager.TurnPhase.Recording
			|| m_lastActionAddedSfxFrame == Time.frameCount)
			return;

		Entity performingEntity = GameManager.Instance.GetEntityFromID(_recordedAction.performingEntityID);
		if (performingEntity == null || !performingEntity.IsAlliedTo(GameManager.Instance.PlayerID))
			return;

		m_lastActionAddedSfxFrame = Time.frameCount;
		SoundManager.Instance.Play(m_onActionAddedSfxID);
	}

	private void RefreshPhaseLabel ()
	{
		m_phaseTitleTmp.text = LocalizationManager.Instance.Get(m_isInInputPhase ? LocalizationKey.ingame_input_phase : LocalizationKey.ingame_play_phase);
	}

	private void OnAnyItemPlaced ( Item _item )
	{
		RefreshObjectiveDisplay();
	}

	private void OnMatchUnitRespawned ()
	{
		m_squadUnitDisplayList.Init();
	}

	private void RefreshObjectiveDisplay ()
	{
		string objectiveText = GetObjectiveText();
		m_objectiveDisplay.SetActive(objectiveText != null);
		if (objectiveText != null)
			m_objectiveTmp.text = objectiveText;
	}

	private string GetObjectiveText ()
	{
		string score = GetScoreText();
		string stalemate = GetStalemateText();
		return score == null ? stalemate : stalemate == null ? score : score + "\n" + stalemate;
	}

	private static string GetStalemateText ()
	{
		TurnManager turnManager = TurnManager.Instance;
		if (turnManager == null || !turnManager.IsStalemateRuleOn || turnManager.QuietRounds == 0)
			return null;

		int limit = GameConfig.current.game.stalemateRounds;
		LocalizationKey key = turnManager.QuietRounds >= limit - 1 ? LocalizationKey.ingame_stalemate_warning : LocalizationKey.ingame_stalemate_count;
		return string.Format(LocalizationManager.Instance.Get(key), turnManager.QuietRounds, limit);
	}

	private string GetScoreText ()
	{
		GameManager gameManager = GameManager.Instance;
		MissionData mission = gameManager != null ? gameManager.CurrentMission : null;
		if (mission == null)
			return null;

		int playerID = gameManager.PlayerID;
		int enemyID = 1 - playerID;
		LocalizationManager localization = LocalizationManager.Instance;

		switch (mission.type)
		{
			case MissionData.MissionType.DefenseDeZone:
				return string.Format(localization.Get(LocalizationKey.ingame_zone_score)
					, gameManager.GetPlayerPoints(playerID), gameManager.GetPlayerPoints(enemyID), GameConfig.current.game.zonePointsToWin);
			case MissionData.MissionType.ControleDePoint:
				return string.Format(localization.Get(LocalizationKey.ingame_control_points_score)
					, gameManager.GetPlayerPoints(playerID), gameManager.GetPlayerPoints(enemyID), GridManager.Instance != null ? GridManager.Instance.ControlPoints.Count : 0);
			case MissionData.MissionType.Construction:
				return string.Format(localization.Get(LocalizationKey.ingame_construction_score), CableItemData.GetPlacedCableTiles(playerID).Count);
			case MissionData.MissionType.Sabotage:
				return string.Format(localization.Get(LocalizationKey.ingame_sabotage_score)
					, gameManager.GetSabotagePointCount(playerID, true), gameManager.GetSabotagePointCount(playerID, false)
					, gameManager.GetSabotagePointCount(enemyID, true), gameManager.GetSabotagePointCount(enemyID, false));
			default:
				return mission.roundLimit > 0 ? string.Format(localization.Get(LocalizationKey.ingame_round_limit)
					, Mathf.Clamp(TurnManager.Instance.RoundCount, 1, mission.roundLimit), mission.roundLimit) : null;
		}
	}

	private void OnDestroy ()
	{
		TurnManager.onStartInputPhase -= OnStartInputPhase;
		TurnManager.onEndInputPhase -= OnEndInputPhase;
		LocalizationManager.onLanguageChanged -= RefreshPhaseLabel;
		LocalizationManager.onLanguageChanged -= RefreshObjectiveDisplay;
		LocalizationManager.onLanguageChanged -= RefreshVisionLayersTooltip;
		LocalizationManager.onLanguageChanged -= RefreshCompendiumTooltip;
		GameManager.onPlayersPointsChanged -= RefreshObjectiveDisplay;
		SabotagePoints.onAnyChanged -= RefreshObjectiveDisplay;
		Item.onAnyItemPlaced -= OnAnyItemPlaced;
		GameManager.onMatchUnitRespawned -= OnMatchUnitRespawned;
		TurnManager.onActionAdded -= OnActionAdded;
		PlayerController.onEntitySelected -= OnEntitySelected;
		PlayerController.onEntityHovered -= OnEntityHovered;
		CameraManager.onFollowUnitsChanged -= OnFollowUnitsChanged;
		m_endPhaseButton.onClick -= OnClickEndPhaseBtn;
		m_followUnitsButton.onClick -= OnClickFollowUnitsBtn;
		m_optionsButton.onClick -= OnClickOptionsBtn;
		m_visionLayersButton.onClick -= OnClickVisionLayersBtn;
		m_compendiumButton.onClick -= OnClickCompendiumBtn;
	}

	public void Init ()
	{
		m_squadUnitDisplayList.Init();
		RefreshObjectiveDisplay();
		RefreshVisual(false, true);
		RefreshFollowUnitsButton(true);
		RefreshVisionLayersButton();
		RefreshVisionLayersTooltip();
		m_logConsole.Init();
		m_entityActionList.Init();
		m_actionQueue.Init();
	}

	public void RefreshVisual(bool _isEntitySelected, bool _isInstant )
	{
		RefreshVisual(_isEntitySelected, _isEntitySelected, _isInstant);
	}

	private void RefreshVisual ( bool _isEntitySelected, bool _isEntityInfoDisplayed, bool _isInstant )
	{
		RectTransform actionQueueTfm = m_actionQueue.transform as RectTransform;

		foreach (RectTransform tfm in m_sectionPlacementsDictionary.Keys)
		{
			bool isSectionShown = tfm == actionQueueTfm ? _isEntitySelected : _isEntityInfoDisplayed;

			if (_isInstant)
				tfm.anchoredPosition = m_sectionPlacementsDictionary[tfm].positions[isSectionShown ? 0 : 1];
			else
				tfm.DOAnchorPos(m_sectionPlacementsDictionary[tfm].positions[isSectionShown ? 0 : 1], m_animationDuration).SetEase(Ease.OutExpo);
		}

		if (m_isInInputPhase)
			m_logConsole.SetConsoleVisibility(!_isEntitySelected);
	}

	#endregion

	#region animation

	protected override void OnHideStarted ()
	{
		if (m_logConsole.CurrentToggleConsoleBtnTween.IsActive())
			m_logConsole.CurrentToggleConsoleBtnTween.Kill();
		base.OnHideStarted();
	}

	#endregion

	#region Callbacks

	private void OnEntitySelected ( int? _entityID )
	{
		RefreshVisual(_entityID.HasValue, _entityID.HasValue || HasHoveredEntity(), false);
	}

	private void OnEntityHovered ( int? _entityID )
	{
		RefreshVisual(HasSelectedEntity(), _entityID.HasValue || HasSelectedEntity(), false);
	}

	private bool HasHoveredEntity ()
	{
		return PlayerController.Instance != null && PlayerController.Instance.HoveredEntity != null;
	}

	private bool HasSelectedEntity ()
	{
		return PlayerController.Instance != null && PlayerController.Instance.SelectedEntity != null;
	}

	private void OnStartInputPhase ()
	{
		m_isInInputPhase = true;
		RefreshPhaseLabel();
		RefreshObjectiveDisplay();
		m_logConsole.SetConsoleVisibility(!HasSelectedEntity());

		m_squadUnitDisplayList.Show(m_animationDuration);
		m_endPhaseButton.SetVisible(true, false);
	}

	private void OnEndInputPhase ()
	{
		m_isInInputPhase = false;
		RefreshPhaseLabel();
		m_logConsole.SetConsoleVisibility(false);

		m_squadUnitDisplayList.Hide(m_animationDuration);
		m_endPhaseButton.SetVisible(false, false);
	}

	private void OnFollowUnitsChanged ()
	{
		RefreshFollowUnitsButton(false);
	}

	private void RefreshFollowUnitsButton ( bool _isInstant )
	{
		CameraManager cameraManager = CameraManager.Instance;
		m_followUnitsButton.SetVisible(cameraManager != null && cameraManager.CanFollowUnits && !cameraManager.IsFollowingUnits, _isInstant);
	}

	private void OnClickFollowUnitsBtn ()
	{
		CameraManager.Instance.FollowUnits();
	}

	private void OnClickOptionsBtn ()
	{
		UIManager.Instance.OpenPopup<OptionPopup>();
	}

	private void OnClickCompendiumBtn ()
	{
		UIManager.Instance.OpenPopup<CompendiumPopup>();
	}

	private void RefreshCompendiumTooltip ()
	{
		m_compendiumTooltip.Init(LocalizationManager.Instance.Get(LocalizationKey.compendium_title), LocalizationManager.Instance.Get(LocalizationKey.compendium_button_hint));
	}

	private void OnClickVisionLayersBtn ()
	{
		FogOfWarRenderer.Instance.SetVisionLayersShown(!FogOfWarRenderer.Instance.AreVisionLayersShown);
		RefreshVisionLayersButton();
	}

	private void RefreshVisionLayersButton ()
	{
		m_visionLayersIcon.color = FogOfWarRenderer.Instance.AreVisionLayersShown ? m_visionLayersOnColor : m_visionLayersOffColor;
	}

	private void RefreshVisionLayersTooltip ()
	{
		m_visionLayersTooltip.Init(LocalizationManager.Instance.Get(LocalizationKey.ingame_vision_layers)
			, LocalizationManager.Instance.Get(LocalizationKey.ingame_vision_layers_tip), m_visionLayersIcon.sprite, m_visionLayersOnColor);
	}

	private void Update ()
	{
		m_endTurnAction ??= PlayerController.Instance == null ? null : PlayerController.Instance.InputActions.FindAction("EndTurn");
		if (m_endTurnAction != null && m_endTurnAction.WasPressedThisFrame() && PlayerController.Instance.CanUseOrderShortcuts)
			m_endPhaseButton.TryPress();
	}

	private void OnClickEndPhaseBtn ()
	{
		if (TurnManager.Instance.currentPhase != TurnManager.TurnPhase.Recording)
			return;

		if (EndTurnRecapPopup.TryBuildRecap(out string recap, out Entity missingTargetUnit))
		{
			if (UIManager.Instance.OpenPopup<EndTurnRecapPopup>() is EndTurnRecapPopup recapPopup)
				recapPopup.Init(recap, missingTargetUnit == null ? EndInputPhase : null, () => SelectUnit(missingTargetUnit));
			return;
		}

		EndInputPhase();
	}

	private static void SelectUnit ( Entity _unit )
	{
		if (_unit != null && PlayerController.Instance.SelectedEntity != _unit)
			PlayerController.Instance.SelectEntity(_unit);
	}

	private void EndInputPhase ()
	{
		if (TurnManager.Instance.currentPhase != TurnManager.TurnPhase.Recording)
			return;

		foreach (Entity entity in GameManager.Instance.PlayersEntityAnchor[GameManager.Instance.PlayerID].Entities)
		{
			if (entity.Equipment.IsDead)
				continue;
			int remainingToken = TurnManager.Instance.RemainingActionToken[entity.ID];
			for (int i = 0; i < remainingToken; i++)
			{
				TurnManager.Instance.AddAction(entity.ID, EntityActionEnumID.Wait, entity.DefaultState, null);
			}
		}

		TurnManager.Instance.ClosePlayerInput();
		TurnManager.onEndInputPhase?.Invoke();
		OnEntitySelected(null);

		if (!GameManager.Instance.IsOnline)
			TurnManager.Instance.EndInputPhase();
		else
		{
			List<TurnManager.RecordedEntityActionsContainer> actionsToSend = new();

			foreach (var kvp in TurnManager.Instance.RecordedActions)
			{
				actionsToSend.Add(new TurnManager.RecordedEntityActionsContainer
				{
					entityId = kvp.Key,
					actions = kvp.Value.ToArray()
				});
			}

			OnlinePlayerInstance.Self.EndInputPhaseServerRPC(actionsToSend.ToArray());
		}
	}

	#endregion
}
