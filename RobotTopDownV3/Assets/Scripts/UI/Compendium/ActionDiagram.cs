using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public sealed class ActionDiagram
{
	public const float TICK_SECONDS = .8f;
	public const int ROWS = 3;
	private const float HOLD_SECONDS = 1.1f;
	private const int MAX_SHOWN_DISTANCE = 9;

	public enum Piece { Unit, Foe, Ally, Item, Drone, Ghost, Projectile }

	private enum Delivery { None, Strike, Bolt, Lob, Beam, Burst, Sweep, Pulse, Dash, Jump, Walk, Place, Chain }

	public struct Token
	{
		public Piece piece;
		public Vector2 position;
		public float lift;
		public float alpha;
		public Color ring;
		public float ringAlpha;
	}

	public struct Glow
	{
		public TileCoordinates tile;
		public float alpha;
		public bool isFlash;
	}

	public struct Beam
	{
		public Vector2 from;
		public Vector2 to;
		public float alpha;
	}

	public struct Tag
	{
		public Vector2 position;
		public string text;
		public Color color;
		public float alpha;
	}

	public sealed class Frame
	{
		public readonly List<Glow> glows = new();
		public readonly List<Beam> beams = new();
		public readonly List<Token> tokens = new();
		public readonly List<Tag> tags = new();
		public float progress;

		public void Clear ()
		{
			glows.Clear();
			beams.Clear();
			tokens.Clear();
			tags.Clear();
		}
	}

	private sealed class Actor
	{
		public Piece piece;
		public TileCoordinates tile;
		public Vector2 start;
		public Vector2 end;
		public float appearAt = -1f;
		public float hitAt = -1f;
		public string hitText;
		public Color hitColor = Color.white;
		public AEntityStatus status;
	}

	private static readonly TileCoordinates s_origin = new(0, 0, -1);
	private static readonly Color s_chargeColor = new(.96f, .76f, .17f);
	private static readonly Color s_cooldownColor = new(.42f, .47f, .6f);
	private static readonly Color s_effectColor = new(.35f, .78f, 1f);
	private static readonly Color s_healColor = new(.42f, .89f, .63f);

	private readonly List<TileCoordinates> m_range = new();
	private readonly List<TileCoordinates> m_zone = new();
	private readonly List<TileCoordinates> m_walls = new();
	private readonly List<Actor> m_actors = new();
	private Delivery m_delivery;
	private float m_impact = .4f;
	private readonly int m_damage;
	private readonly int m_hits;
	private readonly int m_heal;
	private readonly int m_strength;
	private readonly AEntityStatus m_status;
	private readonly AEntityStatus m_selfStatus;
	private readonly bool m_vanishes;
	private readonly Vector2 m_aim;
	private readonly Vector2 m_unitEnd;

	public int Preparation { get; }
	public int Perform { get; }
	public int Cooldown { get; }
	public bool HasTempo { get; }
	public float Reach { get; }
	public IReadOnlyList<TileCoordinates> Range => m_range;
	public IReadOnlyList<TileCoordinates> Walls => m_walls;

	private float Duration => (Preparation + Perform + Cooldown) * TICK_SECONDS;

	public ActionDiagram ( EntityActionData _action )
	{
		ActionTooltipContent content = new(_action, null);
		HasTempo = content.HasTempo;
		Preparation = HasTempo ? content.preparation : 0;
		Perform = HasTempo ? Mathf.Max(1, content.Duration) : 1;
		Cooldown = HasTempo ? content.cooldown : 0;
		m_damage = _action.baseDamage;
		m_hits = content.hits;

		if (_action.passiveEffects != null)
			foreach (AEntityPassiveEffect.PassiveEffectContainer container in _action.passiveEffects)
			{
				if (container.enumID == EntityPassiveEffectEnumID.InstantDeath)
					m_vanishes = true;
				if (!GameAssets.current.game.entityEffects.TryGetValue(container.enumID, out AEntityPassiveEffect effect))
					continue;
				if (effect is PushOrPullPassiveEffect push)
					m_strength += push.movementStrength;
				else if (effect is HealPassiveEffect heal)
					m_heal += heal.healAmount;
				else if (effect is ApplyStatusPassiveEffect apply && m_status == null)
					m_status = apply.Status;
			}
		if (_action.IsSpecialAbility && _action.abilityEffect == EntityActionData.SpecialAbilityEffect.Status)
			GameAssets.current.game.entityStatus.TryGetValue(_action.abilityStatus, out m_status);

		int minRange = Mathf.Max(1, _action.minDistance);
		int maxRange = Mathf.Clamp(content.maxRange, minRange, MAX_SHOWN_DISTANCE);
		TileCoordinates target = Ahead(Mathf.Clamp(Mathf.RoundToInt((minRange + maxRange) * .5f), minRange, maxRange));
		Piece other = _action.targetsAllies ? Piece.Ally : Piece.Foe;

		switch (_action.codeType)
		{
			case EntityActionData.ActionCodeType.SpecialAbility:
				m_selfStatus = m_status;
				if (_action.abilityEffect == EntityActionData.SpecialAbilityEffect.Retreat)
					m_unitEnd = Point(Ahead(-1));
				else if (_action.abilityEffect == EntityActionData.SpecialAbilityEffect.Illusion)
				{
					m_unitEnd = Point(Ahead(1));
					Add(Piece.Ghost, s_origin, 0f);
				}
				break;

			case EntityActionData.ActionCodeType.TargetTileMove:
				m_delivery = Delivery.Walk;
				m_unitEnd = m_aim = Point(Ahead(Mathf.Max(1, _action.movementSpeed) * Perform));
				break;

			case EntityActionData.ActionCodeType.JumpMove:
				m_delivery = Delivery.Jump;
				m_walls.Add(Ahead(1));
				m_unitEnd = m_aim = Point(Ahead(maxRange));
				AddRange(_action.minDistance, content.maxRange);
				break;

			case EntityActionData.ActionCodeType.MoveThenAttack:
				m_delivery = Delivery.Dash;
				m_impact = .6f;
				m_aim = Point(Ahead(maxRange));
				m_unitEnd = Point(Ahead(maxRange - 1));
				AddRange(_action.minDistance, content.maxRange);
				AddHit(other, Ahead(maxRange), m_unitEnd, m_impact);
				break;

			case EntityActionData.ActionCodeType.InvokeItem:
			case EntityActionData.ActionCodeType.InvokeEntity:
				m_delivery = Delivery.Place;
				m_aim = Point(Ahead(minRange));
				AddRange(_action.minDistance, content.maxRange);
				Add(_action.codeType == EntityActionData.ActionCodeType.InvokeItem ? Piece.Item : Piece.Drone, Ahead(minRange), .5f);
				break;

			case EntityActionData.ActionCodeType.MoveItem:
				m_delivery = Delivery.Place;
				m_aim = Point(Ahead(maxRange));
				AddRange(_action.minDistance, content.maxRange);
				Actor item = Add(Piece.Item, Ahead(1), -1f);
				item.end = m_aim;
				item.hitAt = .5f;
				break;

			case EntityActionData.ActionCodeType.DeployDrone:
				m_delivery = Delivery.Lob;
				m_impact = .55f;
				m_aim = Point(target);
				AddRange(_action.minDistance, content.maxRange);
				AddDisk(target, _action.aoeMinEffectRange, _action.aoeMaxEffectRange);
				Add(Piece.Drone, target, m_impact);
				break;

			case EntityActionData.ActionCodeType.TurnShield:
			case EntityActionData.ActionCodeType.Escort:
				m_selfStatus = m_status;
				break;

			default:
				if (_action.targetType == EntityActionData.TargetType.Self)
				{
					if (_action.aoeType == EntityActionData.AOEType.Noone)
					{
						m_selfStatus = m_status;
						break;
					}

					m_delivery = Delivery.Pulse;
					AddDisk(s_origin, Mathf.Max(1, _action.aoeMinEffectRange), Mathf.Min(_action.aoeMaxEffectRange, ROWS));
					foreach (TileCoordinates tile in new[] { Ahead(1), Ahead(-1), Ahead(2) })
						if (m_zone.Contains(tile))
							AddHit(Piece.Foe, tile, Vector2.zero, .15f + .25f * tile.DistanceTo(s_origin));
					break;
				}

				AddRange(_action.minDistance, content.maxRange);
				bool isMelee = maxRange <= 1;
				m_delivery = isMelee ? Delivery.Strike : _action.trajectoryType == EntityActionData.TrajectoryType.Direct ? Delivery.Bolt : Delivery.Lob;
				m_impact = isMelee ? .3f : m_delivery == Delivery.Bolt ? .4f : .55f;
				m_aim = Point(target);
				BuildArea(_action, content, target, other, isMelee);
				break;
		}

		Reach = Mathf.Max(4f, m_actors.Select(_actor => Mathf.Max(_actor.start.x, _actor.end.x)).Concat(m_zone.Select(_tile => Point(_tile).x)).Append(m_aim.x).Append(m_unitEnd.x).Max() + 1.5f);
	}

	private void BuildArea ( EntityActionData _action, ActionTooltipContent _content, TileCoordinates _target, Piece _other, bool _isMelee )
	{
		switch (_action.aoeType)
		{
			case EntityActionData.AOEType.Circle:
				int volleys = Mathf.Max(1, _content.targets);
				for (int i = 0; i < volleys; i++)
				{
					TileCoordinates center = Beside(_target, volleys == 1 ? 0 : i - 1);
					AddDisk(center, _action.aoeMinEffectRange, _action.aoeMaxEffectRange);
					AddHit(_other, center, Vector2.zero, m_impact);
				}
				if (_action.aoeMaxEffectRange > 0)
					AddHit(_other, _target.Neighbor((int)HexDirection.NE), Point(_target), m_impact);
				return;

			case EntityActionData.AOEType.Ray:
				int length = _action.aoECenterType == EntityActionData.AOECenterType.Self ? Mathf.Min(_action.aoeMaxEffectRange, MAX_SHOWN_DISTANCE) : _target.X;
				TileCoordinates end = Ahead(length);
				for (int i = 1; i <= length; i++)
				{
					TileCoordinates tile = GridManager.CubeRound(GridManager.CubeLerp(s_origin, end, (float)i / length));
					if (tile.DistanceTo(s_origin) >= _action.aoeMinEffectRange)
						m_zone.Add(tile);
				}
				SetDelivery(Delivery.Burst, .25f);
				AddHit(_other, Ahead(Mathf.Max(1, length / 2)), Vector2.zero, m_impact);
				AddHit(_other, end, Vector2.zero, m_impact);
				return;

			case EntityActionData.AOEType.LargeCone:
			case EntityActionData.AOEType.ThinCone:
				m_zone.AddRange(GridManager.GetConeCoordinates(s_origin, Mathf.Max(1, _action.minDistance), Mathf.Min(_content.maxRange, MAX_SHOWN_DISTANCE), (int)HexDirection.E, _action.aoeType, ( _from, _to ) => true).Distinct());
				m_zone.Sort(( _a, _b ) => Point(_b).y.CompareTo(Point(_a).y));
				SetDelivery(Perform > 1 ? Delivery.Sweep : Delivery.Burst, .3f);
				foreach (TileCoordinates tile in new[] { m_zone[m_zone.Count / 4], m_zone[m_zone.Count * 3 / 4] })
					AddHit(_other, tile, Vector2.zero, m_delivery == Delivery.Sweep ? SweepTime(tile) : m_impact);
				return;

			case EntityActionData.AOEType.LargeArc:
			case EntityActionData.AOEType.ThinArc:
				m_zone.Add(_target);
				foreach (TileCoordinates tile in Disk(_target, Mathf.Max(1, _action.aoeMinEffectRange), Mathf.Max(1, _action.aoeMaxEffectRange)))
					if (GridManager.IsInArc(_target, tile, HexDirection.E, _action.aoeType == EntityActionData.AOEType.LargeArc))
						m_zone.Add(tile);
				foreach (TileCoordinates tile in m_zone.Take(2))
					AddHit(_other, tile, Vector2.zero, m_impact);
				return;

			case EntityActionData.AOEType.Chain:
				SetDelivery(Delivery.Chain, .3f);
				TileCoordinates[] links = { _target, _target.Neighbor((int)HexDirection.NE).Neighbor((int)HexDirection.E), _target.Neighbor((int)HexDirection.SE).Neighbor((int)HexDirection.SE) };
				for (int i = 0; i < Mathf.Min(links.Length, Mathf.Max(1, _action.maxChainedTarget)); i++)
					AddHit(_other, links[i], Vector2.zero, .3f + .2f * i);
				return;

			default:
				int targets = Mathf.Max(1, _content.targets);
				for (int i = 0; i < targets; i++)
					AddHit(_other, Beside(_target, targets == 1 ? 0 : i - 1), Vector2.zero, m_impact + .18f * i);
				return;
		}
	}

	public void Sample ( float _time, Frame _frame )
	{
		_frame.Clear();
		float time = Mathf.Repeat(_time, Duration + HOLD_SECONDS);
		float performStart = Preparation * TICK_SECONDS;
		float performEnd = performStart + Perform * TICK_SECONDS;
		bool isPreparing = time < performStart;
		bool isDone = time >= performEnd;
		bool isCooling = isDone && time < performEnd + Cooldown * TICK_SECONDS;
		float u = isDone ? 1f : Mathf.Clamp01((time - performStart) / (performEnd - performStart));
		_frame.progress = Mathf.Clamp01(time / Duration);

		float telegraph = isPreparing ? .3f + .15f * Mathf.Sin(time * 7f) : !isDone && u < m_impact ? .25f : 0f;
		foreach (TileCoordinates tile in m_zone)
		{
			if (telegraph > 0f && m_delivery != Delivery.Sweep)
				_frame.glows.Add(new Glow { tile = tile, alpha = telegraph });
			float flash = isPreparing || isDone ? 0f : Flash(tile, u);
			if (flash > 0f)
				_frame.glows.Add(new Glow { tile = tile, alpha = flash, isFlash = true });
		}

		if (isPreparing && m_aim != Vector2.zero)
			_frame.beams.Add(new Beam { from = Vector2.zero, to = m_aim, alpha = .45f });
		if (!isPreparing && !isDone)
			AddDelivery(_frame, u);

		foreach (Actor actor in m_actors)
			AddActor(_frame, actor, u, isPreparing, isDone);

		Token unit = new() { piece = Piece.Unit, position = UnitPosition(u, isPreparing, isDone, out float lift), lift = lift, alpha = m_vanishes && u > .5f ? 0f : 1f };
		if (!isPreparing && unit.position != Vector2.zero && (m_delivery == Delivery.Walk || m_delivery == Delivery.Jump || m_delivery == Delivery.Dash || m_delivery == Delivery.None))
			_frame.beams.Add(new Beam { from = Vector2.zero, to = unit.position, alpha = .3f });
		if (isPreparing)
			SetRing(ref unit, s_chargeColor, .55f + .45f * Mathf.Sin(time * 9f));
		else if (isCooling)
			SetRing(ref unit, s_cooldownColor, 1f);
		else if (m_selfStatus != null && u >= .3f)
		{
			SetRing(ref unit, m_selfStatus.color, 1f);
			if (!isDone)
				_frame.tags.Add(new Tag { position = unit.position + Vector2.up * .7f, text = m_selfStatus.GetLocalizedName(), color = m_selfStatus.color, alpha = 1f });
		}
		else if (m_delivery == Delivery.None && !isDone && u > .2f)
			SetRing(ref unit, s_effectColor, 1f - u);
		_frame.tokens.Add(unit);
	}

	private Vector2 UnitPosition ( float _u, bool _isPreparing, bool _isDone, out float _lift )
	{
		_lift = 0f;
		if (_isPreparing)
			return Vector2.zero;

		switch (m_delivery)
		{
			case Delivery.Strike:
				return Vector2.Lerp(Vector2.zero, m_aim, .35f * Lunge(_u, 0f, .3f, .6f));
			case Delivery.Dash:
				Vector2 stop = Vector2.Lerp(Vector2.zero, m_unitEnd, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(_u / .5f)));
				return Vector2.Lerp(stop, m_aim, .35f * Lunge(_u, .5f, .6f, .85f));
			case Delivery.Jump:
				float jump = Mathf.Clamp01(_u / .7f);
				_lift = Mathf.Sin(jump * Mathf.PI) * .9f;
				return Vector2.Lerp(Vector2.zero, m_unitEnd, jump);
			case Delivery.Walk:
			case Delivery.None:
				return Vector2.Lerp(Vector2.zero, m_unitEnd, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(_u / .9f)));
			default:
				return Vector2.zero;
		}
	}

	private void AddDelivery ( Frame _frame, float _u )
	{
		switch (m_delivery)
		{
			case Delivery.Bolt:
			case Delivery.Lob:
				foreach (Actor actor in m_actors.Where(_actor => Arrival(_actor) >= 0f).GroupBy(Arrival).Select(_group => _group.First()))
				{
					float flight = Mathf.Clamp01((_u - (Arrival(actor) - m_impact)) / m_impact);
					if (flight > 0f && flight < 1f)
						_frame.tokens.Add(new Token { piece = actor.piece == Piece.Drone ? Piece.Drone : Piece.Projectile, position = Vector2.Lerp(Vector2.zero, actor.start, flight), lift = m_delivery == Delivery.Lob ? Mathf.Sin(flight * Mathf.PI) * 1.2f : 0f, alpha = 1f });
				}
				break;
			case Delivery.Beam:
				if (_u < m_impact + .25f)
					_frame.beams.Add(new Beam { from = Vector2.zero, to = m_aim, alpha = 1f - Mathf.Clamp01((_u - m_impact) / .25f) });
				break;
			case Delivery.Sweep:
				int index = Mathf.Min(m_zone.Count - 1, Mathf.FloorToInt(_u * m_zone.Count));
				_frame.beams.Add(new Beam { from = Vector2.zero, to = Point(m_zone[index]), alpha = .6f + .4f * Mathf.Repeat(_u * 40f, 1f) });
				break;
			case Delivery.Chain:
				Vector2 from = Vector2.zero;
				foreach (Actor actor in m_actors)
				{
					if (_u >= actor.hitAt - .15f && _u < actor.hitAt + .1f)
						_frame.beams.Add(new Beam { from = from, to = actor.start, alpha = 1f - Mathf.Clamp01((_u - actor.hitAt) / .1f) });
					from = actor.start;
				}
				break;
			case Delivery.Pulse:
				float radius = _u / .75f * (ROWS + .5f);
				foreach (TileCoordinates tile in m_zone)
					if (Mathf.Abs(tile.DistanceTo(s_origin) - radius) < .5f)
						_frame.glows.Add(new Glow { tile = tile, alpha = .9f, isFlash = true });
				break;
		}
	}

	private void AddActor ( Frame _frame, Actor _actor, float _u, bool _isPreparing, bool _isDone )
	{
		if (_actor.appearAt >= 0f && (_isPreparing || _u < _actor.appearAt))
			return;

		float since = _isPreparing || _actor.hitAt < 0f ? -1f : _u - _actor.hitAt;
		float slide = since >= 0f ? Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(since / .25f)) : 0f;
		Token token = new() { piece = _actor.piece, position = Vector2.Lerp(_actor.start, _actor.end, slide), alpha = _actor.piece == Piece.Ghost ? .4f : 1f };
		if (_actor.appearAt >= 0f)
			token.lift = Mathf.Max(0f, 1f - (_u - _actor.appearAt) / .15f) * .5f;
		if (since >= 0f && _actor.status != null)
			SetRing(ref token, _actor.status.color, 1f);
		else if (since >= 0f && since < .4f && _actor.hitText == null && _actor.hitAt >= 0f)
			SetRing(ref token, s_effectColor, 1f - since / .4f);
		_frame.tokens.Add(token);

		if (since < 0f || _isDone || since > .45f)
			return;

		if (since < .3f && _actor.piece != Piece.Item)
			_frame.glows.Add(new Glow { tile = _actor.tile, alpha = .8f * (1f - since / .3f), isFlash = true });
		string text = _actor.hitText ?? (_actor.status != null ? _actor.status.GetLocalizedName() : null);
		if (text != null)
			_frame.tags.Add(new Tag { position = token.position + new Vector2(0f, .6f + since * 1.2f), text = text, color = _actor.hitText != null ? _actor.hitColor : _actor.status.color, alpha = 1f - since / .45f });
	}

	private float Flash ( TileCoordinates _tile, float _u )
	{
		switch (m_delivery)
		{
			case Delivery.Sweep:
				float at = SweepTime(_tile);
				return _u >= at ? Mathf.Clamp01(1f - (_u - at) / .2f) * .8f : 0f;
			case Delivery.Pulse:
				return 0f;
			default:
				return _u >= m_impact ? Mathf.Clamp01(1f - (_u - m_impact) / .45f) * .8f : 0f;
		}
	}

	private float SweepTime ( TileCoordinates _tile ) => (m_zone.IndexOf(_tile) + .5f) / m_zone.Count;

	private static float Arrival ( Actor _actor ) => _actor.hitAt >= 0f ? _actor.hitAt : _actor.piece == Piece.Drone ? _actor.appearAt : -1f;

	private static float Lunge ( float _u, float _start, float _peak, float _end )
	{
		return _u < _start ? 0f : _u < _peak ? (_u - _start) / (_peak - _start) : 1f - Mathf.Clamp01((_u - _peak) / (_end - _peak));
	}

	private static void SetRing ( ref Token _token, Color _color, float _alpha )
	{
		_token.ring = _color;
		_token.ringAlpha = _alpha;
	}

	private Actor Add ( Piece _piece, TileCoordinates _tile, float _appearAt )
	{
		Actor actor = new() { piece = _piece, tile = _tile, start = Point(_tile), end = Point(_tile), appearAt = _appearAt };
		m_actors.Add(actor);
		return actor;
	}

	private void AddHit ( Piece _piece, TileCoordinates _tile, Vector2 _origin, float _hitAt )
	{
		if (m_actors.Any(_actor => _actor.tile.Equals(_tile)))
			return;

		Actor actor = Add(_piece, _tile, -1f);
		actor.hitAt = _hitAt;
		actor.status = m_status;
		if (m_damage > 0)
			actor.hitText = "-" + m_damage + (m_hits > 1 ? " ×" + m_hits : "");
		else if (m_heal > 0)
		{
			actor.hitText = "+" + m_heal;
			actor.hitColor = s_healColor;
		}

		if (m_strength == 0)
			return;

		Vector2 from = _origin == actor.start ? Vector2.zero : _origin;
		actor.end = actor.start + Snap(actor.start - from) * m_strength;
	}

	private void AddRange ( int _min, int _max )
	{
		m_range.AddRange(Disk(s_origin, Mathf.Max(1, _min), Mathf.Min(_max, MAX_SHOWN_DISTANCE + 6)));
	}

	private void AddDisk ( TileCoordinates _center, int _min, int _max )
	{
		foreach (TileCoordinates tile in Disk(_center, _min, _max))
			if (!m_zone.Contains(tile))
				m_zone.Add(tile);
	}

	private void SetDelivery ( Delivery _delivery, float _impact )
	{
		m_delivery = _delivery;
		m_impact = _impact;
	}

	private static IEnumerable<TileCoordinates> Disk ( TileCoordinates _center, int _min, int _max )
	{
		for (int x = -_max; x <= _max; x++)
			for (int z = Mathf.Max(-_max, -x - _max); z <= Mathf.Min(_max, -x + _max); z++)
			{
				TileCoordinates tile = new(_center.X + x, _center.Z + z, -1);
				if (_center.DistanceTo(tile) >= _min)
					yield return tile;
			}
	}

	private static TileCoordinates Ahead ( int _distance ) => new(_distance, 0, -1);

	private static TileCoordinates Beside ( TileCoordinates _tile, int _side ) => _side == 0 ? _tile : _tile.Neighbor(_side < 0 ? (int)HexDirection.NE : (int)HexDirection.SE);

	private static Vector2 Snap ( Vector2 _direction )
	{
		if (_direction == Vector2.zero)
			return Vector2.right;
		float step = Mathf.Round(Mathf.Atan2(_direction.y, _direction.x) / (Mathf.PI / 3f)) * (Mathf.PI / 3f);
		return new Vector2(Mathf.Cos(step), Mathf.Sin(step));
	}

	public static Vector2 Point ( TileCoordinates _tile ) => new(_tile.X + _tile.Z * .5f, _tile.Z * .8660254f);
}
