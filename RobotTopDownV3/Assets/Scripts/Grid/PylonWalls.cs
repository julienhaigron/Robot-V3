using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

public class PylonWalls : MonoBehaviour
{
	private const string k_settingsResourcePath = "PylonWallSettings";
	private static readonly int s_gridWorldToLocalID = Shader.PropertyToID("_ArenaGridWorldToLocal");
	private static readonly int s_hexRadiiID = Shader.PropertyToID("_ArenaHexRadii");
	private static readonly int s_floorYID = Shader.PropertyToID("_ArenaFloorY");
	private const string k_wallLayerName = "Wall";
	private const int k_batchSize = 1023;
	private const int k_wallMaterial = 0;
	private const int k_coverMaterial = 1;
	private const int k_voidMaterial = 2;
	private const int k_fixedWallMaterial = 3;
	private const int k_materialCount = 4;
	private const int k_pitWallGroup = k_materialCount * 2;
	private const float k_buriedMargin = 0.03f;
	private const float k_riseLeadIn = 0.3f;
	private const float k_minHeight = 0.12f;
	private const float k_capTopRadius = 0.84f;
	private const float k_organRadius = 1f / 3f;
	private const float k_bridgeRadius = 0.38f;
	private const float k_noiseScale = 0.42f;
	private const float k_pitWallInset = 0.004f;
	private const float k_pitWallOverlap = 1.01f;
	private const float k_voidOvershoot = 1.4f;

	private enum Kind
	{
		Core,
		Ring,
		Shoulder,
		Main,
		Top,
		Satellite,
		Bridge,
		VoidPlug
	}

	private enum Curve
	{
		Spring,
		Heavy,
		Piston,
		Sink
	}

	private sealed class Column
	{
		public Vector3 position;
		public float radius;
		public float height;
		public float rotation;
		public int materialIndex;
		public Tile[] deps;
		public int need;
		public Kind kind;
		public float jitter;
		public float when;
		public float riseDuration;
		public float y;
		public float fromY;
		public float toY;
		public float startTime;
		public float duration;
		public Curve curve;
		public bool isAnimating;
		public Plate plate;
		public bool isOpen;

		public bool IsVoid => kind == Kind.VoidPlug;
		public float BuriedY => -height - k_buriedMargin;
	}

	private sealed class Plate
	{
		public Tile tile;
		public Transform transform;
		public MeshRenderer renderer;
		public Mesh mesh;
		public Material material;
		public float thickness;
		public float baseScale;
		public float waveStart;
		public float peak;
		public bool isInWave;
		public Column voidPlug;

		public float Lift { get; private set; }

		public void SetLift ( float _lift )
		{
			Lift = _lift;
			Vector3 scale = transform.localScale;
			scale.y = baseScale * (1f + _lift / thickness);
			transform.localScale = scale;
		}
	}

	private sealed class DrawGroup
	{
		public RenderParams renderParams;
		public Mesh mesh;
		public Matrix4x4[] matrices = System.Array.Empty<Matrix4x4>();
		public int count;
	}

	private sealed class SharedPoint
	{
		public Vector3 position;
		public readonly List<Tile> tiles = new();
	}

	private sealed class Rng
	{
		private uint m_state;

		public Rng ( uint _seed )
		{
			m_state = _seed;
		}

		public float Next ()
		{
			unchecked
			{
				m_state += 0x6D2B79F5u;
				uint t = (m_state ^ (m_state >> 15)) * (1u | m_state);
				t = (t + (t ^ (t >> 7)) * (61u | t)) ^ t;
				return (float)((t ^ (t >> 14)) / 4294967296.0);
			}
		}

		public float Signed () => Next() * 2f - 1f;
	}

	private static PylonWalls s_instance;

	public static PoolData DustPool => s_instance != null ? s_instance.m_settings.dustPool : null;
	public static Material FloorMaterial => s_instance != null ? s_instance.m_floorMaterial : null;

	private PylonWallSettings m_settings;
	private GridManager m_grid;
	private Vector3 m_gridCenter;
	private float m_plateTop;
	private float m_plateRadius;
	private float m_plateThickness;
	private Material m_floorMaterial;
	private RenderParams m_plateCopyParams;
	private int m_layer;
	private bool m_isDirty;
	private bool m_isShakePending;
	private bool m_isBuried;
	private bool m_isCheckerWaveRunning;
	private float m_shakeTime;
	private float m_shakeDuration;
	private int m_nextDust;
	private readonly List<Tile> m_solidTiles = new();
	private readonly List<Tile> m_waveTiles = new();
	private readonly List<Plate> m_plates = new();
	private readonly HashSet<Tile> m_deadTiles = new();
	private readonly List<Column> m_columns = new();
	private readonly Dictionary<Tile, float> m_tileDelays = new();
	private readonly List<(float time, Tile tile)> m_pendingDust = new();
	private readonly List<Mesh> m_generatedMeshes = new();
	private readonly List<Column> m_voidPlugs = new();
	private readonly DrawGroup[] m_groups = new DrawGroup[k_pitWallGroup + 1];

	public static void Build ( GridManager _grid )
	{
		if (s_instance != null)
			Destroy(s_instance.gameObject);

		PylonWallSettings settings = Resources.Load<PylonWallSettings>(k_settingsResourcePath);
		if (settings == null || settings.wallMaterial == null)
		{
			Debug.LogWarning("PylonWalls: Resources/" + k_settingsResourcePath + " or its wall material is missing, the walls keep their blockout cubes.");
			return;
		}

		GameObject pylonsObject = new("PylonWalls");
		pylonsObject.transform.SetParent(_grid.transform, false);
		s_instance = pylonsObject.AddComponent<PylonWalls>();
		s_instance.Init(_grid, settings);
		ObjectiveOverlay.Build(_grid, settings);
	}

	public static void Bury ()
	{
		if (s_instance != null)
			s_instance.SetIntroStart();
	}

	public static void Rise ( bool _shake, float? _delay = null, HashSet<Tile> _lateTiles = null, float _lateDelay = 0f )
	{
		if (s_instance != null && s_instance.m_isBuried)
			s_instance.PlayRise(_shake, _delay ?? s_instance.m_settings.riseDelay, _lateTiles, _lateDelay);
	}

	public static void StartWaitingWalls ()
	{
		if (s_instance == null || s_instance.m_isBuried)
			return;

		foreach (Column column in s_instance.m_columns)
			column.startTime = Mathf.Min(column.startTime, Time.time);
		for (int i = 0; i < s_instance.m_pendingDust.Count; i++)
			s_instance.m_pendingDust[i] = (Mathf.Min(s_instance.m_pendingDust[i].time, Time.time), s_instance.m_pendingDust[i].tile);
	}

	public static bool AreTilesSettled ( HashSet<Tile> _tiles )
	{
		if (s_instance == null)
			return true;
		if (s_instance.m_isBuried)
			return false;
		if (!s_instance.m_isCheckerWaveRunning)
			return true;

		foreach (Plate plate in s_instance.m_plates)
			if (plate.isInWave && _tiles.Contains(plate.tile))
				return false;

		return true;
	}

	private void Init ( GridManager _grid, PylonWallSettings _settings )
	{
		m_grid = _grid;
		m_settings = _settings;
		m_layer = Mathf.Max(0, LayerMask.NameToLayer(k_wallLayerName));
		m_floorMaterial = _settings.floorMaterial;
		if (m_floorMaterial == null)
			GameAssets.current.ui.tileGroundMaterials.TryGetValue(TileGroundType.Empty, out m_floorMaterial);
		Shader.SetGlobalMatrix(s_gridWorldToLocalID, _grid.transform.worldToLocalMatrix);
		Shader.SetGlobalVector(s_hexRadiiID, new Vector4(Tile.innerRadius, Tile.outerRadius, 0f, 0f));
		for (int group = 0; group < m_groups.Length; group++)
			m_groups[group] = new DrawGroup();

		Vector3 min = Vector3.positiveInfinity;
		Vector3 max = Vector3.negativeInfinity;
		foreach (Tile tile in _grid.Tiles)
		{
			if (tile == null)
				continue;

			min = Vector3.Min(min, tile.transform.localPosition);
			max = Vector3.Max(max, tile.transform.localPosition);
			bool hasPlate = AddPlate(tile);
			if (IsSolid(tile))
			{
				m_solidTiles.Add(tile);
				m_waveTiles.Add(tile);
				HideBlockout(tile.Wall);
			}
			else if (hasPlate && tile.GroundType == TileGroundType.Void)
				m_waveTiles.Add(tile);
		}
		m_gridCenter = (min + max) * 0.5f;

		Wall.onAnyWallDestruct += RefreshStanding;
		PylonWallSettings.onChanged += Rebuild;
		Rebuild();
	}

	private void OnDestroy ()
	{
		Wall.onAnyWallDestruct -= RefreshStanding;
		PylonWallSettings.onChanged -= Rebuild;
		if (s_instance == this)
			s_instance = null;

		DestroyGeneratedMeshes();
	}

	private bool AddPlate ( Tile _tile )
	{
		MeshRenderer groundRenderer = _tile.UI != null ? _tile.UI.GroundRenderer : null;
		MeshFilter groundFilter = groundRenderer != null ? groundRenderer.GetComponent<MeshFilter>() : null;
		if (groundFilter == null || groundFilter.sharedMesh == null)
			return false;

		if (m_plates.Count == 0)
		{
			Bounds bounds = groundRenderer.bounds;
			m_plateTop = transform.InverseTransformPoint(bounds.max).y;
			m_plateRadius = Mathf.Max(bounds.extents.x, bounds.extents.z);
			m_plateThickness = bounds.size.y;
			Shader.SetGlobalFloat(s_floorYID, bounds.max.y);
		}

		if (m_floorMaterial != null)
			groundRenderer.sharedMaterial = m_floorMaterial;

		m_plates.Add(new Plate
		{
			tile = _tile,
			transform = groundRenderer.transform,
			renderer = groundRenderer,
			mesh = groundFilter.sharedMesh,
			material = groundRenderer.sharedMaterial,
			thickness = Mathf.Max(0.01f, m_plateThickness),
			baseScale = groundRenderer.transform.localScale.y
		});
		return true;
	}

	private static bool IsSolid ( Tile _tile )
	{
		return _tile != null && _tile.Wall != null && (_tile.GroundType == TileGroundType.Wall || _tile.GroundType == TileGroundType.Cover);
	}

	private static bool IsCover ( Tile _tile ) => _tile.GroundType == TileGroundType.Cover;

	private static bool IsFixed ( Tile _tile ) => _tile.Wall != null && _tile.Wall.IsFixed;

	private static bool IsAlive ( Tile _tile ) => _tile.Wall != null && _tile.Wall.Health > 0;

	private bool IsOrgan ( Tile _tile )
	{
		return m_settings.style == PylonWallSettings.Style.Organ
			|| (m_settings.style == PylonWallSettings.Style.Mixed && !IsCover(_tile));
	}

	private static bool IsStanding ( Column _column )
	{
		int aliveCount = 0;
		foreach (Tile tile in _column.deps)
		{
			if (IsAlive(tile))
				aliveCount++;
		}

		return aliveCount >= _column.need;
	}

	private static float StartY ( Column _column ) => _column.IsVoid ? 0f : _column.BuriedY;

	private float FinalY ( Column _column )
	{
		if (_column.IsVoid)
			return -m_settings.voidDepth;

		return IsStanding(_column) ? 0f : _column.BuriedY;
	}

	private static void HideBlockout ( Wall _wall )
	{
		foreach (GameObject part in _wall.WallParts)
		{
			if (part == null)
				continue;

			foreach (Renderer partRenderer in part.GetComponentsInChildren<Renderer>(true))
				partRenderer.enabled = false;
		}
	}

	#region Layout

	private void Rebuild ()
	{
		Generate();
		Schedule();
		SetFinalState();
		foreach (Tile tile in m_solidTiles)
		{
			if (!IsAlive(tile))
				m_deadTiles.Add(tile);
		}

		PrepareRendering();
	}

	private void Generate ()
	{
		m_columns.Clear();
		int width = Mathf.Max(1, m_grid.Width);
		foreach (Tile tile in m_solidTiles)
		{
			Rng rng = new(Hash(tile.coordinates.ID % width, tile.coordinates.ID / width, m_settings.seed));
			if (IsOrgan(tile))
				AddOrganTile(tile, rng);
			else
				AddSketchTile(tile, rng);
		}

		AddSharedColumns();
		AddVoidPlugs();
	}

	private void AddOrganTile ( Tile _tile, Rng _rng )
	{
		Vector3 center = _tile.transform.localPosition;
		bool isCover = IsCover(_tile);
		float radius = k_organRadius * (1f - m_settings.seam);
		Tile[] owner = { _tile };

		AddColumn(center, radius, Height(isCover, _rng, center, 1.06f), 0f, isCover, owner, 1, Kind.Core, _rng);
		for (int k = 0; k < 6; k++)
		{
			Vector3 position = center + Direction(k * 60f) * (Mathf.Sqrt(3f) * k_organRadius);
			AddColumn(position, radius, Height(isCover, _rng, position, 1f), 0f, isCover, owner, 1, Kind.Ring, _rng);
		}
	}

	private void AddSketchTile ( Tile _tile, Rng _rng )
	{
		Vector3 center = _tile.transform.localPosition;
		bool isCover = IsCover(_tile);
		float baseHeight = BaseHeight(isCover);
		Tile[] owner = { _tile };

		float mainRadius = (isCover ? 0.54f : 0.6f) * (0.94f + _rng.Next() * 0.1f) * (1f - m_settings.seam * 0.5f);
		Vector3 mainPosition = center + new Vector3((_rng.Next() - 0.5f) * 0.1f, 0f, (_rng.Next() - 0.5f) * 0.1f);
		float mainHeight = Height(isCover, _rng, center, 1f);
		AddColumn(mainPosition, mainRadius, mainHeight, 0f, isCover, owner, 1, Kind.Main, _rng);

		if (_rng.Next() < (isCover ? 0.35f : 0.7f))
		{
			float topRadius = mainRadius * (0.42f + _rng.Next() * 0.18f);
			Vector3 topPosition = mainPosition + Direction(_rng.Next() * 360f) * ((mainRadius - topRadius) * 0.6f * _rng.Next());
			float topHeight = mainHeight + baseHeight * (0.18f + _rng.Next() * 0.22f);
			AddColumn(topPosition, topRadius, topHeight, _rng.Next() < 0.5f ? 0f : 30f, isCover, owner, 1, Kind.Top, _rng);
		}

		int satelliteCount = Mathf.RoundToInt((isCover ? 1f : 1.5f) + m_settings.secondaryDensity * (isCover ? 2.5f : 3.5f));
		float startAngle = _rng.Next() * 360f;
		for (int k = 0; k < satelliteCount; k++)
		{
			float radius = 0.1f + _rng.Next() * 0.09f;
			float angle = startAngle + k * 360f / satelliteCount + (_rng.Next() - 0.5f) * 34f;
			float maxDistance = Tile.innerRadius - radius - 0.02f;
			float minDistance = Mathf.Min(maxDistance, mainRadius * 0.9f + radius * 0.2f);
			float distance = minDistance + _rng.Next() * (maxDistance - minDistance);
			float height = baseHeight * (0.22f + _rng.Next() * 0.38f) * (1f + m_settings.heightVariation * 0.3f * _rng.Signed());
			AddColumn(center + Direction(angle) * distance, radius, height, _rng.Next() * 180f, isCover, owner, 1, Kind.Satellite, _rng);
		}
	}

	private void AddSharedColumns ()
	{
		Dictionary<long, SharedPoint> corners = new();
		Dictionary<long, SharedPoint> edges = new();
		foreach (Tile tile in m_solidTiles)
		{
			Vector3 center = tile.transform.localPosition;
			for (int k = 0; k < 6; k++)
			{
				Share(corners, center + Direction(30f + k * 60f) * Tile.outerRadius, tile);
				Share(edges, center + Direction(k * 60f) * Tile.innerRadius, tile);
			}
		}

		foreach (SharedPoint corner in corners.Values)
		{
			List<Tile> organTiles = corner.tiles.FindAll(IsOrgan);
			if (organTiles.Count < 2)
				continue;

			Rng rng = PointRng(corner.position, 7);
			if (organTiles.Count == 2 && rng.Next() > m_settings.secondaryDensity)
				continue;

			bool isCover = organTiles.Exists(IsCover);
			float height = Height(isCover, rng, corner.position, organTiles.Count == 3 ? 1f : 0.62f);
			AddColumn(corner.position, k_organRadius * (1f - m_settings.seam), height, 0f, isCover, organTiles.ToArray(), 2, Kind.Shoulder, rng);
		}

		foreach (SharedPoint edge in edges.Values)
		{
			if (edge.tiles.Count < 2 || (IsOrgan(edge.tiles[0]) && IsOrgan(edge.tiles[1])))
				continue;

			Rng rng = PointRng(edge.position, 13);
			bool isCover = IsCover(edge.tiles[0]) || IsCover(edge.tiles[1]);
			AddColumn(edge.position, k_bridgeRadius * (1f - m_settings.seam), Height(isCover, rng, edge.position, 0.86f), 0f, isCover, edge.tiles.ToArray(), 2, Kind.Bridge, rng);
		}
	}

	private void AddVoidPlugs ()
	{
		m_voidPlugs.Clear();
		foreach (Plate plate in m_plates)
		{
			plate.voidPlug = null;
			if (plate.tile.GroundType != TileGroundType.Void)
				continue;

			Vector3 center = plate.tile.transform.localPosition;
			Column plug = new()
			{
				position = center,
				radius = m_plateRadius,
				height = m_settings.voidDepth,
				materialIndex = k_voidMaterial,
				deps = new[] { plate.tile },
				kind = Kind.VoidPlug,
				jitter = PointRng(center, 17).Next(),
				plate = plate
			};
			plate.voidPlug = plug;
			m_columns.Add(plug);
			m_voidPlugs.Add(plug);
		}
	}

	private static void Share ( Dictionary<long, SharedPoint> _points, Vector3 _position, Tile _tile )
	{
		long key = ((long)Mathf.RoundToInt(_position.x * 100f) << 32) ^ (uint)Mathf.RoundToInt(_position.z * 100f);
		if (!_points.TryGetValue(key, out SharedPoint point))
		{
			point = new SharedPoint { position = _position };
			_points.Add(key, point);
		}

		point.tiles.Add(_tile);
	}

	private void AddColumn ( Vector3 _position, float _radius, float _height, float _rotation, bool _isCover, Tile[] _deps, int _need, Kind _kind, Rng _rng )
	{
		m_columns.Add(new Column
		{
			position = _position,
			radius = _radius,
			height = _height,
			rotation = _rotation,
			materialIndex = _isCover ? k_coverMaterial : System.Array.TrueForAll(_deps, IsFixed) ? k_fixedWallMaterial : k_wallMaterial,
			deps = _deps,
			need = _need,
			kind = _kind,
			jitter = _rng.Next()
		});
	}

	private float BaseHeight ( bool _isCover ) => _isCover ? m_settings.coverHeight : m_settings.wallHeight;

	private float Height ( bool _isCover, Rng _rng, Vector3 _position, float _scale )
	{
		float noise = ValueNoise(_position.x * k_noiseScale, _position.z * k_noiseScale);
		return Mathf.Max(k_minHeight, BaseHeight(_isCover) * _scale * (1f + m_settings.heightVariation * (0.6f * noise + 0.4f * _rng.Signed())));
	}

	private Rng PointRng ( Vector3 _position, int _salt )
	{
		return new Rng(Hash(Mathf.RoundToInt(_position.x * 50f), Mathf.RoundToInt(_position.z * 50f), m_settings.seed + _salt));
	}

	private float ValueNoise ( float _x, float _z )
	{
		int xi = Mathf.FloorToInt(_x);
		int zi = Mathf.FloorToInt(_z);
		float u = Smooth(_x - xi);
		float v = Smooth(_z - zi);
		float a = Lattice(xi, zi);
		float b = Lattice(xi + 1, zi);
		float c = Lattice(xi, zi + 1);
		float d = Lattice(xi + 1, zi + 1);
		return a + (b - a) * u + (c - a) * v + (a - b - c + d) * u * v;
	}

	private float Lattice ( int _x, int _z ) => Hash(_x, _z, m_settings.seed + 99) / 2147483648f - 1f;

	private static float Smooth ( float _t ) => _t * _t * (3f - 2f * _t);

	private static uint Hash ( int _a, int _b, int _c )
	{
		unchecked
		{
			uint hash = ((uint)_a * 374761393u) ^ ((uint)_b * 668265263u) ^ ((uint)_c * 1274126177u);
			hash = (hash ^ (hash >> 13)) * 1103515245u;
			return hash ^ (hash >> 16);
		}
	}

	private static Vector3 Direction ( float _degrees )
	{
		float radians = _degrees * Mathf.Deg2Rad;
		return new Vector3(Mathf.Cos(radians), 0f, Mathf.Sin(radians));
	}

	#endregion

	#region Checker wave, rise and sink

	private void SetIntroStart ()
	{
		foreach (Column column in m_columns)
		{
			column.isAnimating = false;
			column.isOpen = false;
			column.y = StartY(column);
		}

		foreach (Plate plate in m_plates)
		{
			plate.isInWave = false;
			plate.SetLift(0f);
			if (plate.voidPlug != null)
			{
				plate.renderer.sharedMaterial = m_floorMaterial != null ? m_floorMaterial : plate.material;
				plate.renderer.enabled = true;
			}
		}

		m_pendingDust.Clear();
		m_nextDust = 0;
		m_isShakePending = false;
		m_isBuried = true;
		m_isDirty = true;
	}

	private void SetFinalState ()
	{
		foreach (Column column in m_columns)
		{
			column.isAnimating = false;
			column.isOpen = column.IsVoid;
			column.y = FinalY(column);
		}

		foreach (Plate plate in m_plates)
		{
			plate.isInWave = false;
			plate.SetLift(0f);
			if (plate.voidPlug != null)
				OpenPlate(plate);
		}

		m_isBuried = false;
		m_isDirty = true;
	}

	private static void OpenPlate ( Plate _plate )
	{
		_plate.isInWave = false;
		_plate.SetLift(0f);
		_plate.renderer.sharedMaterial = _plate.material;
		_plate.renderer.enabled = false;
	}

	private void PlayRise ( bool _shake, float _delay, HashSet<Tile> _lateTiles, float _lateDelay )
	{
		SetIntroStart();
		float checkerStart = Time.time + k_riseLeadIn;
		StartCheckerWave(checkerStart);
		m_isBuried = false;

		float waveStart = checkerStart + _delay;
		float waveLength = Schedule(_lateTiles, _lateDelay);
		Curve curve = RiseCurve();
		foreach (Column column in m_columns)
		{
			if (column.IsVoid || IsStanding(column))
				Animate(column, FinalY(column), waveStart + column.when, column.riseDuration, curve);
		}

		if (m_settings.dustPool != null)
		{
			foreach (Tile tile in m_waveTiles)
			{
				if (tile.IsVisible && (tile.GroundType == TileGroundType.Void || IsAlive(tile)))
					m_pendingDust.Add((waveStart + m_tileDelays[tile], tile));
			}

			m_pendingDust.Sort((_a, _b) => _a.time.CompareTo(_b.time));
		}

		m_isShakePending = _shake;
		m_shakeTime = waveStart;
		m_shakeDuration = waveLength;
	}

	private void StartCheckerWave ( float _startTime )
	{
		if (m_plates.Count == 0)
			return;

		HashSet<Tile> occupiedTiles = GetVisiblyOccupiedTiles();
		TileCoordinates origin = GetClosestPlate(m_settings.order == PylonWallSettings.RiseOrder.FromPlayers ? GetPlayersCenter() : m_gridCenter).tile.coordinates;
		int lastRing = 1;
		foreach (Plate plate in m_plates)
			lastRing = Mathf.Max(lastRing, origin.DistanceTo(plate.tile.coordinates));

		foreach (Plate plate in m_plates)
		{
			if (occupiedTiles.Contains(plate.tile))
				continue;

			TileCoordinates coordinates = plate.tile.coordinates;
			bool isLow = ((coordinates.OffsetX + coordinates.OffsetZ) & 1) == 0;
			plate.waveStart = _startTime + m_settings.checkerSpread * origin.DistanceTo(coordinates) / lastRing;
			plate.peak = m_settings.checkerHeight * (isLow ? m_settings.checkerLowRatio : 1f);
			plate.isInWave = plate.peak > 0f;
			m_isCheckerWaveRunning |= plate.isInWave;
		}
	}

	private Plate GetClosestPlate ( Vector3 _position )
	{
		Plate closest = m_plates[0];
		foreach (Plate plate in m_plates)
		{
			if (PlanarDistance(plate.tile.transform.localPosition, _position) < PlanarDistance(closest.tile.transform.localPosition, _position))
				closest = plate;
		}

		return closest;
	}

	private static HashSet<Tile> GetVisiblyOccupiedTiles ()
	{
		HashSet<Tile> occupiedTiles = new();
		if (GameManager.Instance == null)
			return occupiedTiles;

		foreach (EntityAnchor anchor in GameManager.Instance.PlayersEntityAnchor)
		{
			foreach (Entity entity in anchor.Entities)
			{
				Tile tile = entity != null && entity.IsShownToLocalPlayer ? entity.Displacement.Coordinates.GetTile() : null;
				if (tile != null)
					occupiedTiles.Add(tile);
			}
		}

		return occupiedTiles;
	}

	private void UpdateCheckerWave ( float _now )
	{
		if (!m_isCheckerWaveRunning)
			return;

		float dropTime = m_settings.checkerRiseDuration + m_settings.checkerHoldDuration;
		m_isCheckerWaveRunning = false;
		foreach (Plate plate in m_plates)
		{
			m_isCheckerWaveRunning |= plate.isInWave;
			if (!plate.isInWave || _now < plate.waveStart)
				continue;

			float time = _now - plate.waveStart;
			float rise = 1f - Mathf.Clamp01(time / m_settings.checkerRiseDuration);
			float drop = Mathf.Clamp01((time - dropTime) / m_settings.checkerDropDuration);
			plate.SetLift(plate.peak * (time < dropTime ? 1f - rise * rise * rise : 1f - drop * drop));
			plate.isInWave = drop < 1f;
		}
	}

	private static void OpenVoid ( Column _plug )
	{
		_plug.fromY += _plug.plate.Lift;
		_plug.isOpen = true;
		OpenPlate(_plug.plate);
	}

	private float Schedule ( HashSet<Tile> _lateTiles = null, float _lateDelay = 0f )
	{
		ComputeTileDelays();
		HashSet<Tile> lateTiles = _lateTiles ?? new();
		foreach (Tile tile in m_waveTiles)
		{
			if (lateTiles.Contains(tile))
				m_tileDelays[tile] = _lateDelay;
		}

		float motionScale = m_settings.motion switch
		{
			PylonWallSettings.RiseMotion.Heavy => 1.25f,
			PylonWallSettings.RiseMotion.Piston => 1.7f,
			_ => 1f
		};

		float total = 0f;
		foreach (Column column in m_columns)
		{
			bool isLate = System.Array.Exists(column.deps, lateTiles.Contains);
			float baseDelay = 0f;
			foreach (Tile tile in column.deps)
				baseDelay += m_tileDelays[tile];

			column.when = (isLate ? _lateDelay : baseDelay / column.deps.Length) + KindOffset(column);
			column.riseDuration = m_settings.columnDuration * motionScale * (0.8f + 0.18f * Mathf.Min(2.5f, column.height));
			if (!isLate)
				total = Mathf.Max(total, column.when + column.riseDuration);
		}

		return total;
	}

	private float KindOffset ( Column _column )
	{
		return _column.kind switch
		{
			Kind.Satellite => _column.jitter * 0.1f,
			Kind.Main => 0.08f + _column.jitter * 0.06f,
			Kind.Top => 0.1f + m_settings.columnDuration * 0.55f + _column.jitter * 0.06f,
			_ => 0.04f + _column.jitter * 0.16f
		};
	}

	private void ComputeTileDelays ()
	{
		m_tileDelays.Clear();
		Vector3 playersCenter = GetPlayersCenter();
		switch (m_settings.order)
		{
			case PylonWallSettings.RiseOrder.Random:
				Rng rng = new(Hash(m_settings.seed, 31, 5));
				foreach (Tile tile in m_waveTiles)
					m_tileDelays[tile] = rng.Next();
				break;

			case PylonWallSettings.RiseOrder.WallByWall:
				AssignWallByWallDelays(playersCenter);
				break;

			default:
				Vector3 origin = m_settings.order == PylonWallSettings.RiseOrder.FromCenter ? m_gridCenter : playersCenter;
				foreach (Tile tile in m_waveTiles)
					m_tileDelays[tile] = PlanarDistance(tile.transform.localPosition, origin);
				break;
		}

		float lowest = float.MaxValue;
		float highest = float.MinValue;
		foreach (float delay in m_tileDelays.Values)
		{
			lowest = Mathf.Min(lowest, delay);
			highest = Mathf.Max(highest, delay);
		}

		float span = m_settings.waveSpread * (m_settings.order == PylonWallSettings.RiseOrder.WallByWall ? 1.8f : 1f);
		foreach (Tile tile in m_waveTiles)
			m_tileDelays[tile] = highest > lowest ? (m_tileDelays[tile] - lowest) / (highest - lowest) * span : 0f;
	}

	private void AssignWallByWallDelays ( Vector3 _origin )
	{
		HashSet<Tile> waveTiles = new(m_waveTiles);
		HashSet<Tile> grouped = new();
		List<(float distance, Tile start, HashSet<Tile> tiles)> groups = new();
		foreach (Tile tile in m_waveTiles)
		{
			if (grouped.Contains(tile))
				continue;

			HashSet<Tile> group = GridManager.GetConnectedTiles(new[] { tile }, waveTiles);
			grouped.UnionWith(group);

			Tile start = tile;
			foreach (Tile member in group)
			{
				if (PlanarDistance(member.transform.localPosition, _origin) < PlanarDistance(start.transform.localPosition, _origin))
					start = member;
			}
			groups.Add((PlanarDistance(start.transform.localPosition, _origin), start, group));
		}

		groups.Sort((_a, _b) => _a.distance.CompareTo(_b.distance));

		float slot = 0f;
		foreach ((float distance, Tile start, HashSet<Tile> tiles) group in groups)
		{
			Dictionary<Tile, int> depths = new() { [group.start] = 0 };
			Queue<Tile> frontier = new();
			frontier.Enqueue(group.start);
			int deepest = 0;
			while (frontier.Count > 0)
			{
				Tile current = frontier.Dequeue();
				m_tileDelays[current] = slot + depths[current];
				deepest = Mathf.Max(deepest, depths[current]);
				foreach (Tile neighbor in current.Neighbors)
				{
					if (neighbor != null && group.tiles.Contains(neighbor) && !depths.ContainsKey(neighbor))
					{
						depths[neighbor] = depths[current] + 1;
						frontier.Enqueue(neighbor);
					}
				}
			}

			slot += deepest + 1.5f;
		}
	}

	private Vector3 GetPlayersCenter ()
	{
		Vector3 sum = Vector3.zero;
		int count = 0;
		if (GameManager.Instance != null)
		{
			foreach (Entity entity in GameManager.Instance.PlayersEntityAnchor[0].Entities)
			{
				if (entity == null)
					continue;

				sum += transform.InverseTransformPoint(entity.transform.position);
				count++;
			}
		}

		return count > 0 ? sum / count : m_gridCenter;
	}

	private static float PlanarDistance ( Vector3 _a, Vector3 _b ) => Vector2.Distance(new Vector2(_a.x, _a.z), new Vector2(_b.x, _b.z));

	private Curve RiseCurve ()
	{
		return m_settings.motion switch
		{
			PylonWallSettings.RiseMotion.Heavy => Curve.Heavy,
			PylonWallSettings.RiseMotion.Piston => Curve.Piston,
			_ => Curve.Spring
		};
	}

	private void RefreshStanding ()
	{
		float now = Time.time;
		foreach (Column column in m_columns)
		{
			if (column.IsVoid)
				continue;

			bool isStanding = IsStanding(column);
			float target = FinalY(column);
			if (Mathf.Approximately(column.isAnimating ? column.toY : column.y, target))
				continue;

			if (isStanding)
				Animate(column, target, now + column.jitter * 0.12f, column.riseDuration, RiseCurve());
			else
				Animate(column, target, now + column.jitter * 0.12f, m_settings.sinkDuration * (0.85f + column.jitter * 0.4f), Curve.Sink);
		}

		foreach (Tile tile in m_solidTiles)
		{
			if (!IsAlive(tile) && m_deadTiles.Add(tile))
				SpawnDust(tile);
		}
	}

	private static void Animate ( Column _column, float _toY, float _startTime, float _duration, Curve _curve )
	{
		_column.fromY = _column.y;
		_column.toY = _toY;
		_column.startTime = _startTime;
		_column.duration = Mathf.Max(0.01f, _duration);
		_column.curve = _curve;
		_column.isAnimating = true;
	}

	private static float Evaluate ( Curve _curve, float _progress )
	{
		switch (_curve)
		{
			case Curve.Spring:
				float back = _progress - 1f;
				return back * back * (2.9f * back + 1.9f) + 1f;

			case Curve.Heavy:
				float eased = _progress < 0.5f ? 4f * _progress * _progress * _progress : 1f - Mathf.Pow(2f - 2f * _progress, 3f) * 0.5f;
				return _progress > 0.86f ? eased - 0.035f * Mathf.Sin((_progress - 0.86f) / 0.14f * Mathf.PI) : eased;

			case Curve.Piston:
				if (_progress < 0.32f)
					return Stage(_progress, 0f, 0.32f, 0f, 0.5f);
				if (_progress < 0.42f)
					return 0.5f;
				if (_progress < 0.7f)
					return Stage(_progress, 0.42f, 0.7f, 0.5f, 0.82f);
				if (_progress < 0.78f)
					return 0.82f;
				return Stage(_progress, 0.78f, 1f, 0.82f, 1f);

			default:
				return _progress * _progress * _progress;
		}
	}

	private static float Stage ( float _progress, float _from, float _to, float _fromValue, float _toValue )
	{
		float local = Mathf.Clamp01((_progress - _from) / (_to - _from));
		return _fromValue + (_toValue - _fromValue) * (1f - (1f - local) * (1f - local));
	}

	private void SpawnDust ( Tile _tile )
	{
		if (m_settings.dustPool != null)
			m_settings.dustPool.Get(_tile.transform.position, Quaternion.identity);
	}

	#endregion

	#region Rendering

	private void Update ()
	{
		float now = Time.time;
		UpdateCheckerWave(now);

		foreach (Column column in m_columns)
		{
			if (!column.isAnimating || now < column.startTime)
				continue;

			if (column.IsVoid && !column.isOpen)
				OpenVoid(column);

			float progress = (now - column.startTime) / column.duration;
			if (progress >= 1f)
			{
				column.y = column.toY;
				column.isAnimating = false;
			}
			else
				column.y = Mathf.LerpUnclamped(column.fromY, column.toY, Evaluate(column.curve, progress));

			m_isDirty = true;
		}

		while (m_nextDust < m_pendingDust.Count && m_pendingDust[m_nextDust].time <= now)
			SpawnDust(m_pendingDust[m_nextDust++].tile);

		if (m_isShakePending && now >= m_shakeTime)
		{
			m_isShakePending = false;
			if (CameraManager.Instance != null)
				CameraManager.Instance.Shake(m_shakeDuration, m_settings.shakeAmplitude, m_settings.shakeFrequency);
		}

		if (m_isDirty)
		{
			WriteBatches();
			m_isDirty = false;
		}

		RenderBatches();
	}

	private void PrepareRendering ()
	{
		DestroyGeneratedMeshes();
		Mesh shaftMesh = m_settings.shaftMesh != null ? m_settings.shaftMesh : Keep(BuildBandMesh("PylonShaft", 1f, 1f, false));
		Mesh capMesh = m_settings.capMesh != null ? m_settings.capMesh : Keep(BuildBandMesh("PylonCap", k_capTopRadius, m_settings.capHeight, true));

		int[] columnCounts = new int[k_materialCount];
		float tallest = 0f;
		Vector3 min = Vector3.positiveInfinity;
		Vector3 max = Vector3.negativeInfinity;
		foreach (Column column in m_columns)
		{
			columnCounts[column.materialIndex]++;
			if (!column.IsVoid)
				tallest = Mathf.Max(tallest, column.height);
			min = Vector3.Min(min, column.position - Vector3.one * column.radius);
			max = Vector3.Max(max, column.position + Vector3.one * column.radius);
		}

		min.y = Mathf.Min(-tallest - 1f, m_plateTop - m_settings.voidDepth * k_voidOvershoot - 2f * PitWallHeight());
		max.y = tallest * 1.6f + 1f;
		Bounds worldBounds = WorldBounds(m_columns.Count > 0 ? new Bounds((min + max) * 0.5f, max - min) : new Bounds());

		Material wallMaterial = m_settings.wallMaterial;
		Material[] materials =
		{
			wallMaterial,
			m_settings.coverMaterial != null ? m_settings.coverMaterial : wallMaterial,
			m_settings.voidMaterial != null ? m_settings.voidMaterial : wallMaterial,
			m_settings.fixedWallMaterial != null ? m_settings.fixedWallMaterial : wallMaterial
		};

		for (int material = 0; material < k_materialCount; material++)
		{
			RenderParams renderParams = CreateRenderParams(materials[material], worldBounds);
			for (int part = 0; part < 2; part++)
			{
				DrawGroup group = m_groups[material * 2 + part];
				group.renderParams = renderParams;
				group.mesh = part == 0 ? shaftMesh : capMesh;
				group.matrices = new Matrix4x4[columnCounts[material]];
				group.count = 0;
			}
		}

		Material plateMaterial = m_settings.voidMaterial != null ? m_settings.voidMaterial : m_floorMaterial != null ? m_floorMaterial : wallMaterial;
		m_plateCopyParams = new RenderParams(plateMaterial)
		{
			layer = m_plates.Count > 0 ? m_plates[0].renderer.gameObject.layer : m_layer,
			shadowCastingMode = ShadowCastingMode.On,
			receiveShadows = true,
			worldBounds = worldBounds
		};

		DrawGroup pitWallGroup = m_groups[k_pitWallGroup];
		pitWallGroup.renderParams = m_groups[k_voidMaterial * 2].renderParams;
		pitWallGroup.mesh = Keep(BuildQuadMesh());
		pitWallGroup.matrices = BuildPitWalls();
		pitWallGroup.count = pitWallGroup.matrices.Length;
		m_isDirty = true;
	}

	private float PitWallHeight () => m_settings.voidDepth * k_voidOvershoot + m_plateThickness + 0.3f;

	private Matrix4x4[] BuildPitWalls ()
	{
		HashSet<Tile> voidTiles = new();
		foreach (Column plug in m_voidPlugs)
			voidTiles.Add(plug.plate.tile);

		List<Matrix4x4> walls = new();
		Matrix4x4 gridMatrix = transform.localToWorldMatrix;
		float height = PitWallHeight();
		float apothem = m_plateRadius * Mathf.Sqrt(3f) * 0.5f - k_pitWallInset;
		Vector3 scale = new(m_plateRadius * k_pitWallOverlap, height, 1f);
		foreach (Tile tile in voidTiles)
		{
			Vector3 center = tile.transform.localPosition;
			for (int k = 0; k < 6; k++)
			{
				Vector3 direction = Direction(k * 60f);
				if (voidTiles.Contains(NeighborToward(tile, direction)))
					continue;

				Vector3 position = center + direction * apothem + Vector3.up * (m_plateTop - height);
				walls.Add(gridMatrix * Matrix4x4.TRS(position, Quaternion.LookRotation(-direction, Vector3.up), scale));
			}
		}

		return walls.ToArray();
	}

	private static Tile NeighborToward ( Tile _tile, Vector3 _direction )
	{
		foreach (Tile neighbor in _tile.Neighbors)
		{
			if (neighbor == null)
				continue;

			Vector3 offset = neighbor.transform.localPosition - _tile.transform.localPosition;
			offset.y = 0f;
			if (Vector3.Dot(offset.normalized, _direction) > 0.99f)
				return neighbor;
		}

		return null;
	}

	private Bounds WorldBounds ( Bounds _local )
	{
		Bounds world = new(transform.TransformPoint(_local.min), Vector3.zero);
		for (int corner = 0; corner < 8; corner++)
		{
			Vector3 point = new((corner & 1) == 0 ? _local.min.x : _local.max.x, (corner & 2) == 0 ? _local.min.y : _local.max.y, (corner & 4) == 0 ? _local.min.z : _local.max.z);
			world.Encapsulate(transform.TransformPoint(point));
		}

		return world;
	}

	private RenderParams CreateRenderParams ( Material _material, Bounds _worldBounds )
	{
		if (!_material.enableInstancing)
		{
			Debug.LogWarning("PylonWalls: tick « Enable GPU Instancing » on " + _material.name + ", the pylons are drawn with instancing. Turned on for this session.");
			_material.enableInstancing = true;
		}

		return new RenderParams(_material)
		{
			layer = m_layer,
			shadowCastingMode = ShadowCastingMode.On,
			receiveShadows = true,
			worldBounds = _worldBounds
		};
	}

	private void WriteBatches ()
	{
		for (int group = 0; group < k_pitWallGroup; group++)
			m_groups[group].count = 0;

		Matrix4x4 gridMatrix = transform.localToWorldMatrix;
		float capRatio = m_settings.capHeight;
		float bodyHeight = PitWallHeight();
		DrawGroup bodyGroup = m_groups[k_voidMaterial * 2];
		foreach (Column plug in m_voidPlugs)
		{
			if (!plug.isOpen)
				continue;

			float bodyTop = m_plateTop + plug.y - m_plateThickness;
			bodyGroup.matrices[bodyGroup.count++] = gridMatrix * Matrix4x4.TRS(new Vector3(plug.position.x, bodyTop - bodyHeight, plug.position.z), Quaternion.identity, new Vector3(plug.radius, bodyHeight, plug.radius));
		}

		foreach (Column column in m_columns)
		{
			if (column.IsVoid || column.y <= -column.height)
				continue;

			DrawGroup shaftGroup = m_groups[column.materialIndex * 2];
			DrawGroup capGroup = m_groups[column.materialIndex * 2 + 1];
			float capHeight = Mathf.Min(capRatio * column.radius, column.height * 0.4f);
			float shaftHeight = column.height - capHeight;
			Quaternion rotation = Quaternion.Euler(0f, column.rotation, 0f);
			Vector3 basePosition = new(column.position.x, column.y, column.position.z);
			shaftGroup.matrices[shaftGroup.count++] = gridMatrix * Matrix4x4.TRS(basePosition, rotation, new Vector3(column.radius, shaftHeight, column.radius));
			capGroup.matrices[capGroup.count++] = gridMatrix * Matrix4x4.TRS(basePosition + Vector3.up * shaftHeight, rotation, new Vector3(column.radius, capHeight / capRatio, column.radius));
		}
	}

	private void RenderBatches ()
	{
		foreach (DrawGroup group in m_groups)
		{
			for (int start = 0; start < group.count; start += k_batchSize)
				Graphics.RenderMeshInstanced(group.renderParams, group.mesh, 0, group.matrices, Mathf.Min(k_batchSize, group.count - start), start);
		}

		foreach (Column plug in m_voidPlugs)
		{
			if (plug.isOpen)
				Graphics.RenderMesh(m_plateCopyParams, plug.plate.mesh, 0, Matrix4x4.Translate(Vector3.up * plug.y) * plug.plate.transform.localToWorldMatrix);
		}
	}

	private Mesh Keep ( Mesh _mesh )
	{
		m_generatedMeshes.Add(_mesh);
		return _mesh;
	}

	private void DestroyGeneratedMeshes ()
	{
		foreach (Mesh mesh in m_generatedMeshes)
		{
			if (mesh != null)
				Destroy(mesh);
		}

		m_generatedMeshes.Clear();
	}

	private static Mesh BuildQuadMesh ()
	{
		Mesh mesh = new() { name = "PylonPitWall" };
		mesh.SetVertices(new List<Vector3> { new(-0.5f, 0f, 0f), new(0.5f, 0f, 0f), new(0.5f, 1f, 0f), new(-0.5f, 1f, 0f) });
		mesh.SetUVs(0, new List<Vector2> { new(0f, 0f), new(1f, 0f), new(1f, 1f), new(0f, 1f) });
		mesh.SetTriangles(new[] { 0, 1, 2, 0, 2, 3 }, 0);
		mesh.RecalculateNormals();
		mesh.RecalculateBounds();
		return mesh;
	}

	private static Mesh BuildBandMesh ( string _name, float _topRadius, float _height, bool _hasTop )
	{
		List<Vector3> vertices = new();
		List<Vector2> uvs = new();
		List<int> triangles = new();
		for (int k = 0; k < 6; k++)
		{
			int first = vertices.Count;
			Vector3 bottomA = Direction(30f + k * 60f);
			Vector3 bottomB = Direction(30f + (k + 1) * 60f);
			vertices.Add(bottomA);
			vertices.Add(bottomB);
			vertices.Add(bottomB * _topRadius + Vector3.up * _height);
			vertices.Add(bottomA * _topRadius + Vector3.up * _height);
			uvs.Add(new Vector2(0f, 0f));
			uvs.Add(new Vector2(1f, 0f));
			uvs.Add(new Vector2(1f, 1f));
			uvs.Add(new Vector2(0f, 1f));
			triangles.AddRange(new[] { first, first + 3, first + 2, first, first + 2, first + 1 });
		}

		if (_hasTop)
		{
			int center = vertices.Count;
			vertices.Add(Vector3.up * _height);
			uvs.Add(new Vector2(0.5f, 0.5f));
			for (int k = 0; k < 6; k++)
			{
				Vector3 corner = Direction(30f + k * 60f) * _topRadius;
				vertices.Add(corner + Vector3.up * _height);
				uvs.Add(new Vector2(0.5f + corner.x * 0.5f, 0.5f + corner.z * 0.5f));
			}

			for (int k = 0; k < 6; k++)
				triangles.AddRange(new[] { center, center + 1 + (k + 1) % 6, center + 1 + k });
		}

		Mesh mesh = new() { name = _name };
		mesh.SetVertices(vertices);
		mesh.SetUVs(0, uvs);
		mesh.SetTriangles(triangles, 0);
		mesh.RecalculateNormals();
		mesh.RecalculateBounds();
		return mesh;
	}

	#endregion
}
