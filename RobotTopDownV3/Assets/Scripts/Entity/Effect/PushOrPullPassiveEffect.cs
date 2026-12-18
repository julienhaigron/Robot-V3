using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(fileName = "PushOrPull", menuName = "ScriptableObject/PassiveEffect/PushOrPull")]
public class PushOrPullPassiveEffect : AEntityPassiveEffect
{
	private const int HexDirectionCount = 6;

	public int movementStrength = 0;

	public override void ApplyEffect ( Entity _entity, Entity _targetEntity, PassiveEffectContainer _effectContainer )
	{
		ApplyEffect(_entity, _targetEntity, _effectContainer, null);
	}

	public struct PushPrediction
	{
		public Tile destination;
		public Entity blockingEntity;
		public Tile blockingTile;
		public bool didCollide;
		public bool fallsIntoVoid;
	}

	public PushPrediction PredictPush ( Entity _targetEntity, Tile _originTile, Tile _casterTile )
	{
		Tile origin = _targetEntity.Displacement.Coordinates.GetTile();
		PushPrediction prediction = new() { destination = origin };
		if (_targetEntity.Status.Contains(EntityStatusEnumID.Anchored))
			return prediction;

		Tile from = _originTile == null || _originTile == origin ? _casterTile : _originTile;
		if (origin == null || from == null || from == origin)
			return prediction;

		int direction = GridManager.Instance.GetClosestOrientation(origin, from);
		if (movementStrength > 0)
			direction = (direction + 3) % HexDirectionCount;

		int stepAmount = Mathf.Abs(movementStrength);
		for (int i = 0; i < stepAmount; i++)
		{
			Tile nextTile = prediction.destination.Neighbors[direction];
			bool isVoid = nextTile != null && nextTile.GroundType == TileGroundType.Void;

			if (nextTile == null || (!isVoid && nextTile.IsObstacle(false)))
			{
				prediction.blockingTile = nextTile;
				prediction.didCollide = true;
				break;
			}

			Entity occupant = nextTile.GetBlockingEntityFor(_targetEntity);
			if (occupant != null)
			{
				prediction.blockingEntity = occupant;
				prediction.didCollide = true;
				break;
			}

			prediction.destination = nextTile;

			if (isVoid && !_targetEntity.Status.Contains(EntityStatusEnumID.Flying))
			{
				prediction.fallsIntoVoid = true;
				break;
			}
		}

		return prediction;
	}

	public override void ApplyEffect ( Entity _entity, Entity _targetEntity, PassiveEffectContainer _effectContainer, Tile _originTile )
	{
		Tile origin = _targetEntity.Displacement.Coordinates.GetTile();
		PushPrediction push = PredictPush(_targetEntity, _originTile, _entity.Displacement.Coordinates.GetTile());
		Tile destination = push.destination;

		if (push.didCollide)
		{
			ApplyCollisionDamage(_targetEntity, push.blockingEntity, push.blockingTile);
			ApplyCollisionStatus(_entity, _targetEntity);
		}

		if (destination != origin && !_targetEntity.Equipment.IsDead)
		{
			TurnManager.RecordedEvent movementEvent = new((movementStrength > 0 ? "Push " : "Pull ") + _targetEntity.Data.name
				+ " (" + this.GetLocalizedName() + ")");
			TurnManager.Instance.AddGameEvent(movementEvent);
			_targetEntity.Displacement.ShoveToTile(destination.coordinates.ID, movementEvent.EndEvent);
		}

		base.ApplyEffect(_entity, _targetEntity, _effectContainer);
	}

	private void ApplyCollisionDamage ( Entity _pushedEntity, Entity _blockingEntity, Tile _blockingTile )
	{
		int collisionDamage = GameConfig.current.game.pushCollisionDamage;
		if (collisionDamage <= 0)
			return;

		TakeCollisionDamage(_pushedEntity, collisionDamage);

		if (_blockingEntity != null)
			TakeCollisionDamage(_blockingEntity, collisionDamage);

		if (_blockingTile != null && _blockingTile.Wall != null && _blockingTile.Wall.Health > 0)
			_blockingTile.Wall.TakeDamage(collisionDamage);
	}

	private static void ApplyCollisionStatus ( Entity _pusher, Entity _pushedEntity )
	{
		GameConfig.GameSettings config = GameConfig.current.game;
		if (config.pushCollisionStatusDuration > 0 && !_pushedEntity.Equipment.IsDead)
			_pushedEntity.AddStatus(config.pushCollisionStatus, config.pushCollisionStatusDuration, _pusher);
	}

	private void TakeCollisionDamage ( Entity _entity, int _damage )
	{
		if (_entity.Equipment.IsDead)
			return;

		int damage = _entity.Equipment.GetDamageAfterResistances(_damage);
		LogConsole.AddLog(string.Format(LocalizationManager.Instance.Get(LocalizationKey.log_collision_damage), LogConsole.Unit(_entity), LogConsole.Value(damage)), LogConsole.LogEventType.Damage, null, _entity);

		_entity.Equipment.TakeDamage(new EntityEquipmentPlugin.TakeDamageCallback()
		{
			entityAttacker = null,
			entityTargeted = _entity,
			damage = damage
		});
	}
}
