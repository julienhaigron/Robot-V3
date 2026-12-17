using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Sirenix.OdinInspector;
using UnityEngine;

public class MatchIntro : MonoBehaviour
{
	private const float c_maxFrameTime = .05f;
	private const int c_turnCount = 12;

	[Serializable]
	private struct CameraKey
	{
		public Vector3 position;
		public Vector3 target;
	}

	[Title("Crane: one shot, from the ground behind the squad up to the gameplay view")]
	[InfoBox("Keys are relative to the centre of the squad, along the gameplay camera. The gameplay view is added as the last key.")]
	[SerializeField] private CameraKey[] m_craneKeys;
	[SerializeField] private float m_craneDuration = 5.6f;
	[SerializeField] private float m_craneLiftTime = 2.2f;
	[SerializeField, Range(0f, 1f)] private float m_craneGroundShare = .4f;
	[SerializeField] private float m_craneFieldOfView = 44f;
	[SerializeField] private float m_craneWallDelay = 1f;
	[SerializeField] private float m_materializeTime = 2.5f;
	[SerializeField] private float m_materializeStagger = .16f;

	[Title("Broadcast: arena, objective, squad, gameplay view")]
	[SerializeField] private float m_broadcastWallDelay = 1.75f;
	[SerializeField] private float m_arenaShotDuration = 2.1f;
	[SerializeField] private float m_arenaFieldOfView = 40f;
	[SerializeField] private float m_objectiveShotDuration = 1.9f;
	[SerializeField] private float m_objectiveFieldOfView = 52f;
	[SerializeField] private float m_squadShotDurationPerUnit = .7f;
	[SerializeField] private Vector2 m_squadShotDurationBounds = new(2.2f, 4.2f);
	[SerializeField] private float m_squadShotDistance = 5.2f;
	[SerializeField] private float m_squadFieldOfView = 44f;
	[SerializeField] private float m_arrivalShotDuration = 1.2f;

	[Title("Frame")]
	[SerializeField] private GameObject m_screen;
	[SerializeField] private Letterbox m_letterbox;
	[SerializeField] private float m_letterboxReleaseDuration = 1.2f;
	[SerializeField] private StagingCard m_card;
	[SerializeField, Range(0f, 1f)] private float m_cardExit = .75f;

	public static bool IsPlaying { get; private set; }

	private readonly List<Entity> m_squad = new();
	private Vector3 m_origin;
	private Quaternion m_heading;
	private Vector3 m_gameplayPosition;
	private Quaternion m_gameplayRotation;
	private Vector3[] m_cranePositions;
	private Vector3[] m_craneTargets;
	private int m_materializedCount;

	private Bounds m_arena;
	private Vector3 m_objective;
	private Quaternion m_objectiveTurn;
	private float m_squadRowDepth;
	private float m_squadShotDuration;

	private void OnDestroy ()
	{
		IsPlaying = false;
	}

	public IEnumerator Play ( MissionData _mission, bool _isBigMatch )
	{
		m_squad.Clear();
		m_squad.AddRange(MatchBriefing.GetPlayerSquad());
		if (m_squad.Count == 0)
			yield break;

		Begin();
		float duration = _isBigMatch ? PrepareBroadcast(_mission) : PrepareCrane(_mission);
		for (float time = 0f; time < duration; time += Mathf.Min(Time.unscaledDeltaTime, c_maxFrameTime))
		{
			if (_isBigMatch)
				ShowBroadcast(time);
			else
				ShowCrane(time);
			m_letterbox.SetAmount(1f - Ease(Span(time, duration - m_letterboxReleaseDuration, duration)));
			yield return null;
			if (IsSkipAsked())
				break;
		}

		End();
	}

	private static bool IsSkipAsked ()
	{
		return Input.GetMouseButtonDown(0) || Input.GetMouseButtonDown(1) || Input.GetKeyDown(KeyCode.Space)
			|| Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.Escape);
	}

	private void Begin ()
	{
		Transform camera = CameraManager.Instance.Camera.transform;
		m_gameplayPosition = camera.position;
		m_gameplayRotation = camera.rotation;
		m_heading = Quaternion.Euler(0f, camera.eulerAngles.y, 0f);
		m_origin = GetCenter(m_squad.Select(unit => unit.transform.position));
		m_materializedCount = 0;
		foreach (Entity unit in m_squad)
			unit.Skin.SetForcedLook(GhostEntity.DefaultHologram);

		IsPlaying = true;
		CameraManager.Instance.SetWorldUIShown(false);
		m_screen.SetActive(true);
	}

	private void End ()
	{
		MaterializeUpTo(m_squad.Count);
		PylonWalls.StartWaitingWalls();
		CameraManager.Instance.PlaceCameraAt(m_gameplayPosition, m_gameplayRotation);
		CameraManager.Instance.SetWorldUIShown(true);
		m_letterbox.SetAmount(0f);
		m_card.Hide(true);
		m_screen.SetActive(false);
		IsPlaying = false;
	}

	private void MaterializeUpTo ( int _count )
	{
		for (; m_materializedCount < Mathf.Min(_count, m_squad.Count); m_materializedCount++)
		{
			if (m_squad[m_materializedCount] != null)
				m_squad[m_materializedCount].Skin.SetForcedLook(null);
		}
	}

	#region Crane

	private float PrepareCrane ( MissionData _mission )
	{
		Vector3 gameplayTarget = m_gameplayPosition + m_gameplayRotation * Vector3.forward * GetDistanceToGround();
		m_cranePositions = m_craneKeys.Select(key => ToWorld(key.position)).Append(m_gameplayPosition).ToArray();
		m_craneTargets = m_craneKeys.Select(key => ToWorld(key.target)).Append(gameplayTarget).ToArray();
		PylonWalls.Rise(_mission.shakeOnWallRise, m_craneWallDelay);
		return m_craneDuration;
	}

	private float GetDistanceToGround ()
	{
		return (m_gameplayPosition.y - m_origin.y) / Mathf.Max(.1f, -(m_gameplayRotation * Vector3.forward).y);
	}

	private void ShowCrane ( float _time )
	{
		float lift = Ease(Span(_time, m_craneLiftTime, m_craneDuration));
		float progress = m_craneGroundShare * Span(_time, 0f, m_materializeTime) + (1f - m_craneGroundShare) * lift;
		LookAt(Sample(m_cranePositions, progress), Sample(m_craneTargets, progress), Mathf.Lerp(m_craneFieldOfView, CameraManager.Instance.DefaultFieldOfView, lift));
		MaterializeUpTo(Mathf.FloorToInt((_time - m_materializeTime) / m_materializeStagger) + 1);
	}

	#endregion

	#region Broadcast

	private float PrepareBroadcast ( MissionData _mission )
	{
		GridManager.Instance.TryGetTileBounds(out m_arena);
		StandingWalls walls = new();
		m_squad.Sort(( _a, _b ) => ToSquadFrame(_a).x.CompareTo(ToSquadFrame(_b).x));
		m_squadRowDepth = m_squad.Max(unit => ToSquadFrame(unit).z);
		m_squadShotDuration = Mathf.Clamp(m_squad.Count * m_squadShotDurationPerUnit, m_squadShotDurationBounds.x, m_squadShotDurationBounds.y);

		m_objective = GetObjectivePosition(_mission);
		m_objectiveTurn = GetClearestTurnAround(m_objective, walls);
		m_card.Show(GameDatas.current.currentPlayerSave.ladder.GetBriefingLabel(), ProceduralMatchGenerator.GetMapDisplayName(_mission.map.name), _mission.type.GetLocalizedTitle());

		float arrivalStart = m_arenaShotDuration + m_objectiveShotDuration + m_squadShotDuration;
		PylonWalls.Rise(_mission.shakeOnWallRise, m_broadcastWallDelay, GetTilesBeforeSquad(), arrivalStart - m_broadcastWallDelay);
		return arrivalStart + m_arrivalShotDuration;
	}

	private void ShowBroadcast ( float _time )
	{
		if (_time < m_arenaShotDuration)
		{
			ShowArena(_time / m_arenaShotDuration);
			return;
		}

		_time -= m_arenaShotDuration;
		if (_time < m_objectiveShotDuration)
		{
			ShowObjective(_time / m_objectiveShotDuration);
			return;
		}

		_time -= m_objectiveShotDuration;
		if (_time < m_squadShotDuration)
			ShowSquad(_time / m_squadShotDuration);
		else
			ShowArrival((_time - m_squadShotDuration) / m_arrivalShotDuration);
	}

	private void ShowArena ( float _progress )
	{
		float radius = Mathf.Max(m_arena.extents.x, m_arena.extents.z);
		Quaternion orbit = Quaternion.Euler(0f, Mathf.Lerp(38f, 16f, _progress), 0f);
		Vector3 offset = orbit * Vector3.back * Mathf.Lerp(2.35f, 2.05f, _progress) + Vector3.up * Mathf.Lerp(.95f, .8f, _progress);
		LookAt(m_arena.center + m_heading * offset * radius, m_arena.center + Vector3.down, m_arenaFieldOfView);
	}

	private void ShowObjective ( float _progress )
	{
		GetObjectiveShot(m_objective, m_objectiveTurn, _progress, out Vector3 position, out Vector3 target);
		LookAt(position, target, m_objectiveFieldOfView);
		if (_progress > m_cardExit)
			m_card.Hide();
	}

	private void GetObjectiveShot ( Vector3 _objective, Quaternion _turn, float _progress, out Vector3 _position, out Vector3 _target )
	{
		_position = _objective + _turn * Vector3.Lerp(new Vector3(-8.5f, 1f, -7.5f), new Vector3(-5f, 1.9f, -8.5f), _progress);
		_target = _objective + _turn * new Vector3(1.5f, 1f, 1f);
	}

	private void ShowSquad ( float _progress )
	{
		float left = ToSquadFrame(m_squad[0]).x;
		float right = ToSquadFrame(m_squad[^1]).x;
		float position = Mathf.Lerp(left - 2.6f, right + .6f, Mathf.Lerp(_progress, Ease(_progress), .35f));
		LookAt(ToWorld(new Vector3(position - 1.6f, 1.15f, m_squadRowDepth + m_squadShotDistance)), ToWorld(new Vector3(position, 1.35f, m_squadRowDepth)), m_squadFieldOfView);

		int presentedCount = m_squad.Count(unit => position >= ToSquadFrame(unit).x - .5f);
		if (presentedCount == m_materializedCount)
			return;

		MaterializeUpTo(presentedCount);
		Entity unit = m_squad[presentedCount - 1];
		m_card.Show("", unit.Data.name, unit.Data.FrameData.GetLocalizedName());
	}

	private void ShowArrival ( float _progress )
	{
		MaterializeUpTo(m_squad.Count);
		m_card.Hide();
		float remaining = Mathf.Pow(1f - Mathf.Clamp01(_progress), 3f);
		CameraManager.Instance.PlaceCameraAt(m_gameplayPosition + m_heading * new Vector3(0f, 9f, -5.2f) * remaining, m_gameplayRotation);
	}

	private HashSet<Tile> GetTilesBeforeSquad ()
	{
		float left = ToSquadFrame(m_squad[0]).x - 6f;
		float right = ToSquadFrame(m_squad[^1]).x + 2f;
		return GridManager.Instance.Tiles.Where(tile => tile != null && IsBetween(ToSquadFrame(tile).x, left, right)
			&& IsBetween(ToSquadFrame(tile).z, m_squadRowDepth, m_squadRowDepth + m_squadShotDistance + 1.5f)).ToHashSet();
	}

	private Quaternion GetClearestTurnAround ( Vector3 _objective, StandingWalls _walls )
	{
		return Enumerable.Range(0, c_turnCount)
			.Select(index => (index - c_turnCount / 2) * 360f / c_turnCount)
			.OrderBy(angle => GetBlockage(_objective, m_heading * Quaternion.Euler(0f, angle, 0f), _walls) + Mathf.Abs(angle) / 360f)
			.Select(angle => m_heading * Quaternion.Euler(0f, angle, 0f))
			.First();
	}

	private int GetBlockage ( Vector3 _objective, Quaternion _turn, StandingWalls _walls )
	{
		int blockage = 0;
		for (float progress = 0f; progress <= 1f; progress += .5f)
		{
			GetObjectiveShot(_objective, _turn, progress, out Vector3 position, out _);
			blockage += _walls.CountBetween(position, _objective) + (_walls.IsNear(position, 1.4f) ? 10 : 0);
		}

		return blockage;
	}

	private Vector3 GetObjectivePosition ( MissionData _mission )
	{
		EntityAnchor[] anchors = GameManager.Instance.PlayersEntityAnchor;
		int playerID = GameManager.Instance.PlayerID;
		IEnumerable<Tile> tiles = _mission.type switch
		{
			MissionData.MissionType.DefenseDeZone => anchors[0].Zones,
			MissionData.MissionType.ControleDePoint => GridManager.Instance.ControlPoints
				.OrderBy(point => (GetCenter(point.Select(tile => tile.transform.position)) - m_arena.center).sqrMagnitude).FirstOrDefault(),
			MissionData.MissionType.Sabotage => anchors[1 - playerID].Structures.Where(tile => tile.IsSabotagePoint).Take(1),
			MissionData.MissionType.Assassinat => anchors[playerID].King == null ? null : new[] { anchors[playerID].King.Displacement.Coordinates.GetTile() },
			_ => null
		};

		return tiles == null || !tiles.Any() ? m_arena.center : GetCenter(tiles.Select(tile => tile.transform.position));
	}

	#endregion

	private static Vector3 GetCenter ( IEnumerable<Vector3> _positions )
	{
		Bounds bounds = new(_positions.First(), Vector3.zero);
		foreach (Vector3 position in _positions)
			bounds.Encapsulate(position);
		return bounds.center;
	}

	private Vector3 ToWorld ( Vector3 _position )
	{
		return m_origin + m_heading * _position;
	}

	private Vector3 ToSquadFrame ( Component _object )
	{
		return Quaternion.Inverse(m_heading) * (_object.transform.position - m_origin);
	}

	private static bool IsBetween ( float _value, float _min, float _max )
	{
		return _value >= _min && _value <= _max;
	}

	private static void LookAt ( Vector3 _position, Vector3 _target, float _fieldOfView )
	{
		CameraManager.Instance.PlaceCameraAt(_position, Quaternion.LookRotation(_target - _position, Vector3.up), _fieldOfView);
	}

	private static float Span ( float _time, float _start, float _end )
	{
		return Mathf.Clamp01((_time - _start) / (_end - _start));
	}

	private static float Ease ( float _progress )
	{
		return _progress * _progress * _progress * (_progress * (_progress * 6f - 15f) + 10f);
	}

	private static Vector3 Sample ( Vector3[] _points, float _progress )
	{
		float position = Mathf.Clamp01(_progress) * (_points.Length - 1);
		int index = Mathf.Min((int)position, _points.Length - 2);
		float t = position - index;
		Vector3 before = _points[Mathf.Max(0, index - 1)];
		Vector3 from = _points[index];
		Vector3 to = _points[index + 1];
		Vector3 after = _points[Mathf.Min(_points.Length - 1, index + 2)];
		return .5f * (2f * from + (to - before) * t + (2f * before - 5f * from + 4f * to - after) * t * t + (3f * from - before - 3f * to + after) * t * t * t);
	}
}
