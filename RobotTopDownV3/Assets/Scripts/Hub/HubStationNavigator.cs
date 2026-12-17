using System;
using System.Collections.Generic;
using System.Linq;
using Sirenix.OdinInspector;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

public class HubStationNavigator : MonoBehaviour
{
	[Serializable]
	private struct BuildingColor
	{
		public HubManager.Building building;
		public Color color;
	}

	public static Action<HubManager.Building?> onHoveredBuildingChanged;

	private static readonly int s_highlightColorId = Shader.PropertyToID("_HubHighlightColor");

	[SerializeField] private HubManager m_hub;

	[Title("Rail")]
	[Tooltip("Where the rail ends inside the station: the axial position from the moon centre, toward the entrance.")]
	[SerializeField] private float m_railEndAxial = -.2f;
	[SerializeField] private float m_wheelStep = .15f;
	[SerializeField] private float m_railSmoothTime = .3f;

	[Title("Look")]
	[SerializeField] private float m_degreesPerPixel = .12f;
	[SerializeField] private Vector2 m_yawLimits = new(-180f, 180f);
	[SerializeField] private Vector2 m_pitchLimits = new(-60f, 60f);
	[SerializeField] private float m_lookSmoothTime = .1f;
	[SerializeField] private float m_dragThreshold = 6f;

	[Title("Buildings")]
	[SerializeField] private float m_pickDistance = 12f;
	[SerializeField] private Material m_highlightMaterial;
	[SerializeField] private Color m_defaultColor = new(.56f, .89f, 1f);
	[SerializeField] private Color m_lockedColor = new(.42f, .45f, .5f);
	[SerializeField] private BuildingColor[] m_buildingColors =
	{
		new() { building = HubManager.Building.PsyShop, color = new Color(.95f, .35f, .41f) },
		new() { building = HubManager.Building.CommandoShop, color = new Color(.21f, .63f, .94f) },
		new() { building = HubManager.Building.PaladinShop, color = new Color(1f, .78f, .16f) },
	};
	[SerializeField] private float m_highlightIntensity = 1.3f;
	[SerializeField, Range(0f, 1f)] private float m_highlightPulse = .25f;
	[SerializeField] private float m_highlightFadeIn = .15f;

	private Vector3[] m_railPoints;
	private Quaternion[] m_railRotations;
	private float[] m_railDistances;
	private float m_rail, m_railTarget, m_railVelocity;
	private Vector2 m_look, m_lookTarget, m_lookVelocity;
	private float m_appliedRail;
	private Vector2 m_appliedLook;
	private bool m_isPressed, m_isDragging;
	private Vector2 m_pressPosition, m_lastPointerPosition;
	private HubManager.Building? m_hovered;
	private float m_hoverTime;
	private int m_pickMask;
	private CommandBuffer m_highlight;
	private Camera m_highlightCamera;
	private readonly Dictionary<HubManager.Building, Renderer[]> m_buildingRenderers = new();

	private void Start ()
	{
		foreach (Renderer renderer in m_hub.GetStationRenderers())
			m_pickMask |= 1 << renderer.gameObject.layer;
	}

	private void OnEnable ()
	{
		m_highlight ??= new CommandBuffer { name = "Hub building highlight" };
		m_highlightCamera = CameraManager.Instance != null ? CameraManager.Instance.Camera : null;
		if (m_highlightCamera != null)
			m_highlightCamera.AddCommandBuffer(CameraEvent.AfterForwardAlpha, m_highlight);
	}

	private void OnDisable ()
	{
		SetHovered(null);
		if (m_highlightCamera != null)
			m_highlightCamera.RemoveCommandBuffer(CameraEvent.AfterForwardAlpha, m_highlight);
	}

	private void OnDestroy ()
	{
		m_highlight?.Release();
	}

	private void Update ()
	{
		if (!IsActive() || Mouse.current == null)
		{
			SetHovered(null);
			Settle();
			return;
		}

		Mouse mouse = Mouse.current;
		Vector2 pointer = mouse.position.ReadValue();
		bool isOverUI = InputManager.IsPointerOverBlockingUI();

		float scroll = mouse.scroll.ReadValue().y;
		if (!isOverUI && Mathf.Abs(scroll) > .01f)
			m_railTarget = Mathf.Clamp01(m_railTarget + Mathf.Sign(scroll) * m_wheelStep);

		if (HandlePointer(mouse, pointer, isOverUI))
			return;

		float deltaTime = Time.unscaledDeltaTime;
		m_rail = Mathf.SmoothDamp(m_rail, m_railTarget, ref m_railVelocity, m_railSmoothTime, Mathf.Infinity, deltaTime);
		m_look = Vector2.SmoothDamp(m_look, m_lookTarget, ref m_lookVelocity, m_lookSmoothTime, Mathf.Infinity, deltaTime);
		if ((Mathf.Abs(m_rail - m_appliedRail) > 1e-5f || (m_look - m_appliedLook).sqrMagnitude > 1e-6f) && TryGetPose(out Vector3 position, out Quaternion rotation))
		{
			CameraManager.Instance.PlaceCameraAt(position, rotation, CameraManager.Instance.DefaultFieldOfView);
			m_appliedRail = m_rail;
			m_appliedLook = m_look;
		}

		SetHovered(isOverUI || m_isDragging ? null : PickBuilding(pointer));
		RefreshHighlightColor(deltaTime);
	}

	private bool IsActive ()
	{
		return UIManager.Instance != null
			&& UIManager.Instance.currentPanel is SoloHubPanel
			&& !UIManager.Instance.HaveAnActivePopup()
			&& m_hub.IsCameraFree;
	}

	private void Settle ()
	{
		m_isPressed = m_isDragging = false;
		m_rail = m_appliedRail = m_railTarget;
		m_look = m_appliedLook = m_lookTarget;
		m_railVelocity = 0f;
		m_lookVelocity = Vector2.zero;
	}

	private bool HandlePointer ( Mouse _mouse, Vector2 _pointer, bool _isOverUI )
	{
		if (!m_isPressed)
		{
			if (!_isOverUI && (_mouse.leftButton.wasPressedThisFrame || _mouse.rightButton.wasPressedThisFrame))
			{
				m_isPressed = true;
				m_isDragging = false;
				m_pressPosition = m_lastPointerPosition = _pointer;
			}
			return false;
		}

		if (!m_isDragging && (_pointer - m_pressPosition).magnitude > m_dragThreshold)
			m_isDragging = true;

		if (m_isDragging)
		{
			Vector2 delta = _pointer - m_lastPointerPosition;
			m_lookTarget.x = Mathf.Clamp(m_lookTarget.x - delta.x * m_degreesPerPixel, m_yawLimits.x, m_yawLimits.y);
			m_lookTarget.y = Mathf.Clamp(m_lookTarget.y + delta.y * m_degreesPerPixel, m_pitchLimits.x, m_pitchLimits.y);
		}
		m_lastPointerPosition = _pointer;

		if (_mouse.leftButton.isPressed || _mouse.rightButton.isPressed)
			return false;

		bool isClick = !m_isDragging && _mouse.leftButton.wasReleasedThisFrame;
		m_isPressed = m_isDragging = false;
		if (!isClick || !m_hovered.HasValue || !HubManager.IsBuildingOpen(m_hovered.Value))
			return false;

		HubManager.Building building = m_hovered.Value;
		SetHovered(null);
		HubManager.OpenBuildingPanel(building);
		return true;
	}

	private HubManager.Building? PickBuilding ( Vector2 _pointer )
	{
		Ray ray = CameraManager.Instance.Camera.ScreenPointToRay(_pointer);
		if (Physics.Raycast(ray, out RaycastHit hit, m_pickDistance, m_pickMask, QueryTriggerInteraction.Ignore)
			&& m_hub.TryGetBuildingNamed(hit.collider.name, out HubManager.Building building))
			return building;

		return null;
	}

	public bool TryGetPose ( out Vector3 _position, out Quaternion _rotation )
	{
		_position = default;
		_rotation = default;
		if (!TryBuildRail())
			return false;

		float distance = m_rail * m_railDistances[^1];
		int index = 0;
		while (index < m_railDistances.Length - 2 && distance > m_railDistances[index + 1])
			index++;

		float segment = Mathf.Max(m_railDistances[index + 1] - m_railDistances[index], 1e-5f);
		float local = Mathf.Clamp01((distance - m_railDistances[index]) / segment);
		_position = CameraManager.SampleSpline(m_railPoints, (index + local) / (m_railPoints.Length - 1));
		Quaternion along = Quaternion.Slerp(m_railRotations[index], m_railRotations[index + 1], Mathf.SmoothStep(0f, 1f, local));
		_rotation = Quaternion.AngleAxis(m_look.x, Vector3.up) * along * Quaternion.AngleAxis(m_look.y, Vector3.right);
		return true;
	}

	private bool TryBuildRail ()
	{
		if (m_railPoints != null)
			return true;

		if (!m_hub.TryGetStationAxis(out HubManager.StationAxis station) || !CameraManager.Instance.TryGetHubCameraPose(out Vector3 overview, out Quaternion overviewRotation))
			return false;

		Quaternion inside = Quaternion.LookRotation(-station.axis, Vector3.up);
		m_railPoints = new[] { overview, station.At(station.entranceAnchor), station.At(m_railEndAxial) };
		m_railRotations = new[] { overviewRotation, inside, inside };
		m_railDistances = new float[m_railPoints.Length];
		for (int i = 1; i < m_railPoints.Length; i++)
			m_railDistances[i] = m_railDistances[i - 1] + Vector3.Distance(m_railPoints[i - 1], m_railPoints[i]);
		return true;
	}

	private void SetHovered ( HubManager.Building? _building )
	{
		if (m_hovered == _building)
			return;

		m_hovered = _building;
		m_hoverTime = 0f;
		RecordHighlight();
		onHoveredBuildingChanged?.Invoke(_building);
	}

	private void RecordHighlight ()
	{
		if (m_highlight == null)
			return;

		m_highlight.Clear();
		if (!m_hovered.HasValue || m_highlightMaterial == null)
			return;

		foreach (Renderer renderer in GetRenderers(m_hovered.Value))
		{
			for (int submesh = 0; submesh < renderer.sharedMaterials.Length; submesh++)
				m_highlight.DrawRenderer(renderer, m_highlightMaterial, submesh, 0);
		}
	}

	private void RefreshHighlightColor ( float _deltaTime )
	{
		if (!m_hovered.HasValue)
			return;

		m_hoverTime += _deltaTime;
		Color color = HubManager.IsBuildingOpen(m_hovered.Value) ? GetColor(m_hovered.Value) : m_lockedColor;
		float fade = m_highlightFadeIn > 0f ? Mathf.Clamp01(m_hoverTime / m_highlightFadeIn) : 1f;
		float intensity = m_highlightIntensity * fade * (1f + m_highlightPulse * Mathf.Sin(m_hoverTime * 5f));
		Shader.SetGlobalColor(s_highlightColorId, color * intensity);
	}

	private Color GetColor ( HubManager.Building _building )
	{
		foreach (BuildingColor buildingColor in m_buildingColors)
		{
			if (buildingColor.building == _building)
				return buildingColor.color;
		}
		return m_defaultColor;
	}

	private Renderer[] GetRenderers ( HubManager.Building _building )
	{
		if (!m_buildingRenderers.TryGetValue(_building, out Renderer[] renderers))
		{
			renderers = m_hub.GetBuildingRenderers(_building).ToArray();
			m_buildingRenderers[_building] = renderers;
		}
		return renderers;
	}
}
