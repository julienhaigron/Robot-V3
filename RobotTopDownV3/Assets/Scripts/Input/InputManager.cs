using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using System;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using TMPro;

public class InputManager : MonoBehaviour
{
	public static Action<Tile> onTileleftClick;
	public static Action<Tile> onTileLeftRelease;
	public static Action<Tile> onTileRightClick;
	public static Action onEmptyRightClick;
	public static Action<Tile> onTileHovered;

	public static Action<string, TMP_Text> onTMPLinkHovered;
	public static Action onTMPLinkUnhovered;

	private Vector3 m_mousePosition;

	[SerializeField] private float m_rightClickDragThreshold = 8f;
	private Vector2 m_rightClickStartScreenPosition;
	private bool m_didRightClickStart;

	private bool m_isLogConsoleOpen = false;
	private Tile m_lastHoveredTile;

	private int m_lastHoveredTMPLink = -1;
	private TMP_Text m_lastTMPText;

	public static bool IsLeftHeld { get; private set; }

	public static bool IsPointerOverBlockingUI ()
	{
		if (EventSystem.current == null)
			return false;

		PointerEventData data = new PointerEventData(EventSystem.current);
		data.position = Mouse.current.position.ReadValue();

		List<RaycastResult> results = new List<RaycastResult>();
		EventSystem.current.RaycastAll(data, results);

		foreach (var r in results)
		{
			var graphic = r.gameObject.GetComponent<Graphic>();
			if (graphic != null && graphic.raycastTarget)
				return true;
		}

		return false;
	}


	public void OnInteract ( InputAction.CallbackContext context )
	{
		if (string.Equals(context.control.name, "leftButton") && context.canceled)
		{
			if (!IsLeftHeld)
				return;

			IsLeftHeld = false;
			onTileLeftRelease?.Invoke(IsPointerOverBlockingUI() ? null : GetTileUnderPointer());
			return;
		}

		if (string.Equals(context.control.name, "rightButton"))
		{
			if (context.started)
			{
				m_rightClickStartScreenPosition = Input.mousePosition;
				m_didRightClickStart = true;
				return;
			}

			if (!context.canceled || !m_didRightClickStart)
				return;

			m_didRightClickStart = false;

			if ((((Vector2)Input.mousePosition) - m_rightClickStartScreenPosition).sqrMagnitude > m_rightClickDragThreshold * m_rightClickDragThreshold)
				return;
		}
		else if (context.started == false)
			return;

		if (HubManager.Instance != null)
		{
			if(UIManager.Instance.currentPanel is HangarPanel && UIManager.Instance.activePopup == null)
			{
				Ray ray = CameraManager.Instance.Camera.ScreenPointToRay(Input.mousePosition);

				if (Physics.Raycast(ray, out RaycastHit hitInfo, GameConfig.current.input.interactionRayCastLength, GameConfig.current.input.entityLayer))
				{

					if (hitInfo.transform.parent.parent.TryGetComponent(out Entity entity))
					{
						if (string.Equals(context.control.name, "leftButton"))
							HubManager.Instance.SelectEntity(entity);
					}
				}
			}
		}
		else
		{
			if (IsPointerOverBlockingUI())
				return;

			Tile clickedTile = GetTileUnderPointer();
			if (clickedTile != null)
			{
				if (string.Equals(context.control.name, "leftButton"))
				{
					IsLeftHeld = true;
					onTileleftClick?.Invoke(clickedTile);
				}
				else if (string.Equals(context.control.name, "rightButton"))
					onTileRightClick?.Invoke(clickedTile);
			}
			else if (string.Equals(context.control.name, "rightButton"))
				onEmptyRightClick?.Invoke();
		}
	}

	private static Tile GetTileUnderPointer ()
	{
		Ray ray = CameraManager.Instance.Camera.ScreenPointToRay(Input.mousePosition);
		return Physics.Raycast(ray, out RaycastHit hitInfo, GameConfig.current.input.interactionRayCastLength, GameConfig.current.input.interactionRayCastLayer)
			&& hitInfo.transform.parent.TryGetComponent(out Tile tile) ? tile : null;
	}

	private void Update ()
	{
		if (Keyboard.current != null && Keyboard.current.backquoteKey.wasPressedThisFrame)
		{
			if (m_isLogConsoleOpen)
				UIManager.Instance.ClosePopup<LogConsolePopup>();
			else
				UIManager.Instance.OpenPopup<LogConsolePopup>();

			m_isLogConsoleOpen = !m_isLogConsoleOpen;
		}


		if (Input.mousePosition == m_mousePosition)
			return;

		m_mousePosition = Input.mousePosition;

		HandleTMPHover();

		HandleTileHover();
	}

	private void HandleTMPHover ()
	{
		if (EventSystem.current == null)
			return;

		PointerEventData pointerData = new PointerEventData(EventSystem.current)
		{
			position = Mouse.current.position.ReadValue()
		};

		List<RaycastResult> results = new List<RaycastResult>();
		EventSystem.current.RaycastAll(pointerData, results);

		foreach (RaycastResult result in results)
		{
			if (result.gameObject.TryGetComponent(out TMP_Text tmpText))
			{
				Camera uiCamera = null;

				Canvas canvas = tmpText.GetComponentInParent<Canvas>();
				if (canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay)
					uiCamera = canvas.worldCamera;

				int linkIndex = TMP_TextUtilities.FindIntersectingLink(
					tmpText,
					pointerData.position,
					uiCamera
				);

				if (linkIndex != -1)
				{
					if (linkIndex != m_lastHoveredTMPLink || tmpText != m_lastTMPText)
					{
						m_lastHoveredTMPLink = linkIndex;
						m_lastTMPText = tmpText;

						TMP_LinkInfo linkInfo =
							tmpText.textInfo.linkInfo[linkIndex];

						onTMPLinkHovered?.Invoke(linkInfo.GetLinkID(), tmpText);
					}

					return;
				}
			}
		}

		// Exit hover
		if (m_lastHoveredTMPLink != -1)
		{
			m_lastHoveredTMPLink = -1;
			m_lastTMPText = null;

			onTMPLinkUnhovered?.Invoke();
		}
	}

	private void HandleTileHover ()
	{
		Tile hoveredTile = MatchIntro.IsPlaying ? null : GetTileUnderPointer();
		if (hoveredTile == m_lastHoveredTile)
			return;

		m_lastHoveredTile = hoveredTile;
		onTileHovered?.Invoke(hoveredTile);
	}
}
