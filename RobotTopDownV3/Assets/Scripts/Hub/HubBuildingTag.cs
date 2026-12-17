using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

public class HubBuildingTag : MonoBehaviour
{
	[SerializeField] private CanvasGroup m_group;
	[SerializeField] private TextMeshProUGUI m_nameTMP;
	[SerializeField] private TextMeshProUGUI m_stateTMP;
	[SerializeField] private Vector2 m_cursorOffset = new(22f, -18f);
	[SerializeField] private float m_fadeDuration = .12f;
	[SerializeField] private Color m_lockedNameColor = new(.62f, .66f, .72f);

	private RectTransform m_rect;
	private RectTransform m_area;
	private Canvas m_canvas;
	private Color m_nameColor;
	private Tween m_fade;

	private void Awake ()
	{
		m_rect = (RectTransform)transform;
		m_area = (RectTransform)transform.parent;
		m_canvas = GetComponentInParent<Canvas>().rootCanvas;
		m_nameColor = m_nameTMP.color;
		m_group.alpha = 0f;
	}

	private void OnEnable ()
	{
		HubStationNavigator.onHoveredBuildingChanged += Show;
	}

	private void OnDisable ()
	{
		HubStationNavigator.onHoveredBuildingChanged -= Show;
		m_fade?.Kill();
		m_group.alpha = 0f;
	}

	private void Show ( HubManager.Building? _building )
	{
		m_fade?.Kill();
		if (!_building.HasValue)
		{
			m_fade = m_group.DOFade(0f, m_fadeDuration).SetUpdate(true);
			return;
		}

		bool isOpen = HubManager.IsBuildingOpen(_building.Value);
		m_nameTMP.text = LocalizationManager.Instance.Get(GetNameKey(_building.Value));
		m_nameTMP.color = isOpen ? m_nameColor : m_lockedNameColor;
		m_stateTMP.gameObject.SetActive(!isOpen);
		if (!isOpen)
			m_stateTMP.text = LocalizationManager.Instance.Get(LocalizationKey.hub_not_open_yet);

		Follow();
		m_fade = m_group.DOFade(1f, m_fadeDuration).SetUpdate(true);
	}

	private void LateUpdate ()
	{
		if (m_group.alpha > 0f)
			Follow();
	}

	private void Follow ()
	{
		Camera eventCamera = m_canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : m_canvas.worldCamera;
		if (Mouse.current == null || !RectTransformUtility.ScreenPointToLocalPointInRectangle(m_area, Mouse.current.position.ReadValue(), eventCamera, out Vector2 pointer))
			return;

		Rect area = m_area.rect;
		Vector2 size = m_rect.rect.size;
		Vector2 position = pointer + m_cursorOffset;
		position.x = Mathf.Min(position.x, area.xMax - size.x);
		position.y = Mathf.Max(position.y, area.yMin + size.y);
		m_rect.localPosition = position;
	}

	private static LocalizationKey GetNameKey ( HubManager.Building _building )
	{
		return _building switch
		{
			HubManager.Building.Hangar => LocalizationKey.hub_hangar,
			HubManager.Building.Recycler => LocalizationKey.hub_recycle,
			HubManager.Building.RepairStation => LocalizationKey.hub_repair,
			HubManager.Building.PsyShop => LocalizationKey.hub_shop_psy,
			HubManager.Building.CommandoShop => LocalizationKey.hub_shop_comando,
			HubManager.Building.PaladinShop => LocalizationKey.hub_shop_paladin,
			_ => LocalizationKey.hub_arena,
		};
	}
}
