using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

public class ObjectiveOverlay : MonoBehaviour
{
	private enum AreaState { Neutral, Ally, Enemy, Contested }

	private class Area
	{
		public HashSet<Tile> tiles;
		public AreaState knownState;
		public bool isDimmed = true;
		public float flashStart = float.NegativeInfinity;
		public int flashSide;
		public TMPro.TextMeshPro label;
	}

	private const int k_maxAreas = 8;
	private const float k_heightAboveGround = 0.03f;
	private const float k_labelHeight = 0.045f;
	private const float k_flashDuration = 0.8f;
	private const float k_labelBlinkPeriod = 0.6f;
	private const float k_unlitState = -1f;

	private static readonly int s_dataID = Shader.PropertyToID("_ObjectiveData");
	private static readonly int s_gridID = Shader.PropertyToID("_ObjectiveGrid");
	private static readonly int s_centersID = Shader.PropertyToID("_AreaCenters");
	private static readonly int s_statesID = Shader.PropertyToID("_AreaStates");
	private static readonly int s_neutralColorID = Shader.PropertyToID("_NeutralColor");
	private static readonly int s_allyColorID = Shader.PropertyToID("_AllyColor");
	private static readonly int s_enemyColorID = Shader.PropertyToID("_EnemyColor");
	private static readonly int s_dimOpacityID = Shader.PropertyToID("_DimOpacity");

	private static ObjectiveOverlay s_instance;

	private readonly List<Area> m_areas = new();
	private readonly Vector4[] m_centers = new Vector4[k_maxAreas];
	private readonly Vector4[] m_states = new Vector4[k_maxAreas];
	private MaterialPropertyBlock m_block;
	private Texture2D m_data;
	private MeshRenderer m_renderer;
	private Material m_material;

	public static void Build ( GridManager _grid, PylonWallSettings _settings )
	{
		if (s_instance != null)
			Destroy(s_instance.gameObject);

		if (_settings.objectiveMaterial == null || GameManager.Instance == null)
			return;

		List<HashSet<Tile>> areas = new();
		HashSet<Tile> zone = GameManager.Instance.PlayersEntityAnchor[0].Zones;
		if (zone.Count > 0)
			areas.Add(zone);
		int firstPoint = areas.Count;
		areas.AddRange(_grid.ControlPoints);
		if (areas.Count == 0)
			return;

		GameObject overlayObject = new("ObjectiveOverlay");
		overlayObject.transform.SetParent(_grid.transform, false);
		s_instance = overlayObject.AddComponent<ObjectiveOverlay>();
		s_instance.Init(_grid, _settings, areas, firstPoint);
	}

	public static void FlashHeldAreas ()
	{
		if (s_instance == null)
			return;

		foreach (Area area in s_instance.m_areas)
		{
			if (area.isDimmed || (area.knownState != AreaState.Ally && area.knownState != AreaState.Enemy))
				continue;

			area.flashStart = Time.time;
			area.flashSide = area.knownState == AreaState.Ally ? 1 : 2;
		}
	}

	private void Init ( GridManager _grid, PylonWallSettings _settings, List<HashSet<Tile>> _areas, int _firstPoint )
	{
		m_material = _settings.objectiveMaterial;
		int width = _grid.GridData.width;
		int height = _grid.GridData.height;
		byte[] bytes = new byte[width * height * 4];
		for (int i = 0; i < _areas.Count && i < k_maxAreas; i++)
		{
			Area area = new() { tiles = _areas[i] };
			Vector3 center = Vector3.zero;
			foreach (Tile tile in area.tiles)
			{
				bytes[tile.coordinates.ID * 4] = (byte)(i + 1);
				center += transform.InverseTransformPoint(tile.transform.position);
			}
			center /= Mathf.Max(1, area.tiles.Count);
			m_centers[i] = new Vector4(center.x, center.z, 0f, 0f);

			if (i >= _firstPoint && _settings.objectiveLabelPrefab != null)
			{
				area.label = Instantiate(_settings.objectiveLabelPrefab, transform);
				area.label.transform.localPosition = new Vector3(center.x, k_labelHeight, center.z);
				area.label.text = ((char)('A' + i - _firstPoint)).ToString();
			}
			m_areas.Add(area);
		}

		m_data = new(width, height, TextureFormat.RGBA32, false, true)
		{
			name = "ObjectiveOverlayData",
			filterMode = FilterMode.Point,
			wrapMode = TextureWrapMode.Clamp
		};
		m_data.SetPixelData(bytes, 0);
		m_data.Apply(false, true);

		gameObject.AddComponent<MeshFilter>().sharedMesh = RangeOverlay.BuildGridQuad(width, height, k_heightAboveGround, "ObjectiveOverlayQuad");
		m_renderer = gameObject.AddComponent<MeshRenderer>();
		m_renderer.sharedMaterial = m_material;
		m_renderer.shadowCastingMode = ShadowCastingMode.Off;
		m_renderer.receiveShadows = false;
		m_renderer.lightProbeUsage = LightProbeUsage.Off;
		m_renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;

		m_block = new MaterialPropertyBlock();
		m_block.SetTexture(s_dataID, m_data);
		m_block.SetVector(s_gridID, new Vector4(width, height, Tile.innerRadius, Tile.outerRadius));
		m_block.SetVectorArray(s_centersID, m_centers);
		Refresh();
	}

	private void LateUpdate ()
	{
		Refresh();
	}

	private void OnDestroy ()
	{
		if (s_instance == this)
			s_instance = null;

		if (m_data != null)
			Destroy(m_data);

		MeshFilter meshFilter = GetComponent<MeshFilter>();
		if (meshFilter != null && meshFilter.sharedMesh != null)
			Destroy(meshFilter.sharedMesh);
	}

	private void Refresh ()
	{
		int playerID = GameManager.Instance.PlayerID;
		for (int i = 0; i < m_areas.Count; i++)
		{
			Area area = m_areas[i];
			area.isDimmed = !TryReadState(area, playerID, out AreaState state);
			if (!area.isDimmed)
				area.knownState = state;

			float flash = Mathf.Clamp01(1f - (Time.time - area.flashStart) / k_flashDuration);
			bool isLit = PylonWalls.AreTilesSettled(area.tiles);
			m_states[i] = new Vector4(isLit ? (int)area.knownState : k_unlitState, area.isDimmed ? 1f : 0f, flash, area.flashSide);
			RefreshLabel(area, isLit);
		}

		m_block.SetVectorArray(s_statesID, m_states);
		m_renderer.SetPropertyBlock(m_block);
	}

	private static bool TryReadState ( Area _area, int _playerID, out AreaState _state )
	{
		_state = AreaState.Neutral;
		bool isSeen = false;
		foreach (Tile tile in _area.tiles)
		{
			if (tile.IsVisible)
			{
				isSeen = true;
				break;
			}
		}

		if (!isSeen)
			return false;

		bool hasAlly = false;
		bool hasEnemy = false;
		foreach (EntityAnchor anchor in GameManager.Instance.PlayersEntityAnchor)
		{
			foreach (Entity entity in anchor.Entities)
			{
				if (entity.Equipment.IsDead || !entity.IsShownToLocalPlayer || !_area.tiles.Contains(entity.Displacement.Coordinates.GetTile()))
					continue;

				hasAlly |= entity.OwnerID == _playerID;
				hasEnemy |= entity.OwnerID != _playerID;
			}
		}

		_state = hasAlly && hasEnemy ? AreaState.Contested : hasAlly ? AreaState.Ally : hasEnemy ? AreaState.Enemy : AreaState.Neutral;
		return true;
	}

	private void RefreshLabel ( Area _area, bool _isLit )
	{
		if (_area.label == null)
			return;

		_area.label.gameObject.SetActive(_isLit);

		AreaState shown = _area.knownState == AreaState.Contested
			? (Mathf.Repeat(Time.time, k_labelBlinkPeriod * 2f) < k_labelBlinkPeriod ? AreaState.Ally : AreaState.Enemy)
			: _area.knownState;
		Color color = m_material.GetColor(shown == AreaState.Ally ? s_allyColorID : shown == AreaState.Enemy ? s_enemyColorID : s_neutralColorID);
		color.a = _area.isDimmed ? m_material.GetFloat(s_dimOpacityID) : 1f;
		_area.label.color = color;
	}
}
