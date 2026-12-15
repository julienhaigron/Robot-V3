using System.Collections.Generic;
using UnityEngine;

public class EnergyBarrier : MonoBehaviour
{
	private enum Phase { Down, Rising, Up, Lowering, Breaking }

	private const int k_maxHits = 4;
	private const float k_goldenRatio = .618034f;

	private static readonly int s_colorID = Shader.PropertyToID("_Color");
	private static readonly int s_shapeID = Shader.PropertyToID("_Shape");
	private static readonly int s_stateID = Shader.PropertyToID("_State");
	private static readonly int s_clockID = Shader.PropertyToID("_Clock");
	private static readonly int s_hitsID = Shader.PropertyToID("_Hits");

	[SerializeField] private MeshFilter m_filter;
	[SerializeField] private MeshRenderer m_renderer;

	[Header("Shape")]
	[SerializeField] private float m_radius = .94f;
	[SerializeField] private float m_halfSpan = 29f;
	[SerializeField] private float m_plateRadius = .24f;
	[SerializeField, Range(.5f, 1f)] private float m_plateFill = .92f;

	[Header("Feedback")]
	[SerializeField] private float m_raiseDuration = .6f;
	[SerializeField] private float m_lowerDuration = .4f;
	[SerializeField] private float m_breakDuration = .6f;
	[SerializeField] private Vector2 m_hitHeightRange = new(.35f, .75f);

	private readonly Vector4[] m_hits = new Vector4[k_maxHits];
	private MaterialPropertyBlock m_block;
	private Mesh m_mesh;
	private Phase m_phase;
	private float m_phaseStart;
	private int m_sides;
	private float m_height;
	private int m_hitCount;

	private void Awake ()
	{
		m_block = new MaterialPropertyBlock();
		m_renderer.enabled = false;
	}

	private void OnDestroy ()
	{
		if (m_mesh != null)
			Destroy(m_mesh);
	}

	public void Bind ( int _sides, float _height, bool _isUp )
	{
		if (_sides != m_sides || _height != m_height)
			BuildMesh(_sides, _height);

		Enter(_isUp ? Phase.Up : Phase.Down);
		ClearHits();
	}

	public void Raise ()
	{
		if (m_phase == Phase.Up || m_phase == Phase.Rising)
			return;

		float raised = m_phase == Phase.Lowering ? RaiseProgress() : 0f;
		ClearHits();
		Enter(Phase.Rising);
		m_phaseStart -= raised * m_raiseDuration;
	}

	public void Hit ( float _angle )
	{
		float height = m_height * Mathf.Lerp(m_hitHeightRange.x, m_hitHeightRange.y, Mathf.Repeat(m_hitCount * k_goldenRatio, 1f));
		m_hits[m_hitCount % k_maxHits] = new Vector4(_angle * Mathf.Deg2Rad * m_radius, height, Time.time, 1f);
		m_hitCount++;
	}

	public void Break ()
	{
		Enter(Phase.Breaking);
	}

	public bool Refresh ( bool _isVisible, bool _isUp )
	{
		if (!_isUp && (m_phase == Phase.Up || m_phase == Phase.Rising))
			Enter(Phase.Lowering);

		if (PhaseProgress() >= 1f)
			Enter(m_phase == Phase.Rising ? Phase.Up : Phase.Down);

		m_renderer.enabled = _isVisible && m_phase != Phase.Down;
		return m_renderer.enabled;
	}

	public void Draw ( Color _color, float _integrity, float _glow )
	{
		m_block.SetColor(s_colorID, _color);
		m_block.SetVector(s_shapeID, new Vector4(m_radius, m_height, 0f, 0f));
		m_block.SetVector(s_stateID, new Vector4(RaiseProgress(), m_phase == Phase.Breaking ? PhaseProgress() : 0f, _integrity, _glow));
		m_block.SetFloat(s_clockID, Time.time);
		m_block.SetVectorArray(s_hitsID, m_hits);
		m_renderer.SetPropertyBlock(m_block);
	}

	private void Enter ( Phase _phase )
	{
		if (_phase == m_phase)
			return;

		m_phase = _phase;
		m_phaseStart = Time.time;
	}

	private void ClearHits ()
	{
		for (int i = 0; i < k_maxHits; i++)
			m_hits[i] = Vector4.zero;
	}

	private float PhaseProgress ()
	{
		float duration = m_phase switch
		{
			Phase.Rising => m_raiseDuration,
			Phase.Lowering => m_lowerDuration,
			Phase.Breaking => m_breakDuration,
			_ => 0f
		};
		return duration > 0f ? Mathf.Clamp01((Time.time - m_phaseStart) / duration) : 0f;
	}

	private float RaiseProgress ()
	{
		return m_phase switch
		{
			Phase.Rising => PhaseProgress(),
			Phase.Lowering => 1f - PhaseProgress(),
			Phase.Down => 0f,
			_ => 1f
		};
	}

	private void BuildMesh ( int _sides, float _height )
	{
		m_sides = _sides;
		m_height = _height;
		List<Vector3> vertices = new();
		List<Vector4> plates = new();
		List<int> triangles = new();

		float start = -(m_halfSpan + (_sides >= 3 ? 60f : 0f)) * Mathf.Deg2Rad * m_radius;
		float end = (m_halfSpan + (_sides >= 2 ? 60f : 0f)) * Mathf.Deg2Rad * m_radius;
		float columnStep = Mathf.Sqrt(3f) * m_plateRadius;
		float rowStep = 1.5f * m_plateRadius;
		int lastColumn = Mathf.CeilToInt(Mathf.Max(-start, end) / columnStep) + 1;
		for (int row = 0; (row + 1) * rowStep <= _height; row++)
		{
			float height = (row + .5f) * rowStep;
			for (int column = -lastColumn; column <= lastColumn; column++)
			{
				float along = (column + (row & 1) * .5f) * columnStep;
				if (along > start - columnStep * .25f && along < end + columnStep * .25f)
					AddPlate(Mathf.Clamp(along, start, end), along, height, start, end, vertices, plates, triangles);
			}
		}

		if (m_mesh == null)
			m_mesh = new Mesh { name = "EnergyBarrier" };
		m_mesh.Clear();
		m_mesh.SetVertices(vertices);
		m_mesh.SetUVs(0, plates);
		m_mesh.SetTriangles(triangles, 0);
		m_mesh.bounds = new Bounds(Vector3.up * _height * .5f, new Vector3(4f, _height + 2f, 4f));
		m_filter.sharedMesh = m_mesh;
	}

	private void AddPlate ( float _center, float _along, float _height, float _start, float _end, List<Vector3> _vertices, List<Vector4> _plates, List<int> _triangles )
	{
		int first = _vertices.Count;
		float seed = Mathf.Repeat(Mathf.Sin(_along * 127.1f + _height * 311.7f) * 43758.55f, 1f);
		_vertices.Add(OnBarrier(_center, _height));
		_plates.Add(new Vector4(_center, _height, seed, 0f));
		for (int corner = 0; corner < 6; corner++)
		{
			float angle = (30f + 60f * corner) * Mathf.Deg2Rad;
			float along = Mathf.Clamp(_along + m_plateRadius * m_plateFill * Mathf.Cos(angle), _start, _end);
			float height = Mathf.Max(0f, _height + m_plateRadius * m_plateFill * Mathf.Sin(angle));
			_vertices.Add(OnBarrier(along, height));
			_plates.Add(new Vector4(_center, _height, seed, 1f));
			_triangles.Add(first);
			_triangles.Add(first + 1 + corner);
			_triangles.Add(first + 1 + (corner + 1) % 6);
		}
	}

	private Vector3 OnBarrier ( float _along, float _height )
	{
		float angle = _along / m_radius;
		return new Vector3(Mathf.Sin(angle) * m_radius, _height, Mathf.Cos(angle) * m_radius);
	}
}
