using System.Linq;
using UnityEngine;

public sealed class CloseUpFraming
{
	private const int c_directionCount = 24;
	private const float c_duelMaxDistance = 8f;
	private const float c_victimRadius = 5.4f;
	private const float c_victimOffset = 1.3f;
	private const float c_duelMargin = 1.5f;
	private const float c_duelMinRadius = 4.2f;
	private const float c_targetHeight = 1.3f;
	private const float c_duelFit = .754f;
	private const float c_keptAnglePenalty = 2.5f;

	private readonly Entity m_actor;
	private readonly Entity m_victim;
	private readonly bool m_isKill;

	public Vector3 Direction { get; private set; }
	public bool IsAlive => m_actor != null && m_victim != null;

	public CloseUpFraming ( ForecastStrike _strike, CloseUpFraming _previous )
	{
		m_actor = _strike.actor.IsShownToLocalPlayer ? _strike.actor : _strike.victim;
		m_victim = _strike.victim;
		m_isKill = _strike.isKill;

		Vector3 actor = TileCenterOf(m_actor);
		Vector3 victim = TileCenterOf(m_victim);
		StandingWalls walls = new();
		(Vector3 direction, float cost) best = Enumerable.Range(0, c_directionCount)
			.Select(index => Quaternion.Euler(0f, index * 360f / c_directionCount, 0f) * Vector3.back)
			.Select(direction => (direction, cost: GetCost(direction, actor, victim, walls)))
			.OrderBy(candidate => candidate.cost).First();

		bool keepsAngle = _previous != null && _previous.IsSamePairAs(this) && GetCost(_previous.Direction, actor, victim, walls) <= best.cost + c_keptAnglePenalty;
		Direction = keepsAngle ? _previous.Direction : best.direction;
	}

	public bool IsSamePairAs ( CloseUpFraming _other )
	{
		return _other != null && m_actor == _other.m_actor && m_victim == _other.m_victim && m_isKill == _other.m_isKill;
	}

	public void GetPose ( float _pushIn, out Vector3 _position, out Vector3 _target )
	{
		Vector3 actor = GroundOf(m_actor.transform.position);
		Vector3 victim = GroundOf(m_victim.transform.position);
		_target = GetTarget(actor, victim) + Vector3.up * c_targetHeight;
		_position = Vector3.MoveTowards(GetPosition(Direction, actor, victim), _target, _pushIn);
	}

	private bool IsCentredOnVictim ( Vector3 _actor, Vector3 _victim )
	{
		return m_isKill || (_victim - _actor).magnitude > c_duelMaxDistance;
	}

	private Vector3 GetTarget ( Vector3 _actor, Vector3 _victim )
	{
		return IsCentredOnVictim(_actor, _victim)
			? Vector3.MoveTowards(_victim, _actor, Mathf.Min(c_victimOffset, (_actor - _victim).magnitude * .5f))
			: (_actor + _victim) * .5f;
	}

	private Vector3 GetPosition ( Vector3 _direction, Vector3 _actor, Vector3 _victim )
	{
		float radius = IsCentredOnVictim(_actor, _victim) ? c_victimRadius : Mathf.Max(c_duelMinRadius, ((_victim - _actor).magnitude * .5f + c_duelMargin) / c_duelFit);
		return GetTarget(_actor, _victim) + _direction * radius + Vector3.up * (1.2f + radius * .07f);
	}

	private float GetCost ( Vector3 _direction, Vector3 _actor, Vector3 _victim, StandingWalls _walls )
	{
		bool isCentredOnVictim = IsCentredOnVictim(_actor, _victim);
		Vector3 camera = GroundOf(GetPosition(_direction, _actor, _victim));
		float cost = _walls.IsNear(camera, 1.25f) ? 20f : 0f;
		cost += _walls.CountBetween(_victim, camera) * 4f + _walls.CountBetween(_actor, camera) * (isCentredOnVictim ? .8f : 2.5f);

		foreach (Entity unit in GameManager.Instance.PlayersEntityAnchor.SelectMany(anchor => anchor.Entities))
		{
			if (unit == null || unit == m_actor || unit == m_victim || unit.Equipment.IsDead || !unit.IsShownToLocalPlayer)
				continue;

			Vector3 position = TileCenterOf(unit);
			if ((position - camera).magnitude < 1.9f)
				cost += 7f;
			if (GetDistanceToSegment(position, camera, _victim) < 1.1f)
				cost += 6f;
			if (GetDistanceToSegment(position, camera, _actor) < 1f)
				cost += isCentredOnVictim ? 1.5f : 4f;
		}

		if (GetDistanceToSegment(_actor, camera, _victim) < 1f)
			cost += 3f;

		float alignment = Vector3.Dot(_direction, (_victim - _actor).normalized);
		cost += Mathf.Abs(alignment) * 1.6f;
		if (isCentredOnVictim && alignment < 0f)
			cost += .9f;
		return Vector3.Dot(_direction, Vector3.back) < 0f ? cost + .25f : cost;
	}

	private static float GetDistanceToSegment ( Vector3 _point, Vector3 _start, Vector3 _end )
	{
		Vector3 segment = _end - _start;
		float progress = Mathf.Clamp01(Vector3.Dot(_point - _start, segment) / Mathf.Max(.01f, segment.sqrMagnitude));
		return (_point - _start - segment * progress).magnitude;
	}

	private static Vector3 TileCenterOf ( Entity _unit )
	{
		return GroundOf(_unit.Displacement.Coordinates.GetTile().transform.position);
	}

	private static Vector3 GroundOf ( Vector3 _position )
	{
		return new Vector3(_position.x, 0f, _position.z);
	}
}
