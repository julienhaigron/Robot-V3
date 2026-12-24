using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Sirenix.OdinInspector;
using System.Linq;

[CreateAssetMenu(fileName = "GridData", menuName = "ScriptableObject/GridData", order = 1)]
public class GridData : ScriptableObject
{
	public enum MapSize { S, M, L }

	public enum WallDurability
	{
		[Tooltip("Keeps the health baked in the scene.")] Baked,
		Fixed,
		Breakable
	}

	public int width;
	public int height;
	public TileData[] tiles;
	[Tooltip("Les unités apparaissent tournées vers le spawn adverse. Décoché : premier camp vers l'est, second camp vers l'ouest.")]
	public bool unitsFaceEnemySpawn = true;
	public MapSize size = MapSize.M;
	[Tooltip("Match types this map is drawn for. Tools > LD > Construire les maps rebuilds GameAssets.mapsPerMissionType from it.")]
	public List<MissionData.MissionType> matchTypes = new();
	[Tooltip("First division phase whose matches draw this map.")]
	public PlaythroughPhase earliestPhase = PlaythroughPhase.Early;

	[System.Serializable]
	public class TileData
	{
		public TileGroundType groundType;

		public Wall.WallType wallType;
		public int orientation; //between 0-5
		public WallDurability wallDurability;

		public TileData(TileGroundType _groundType, Wall.WallType _wallType, int _orientation, WallDurability _wallDurability )
		{
			groundType = _groundType;
			wallType = _wallType;
			orientation = _orientation;
			wallDurability = _wallDurability;
		}
	}

	//[Button]
}
