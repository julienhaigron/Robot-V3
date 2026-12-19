using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class CompendiumActionDiagram : MaskableGraphic
{
	private const float SQRT3 = 1.7320508f;
	private const int DISC_SEGMENTS = 20;

	[Header("Labels")]
	[SerializeField] private TextMeshProUGUI[] m_phaseLabels;
	[SerializeField] private TextMeshProUGUI[] m_tagLabels;

	[Header("Layout")]
	[SerializeField] private float m_barHeight = 7f;
	[SerializeField] private float m_barArea = 34f;
	[SerializeField] private float m_cellInset = .9f;

	[Header("Colors")]
	[SerializeField] private Color m_cellColor = new(.07f, .1f, .2f, 1f);
	[SerializeField] private Color m_rangeColor = new(.1f, .22f, .36f, 1f);
	[SerializeField] private Color m_wallColor = new(.3f, .33f, .43f, 1f);
	[SerializeField] private Color m_zoneColor = new(.35f, .78f, 1f, 1f);
	[SerializeField] private Color m_flashColor = new(.78f, .94f, 1f, 1f);
	[SerializeField] private Color m_unitColor = new(.35f, .78f, 1f, 1f);
	[SerializeField] private Color m_foeColor = new(.95f, .35f, .41f, 1f);
	[SerializeField] private Color m_allyColor = new(.42f, .89f, .63f, 1f);
	[SerializeField] private Color m_itemColor = new(.91f, .93f, .96f, 1f);
	[SerializeField] private Color m_projectileColor = new(.82f, .95f, 1f, 1f);
	[SerializeField] private Color m_shadowColor = new(0f, 0f, 0f, .35f);
	[SerializeField] private Color[] m_phaseColors = { new(.96f, .76f, .17f, 1f), new(.35f, .78f, 1f, 1f), new(.42f, .47f, .6f, 1f) };

	private static readonly LocalizationKey[] s_phaseKeys = { LocalizationKey.compendium_phase_preparation, LocalizationKey.compendium_phase_perform, LocalizationKey.compendium_phase_cooldown };

	private readonly ActionDiagram.Frame m_frame = new();
	private readonly HashSet<TileCoordinates> m_range = new();
	private readonly HashSet<TileCoordinates> m_walls = new();
	private ActionDiagram m_diagram;
	private float m_time;
	private float m_unit;
	private Vector2 m_origin;

	public void Show ( EntityActionData _action )
	{
		m_diagram = new ActionDiagram(_action);
		m_range.Clear();
		m_range.UnionWith(m_diagram.Range);
		m_walls.Clear();
		m_walls.UnionWith(m_diagram.Walls);
		m_time = 0f;

		int[] ticks = Ticks;
		for (int i = 0; i < m_phaseLabels.Length; i++)
		{
			bool isShown = m_diagram.HasTempo && ticks[i] > 0;
			m_phaseLabels[i].gameObject.SetActive(isShown);
			if (isShown)
			{
				m_phaseLabels[i].text = LocalizationManager.Instance.Get(s_phaseKeys[i]);
				m_phaseLabels[i].color = m_phaseColors[i];
			}
		}
		Refresh();
	}

	private void Update ()
	{
		if (m_diagram == null)
			return;

		m_time += Time.unscaledDeltaTime;
		Refresh();
	}

	private void Refresh ()
	{
		m_diagram.Sample(m_time, m_frame);
		Rect rect = Layout();
		PlaceLabels(rect);
		SetVerticesDirty();
	}

	private Rect Layout ()
	{
		Rect rect = rectTransform.rect;
		float barArea = m_diagram.HasTempo ? m_barArea : 0f;
		float boardHeight = rect.height - barArea;
		m_unit = boardHeight / (2f * ActionDiagram.ROWS * .8660254f + 2f / SQRT3);
		float spanCenter = (m_diagram.Reach - .5f) * .5f;
		m_origin = new Vector2(Mathf.Max(rect.xMin + 1.2f * m_unit, rect.center.x - spanCenter * m_unit), rect.yMin + barArea + boardHeight * .5f);
		return rect;
	}

	protected override void OnPopulateMesh ( VertexHelper _vh )
	{
		_vh.Clear();
		if (m_diagram == null)
			return;

		Rect rect = Layout();
		float apothem = m_unit * .5f * m_cellInset;
		DrawBoard(_vh, rect, apothem);
		foreach (ActionDiagram.Glow glow in m_frame.glows)
			AddHex(_vh, Pixel(ActionDiagram.Point(glow.tile)), apothem * .9f, Alpha(glow.isFlash ? m_flashColor : m_zoneColor, glow.alpha));
		foreach (ActionDiagram.Beam beam in m_frame.beams)
			AddSegment(_vh, Pixel(beam.from), Pixel(beam.to), m_unit * .07f, Alpha(m_projectileColor, beam.alpha));
		foreach (ActionDiagram.Token token in m_frame.tokens)
			DrawToken(_vh, token);
		if (m_diagram.HasTempo)
			DrawBar(_vh, rect);
	}

	private void DrawBoard ( VertexHelper _vh, Rect _rect, float _apothem )
	{
		int first = Mathf.FloorToInt((_rect.xMin - m_origin.x) / m_unit) - 1;
		int last = Mathf.CeilToInt((_rect.xMax - m_origin.x) / m_unit) + 1;
		for (int z = -ActionDiagram.ROWS; z <= ActionDiagram.ROWS; z++)
			for (int column = first; column <= last; column++)
			{
				TileCoordinates tile = new(column - (z - (z & 1)) / 2, z, -1);
				Vector2 center = Pixel(ActionDiagram.Point(tile));
				if (center.x - m_unit * .5f < _rect.xMin || center.x + m_unit * .5f > _rect.xMax)
					continue;

				Color color = m_walls.Contains(tile) ? m_wallColor : m_range.Contains(tile) ? m_rangeColor : m_cellColor;
				AddHex(_vh, center, _apothem, color);
			}
	}

	private void DrawToken ( VertexHelper _vh, ActionDiagram.Token _token )
	{
		if (_token.alpha <= 0f)
			return;

		Vector2 ground = Pixel(_token.position);
		Vector2 center = ground + Vector2.up * _token.lift * m_unit * .6f;
		if (_token.lift > .02f)
			AddDisc(_vh, ground, m_unit * .22f, m_unit * .12f, m_shadowColor);

		float size = m_unit * (_token.piece == ActionDiagram.Piece.Projectile ? .11f : _token.piece == ActionDiagram.Piece.Drone ? .2f : .3f);
		switch (_token.piece)
		{
			case ActionDiagram.Piece.Item:
				AddDiamond(_vh, center, m_unit * .26f, Alpha(m_itemColor, _token.alpha));
				break;
			case ActionDiagram.Piece.Unit:
			case ActionDiagram.Piece.Ghost:
				AddDisc(_vh, center, size, size, Alpha(m_unitColor, _token.alpha));
				AddTriangle(_vh, center + new Vector2(size * 1.85f, 0f), size * .6f, Alpha(m_unitColor, _token.alpha));
				break;
			default:
				AddDisc(_vh, center, size, size, Alpha(TokenColor(_token.piece), _token.alpha));
				break;
		}

		if (_token.ringAlpha > 0f)
			AddRing(_vh, center, size * 1.35f, size * 1.6f, Alpha(_token.ring, _token.ringAlpha * _token.alpha));
	}

	private void DrawBar ( VertexHelper _vh, Rect _rect )
	{
		int[] ticks = Ticks;
		float tickWidth = _rect.width / (ticks[0] + ticks[1] + ticks[2]);
		float y = _rect.yMin + m_barArea - m_barHeight - 4f;
		float x = _rect.xMin;
		for (int phase = 0; phase < ticks.Length; phase++)
		{
			for (int i = 0; i < ticks[phase]; i++)
			{
				AddRect(_vh, new Rect(x + 1.5f, y, tickWidth - 3f, m_barHeight), m_phaseColors[phase]);
				x += tickWidth;
			}
		}
		AddRect(_vh, new Rect(_rect.xMin + _rect.width * m_frame.progress - 1f, y - 4f, 2f, m_barHeight + 8f), Color.white);
	}

	private void PlaceLabels ( Rect _rect )
	{
		if (m_diagram.HasTempo)
		{
			int[] ticks = Ticks;
			float tickWidth = _rect.width / (ticks[0] + ticks[1] + ticks[2]);
			float x = 0f;
			for (int phase = 0; phase < ticks.Length; phase++)
			{
				m_phaseLabels[phase].rectTransform.anchoredPosition = new Vector2(x, 0f);
				x += ticks[phase] * tickWidth;
			}
		}

		for (int i = 0; i < m_tagLabels.Length; i++)
		{
			bool isShown = i < m_frame.tags.Count;
			m_tagLabels[i].gameObject.SetActive(isShown);
			if (!isShown)
				continue;

			ActionDiagram.Tag tag = m_frame.tags[i];
			m_tagLabels[i].text = tag.text;
			m_tagLabels[i].color = Alpha(tag.color, tag.alpha);
			m_tagLabels[i].rectTransform.anchoredPosition = Pixel(tag.position) - _rect.min;
		}
	}

	private int[] Ticks => new[] { m_diagram.Preparation, m_diagram.Perform, m_diagram.Cooldown };

	private Color TokenColor ( ActionDiagram.Piece _piece )
	{
		return _piece switch
		{
			ActionDiagram.Piece.Foe => m_foeColor,
			ActionDiagram.Piece.Ally => m_allyColor,
			ActionDiagram.Piece.Projectile => m_projectileColor,
			_ => m_unitColor
		};
	}

	private Vector2 Pixel ( Vector2 _point ) => m_origin + _point * m_unit;

	private static Color Alpha ( Color _color, float _alpha )
	{
		_color.a *= Mathf.Clamp01(_alpha);
		return _color;
	}

	private static void AddHex ( VertexHelper _vh, Vector2 _center, float _apothem, Color _color )
	{
		float radius = _apothem * 2f / SQRT3;
		int start = _vh.currentVertCount;
		_vh.AddVert(_center, _color, Vector2.zero);
		for (int i = 0; i < 6; i++)
		{
			float angle = Mathf.Deg2Rad * (60f * i + 30f);
			_vh.AddVert(_center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius, _color, Vector2.zero);
		}
		for (int i = 0; i < 6; i++)
			_vh.AddTriangle(start, start + 1 + i, start + 1 + (i + 1) % 6);
	}

	private static void AddDisc ( VertexHelper _vh, Vector2 _center, float _radiusX, float _radiusY, Color _color )
	{
		int start = _vh.currentVertCount;
		_vh.AddVert(_center, _color, Vector2.zero);
		for (int i = 0; i < DISC_SEGMENTS; i++)
		{
			float angle = Mathf.PI * 2f * i / DISC_SEGMENTS;
			_vh.AddVert(_center + new Vector2(Mathf.Cos(angle) * _radiusX, Mathf.Sin(angle) * _radiusY), _color, Vector2.zero);
		}
		for (int i = 0; i < DISC_SEGMENTS; i++)
			_vh.AddTriangle(start, start + 1 + i, start + 1 + (i + 1) % DISC_SEGMENTS);
	}

	private static void AddRing ( VertexHelper _vh, Vector2 _center, float _inner, float _outer, Color _color )
	{
		int start = _vh.currentVertCount;
		for (int i = 0; i < DISC_SEGMENTS; i++)
		{
			Vector2 direction = new(Mathf.Cos(Mathf.PI * 2f * i / DISC_SEGMENTS), Mathf.Sin(Mathf.PI * 2f * i / DISC_SEGMENTS));
			_vh.AddVert(_center + direction * _inner, _color, Vector2.zero);
			_vh.AddVert(_center + direction * _outer, _color, Vector2.zero);
		}
		for (int i = 0; i < DISC_SEGMENTS; i++)
		{
			int a = start + i * 2;
			int b = start + (i + 1) % DISC_SEGMENTS * 2;
			_vh.AddTriangle(a, a + 1, b + 1);
			_vh.AddTriangle(a, b + 1, b);
		}
	}

	private static void AddDiamond ( VertexHelper _vh, Vector2 _center, float _radius, Color _color )
	{
		int start = _vh.currentVertCount;
		_vh.AddVert(_center + Vector2.up * _radius, _color, Vector2.zero);
		_vh.AddVert(_center + Vector2.right * _radius, _color, Vector2.zero);
		_vh.AddVert(_center + Vector2.down * _radius, _color, Vector2.zero);
		_vh.AddVert(_center + Vector2.left * _radius, _color, Vector2.zero);
		_vh.AddTriangle(start, start + 1, start + 2);
		_vh.AddTriangle(start, start + 2, start + 3);
	}

	private static void AddTriangle ( VertexHelper _vh, Vector2 _tip, float _size, Color _color )
	{
		int start = _vh.currentVertCount;
		_vh.AddVert(_tip, _color, Vector2.zero);
		_vh.AddVert(_tip + new Vector2(-_size, _size * .7f), _color, Vector2.zero);
		_vh.AddVert(_tip + new Vector2(-_size, -_size * .7f), _color, Vector2.zero);
		_vh.AddTriangle(start, start + 1, start + 2);
	}

	private static void AddSegment ( VertexHelper _vh, Vector2 _from, Vector2 _to, float _width, Color _color )
	{
		Vector2 side = Vector2.Perpendicular((_to - _from).normalized) * _width * .5f;
		int start = _vh.currentVertCount;
		_vh.AddVert(_from - side, _color, Vector2.zero);
		_vh.AddVert(_from + side, _color, Vector2.zero);
		_vh.AddVert(_to + side, _color, Vector2.zero);
		_vh.AddVert(_to - side, _color, Vector2.zero);
		_vh.AddTriangle(start, start + 1, start + 2);
		_vh.AddTriangle(start, start + 2, start + 3);
	}

	private static void AddRect ( VertexHelper _vh, Rect _rect, Color _color )
	{
		int start = _vh.currentVertCount;
		_vh.AddVert(new Vector2(_rect.xMin, _rect.yMin), _color, Vector2.zero);
		_vh.AddVert(new Vector2(_rect.xMin, _rect.yMax), _color, Vector2.zero);
		_vh.AddVert(new Vector2(_rect.xMax, _rect.yMax), _color, Vector2.zero);
		_vh.AddVert(new Vector2(_rect.xMax, _rect.yMin), _color, Vector2.zero);
		_vh.AddTriangle(start, start + 1, start + 2);
		_vh.AddTriangle(start, start + 2, start + 3);
	}
}
