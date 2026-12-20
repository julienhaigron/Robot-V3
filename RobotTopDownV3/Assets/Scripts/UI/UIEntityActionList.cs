using System.Collections.Generic;
using UnityEngine;
using System.Linq;
using Sirenix.OdinInspector;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

public class UIEntityActionList : MonoBehaviour
{
	private static readonly EntityActionData.MainActionType[] s_groupOrder = { EntityActionData.MainActionType.Movement, EntityActionData.MainActionType.Attack, EntityActionData.MainActionType.Special };

	[SerializeField] private RectTransform m_actionButtonsParent;
	[SerializeField] private RectTransform m_modActionButtonsParent;

	[SerializeField] private ActionButton[] m_actionButtons;
	[SerializeField] private ModActionButton[] m_modActionButtons;

	[Title("Parameters")]
	[SerializeField] private float m_actionListBaseWidth = 115.6f;
	[SerializeField] private float m_actionListElementWidth = 71.6f;
	[SerializeField] private float m_groupGap = 18f;
	[SerializeField] private float m_modActionListBaseWidth = 92.24f;
	[SerializeField] private float m_modActionListElementWidth = 31.93f;

	private sealed class ActionGroup
	{
		public EntityActionData.MainActionType? type;
		public List<EntityActionEnumID> actions;
		public int firstSlot;
		public bool IsRanked => type.HasValue && actions.Count > 1;
		public int LastSlot => firstSlot + actions.Count - 1;
	}

	private readonly List<ActionGroup> m_groups = new();
	private float[] m_slotX;
	private float m_firstSlotX;
	private Entity m_entity;
	private ActionButton m_draggedButton;
	private ActionGroup m_draggedGroup;
	private int m_dragFrom;
	private int m_dragTo;

	private InputAction m_orderSlotAction;
	private InputAction m_turnUnitAction;

	private void Awake ()
	{
		m_firstSlotX = ((RectTransform)m_actionButtons[0].transform).anchoredPosition.x;
		m_slotX = new float[m_actionButtons.Length];
		PlayerController.onEntitySelected += OnEntitySelected;
		TurnManager.onEndInputPhase += HideButtons;
	}

	private void OnDestroy ()
	{
		PlayerController.onEntitySelected -= OnEntitySelected;
		TurnManager.onEndInputPhase -= HideButtons;
	}

	public void Init ()
	{
		OnEntitySelected(null);
	}

	private void OnEntitySelected ( int? _entityID )
	{
		m_draggedButton = null;
		m_draggedGroup = null;
		if (_entityID == null)
		{
			gameObject.SetActive(false);
			return;
		}

		gameObject.SetActive(true);
		m_entity = PlayerController.Instance.SelectedEntity;
		RefreshActionButtons();

		List<EntityActionEnumID> modActions = m_entity.KnownedModActions;
		Vector2 modSize = m_modActionButtonsParent.sizeDelta;
		modSize.x = m_modActionListBaseWidth + ((modActions.Count - 1) * m_modActionListElementWidth);
		m_modActionButtonsParent.sizeDelta = modSize;
		m_modActionButtonsParent.gameObject.SetActive(modActions.Count > 0);

		for (int i = 0; i < m_modActionButtons.Length; i++)
		{
			if (modActions.Count > i)
			{
				m_modActionButtons[i].Init(modActions[i], m_entity.ComponentLinkedToAction[modActions[i]][0]);
				m_modActionButtons[i].SetVisible(_isVisible: true, _isInstant: true);
			}
			else
				m_modActionButtons[i].SetVisible(_isVisible: false, _isInstant: true);
		}
	}

	private void RefreshActionButtons ()
	{
		BuildGroups();
		int slot = 0;
		for (int g = 0; g < m_groups.Count; g++)
		{
			ActionGroup group = m_groups[g];
			group.firstSlot = slot;
			for (int i = 0; i < group.actions.Count; i++, slot++)
			{
				if (slot >= m_actionButtons.Length)
				{
					Debug.LogError(m_entity.Data.name + " knows more actions than the " + m_actionButtons.Length + " buttons of the action bar");
					break;
				}

				ActionButton button = m_actionButtons[slot];
				EntityActionEnumID action = group.actions[i];
				m_slotX[slot] = m_firstSlotX + slot * m_actionListElementWidth + g * m_groupGap;
				PlaceAt(button, m_slotX[slot]);
				button.Init(action, m_entity.ComponentLinkedToAction[action][0]);
				button.SetKeyHint(GetSlotKey(slot));
				button.SetGroupLayout(i == 0 && g > 0 && group.type.HasValue ? GameAssets.current.ui.mainActionTypeIcons[group.type.Value] : null
					, group.IsRanked && i == 0, group.IsRanked ? i + 1 : 0);
				button.SetVisible(_isVisible: true, _isInstant: true);
			}
		}

		for (int i = slot; i < m_actionButtons.Length; i++)
			m_actionButtons[i].SetVisible(_isVisible: false, _isInstant: true);

		Vector2 size = m_actionButtonsParent.sizeDelta;
		size.x = m_actionListBaseWidth + (slot - 1) * m_actionListElementWidth + (m_groups.Count - 1) * m_groupGap;
		m_actionButtonsParent.sizeDelta = size;
	}

	private void BuildGroups ()
	{
		m_groups.Clear();
		List<EntityActionEnumID> groupedActions = new();
		foreach (EntityActionData.MainActionType type in s_groupOrder)
		{
			if (!m_entity.AI.ActionPriorityQueues.TryGetValue(type, out EntityAIPlugin.ActionReplacements queue))
				continue;

			List<EntityActionEnumID> actions = queue.priorityQueue.Where(m_entity.KnownedActions.Contains).ToList();
			if (actions.Count == 0)
				continue;

			m_groups.Add(new ActionGroup { type = type, actions = actions });
			groupedActions.AddRange(actions);
		}

		List<EntityActionEnumID> otherActions = m_entity.KnownedActions.Where(_action => !groupedActions.Contains(_action)).ToList();
		if (otherActions.Count > 0)
			m_groups.Add(new ActionGroup { actions = otherActions });
	}

	public void BeginReorder ( ActionButton _button )
	{
		int slot = System.Array.IndexOf(m_actionButtons, _button);
		ActionGroup group = slot < 0 ? null : m_groups.FirstOrDefault(_group => slot >= _group.firstSlot && slot <= _group.LastSlot);
		if (group == null || !group.IsRanked)
			return;

		m_draggedButton = _button;
		m_draggedGroup = group;
		m_dragFrom = slot;
		m_dragTo = slot;
		_button.transform.SetAsLastSibling();
		ToolTipManager.Instance.Hide();
	}

	public void Reorder ( ActionButton _button, PointerEventData _eventData )
	{
		if (_button != m_draggedButton
			|| !RectTransformUtility.ScreenPointToLocalPointInRectangle(m_actionButtonsParent, _eventData.position, _eventData.pressEventCamera, out Vector2 local))
			return;

		int first = m_draggedGroup.firstSlot;
		int last = m_draggedGroup.LastSlot;
		float x = Mathf.Clamp(local.x + m_actionButtonsParent.rect.width * m_actionButtonsParent.pivot.x, m_slotX[first], m_slotX[last]);
		PlaceAt(_button, x);

		int target = first;
		for (int slot = first + 1; slot <= last; slot++)
		{
			if (Mathf.Abs(m_slotX[slot] - x) < Mathf.Abs(m_slotX[target] - x))
				target = slot;
		}

		if (target == m_dragTo)
			return;

		m_dragTo = target;
		for (int slot = first; slot <= last; slot++)
		{
			if (slot == m_dragFrom)
				continue;

			int shift = m_dragFrom < m_dragTo && slot > m_dragFrom && slot <= m_dragTo ? -1
				: m_dragFrom > m_dragTo && slot >= m_dragTo && slot < m_dragFrom ? 1 : 0;
			PlaceAt(m_actionButtons[slot], m_slotX[slot + shift]);
		}
	}

	public void EndReorder ( ActionButton _button )
	{
		if (_button != m_draggedButton)
			return;

		ActionGroup group = m_draggedGroup;
		int from = m_dragFrom - group.firstSlot;
		int to = m_dragTo - group.firstSlot;
		m_draggedButton = null;
		m_draggedGroup = null;

		if (from != to)
		{
			List<EntityActionEnumID> order = new(group.actions);
			EntityActionEnumID moved = order[from];
			order.RemoveAt(from);
			order.Insert(to, moved);
			order.AddRange(m_entity.AI.ActionPriorityQueues[group.type.Value].priorityQueue.Where(_action => !order.Contains(_action)));
			m_entity.AI.SetActionPriorityQueue(group.type.Value, order);
		}

		RefreshActionButtons();
	}

	private static void PlaceAt ( ActionButton _button, float _x )
	{
		RectTransform rect = (RectTransform)_button.transform;
		rect.anchoredPosition = new Vector2(_x, rect.anchoredPosition.y);
	}

	private void Update ()
	{
		PlayerController player = PlayerController.Instance;
		if (player == null || !player.CanUseOrderShortcuts)
			return;

		m_orderSlotAction ??= player.InputActions.FindAction("OrderSlot");
		m_turnUnitAction ??= player.InputActions.FindAction("TurnUnit");
		if (m_orderSlotAction.WasPressedThisFrame() && m_orderSlotAction.activeControl != null)
		{
			int slot = m_orderSlotAction.GetBindingIndexForControl(m_orderSlotAction.activeControl);
			if (slot >= 0 && slot < m_actionButtons.Length)
				m_actionButtons[slot].TryPress();
		}

		if (m_turnUnitAction.WasPressedThisFrame())
			m_modActionButtons.FirstOrDefault(_button => _button.IsVisible && GameAssets.current.game.entityActionsData[_button.ActionEnumID].IsRotation)?.TryPress();
	}

	private static string GetSlotKey ( int _slot )
	{
		InputAction slotAction = PlayerController.Instance == null ? null : PlayerController.Instance.InputActions.FindAction("OrderSlot");
		return slotAction == null || _slot >= slotAction.bindings.Count ? null
			: InputControlPath.ToHumanReadableString(slotAction.bindings[_slot].effectivePath, InputControlPath.HumanReadableStringOptions.OmitDevice);
	}

	public void HideButtons ()
	{
		OnEntitySelected(null);
	}

	public string[] GetHighlightZoneIDsOfType ( params EntityActionData.ActionType[] _types )
	{
		return m_actionButtons.Where(button => button.gameObject.activeInHierarchy
			&& GameAssets.current.game.entityActionsData.TryGetValue(button.ActionEnumID, out EntityActionData data)
			&& data.codeType != EntityActionData.ActionCodeType.Wait && System.Array.IndexOf(_types, data.type) >= 0)
			.Select(button => button.HighlightZoneID).ToArray();
	}
}
