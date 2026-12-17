using System.Collections.Generic;
using UnityEngine;

public sealed class StandingWalls
{
	private const int c_sampleCount = 8;
	private const float c_wallRadius = .95f;

	private readonly List<Vector2> m_positions = new();

	public StandingWalls ()
	{
		foreach (Tile tile in GridManager.Instance.Tiles)
		{
			if (tile != null && tile.Wall != null && tile.Wall.Health > 0 && tile.GroundType is TileGroundType.Wall or TileGroundType.Cover)
				m_positions.Add(Flat(tile.transform.position));
		}
	}

	public bool IsNear ( Vector3 _position, float _radius )
	{
		Vector2 position = Flat(_position);
		foreach (Vector2 wall in m_positions)
		{
			if ((wall - position).sqrMagnitude < _radius * _radius)
				return true;
		}

		return false;
	}

	public int CountBetween ( Vector3 _from, Vector3 _to )
	{
		int count = 0;
		for (int sample = 1; sample < c_sampleCount; sample++)
		{
			if (IsNear(Vector3.Lerp(_from, _to, (float)sample / c_sampleCount), c_wallRadius))
				count++;
		}

		return count;
	}

	private static Vector2 Flat ( Vector3 _position )
	{
		return new Vector2(_position.x, _position.z);
	}
}
