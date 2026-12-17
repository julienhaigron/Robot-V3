using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Sirenix.OdinInspector;
using System;
using System.Linq;


#if UNITY_EDITOR
using UnityEditor;
#endif

public class GridManager : Singleton<GridManager>
{
	[SerializeField, HideInInspector] private Tile[] m_tiles;
	public Tile[] Tiles => m_tiles;

	public bool TryGetTileBounds ( out Bounds _bounds )
	{
		_bounds = default;
		bool hasBounds = false;

		if (m_tiles == null)
			return false;

		foreach (Tile tile in m_tiles)
		{
			if (tile == null)
				continue;

			if (hasBounds)
				_bounds.Encapsulate(tile.transform.position);
			else
				_bounds = new Bounds(tile.transform.position, Vector3.zero);
			hasBounds = true;
		}

		return hasBounds;
	}

	[SerializeField] private int m_height;
	public int Height => m_height;
	[SerializeField] private int m_width;
	public int Width => m_width;

	public class PlayerVisionRangeInfo
	{
		public readonly Dictionary<Entity, EntityVision> entitiesVisionRange = new();
		public readonly Dictionary<Entity, Tile> lastKnownEnemyPositions = new();
	}

	public class EntityVision
	{
		public readonly HashSet<Tile> opticTiles;
		public readonly HashSet<Tile> closeTiles;
		public readonly HashSet<Tile> senseTiles;
		public readonly NeuronalMembraneEquipmentData.VisionTypes sense;

		public EntityVision ( HashSet<Tile> _opticTiles, HashSet<Tile> _closeTiles, HashSet<Tile> _senseTiles, NeuronalMembraneEquipmentData.VisionTypes _sense )
		{
			opticTiles = _opticTiles;
			closeTiles = _closeTiles;
			senseTiles = _senseTiles;
			sense = _sense;
		}
	}

	private static readonly HashSet<Tile> s_noTiles = new();
	private Dictionary<int, PlayerVisionRangeInfo> m_entitiesVisions = new();
	public Dictionary<int, PlayerVisionRangeInfo> EntitiesVisions => m_entitiesVisions;

	private bool m_wasWallDestroyedThisRound;
	public bool WasWallDestroyedThisRound => m_wasWallDestroyedThisRound;

	private readonly Dictionary<(int, int, int), List<Tile>> m_curvedShotReachCache = new();
	private int m_curvedShotReachCacheFrame = -1;
	private int m_curvedShotReachCacheVersion = -1;
	private int m_lineOfSightVersion;

	private List<HashSet<Tile>> m_controlPoints = new();
	public List<HashSet<Tile>> ControlPoints => m_controlPoints;
	private List<HashSet<Tile>>[] m_commPoints = { new(), new() };
	public List<HashSet<Tile>> GetCommPoints ( int _playerID ) => m_commPoints[_playerID];

	[SerializeField] private GridData m_gridData;
	public GridData GridData
	{
		get
		{
			if (m_gridData == null)
			{
				Debug.LogError("Missing GridData ScriptableObject in the GridManager of this scene");
				return null;
			}
			else
				return m_gridData;
		}
	}

	public void LoadGrid ( bool _isEditorMode = false )
	{
		//GenerateGrid(_data.height, _data.width);

		m_entitiesVisions.Clear();
		m_entitiesVisions.Add(0, new());
		m_entitiesVisions.Add(1, new());
		HashSet<Tile> controlPointTiles = new();
		HashSet<Tile>[] commPointTiles = { new(), new() };
		MissionData mission = null;
		if (!_isEditorMode)
		{
			GameManager.Instance.PlayersEntityAnchor[0].Clear();
			GameManager.Instance.PlayersEntityAnchor[1].Clear();
			mission = GameManager.Instance.CurrentMission;
		}
		bool isSabotageMatch = mission != null && mission.type == MissionData.MissionType.Sabotage;

		for (int i = 0; i < m_tiles.Length; i++)
		{
			TileGroundType groundType = GridData.tiles[i].groundType;

			if (_isEditorMode)
			{
#if UNITY_EDITOR
				m_tiles[i].SetGroundType(groundType);
				if (groundType == TileGroundType.Wall || groundType == TileGroundType.Cover)
				{
					m_tiles[i].SetupWall(GridData.tiles[i].wallType, GridData.tiles[i].orientation, groundType == TileGroundType.Cover);
				}
				else if (m_tiles[i].Wall != null && (groundType == TileGroundType.Wall || groundType == TileGroundType.Cover))
				{
					m_tiles[i].RemoveWall();
				}
#endif
			}
			else
			{
				m_tiles[i].SetActiveFOW(NeuronalMembraneEquipmentData.VisionTypes.Optic, true);

				if (mission != null && IsUnusedObjective(groundType, mission.type))
				{
					m_tiles[i].ClearObjective();
					groundType = TileGroundType.Empty;
				}
				else if (groundType == TileGroundType.Wall || groundType == TileGroundType.Cover)
					ApplyWallDurability(m_tiles[i], GridData.tiles[i].wallDurability);

				if (groundType == TileGroundType.StaticPlayerSpawn || groundType == TileGroundType.DynamicPlayerSpawn)
					GameManager.Instance.PlayersEntityAnchor[0].AddSpawn(m_tiles[i].coordinates, true, groundType == TileGroundType.StaticPlayerSpawn);
				else if (groundType == TileGroundType.StaticEnemySpawn || groundType == TileGroundType.DynamicEnemySpawn)
					GameManager.Instance.PlayersEntityAnchor[1].AddSpawn(m_tiles[i].coordinates, false, groundType == TileGroundType.StaticEnemySpawn);
				else if (groundType == TileGroundType.PlayerStructure || groundType == TileGroundType.EnemyStructure)
				{
					GameManager.Instance.PlayersEntityAnchor[groundType == TileGroundType.PlayerStructure ? 0 : 1].AddStructure(m_tiles[i]);
					if (isSabotageMatch)
						m_tiles[i].SetupSabotagePoint(GameConfig.current.game.sabotagePointHealth, GameAssets.current.game.sabotagePointVisual);
				}
				else if (groundType == TileGroundType.Zone)
					GameManager.Instance.PlayersEntityAnchor[0].AddZone(m_tiles[i]);
				/*else if (groundType == TileGroundType.EnemyZone)
					GameManager.Instance.PlayersEntityAnchor[1].AddZone(m_tiles[i]);*/
				else if (groundType == TileGroundType.ControlPoint)
					controlPointTiles.Add(m_tiles[i]);
				else if (groundType == TileGroundType.PlayerCommPoint)
					commPointTiles[0].Add(m_tiles[i]);
				else if (groundType == TileGroundType.EnemyCommPoint)
					commPointTiles[1].Add(m_tiles[i]);
			}

		}

		m_controlPoints = GroupAdjacentTiles(controlPointTiles);
		m_commPoints = new[] { GroupAdjacentTiles(commPointTiles[0]), GroupAdjacentTiles(commPointTiles[1]) };

		if (!_isEditorMode)
			PylonWalls.Build(this);

		FogOfWarRenderer.Instance.ConfigureTopDownFogCamera();
	}

	private static bool IsUnusedObjective ( TileGroundType _groundType, MissionData.MissionType _type ) => _groundType switch
	{
		TileGroundType.Zone => _type != MissionData.MissionType.DefenseDeZone,
		TileGroundType.ControlPoint => _type != MissionData.MissionType.ControleDePoint,
		TileGroundType.PlayerCommPoint or TileGroundType.EnemyCommPoint => _type != MissionData.MissionType.Construction,
		TileGroundType.PlayerStructure or TileGroundType.EnemyStructure => _type != MissionData.MissionType.Sabotage,
		_ => false
	};

	private static void ApplyWallDurability ( Tile _tile, GridData.WallDurability _durability )
	{
		if (_tile.Wall == null)
			return;

		if (_durability == GridData.WallDurability.Fixed)
			_tile.Wall.SetFixed();
		else if (_durability == GridData.WallDurability.Breakable)
			_tile.Wall.SetHealth(_tile.GroundType == TileGroundType.Cover ? GameConfig.current.game.coverHealth : GameConfig.current.game.breakableWallHealth);
	}

	private static List<HashSet<Tile>> GroupAdjacentTiles ( HashSet<Tile> _tiles )
	{
		List<HashSet<Tile>> groups = new();
		HashSet<Tile> grouped = new();
		foreach (Tile start in _tiles)
		{
			if (grouped.Contains(start))
				continue;

			HashSet<Tile> group = GetConnectedTiles(new[] { start }, _tiles);
			grouped.UnionWith(group);
			groups.Add(group);
		}

		return groups;
	}

	public static HashSet<Tile> GetConnectedTiles ( IEnumerable<Tile> _starts, HashSet<Tile> _allowedTiles )
	{
		HashSet<Tile> reached = new(_starts);
		Queue<Tile> frontier = new(reached);
		while (frontier.Count > 0)
		{
			foreach (Tile neighbor in frontier.Dequeue().Neighbors)
			{
				if (neighbor != null && _allowedTiles.Contains(neighbor) && reached.Add(neighbor))
					frontier.Enqueue(neighbor);
			}
		}

		return reached;
	}

	public bool AreCommPointsLinked ( int _playerID, IEnumerable<Tile> _cableTiles )
	{
		List<HashSet<Tile>> commPoints = m_commPoints[_playerID];
		if (commPoints.Count < 2)
			return false;

		HashSet<Tile> network = new(_cableTiles);
		foreach (HashSet<Tile> commPoint in commPoints)
			network.UnionWith(commPoint);

		HashSet<Tile> reached = GetConnectedTiles(commPoints[0], network);
		return commPoints.All(commPoint => commPoint.Overlaps(reached));
	}

	#region Editor
#if UNITY_EDITOR

	//public bool isGroundBrushSelected = false;
	public TileGroundType currentGroundBrushSelected;

	public void GenerateGrid ()
	{
		m_tiles = new Tile[GridData.height * GridData.width];
		m_height = GridData.height;
		m_width = GridData.width;

		for (int i = transform.childCount; i > 0; --i)
			DestroyImmediate(transform.GetChild(0).gameObject);

		for (int z = 0, i = 0; z < m_gridData.height; z++)
		{
			for (int x = 0; x < m_gridData.width; x++)
			{
				CreateTile(x, z, i, GridData.tiles.Length > i ? GridData.tiles[i] : null);
				i++;
			}
		}

		UnityEditor.EditorUtility.SetDirty(this);
		//InitFOW();
	}

	public void EmptyGridTypesInScene ()
	{
		foreach (Tile tile in m_tiles)
		{
			tile.SetGroundType(TileGroundType.Empty);
			tile.RemoveWall();
		}
	}

	private void CreateTile ( int _x, int _z, int _i, GridData.TileData _data = null )
	{
		Vector3 position;
		position.x = (_x + _z * 0.5f - _z / 2) * (Tile.innerRadius * 2f);
		position.y = 0f;
		position.z = _z * (Tile.outerRadius * 1.5f);

		Tile newTile = PrefabUtility.InstantiatePrefab(GameAssets.current.game.baseTile) as Tile;
		m_tiles[_i] = newTile;

		newTile.gameObject.name = "Tile " + _x + "." + _z;
		newTile.transform.SetParent(transform, false);
		newTile.transform.localPosition = position;
		newTile.Init(_x, _z, _data);
		newTile.coordinates = TileCoordinates.FromOffsetCoordinates(_x, _z, _i);

		if (_x > 0)
		{
			newTile.SetNeighbor(HexDirection.W, m_tiles[_i - 1]);
		}
		if (_z > 0)
		{
			if ((_z & 1) == 0)
			{
				newTile.SetNeighbor(HexDirection.SE, m_tiles[_i - m_width]);
				if (_x > 0)
				{
					newTile.SetNeighbor(HexDirection.SW, m_tiles[_i - m_width - 1]);
				}
			}
			else
			{
				newTile.SetNeighbor(HexDirection.SW, m_tiles[_i - m_width]);
				if (_x < m_width - 1)
				{
					newTile.SetNeighbor(HexDirection.SE, m_tiles[_i - m_width + 1]);
				}
			}
		}

		UnityEditor.EditorUtility.SetDirty(newTile);
	}

	public void SaveGrid ()
	{
		GridData.TileData[] previousTiles = GridData.tiles ?? Array.Empty<GridData.TileData>();
		GridData.height = m_height;
		GridData.width = m_width;
		GridData.tiles = new GridData.TileData[m_tiles.Length];

		for (int i = 0; i < m_tiles.Length; i++)
		{
			GridData.tiles[i] = new GridData.TileData
				(m_tiles[i].GroundType,
				m_tiles[i].GroundType == TileGroundType.Wall || m_tiles[i].GroundType == TileGroundType.Cover ? m_tiles[i].Wall.Type : Wall.WallType.VerticalStrait,
				m_tiles[i].GroundType == TileGroundType.Wall || m_tiles[i].GroundType == TileGroundType.Cover ? m_tiles[i].Wall.Orientation : 0,
				i < previousTiles.Length ? previousTiles[i].wallDurability : GridData.WallDurability.Baked);
		}

		EditorUtility.SetDirty(m_gridData);
	}

	[Button]
	public void FixTiles ()
	{
		int counter = 0;
		foreach (Tile tile in m_tiles)
		{
			GridData.TileData tileData = m_gridData.tiles[counter++];

			if (tile.GroundType != TileGroundType.Wall && tile.GroundType != TileGroundType.Cover)
			{
				tile.RemoveWall();
			}
			else if (tile.GroundType == TileGroundType.Wall || tile.GroundType == TileGroundType.Cover)
			{
				if (tile.Wall != null && tile.WallPartsParent.childCount > 0)
				{
					for (int i = tile.WallPartsParent.childCount - 1; i >= 0; i--)
					{
						DestroyImmediate(tile.WallPartsParent.GetChild(i).gameObject);
					}
				}
				tile.SetupWall(tileData.wallType, tileData.orientation, tile.GroundType == TileGroundType.Cover);
			}

			EditorUtility.SetDirty(tile);
		}
	}

#endif
	#endregion

	public override void Awake ()
	{
		base.Awake();
		//InputManager.onTileSelected += OnTileSelected;
		Wall.onAnyWallDestruct += OnWallDestruction;
		EntityDisplacementPlugin.onAnyEntityMovement += OnEntityMovement;
		EntityDisplacementPlugin.onAnyEntitySpawn += OnNewEntity;
		EntityEquipmentPlugin.onAnyEntityDeath += OnEntityDeath;
		TurnManager.onEndInputPhase += OnEndInputPhase;
	}

	private void OnEndInputPhase ()
	{
		m_wasWallDestroyedThisRound = false;
	}

	private void OnDestroy ()
	{
		//InputManager.onTileSelected -= OnTileSelected;
		Wall.onAnyWallDestruct -= OnWallDestruction;
		EntityDisplacementPlugin.onAnyEntityMovement -= OnEntityMovement;
		EntityDisplacementPlugin.onAnyEntitySpawn -= OnNewEntity;
		EntityEquipmentPlugin.onAnyEntityDeath -= OnEntityDeath;
		TurnManager.onEndInputPhase -= OnEndInputPhase;
	}

	#region Utils

	public List<Tile> GetPath ( Tile _from, Tile _to, bool _isThisTurn, bool _ignoreObstacles = false, Entity _movingEntity = null, bool _canTraverseAllies = false, bool _canEndOnOccupiedTile = true )
	{
		BFS(_from, _to: _to, _isThisTurn: _isThisTurn, _ignoreObstacles: _ignoreObstacles, _movingEntity: _movingEntity, _canTraverseAllies: _canTraverseAllies, _canEndOnOccupiedTile: _canEndOnOccupiedTile);

		if (_to.Distance == int.MaxValue && _movingEntity != null && _movingEntity.IsBotControlled)
			BFS(_from, _to: _to, _isThisTurn: _isThisTurn, _ignoreObstacles: _ignoreObstacles, _movingEntity: _movingEntity, _canTraverseAllies: _canTraverseAllies
				, _canEndOnOccupiedTile: _canEndOnOccupiedTile, _avoidAlliedMines: false);

		if (_to.Distance == int.MaxValue)
			return null;

		List<Tile> path = new();
		path.Add(_to);

		Tile current = _to;
		int lastDirection = -1;

		while (current.Distance > 0)
		{
			Tile next = null;
			int nextDirection = -1;
			int bestDistance = current.Distance;

			for (int i = 0; i < 6; i++)
			{
				int direction = lastDirection < 0 ? i : (lastDirection + i) % 6;
				Tile neighbor = current.GetNeighbor((HexDirection)direction);

				if (neighbor == null || neighbor.Distance >= bestDistance)
					continue;

				next = neighbor;
				nextDirection = direction;
				bestDistance = neighbor.Distance;
			}

			if (next == null)
				break;

			path.Add(next);
			current = next;
			lastDirection = nextDirection;
		}

		return path;
	}

	public List<Entity> GetEntitiesInRange ( Tile _from, int _maxDist )
	{
		List<Entity> entitiesInRange = new();
		foreach (Tile tile in GetTilesInVisionRange(_from, 0, _maxDist, false, true, true))
		{
			Entity entity = tile.GetCurrentEntity();
			if (entity != null && !entity.Equipment.IsDead && !entitiesInRange.Contains(entity))
				entitiesInRange.Add(entity);
		}

		return entitiesInRange;
	}

	public int[] GetWalkDistances ( Tile _from, int _ownerID, int _maxSteps = -1 )
	{
		int[] distances = new int[m_tiles.Length];
		for (int i = 0; i < distances.Length; i++)
			distances[i] = -1;

		if (_from == null)
			return distances;

		distances[_from.coordinates.ID] = 0;
		Queue<Tile> frontier = new();
		frontier.Enqueue(_from);
		while (frontier.Count > 0)
		{
			Tile current = frontier.Dequeue();
			int next = distances[current.coordinates.ID] + 1;
			if (_maxSteps >= 0 && next > _maxSteps)
				continue;

			foreach (Tile neighbor in current.Neighbors)
			{
				if (neighbor == null || distances[neighbor.coordinates.ID] >= 0 || neighbor.IsObstacle(true))
					continue;

				distances[neighbor.coordinates.ID] = next;
				Entity occupant = neighbor.GetEntity(true);
				if (occupant == null || occupant.IsAlliedTo(_ownerID))
					frontier.Enqueue(neighbor);
			}
		}

		return distances;
	}

	/*public List<Tile> GetTilesInVisionRange ( Tile _from, int _minDist, int _maxDist, bool _ignoreObstacles, bool _isThisTurn, bool _applyVisibilityChanges )
	{
		List<Tile> tilesInRange = new();
		TileCoordinates origin = _from.coordinates;
		for (int x = -_maxDist; x <= _maxDist; x++)
		{
			for (int y = Mathf.Max(-_maxDist, -x - _maxDist); y <= Mathf.Min(_maxDist, -x + _maxDist); y++)
			{
				int z = -x - y;

				int dist = Mathf.Max(Mathf.Abs(x), Mathf.Abs(y), Mathf.Abs(z));
				if (dist < _minDist)
					continue;

				TileCoordinates coord = new TileCoordinates(origin.X + x, origin.Z + z, -1);
				Tile tile = coord.GetTile();
				if (tile == null)
					continue;
				if (tile == _from)
				{
					tilesInRange.Add(tile);
					continue;
				}
				bool visible = _ignoreObstacles || (_applyVisibilityChanges ? IsVisionLineClear(_from, tile, _isThisTurn) : tile.IsVisible);
				if (visible)
					tilesInRange.Add(tile);
			}
		}
		return tilesInRange;
	}
*/

	public List<Tile> GetTilesInVisionRange ( Tile _from, int _minDist, int _maxDist, bool _ignoreObstacles, bool _isThisTurn, bool _applyVisibilityChanges )
	{
		List<Tile> tilesInRange = new();
		TileCoordinates origin = _from.coordinates;

		Dictionary<Tile, bool> visibilityCache = new() { [_from] = true };

		for (int dist = 0; dist <= _maxDist; dist++)
		{
			for (int x = -dist; x <= dist; x++)
			{
				for (int y = Mathf.Max(-dist, -x - dist); y <= Mathf.Min(dist, -x + dist); y++)
				{
					int z = -x - y;
					if (Mathf.Max(Mathf.Abs(x), Mathf.Abs(y), Mathf.Abs(z)) != dist)
						continue;

					TileCoordinates coord = new TileCoordinates(origin.X + x, origin.Z + z, -1);
					Tile tile = coord.GetTile();
					if (tile == null) continue;

					bool visible;
					if (tile == _from || _ignoreObstacles)
						visible = true;
					else if (!_applyVisibilityChanges)
						visible = tile.IsVisible;
					else
					{
						// Tuile parente sur la ligne origine -> tile, � distance dist-1
						float t = (dist - 1f) / dist;
						TileCoordinates parentCoord = CubeRound(CubeLerp(origin, coord, t));
						Tile parentTile = parentCoord.GetTile();

						bool parentVisible = parentTile != null
							&& visibilityCache.TryGetValue(parentTile, out bool pv) && pv;
						bool parentSeeThrough = parentTile == _from || (parentTile != null && parentTile.CanSeeThrough());

						visible = parentVisible && parentSeeThrough;
					}

					visibilityCache[tile] = visible;

					if (dist >= _minDist && visible)
						tilesInRange.Add(tile);
				}
			}
		}
		return tilesInRange;
	}

	public List<Tile> GetTilesInAoERange ( EntityActionData.AOEType _type, Entity _caster, Tile _from, Tile _targetTile, int _minDistance, int _maxDistance, int _extraValue, bool _isThisTurn = false, int _orientation = -1, Func<Tile, Entity> _entityOnTile = null )
	{
		List<Tile> tilesInRange = new();
		int orientation = _orientation < 0 ? _caster.Displacement.CurrentOrientation : _orientation;

		switch (_type)
		{
			case EntityActionData.AOEType.Circle:

				tilesInRange.AddRange(GetTilesInVisionRange(_from, _minDistance, _maxDistance, true, _isThisTurn, false));
				break;
			case EntityActionData.AOEType.Ray:

				tilesInRange.AddRange(GetTilesInRay(_from, _targetTile, _isThisTurn, false));
				break;
			case EntityActionData.AOEType.LargeCone:
			case EntityActionData.AOEType.ThinCone:

				tilesInRange.AddRange(GetTilesInCone(_from, _minDistance, _maxDistance, orientation, _type, _isThisTurn));
				break;
			case EntityActionData.AOEType.ThinArc:
			case EntityActionData.AOEType.LargeArc:

				tilesInRange.AddRange(GetTilesInArc(_from, _minDistance, _maxDistance, orientation, true, _type == EntityActionData.AOEType.LargeArc, _isThisTurn));
				break;
			case EntityActionData.AOEType.Chain:
				Func<Tile, Entity> entityOn = _entityOnTile ?? (tile => tile.TryGetEntity(_isThisTurn, out Entity entity) ? entity : null);
				Entity primaryEntity = _targetTile != null ? entityOn(_targetTile) : null;
				if (primaryEntity != null && !primaryEntity.IsAlliedTo(_caster.OwnerID))
					tilesInRange.Add(_targetTile);

				foreach (Tile tile in GetTilesInVisionRange(_from, _minDistance, _maxDistance, false, _isThisTurn, true))
				{
					if (tilesInRange.Count >= _extraValue + 1)
						break;

					Entity chainedEntity = tile == _targetTile ? null : entityOn(tile);
					if (chainedEntity == null || chainedEntity.IsAlliedTo(_caster.OwnerID) || !IsDetectedBy(_caster.OwnerID, chainedEntity))
						continue;

					tilesInRange.Add(tile);
				}
				break;
		}

		foreach (Tile tile in tilesInRange.ToArray())
		{
			if (_type == EntityActionData.AOEType.Chain && tile == _targetTile)
				continue;

			if (_from.coordinates.DistanceTo(tile.coordinates) < _minDistance)
				tilesInRange.Remove(tile);
		}

		return tilesInRange;
	}

	public HashSet<Tile> GetTilesInArc ( Tile _from, int _minDistance, int _maxDistance, int _orientation, bool _ignoreObstacles, bool _isLargeArc, bool _isThisTurn )
	{
		HashSet<Tile> tilesInRange = new();

		List<Tile> candidates = GetTilesInVisionRange(_from, _minDistance, _maxDistance, _ignoreObstacles, _isThisTurn, false);
		foreach (Tile tile in candidates)
		{
			if (IsInArc(_from, tile, (HexDirection)_orientation, _isLargeArc))
				tilesInRange.Add(tile);
		}

		return tilesInRange;
	}

	public List<Tile> GetTilesInRay ( Tile _from, Tile _to, bool _isThisTurn, bool _isVision )
	{
		List<Tile> tilesInRange = new();

		TileCoordinates a = _from.coordinates;
		TileCoordinates b = _to.coordinates;
		Vector2 origin = new Vector2(_from.transform.position.x, _from.transform.position.z);
		Vector2 destination = new Vector2(_to.transform.position.x, _to.transform.position.z);
		float angle = GetAngleFrom(origin, destination);
		//bool isInSplitLine = (angle - 30f) % 60f == 0f;
		bool isInSplitLine = Mathf.Abs(Mathf.Repeat(angle - 30f, 60f)) < 0.001f;

		int N = a.DistanceTo(b);

		for (int i = 0; i <= N; i++)
		{
			float t = N == 0 ? 0f : (float)i / N;

			CubeF f = CubeLerp(a, b, t);
			TileCoordinates c = CubeRound(f);

			Tile mainTile = c.GetTile();
			if (mainTile == null)
				break;

			tilesInRange.Add(mainTile);

			if ((_isVision ? !mainTile.CanSeeThrough() : mainTile.IsObstacle(_isThisTurn)) && mainTile != _to)
				break;

			if (!isInSplitLine)
				continue;

			float dx = f.x - c.X;
			float dy = f.y - c.Y;
			float dz = f.z - c.Z;
			if (dx == 0 && dy == 0 && dz == 0)
				continue;
			else if (dx == 0f || dy == 0f || dz == 0f)
			{
				TileCoordinates adj = new TileCoordinates(c.X + Mathf.RoundToInt(dx * 2f)
					, c.Z + Mathf.RoundToInt(dz * 2f), -1);
				TryAdd(adj, tilesInRange, _isThisTurn);
			}

		}

		return tilesInRange;
	}

	public CubeF CubeLerp ( TileCoordinates a, TileCoordinates b, float t )
	{
		return new CubeF(
			Mathf.Lerp(a.X, b.X, t),
			Mathf.Lerp(a.Y, b.Y, t),
			Mathf.Lerp(a.Z, b.Z, t)
		);
	}

	public TileCoordinates CubeRound ( CubeF f )
	{
		int rx = Mathf.RoundToInt(f.x);
		int ry = Mathf.RoundToInt(f.y);
		int rz = Mathf.RoundToInt(f.z);

		float dx = Mathf.Abs(rx - f.x);
		float dy = Mathf.Abs(ry - f.y);
		float dz = Mathf.Abs(rz - f.z);

		if (dx > dy && dx > dz)
			rx = -ry - rz;
		else if (dy > dz)
			ry = -rx - rz;
		else
			rz = -rx - ry;

		return new TileCoordinates(rx, rz, -1);
	}

	void TryAdd ( TileCoordinates c, List<Tile> set, bool _isThisTurn )
	{
		Tile t = c.GetTile();
		if (t != null/* && !t.IsObstacle(_isThisTurn)*/)
			set.Add(t);
	}

	public List<Tile> GetTilesInCone ( Tile _from, int _minDistance, int _maxDistance, int _orientation, EntityActionData.AOEType _type, bool _isThisTurn )
	{
		List<Tile> tilesInRange = new();

		Tile origin = _from.Neighbors[_orientation];
		if (origin == null || !IsVisionLineClear(_from, origin, _isThisTurn))
			return tilesInRange;

		List<Tile> previousLine = new();
		previousLine.Add(origin);
		tilesInRange.Add(origin);
		int leftOrientation = _orientation - 1;
		if (leftOrientation < 0)
			leftOrientation += 6;
		int rightOrientation = _orientation + 1;
		if (rightOrientation > 5)
			rightOrientation -= 6;

		int cursor = 0;
		/*if(_type == EntityActionData.ConeType.Thin)
		{
			if (_distance <= 1 || !IsVisionLineClear(_from, origin.Neighbors[_orientation], _isThisTurn))
				return tilesInRange;

			previousLine.Clear();
			previousLine.Add(origin.Neighbors[_orientation]);
			tilesInRange.Add(origin.Neighbors[_orientation]);
			cursor++;
		}*/

		Tile leftestTile = previousLine[0];
		Tile rightestTile = previousLine[^1];
		for (; cursor < _maxDistance - 1; cursor++)
		{
			if (previousLine.Count == 0)
				break;

			List<Tile> newLine = new();

			if (_type == EntityActionData.AOEType.ThinCone)
			{
				if (cursor % 2 == 0)
				{
					if (leftestTile.Neighbors[_orientation] != null && IsVisionLineClear(origin, leftestTile.Neighbors[_orientation], _isThisTurn))
						leftestTile = leftestTile.Neighbors[_orientation];
					if (rightestTile.Neighbors[_orientation] != null && IsVisionLineClear(origin, rightestTile.Neighbors[_orientation], _isThisTurn))
						rightestTile = rightestTile.Neighbors[_orientation];
					foreach (Tile tile in previousLine)
					{
						if (tile.Neighbors[_orientation] != null && IsVisionLineClear(origin, tile.Neighbors[_orientation], _isThisTurn))
							newLine.Add(tile.Neighbors[_orientation]);
					}
				}
				else
				{
					if (leftestTile.Neighbors[leftOrientation] != null && IsVisionLineClear(origin, leftestTile.Neighbors[leftOrientation], _isThisTurn))
					{
						leftestTile = leftestTile.Neighbors[leftOrientation];
						newLine.Add(leftestTile);
					}
					if (rightestTile.Neighbors[rightOrientation] != null && IsVisionLineClear(origin, rightestTile.Neighbors[rightOrientation], _isThisTurn))
					{
						rightestTile = rightestTile.Neighbors[rightOrientation];
						newLine.Add(rightestTile);
					}
					for (int j = 0; j < previousLine.Count; j++)
					{
						if (previousLine[j].Neighbors[_orientation] != null && IsVisionLineClear(origin, previousLine[j].Neighbors[_orientation], _isThisTurn))
						{
							newLine.Add(previousLine[j].Neighbors[_orientation]);
						}
					}
				}
			}
			else
			{
				if (cursor == 0)
				{
					if (previousLine[0].Neighbors[leftOrientation] != null && IsVisionLineClear(origin, previousLine[0].Neighbors[leftOrientation], _isThisTurn))
					{
						newLine.Add(previousLine[0].Neighbors[leftOrientation]);
						leftestTile = previousLine[0].Neighbors[leftOrientation];
					}
					if (previousLine[0].Neighbors[_orientation] != null && IsVisionLineClear(origin, previousLine[0].Neighbors[_orientation], _isThisTurn))
						newLine.Add(previousLine[0].Neighbors[_orientation]);
					if (previousLine[0].Neighbors[rightOrientation] != null && IsVisionLineClear(origin, previousLine[0].Neighbors[rightOrientation], _isThisTurn))
					{
						newLine.Add(previousLine[0].Neighbors[rightOrientation]);
						rightestTile = previousLine[0].Neighbors[rightOrientation];
					}
				}
				else
				{
					Tile leftAnchor = leftestTile.Neighbors[leftOrientation];
					if (leftAnchor != null && IsVisionLineClear(origin, leftAnchor, _isThisTurn))
					{
						newLine.Add(leftAnchor);
						if (leftAnchor.Neighbors[leftOrientation] != null && IsVisionLineClear(origin, leftAnchor.Neighbors[leftOrientation], _isThisTurn))
						{
							leftestTile = leftAnchor.Neighbors[leftOrientation];
							newLine.Add(leftestTile);
						}
						if (leftAnchor.Neighbors[_orientation] != null && IsVisionLineClear(origin, leftAnchor.Neighbors[_orientation], _isThisTurn))
							newLine.Add(leftAnchor.Neighbors[_orientation]);
					}
					Tile rightAnchor = rightestTile.Neighbors[rightOrientation];
					if (rightAnchor != null && IsVisionLineClear(origin, rightAnchor, _isThisTurn))
					{
						newLine.Add(rightAnchor);
						if (rightAnchor.Neighbors[rightOrientation] != null && IsVisionLineClear(origin, rightAnchor.Neighbors[rightOrientation], _isThisTurn))
						{
							rightestTile = rightAnchor.Neighbors[rightOrientation];
							newLine.Add(rightestTile);
						}
						if (rightAnchor.Neighbors[_orientation] != null && IsVisionLineClear(origin, rightAnchor.Neighbors[_orientation], _isThisTurn))
							newLine.Add(rightAnchor.Neighbors[_orientation]);
					}

					foreach (Tile tile in previousLine)
					{
						if (tile.Neighbors[_orientation] != null && IsVisionLineClear(origin, tile.Neighbors[_orientation], _isThisTurn)
							&& !tilesInRange.Contains(tile.Neighbors[_orientation]) && !newLine.Contains(tile.Neighbors[_orientation]))
							newLine.Add(tile.Neighbors[_orientation]);
					}
				}

			}

			tilesInRange.AddRange(newLine);
			previousLine = new(newLine);
		}

		for (int i = tilesInRange.Count - 1; i >= 0; i--)
			if (_from.coordinates.DistanceTo(tilesInRange[i].coordinates) < _minDistance)
				tilesInRange.RemoveAt(i);

		return tilesInRange;
	}

	public HashSet<Tile> GetTilesInVisionCone ( Tile _from, int _minDistance, int _maxDistance, int _orientation, bool _ignoreObstacles, bool _isThisTurn, bool _ignoreVisibility = false )
	{
		HashSet<Tile> result = new();

		List<Tile> candidates = GetTilesInVisionRange(_from, _minDistance, _maxDistance, _ignoreObstacles, _isThisTurn, _ignoreVisibility);

		foreach (Tile tile in candidates)
		{
			if (IsInVisionCone(_from, tile, (HexDirection)_orientation))
				result.Add(tile);
		}

		return result;
	}

	public bool IsInVisionCone ( Tile _origin, Tile _target, HexDirection _facing )
	{
		int dx = _target.coordinates.X - _origin.coordinates.X;
		int dy = _target.coordinates.Y - _origin.coordinates.Y;
		int dz = _target.coordinates.Z - _origin.coordinates.Z;

		var (fx, fy, fz) = TileCoordinates.ForwardVectors[(int)_facing];
		int forward = dx * fx + dy * fy + dz * fz;
		if (forward <= 0)
			return false;

		int distance = Mathf.Max(Mathf.Abs(dx), Mathf.Max(Mathf.Abs(dy), Mathf.Abs(dz)));
		int side = dx * fz - dz * fx;
		int halfWidth = distance / 2;

		return Mathf.Abs(side) <= halfWidth;
	}

	public bool IsVisionLineClear ( Tile from, Tile to, bool isThisTurn )
	{
		TileCoordinates a = from.coordinates;
		TileCoordinates b = to.coordinates;
		int N = a.DistanceTo(b);
		if (N == 0) return true;

		for (int i = 0; i <= N; i++)
		{
			float t = (float)i / N;
			CubeF f = CubeLerp(a, b, t);
			TileCoordinates c = CubeRound(f);
			Tile mainTile = c.GetTile();
			if (mainTile == null)
				return false;
			if (mainTile == to)
				return true; // atteint la cible, rien ne bloque
			if (!mainTile.CanSeeThrough())
				return false;
		}
		return true;
	}

	public bool IsThereBlockingWallBetween ( Tile _from, Tile _to, bool _isThisTurn, out Tile _wallTile )
	{
		_wallTile = null;
		if (_from == null || _to == null)
			return false;

		foreach (Tile tile in GetLineOfSightPath(_from, _to))
		{
			if (!IsShotBlockingWall(tile))
				continue;

			_wallTile = tile;
			return true;
		}

		return false;
	}

	private static bool IsShotBlockingWall ( Tile _tile )
	{
		return (_tile.GroundType == TileGroundType.Wall || _tile.IsSabotagePoint) && _tile.Wall != null && _tile.Wall.Health > 0;
	}

	public List<Tile> GetLineOfSightPath ( Tile _from, Tile _to )
	{
		List<Tile> path = new();
		if (_from == null || _to == null)
			return path;

		TileCoordinates origin = _from.coordinates;
		Tile current = _to;
		int distance = origin.DistanceTo(current.coordinates);
		int guard = 0;

		while (distance > 1 && guard++ < 64)
		{
			float step = (distance - 1f) / distance;
			Tile parent = CubeRound(CubeLerp(origin, current.coordinates, step)).GetTile();
			if (parent == null)
				break;

			int parentDistance = origin.DistanceTo(parent.coordinates);
			if (parentDistance >= distance)
				break;

			path.Add(parent);
			current = parent;
			distance = parentDistance;
		}

		path.Reverse();
		return path;
	}

	public List<Tile> GetShotPath ( Tile _from, Tile _to, Tile _curveTile = null )
	{
		if (_curveTile == null)
			return GetLineOfSightPath(_from, _to);

		List<Tile> path = GetLineOfSightPath(_from, _curveTile);
		path.Add(_curveTile);
		path.AddRange(GetLineOfSightPath(_curveTile, _to));
		return path;
	}

	public bool IsInLineOfSight ( Tile _from, Tile _to, HashSet<Tile> _extraBlockers = null )
	{
		if (_from == null || _to == null)
			return false;

		TileCoordinates origin = _from.coordinates;
		Tile current = _to;
		int distance = origin.DistanceTo(current.coordinates);

		while (distance > 1)
		{
			Tile parent = CubeRound(CubeLerp(origin, current.coordinates, (distance - 1f) / distance)).GetTile();
			if (parent == null || !parent.CanSeeThrough() || origin.DistanceTo(parent.coordinates) != distance - 1
				|| (_extraBlockers != null && _extraBlockers.Contains(parent)))
				return false;

			current = parent;
			distance--;
		}

		return true;
	}

	public void MarkLineOfSightDirty ()
	{
		m_lineOfSightVersion++;
	}

	public IReadOnlyList<Tile> GetTilesInCurvedShotReach ( Tile _from, int _minDistance, int _maxPathLength )
	{
		if (m_curvedShotReachCacheFrame != Time.frameCount || m_curvedShotReachCacheVersion != m_lineOfSightVersion)
		{
			m_curvedShotReachCache.Clear();
			m_curvedShotReachCacheFrame = Time.frameCount;
			m_curvedShotReachCacheVersion = m_lineOfSightVersion;
		}

		(int, int, int) key = (_from.coordinates.ID, _minDistance, _maxPathLength);
		if (!m_curvedShotReachCache.TryGetValue(key, out List<Tile> reach))
		{
			reach = ComputeCurvedShotReach(_from, _minDistance, _maxPathLength);
			m_curvedShotReachCache.Add(key, reach);
		}

		return reach;
	}

	private List<Tile> ComputeCurvedShotReach ( Tile _from, int _minDistance, int _maxPathLength )
	{
		List<Tile> reach = new();
		HashSet<Tile> addedTiles = new();
		TileCoordinates origin = _from.coordinates;
		List<Tile> tilesInSight = GetTilesInVisionRange(_from, 0, _maxPathLength, false, true, true);

		foreach (Tile tile in tilesInSight)
		{
			if (origin.DistanceTo(tile.coordinates) >= _minDistance && addedTiles.Add(tile))
				reach.Add(tile);
		}

		foreach (Tile curveTile in tilesInSight)
		{
			int curveDistance = origin.DistanceTo(curveTile.coordinates);
			if (curveTile == _from || curveDistance >= _maxPathLength || !curveTile.CanSeeThrough())
				continue;

			foreach (Tile tile in GetTilesInVisionRange(curveTile, 1, _maxPathLength - curveDistance, false, true, true))
			{
				if (origin.DistanceTo(tile.coordinates) >= _minDistance && addedTiles.Add(tile))
					reach.Add(tile);
			}
		}

		return reach;
	}

	public bool IsInCurvedShotReach ( Tile _from, Tile _to, int _minDistance, int _maxPathLength )
	{
		if (_from == null || _to == null)
			return false;

		int distance = _from.coordinates.DistanceTo(_to.coordinates);
		if (distance < _minDistance || distance > _maxPathLength)
			return false;

		return IsInLineOfSight(_from, _to) || TryGetCurveTile(_from, _to, _maxPathLength, false, out _);
	}

	public bool TryGetCurvedShotTile ( Tile _from, Tile _to, int _maxPathLength, out Tile _curveTile )
	{
		return TryGetCurveTile(_from, _to, _maxPathLength, true, out _curveTile);
	}

	private bool TryGetCurveTile ( Tile _from, Tile _to, int _maxPathLength, bool _isShotResolution, out Tile _curveTile )
	{
		_curveTile = null;
		if (_from == null || _to == null)
			return false;

		TileCoordinates origin = _from.coordinates;
		Vector2 start = new Vector2(_from.transform.position.x, _from.transform.position.z);
		Vector2 end = new Vector2(_to.transform.position.x, _to.transform.position.z);
		int bestLength = int.MaxValue;
		float bestDeviation = float.MaxValue;

		foreach (Tile candidate in m_tiles)
		{
			if (candidate == _from || candidate == _to)
				continue;

			int length = origin.DistanceTo(candidate.coordinates) + candidate.coordinates.DistanceTo(_to.coordinates);
			if (length > _maxPathLength || length > bestLength)
				continue;

			float deviation = _isShotResolution
				? GetDistanceToSegment(new Vector2(candidate.transform.position.x, candidate.transform.position.z), start, end)
				: 0f;
			if (length == bestLength && deviation >= bestDeviation)
				continue;

			bool isPathClear = _isShotResolution
				? !IsShotBlockingWall(candidate) && !IsThereBlockingWallBetween(_from, candidate, true, out _) && !IsThereBlockingWallBetween(candidate, _to, true, out _)
				: candidate.CanSeeThrough() && IsInLineOfSight(_from, candidate) && IsInLineOfSight(candidate, _to);
			if (!isPathClear)
				continue;

			_curveTile = candidate;
			if (!_isShotResolution)
				return true;

			bestLength = length;
			bestDeviation = deviation;
		}

		return _curveTile != null;
	}

	private static float GetDistanceToSegment ( Vector2 _point, Vector2 _start, Vector2 _end )
	{
		Vector2 segment = _end - _start;
		float sqrLength = segment.sqrMagnitude;
		float t = sqrLength <= 0f ? 0f : Mathf.Clamp01(Vector2.Dot(_point - _start, segment) / sqrLength);

		return Vector2.Distance(_point, _start + segment * t);
	}

	public bool IsThereCoverBeween ( Tile _from, Tile _to, out Tile _cover, out float _coverBonus, Tile _curveTile = null )
	{
		_cover = null;
		_coverBonus = 0f;

		foreach (Tile tile in GetShotPath(_from, _to, _curveTile))
		{
			float coverValue = GetCoverValueOf(tile);
			if (coverValue <= _coverBonus)
				continue;

			_cover = tile;
			_coverBonus = coverValue;
		}

		return _cover != null;
	}

	private static float GetCoverValueOf ( Tile _tile )
	{
		float coverValue = 0f;
		if (_tile.Wall != null && _tile.Wall.RegisteredHealth > 0 && GameConfig.current.game.coverBonusPerGroundType.TryGetValue(_tile.GroundType, out float wallCover))
			coverValue = wallCover;

		if (_tile.GetItem(true)?.Data is CoverItemData coverItem)
			coverValue = Mathf.Max(coverValue, coverItem.coverBonus);

		return coverValue;
	}

	public static string GetLocalizedCoverName ( Tile _coverTile )
	{
		return _coverTile.GetItem(true)?.Data is CoverItemData coverItem ? coverItem.GetLocalizedName() : _coverTile.GroundType.GetLocalizedCoverName();
	}

	public Tile.TileDirectionType GetHitTileSide ( Entity _from, Entity _to, Tile _defenderTile, Tile _shotOrigin = null )
	{
		int incomingSide = GetIncomingSide(_shotOrigin != null ? _shotOrigin : m_tiles[_from.Displacement.Coordinates.ID], _defenderTile);
		if (incomingSide < 0)
			return Tile.TileDirectionType.Front;

		return GetSideFromDelta((incomingSide - _to.Displacement.CurrentOrientation + 6) % 6);
	}

	public static Tile.TileDirectionType GetSideFromDelta ( int _delta )
	{
		switch (_delta)
		{
			case 1:
			case 5:
				return Tile.TileDirectionType.ForwardSide;

			case 2:
			case 4:
				return Tile.TileDirectionType.BackSide;

			case 3:
				return Tile.TileDirectionType.Back;

			default:
				return Tile.TileDirectionType.Front;
		}
	}

	public int GetIncomingSide ( Tile _shotOrigin, Tile _hitTile )
	{
		return _shotOrigin == null || _hitTile == null || _shotOrigin == _hitTile ? -1 : (GetClosestOrientation(_shotOrigin, _hitTile) + 3) % 6;
	}

	public int GetClosestOrientation ( Tile _from, Tile _to )
	{
		Vector2 origin = new Vector2(_from.transform.position.x, _from.transform.position.z);
		Vector2 destination = new Vector2(_to.transform.position.x, _to.transform.position.z);
		float angle = (GetAngleFrom(origin, destination) + 90f) % 360f;
		if (angle < 0f)
			angle += 360f;

		return Mathf.FloorToInt(angle / 60f) % 6;
	}

	public static bool CanPhaseThrough ( Entity _entity )
	{
		if (_entity == null)
			return false;

		TurnManager turnManager = TurnManager.Instance;
		return turnManager != null && turnManager.currentPhase == TurnManager.TurnPhase.Recording
			? turnManager.IsStatusPlannedAt(_entity, EntityStatusEnumID.Intangible, turnManager.GetNextActionStartTime(_entity.ID))
			: _entity.Status.Contains(EntityStatusEnumID.Intangible);
	}

	public static bool IsObstacleFor ( Tile _tile, Tile _to, bool _isThisTurn, Entity _movingEntity, bool _isEnteredThisTick = false )
	{
		return (_tile.IsObstacle(_isThisTurn, _isEnteredThisTick) || IsPlannedObstacleFor(_tile, _isThisTurn, _movingEntity))
			&& (!CanPhaseThrough(_movingEntity) || _tile.GroundType == TileGroundType.Void || _tile == _to);
	}

	//Planning reads the round-start slot, where no post of this round exists yet. A mover still knows the posts
	//its own side plans this round, at any tick, but not the other side's.
	private static bool IsPlannedObstacleFor ( Tile _tile, bool _isThisTurn, Entity _movingEntity )
	{
		TurnManager turnManager = TurnManager.Instance;
		return _isThisTurn && _movingEntity != null && turnManager != null && turnManager.currentPhase == TurnManager.TurnPhase.Recording
			&& _tile.HasPlannedObstacleOf(_movingEntity.OwnerID);
	}

	public Tile GetNearestFreeTile ( Tile _origin, Entity _mover )
	{
		HashSet<Tile> visited = new() { _origin };
		Queue<Tile> frontier = new();
		frontier.Enqueue(_origin);
		while (frontier.Count > 0)
		{
			Tile current = frontier.Dequeue();
			Entity occupant = current.GetCurrentEntity();
			if (!current.IsObstacle(true) && (occupant == null || occupant == _mover) && current.GetBlockingEntityFor(_mover) == null)
				return current;

			for (int i = 0; i < 6; i++)
			{
				Tile neighbor = current.GetNeighbor((HexDirection)i);
				if (neighbor != null && visited.Add(neighbor))
					frontier.Enqueue(neighbor);
			}
		}

		return null;
	}

	private static bool IsAlliedMineFor ( Tile _tile, Tile _to, Entity _movingEntity )
	{
		if (_movingEntity == null || _tile == _to || !_movingEntity.IsBotControlled)
			return false;

		Item item = _tile.GetItem(true);
		return item != null && item.Data is MineItemData && item.Invocator != null && item.Invocator.IsAlliedTo(_movingEntity.OwnerID);
	}

	private bool IsBlockedByEntity ( Tile _tile, Tile _to, bool _isThisTurn, Entity _movingEntity, bool _canTraverseAllies, bool _canEndOnOccupiedTile )
	{
		if (_to == null || (_canEndOnOccupiedTile && _tile.coordinates.ID == _to.coordinates.ID))
			return false;

		Entity blocker = _tile.GetEntity(_isThisTurn);

		if (blocker == null && !_isThisTurn)
			blocker = _tile.GetStayingEntityOtherThan(null);

		if (blocker == null)
			return false;

		if (_movingEntity == null)
			return true;

		if (blocker.ID == _movingEntity.ID)
			return false;

		return !_canTraverseAllies || !blocker.IsAlliedTo(_movingEntity.OwnerID);
	}


	public void BFS ( Tile _from, int _maxDistance = -1, Tile _to = null, bool _isThisTurn = false, bool _ignoreObstacles = false, Entity _movingEntity = null, bool _canTraverseAllies = false, bool _canEndOnOccupiedTile = true
		, bool _avoidAlliedMines = true )
	{
		/*m_lastBFSOriginTile = _from;
		m_lastBFSMaxDistance = _maxDistance;*/
		for (int i = 0; i < m_tiles.Length; i++)
		{
			m_tiles[i].Distance = int.MaxValue;
		}

		Queue<Tile> frontier = new Queue<Tile>();
		_from.Distance = 0;
		frontier.Enqueue(_from);
		bool isDestinationReached = false;
		bool isDestinationNotNull = _to != null;

		while (frontier.Count > 0 && isDestinationReached == false)
		{
			Tile current = frontier.Dequeue();
			for (int i = 0; i < 6; i++)
			{
				Tile neighbor = current.GetNeighbor((HexDirection)i);

				if (neighbor == null || neighbor.Distance != int.MaxValue)
				{
					continue;
				}

				//destination reached
				if (isDestinationNotNull && neighbor.coordinates.ID == _to.coordinates.ID)
					isDestinationReached = true;

				//max distance
				if (_maxDistance != -1 && current.Distance + 1 > _maxDistance)
				{
					continue;
				}

				//obstacle
				if (!_ignoreObstacles && (IsObstacleFor(neighbor, _to, _isThisTurn, _movingEntity) || IsBlockedByEntity(neighbor, _to, _isThisTurn, _movingEntity, _canTraverseAllies, _canEndOnOccupiedTile)
					|| (_avoidAlliedMines && IsAlliedMineFor(neighbor, _to, _movingEntity))))
				{
					continue;
				}

				neighbor.Distance = current.Distance + 1;
				frontier.Enqueue(neighbor);
			}
		}
	}

	public float GetAngleFrom ( Vector2 origin, Vector2 destination )
	{
		/*int deltaX = origin.x - destination.x;
		int deltaY = origin.y - destination.y;
		return Mathf.Atan2(deltaY, deltaX) * 180f / Mathf.PI;*/
		float x1 = origin.x + 1 - origin.x; //Vector 1 - x
		float y1 = origin.y - origin.y; //Vector 1 - y

		float x2 = destination.x - origin.x; //Vector 2 - x
		float y2 = destination.y - origin.y; //Vector 2 - y

		float angle = Mathf.Atan2(y1, x1) - Mathf.Atan2(y2, x2);
		angle = angle * 360 / (2 * Mathf.PI);

		if (angle < 0)
		{
			angle += 360;
		}

		return angle;
	}

	public int GetDistanceBetween ( Tile _from, Tile _to, int _maxDistance, bool _isThisTurn = false )
	{
		//record last BFS done and avaid doing one if last one is valid
		/*if (m_lastBFSOriginTile == _from && m_lastBFSMaxDistance >= _maxDistance)
			return _to.Distance;*/

		BFS(_from, _maxDistance, _to: _to, _isThisTurn: _isThisTurn);

		return _to.Distance;
	}

	public bool IsInArc ( Tile _origin, Tile _target, HexDirection _facing, bool _largeArc )
	{
		int dx = _target.coordinates.X - _origin.coordinates.X;
		int dy = _target.coordinates.Y - _origin.coordinates.Y;
		int dz = _target.coordinates.Z - _origin.coordinates.Z;

		var (fx, fy, fz) = TileCoordinates.ForwardVectors[(int)_facing];
		int forward = dx * fx + dy * fy + dz * fz;

		if (forward <= 0) return false;
		int side = dx * fz - dz * fx;

		return Mathf.Abs(side) <= (_largeArc ? forward : forward / 2);
	}

	#endregion

	#region Turn sys

	public void RegisterEntitiesOnTheirTiles ()
	{
		foreach (Tile tile in m_tiles)
		{
			tile.SetEntity(null, true);
			tile.SetEntity(null, false);
		}

		foreach (EntityAnchor anchor in GameManager.Instance.PlayersEntityAnchor)
			foreach (Entity entity in anchor.Entities)
				if (!entity.Equipment.IsDead)
					entity.Displacement.Coordinates.GetTile().SetEntity(entity, true);
	}

	public void StartNewPhase ( int _currentTick )
	{
		for (int i = 0; i < m_tiles.Length; i++)
		{
			m_tiles[i].NewPhase(_currentTick);
		}
	}

	#endregion

	#region FOW

	public List<Tile> GetVisionTilesOf ( Entity _entity, Tile _from )
	{
		EntityVision vision = ComputeVisionOf(_entity, _from);
		return vision.opticTiles.Union(vision.senseTiles).ToList();
	}

	private EntityVision ComputeVisionOf ( Entity _entity, Tile _from )
	{
		NeuronalMembraneEquipmentData.VisionTypes sense = _entity.Data.NeuronalMembraneData.visionType;
		HashSet<Tile> opticTiles = GetTilesInVisionRange(_from, 0, _entity.Data.GetOpticRange(), false, true, true).ToHashSet();
		HashSet<Tile> senseTiles = sense == NeuronalMembraneEquipmentData.VisionTypes.Optic
			? new HashSet<Tile>()
			: GetTilesInVisionRange(_from, 0, _entity.Data.GetVisionRange(), true, true, true).ToHashSet();

		HashSet<Tile> closeTiles = opticTiles.Where(tile => _from.coordinates.DistanceTo(tile.coordinates) <= GameConfig.current.game.occultedOpticRange).ToHashSet();
		return new EntityVision(opticTiles, closeTiles, senseTiles, sense);
	}

	public void OnNewEntity ( Entity _entity )
	{
		EntityVision vision = ComputeVisionOf(_entity, _entity.Displacement.Coordinates.GetTile());
		m_entitiesVisions[_entity.OwnerID].entitiesVisionRange.Add(_entity, vision);

		if (_entity.IsAlliedTo(GameManager.Instance.PlayerID))
			ApplyFogChange(null, vision);

		RefreshDetections();
	}

	public void ClearEntityFromAllTiles ( Entity _entity )
	{
		for (int i = 0; i < m_tiles.Length; i++)
			m_tiles[i].ClearEntityAnyTurn(_entity);
	}

	public void OnEntityDeath ( Entity _entity )
	{
		PlayerVisionRangeInfo visionInfo = m_entitiesVisions[_entity.OwnerID];
		ForgetLastKnownPositionOf(_entity);
		LastSeenMarkers.Instance.Forget(_entity);

		if (!visionInfo.entitiesVisionRange.TryGetValue(_entity, out EntityVision vision))
			return;
		if (_entity.IsAlliedTo(GameManager.Instance.PlayerID))
			ApplyFogChange(vision, null);

		visionInfo.entitiesVisionRange.Remove(_entity);
		RefreshDetections();
	}

	public void OnEntityMovement ( Entity _entity )
	{
		if (!m_entitiesVisions.TryGetValue(_entity.OwnerID, out PlayerVisionRangeInfo visionInfo) || !visionInfo.entitiesVisionRange.ContainsKey(_entity))
			return;

		RefreshVisionOf(_entity, visionInfo);
		if (_entity.IsAlliedTo(GameManager.Instance.PlayerID))
			LastSeenMarkers.Instance.ForgetMarkersOn(_entity.Displacement.Coordinates.GetTile());

		RefreshDetections();
	}

	private void RefreshVisionOf ( Entity _entity, PlayerVisionRangeInfo _visionInfo )
	{
		EntityVision previous = _visionInfo.entitiesVisionRange[_entity];
		EntityVision current = ComputeVisionOf(_entity, _entity.Displacement.Coordinates.GetTile());
		_visionInfo.entitiesVisionRange[_entity] = current;

		if (_entity.IsAlliedTo(GameManager.Instance.PlayerID))
			ApplyFogChange(previous, current);
	}

	private static void ApplyFogChange ( EntityVision _previous, EntityVision _current )
	{
		NeuronalMembraneEquipmentData.VisionTypes sense = (_current ?? _previous).sense;
		ApplySightChange(_previous?.opticTiles, _current?.opticTiles, ( tile, isRemoving ) => tile.SetActiveFOW(NeuronalMembraneEquipmentData.VisionTypes.Optic, isRemoving));
		ApplySightChange(_previous?.closeTiles, _current?.closeTiles, ( tile, isRemoving ) => tile.SetCloseSight(isRemoving));
		ApplySightChange(_previous?.senseTiles, _current?.senseTiles, ( tile, isRemoving ) => tile.SetActiveFOW(sense, isRemoving));
	}

	private static void ApplySightChange ( HashSet<Tile> _previous, HashSet<Tile> _current, Action<Tile, bool> _setSight )
	{
		_previous ??= s_noTiles;
		_current ??= s_noTiles;
		foreach (Tile tile in _previous)
		{
			if (!_current.Contains(tile))
				_setSight(tile, true);
		}

		foreach (Tile tile in _current)
		{
			if (!_previous.Contains(tile))
				_setSight(tile, false);
		}
	}

	public void OnWallDestruction ()
	{
		m_wasWallDestroyedThisRound = true;
		OnSightBlockersChanged();
	}

	public void OnSightBlockersChanged ()
	{
		MarkLineOfSightDirty();

		foreach (PlayerVisionRangeInfo ownerVision in m_entitiesVisions.Values)
		{
			foreach (Entity entity in ownerVision.entitiesVisionRange.Keys.ToList())
				RefreshVisionOf(entity, ownerVision);
		}

		RefreshDetections();
	}

	public void SetLastKnownPositionOf ( int _ownerID, Entity _entity, Tile _tile )
	{
		if (_entity == null || _tile == null || !m_entitiesVisions.TryGetValue(_ownerID, out PlayerVisionRangeInfo visionInfo))
			return;

		visionInfo.lastKnownEnemyPositions[_entity] = _tile;
	}

	public void ForgetLastKnownPositionOf ( Entity _entity )
	{
		foreach (PlayerVisionRangeInfo ownerVision in m_entitiesVisions.Values)
			ownerVision.lastKnownEnemyPositions.Remove(_entity);
	}

	private bool IsTileHoldingAllyOf ( int _ownerID, Tile _tile )
	{
		return _tile != null && _tile.TryGetCurrentEntity(out Entity entity)
			&& !entity.Equipment.IsDead && entity.IsAlliedTo(_ownerID);
	}

	#endregion

	#region Detection

	public void RefreshDetections ()
	{
		if (GameManager.Instance == null)
			return;

		RefreshLastKnownEnemyPositions();
		RefreshLocalPlayerDetections();
	}

	private void RefreshLocalPlayerDetections ()
	{
		int playerID = GameManager.Instance.PlayerID;
		foreach (EntityAnchor anchor in GameManager.Instance.PlayersEntityAnchor)
		{
			foreach (Entity entity in anchor.Entities)
			{
				if (entity == null || entity.IsAlliedTo(playerID) || entity.Equipment.IsDead || entity.IsPendingInvocation)
					continue;

				bool isDetected = TryGetDetectionOf(playerID, entity, out NeuronalMembraneEquipmentData.VisionTypes vision);
				bool isInTheOpen = isDetected && vision == NeuronalMembraneEquipmentData.VisionTypes.Radar && IsInTheOpenFor(playerID, entity.Displacement.Coordinates.GetTile());
				entity.SetVisibility(isDetected, vision, isInTheOpen);
			}
		}
	}

	private bool IsInTheOpenFor ( int _ownerID, Tile _tile )
	{
		foreach (Entity observer in m_entitiesVisions[_ownerID].entitiesVisionRange.Keys)
		{
			if (observer == null || observer.Equipment.IsDead || observer.IsPendingInvocation)
				continue;

			Tile from = observer.Displacement.Coordinates.GetTile();
			if (from.coordinates.DistanceTo(_tile.coordinates) <= Mathf.Max(observer.Data.GetOpticRange(), observer.Data.GetVisionRange())
				&& !IsThereBlockingWallBetween(from, _tile, true, out _))
				return true;
		}

		return false;
	}

	private void RefreshLastKnownEnemyPositions ()
	{
		foreach (KeyValuePair<int, PlayerVisionRangeInfo> ownerVision in m_entitiesVisions)
		{
			foreach (EntityAnchor anchor in GameManager.Instance.PlayersEntityAnchor)
			{
				foreach (Entity entity in anchor.Entities)
				{
					if (entity == null || entity.IsAlliedTo(ownerVision.Key))
						continue;

					if (entity.Equipment.IsDead)
					{
						ownerVision.Value.lastKnownEnemyPositions.Remove(entity);
						continue;
					}

					Tile currentTile = entity.Displacement.Coordinates.GetTile();
					if (TryGetDetection(ownerVision.Value, entity, currentTile, null, out _))
						ownerVision.Value.lastKnownEnemyPositions[entity] = currentTile;
					else if (ownerVision.Value.lastKnownEnemyPositions.TryGetValue(entity, out Tile lastKnownTile)
						&& (IsTileHoldingAllyOf(ownerVision.Key, lastKnownTile) || TryGetDetection(ownerVision.Value, entity, lastKnownTile, null, out _)))
						ownerVision.Value.lastKnownEnemyPositions.Remove(entity);
				}
			}
		}
	}

	public bool IsDetectedBy ( int _ownerID, Entity _target )
	{
		return TryGetDetectionOf(_ownerID, _target, out _);
	}

	public bool TryGetDetectionOf ( int _ownerID, Entity _target, out NeuronalMembraneEquipmentData.VisionTypes _vision, Entity _excludedObserver = null )
	{
		_vision = NeuronalMembraneEquipmentData.VisionTypes.Radar;
		if (_target == null || _target.Equipment.IsDead || !m_entitiesVisions.TryGetValue(_ownerID, out PlayerVisionRangeInfo visionInfo))
			return false;

		if (_target.IsAlliedTo(_ownerID))
		{
			_vision = NeuronalMembraneEquipmentData.VisionTypes.Optic;
			return true;
		}

		return TryGetDetection(visionInfo, _target, _target.Displacement.Coordinates.GetTile(), _excludedObserver, out _vision);
	}

	private bool TryGetDetection ( PlayerVisionRangeInfo _visionInfo, Entity _target, Tile _targetTile, Entity _excludedObserver, out NeuronalMembraneEquipmentData.VisionTypes _vision )
	{
		_vision = NeuronalMembraneEquipmentData.VisionTypes.Radar;
		bool isDetected = false;
		foreach (Entity observer in _visionInfo.entitiesVisionRange.Keys)
		{
			if (observer == null || observer == _excludedObserver || observer.Equipment.IsDead
				|| !CanDetect(observer, observer.Displacement.Coordinates.GetTile(), _target, _targetTile, out NeuronalMembraneEquipmentData.VisionTypes vision)
				|| (isDetected && (int)vision >= (int)_vision))
				continue;

			_vision = vision;
			isDetected = true;
			if (vision == NeuronalMembraneEquipmentData.VisionTypes.Optic)
				break;
		}

		return isDetected;
	}

	public bool CanDetect ( Entity _observer, Tile _from, Entity _target, Tile _targetTile, out NeuronalMembraneEquipmentData.VisionTypes _vision )
	{
		_vision = NeuronalMembraneEquipmentData.VisionTypes.Optic;
		NeuronalMembraneEquipmentData membrane = _observer.Data.NeuronalMembraneData;
		if (membrane == null || _from == null || _targetTile == null || _observer.IsPendingInvocation || _target.IsPendingInvocation)
			return false;

		GameConfig.GameSettings rules = GameConfig.current.game;
		int distance = _from.coordinates.DistanceTo(_targetTile.coordinates);
		int opticRange = _target.Data.HasOccultorAgainst(_vision) ? Mathf.Min(_observer.Data.GetOpticRange(), rules.occultedOpticRange) : _observer.Data.GetOpticRange();
		if (distance <= opticRange && _targetTile.CanBeSeenWith(_vision) && IsInLineOfSight(_from, _targetTile))
			return true;

		_vision = membrane.visionType;
		bool isOcculted = _target.Data.HasOccultorAgainst(_vision);
		switch (_vision)
		{
			case NeuronalMembraneEquipmentData.VisionTypes.Thermic:
				int thermicRange = isOcculted || !_target.IsHot ? _observer.Data.GetVisionRange()
					: _observer.Data.GetVisionRange(Mathf.Max(rules.heatedThermicRange, rules.rangePerVisionType[_vision]));
				return distance <= thermicRange && (!isOcculted || !IsThereBlockingWallBetween(_from, _targetTile, true, out _));

			case NeuronalMembraneEquipmentData.VisionTypes.Radar:
				return !isOcculted && _target.Displacement.HasChangedTileRecently && distance <= _observer.Data.GetVisionRange();

			default:
				return false;
		}
	}

	#endregion

}

[System.Serializable]
public struct TileCoordinates
{

	[SerializeField] private int m_x;
	[SerializeField] private int m_z;
	[SerializeField] private int m_id;

	public int X
	{
		get
		{
			return m_x;
		}
	}
	public int Z
	{
		get
		{
			return m_z;
		}
	}
	public int Y
	{
		get
		{
			return -X - Z;
		}
	}

	public int ID => m_id;
	public int OffsetX => X + (Z - (Z & 1)) / 2;
	public int OffsetZ => Z;

	public TileCoordinates ( int x, int z, int id )
	{
		m_x = x;
		m_z = z;
		m_id = id;
	}

	public void SetCoordinate ( int x, int z, int id )
	{
		m_x = x;
		m_z = z;
		m_id = id;
	}

	public static TileCoordinates FromOffsetCoordinates ( int x, int z, int id )
	{
		return new TileCoordinates(x - z / 2, z, id);
	}

	public Tile GetTile ()
	{
		if (ID != -1)
			return GridManager.Instance.Tiles[ID];

		int ox = OffsetX;
		int oz = OffsetZ;

		int width = GridManager.Instance.GridData.width;
		int height = GridManager.Instance.GridData.height;

		if (ox < 0 || oz < 0 || ox >= width || oz >= height)
			return null;

		int index = ox + oz * width;
		return GridManager.Instance.Tiles[index];
	}

	public int DistanceTo ( TileCoordinates other )
	{
		return (Mathf.Abs(X - other.X)
			  + Mathf.Abs(Y - other.Y)
			  + Mathf.Abs(Z - other.Z)) / 2;
	}

	public bool IsEqualTo ( TileCoordinates _otherCoordinates )
	{
		return _otherCoordinates.X == X && _otherCoordinates.Y == Y && _otherCoordinates.Z == Z;
	}

	public override string ToString ()
	{
		return "(" +
			X.ToString() + ", " + Y.ToString() + ", " + Z.ToString() + ")";
	}

	public Entity IsOccupied ( bool _isThisTurn )
	{
		return GetTile().GetEntity(_isThisTurn: _isThisTurn);
	}

	public static readonly (int x, int y, int z)[] ForwardVectors =
	{
		/*( 1,-1, 0), // NE
		( 1, 0,-1), // E
		( 0, 1,-1), // SE
		(-1, 1, 0), // SW
		(-1, 0, 1), // W
		( 0,-1, 1), // NW*/
		( 0,-1, 1), // NE  (ancien NW)
    ( 1,-1, 0), // E   (ancien NE)
    ( 1, 0,-1), // SE  (ancien E)
    ( 0, 1,-1), // SW  (ancien SE)
    (-1, 1, 0), // W   (ancien SW)
    (-1, 0, 1), // NW  (ancien W)
	};

	public int Dot ( (int x, int y, int z) _a, (int x, int y, int z) _b )
	{
		return _a.x * _b.x +
			   _a.y * _b.y +
			   _a.z * _b.z;
	}

}

public struct CubeF
{
	public float x, y, z;

	public CubeF ( float x, float y, float z )
	{
		this.x = x;
		this.y = y;
		this.z = z;
	}
}


public enum HexDirection
{
	NE, E, SE, SW, W, NW
}

public enum TileGroundType
{
	Empty,
	Wall,
	Note,
	StaticPlayerSpawn,
	StaticEnemySpawn,
	Void,
	Cover,
	Trigger,
	DynamicPlayerSpawn,
	DynamicEnemySpawn,
	PlayerStructure,
	EnemyStructure,
	Zone,
	ControlPoint,
	PlayerCommPoint,
	EnemyCommPoint
}

public static class HexDirectionExtensions
{

	public static HexDirection Opposite ( this HexDirection direction )
	{
		return (int)direction < 3 ? (direction + 3) : (direction - 3);
	}
}