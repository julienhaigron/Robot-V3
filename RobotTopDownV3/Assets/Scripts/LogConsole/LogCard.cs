using System.Collections.Generic;
using UnityEngine;

public class LogCard
{
	public enum Kind { HitRoll, StatusRoll, Damage, Status, Death, Sabotage, Action, Note }
	public enum Tone { Neutral, Up, Down }
	public enum ColumnKind { Neutral, Attack, Defense }

	public readonly struct Row
	{
		public readonly string label;
		public readonly string value;

		public Row ( string _label, string _value )
		{
			label = _label;
			value = _value;
		}
	}

	public class Column
	{
		public readonly ColumnKind kind;
		public readonly string title;
		public readonly string total;
		public readonly List<Row> rows = new();

		public Column ( ColumnKind _kind, string _title, float _total )
		{
			kind = _kind;
			title = _title;
			total = _total.ToPercentText();
		}

		public void Add ( string _label, float _ratio )
		{
			int percent = _ratio.ToPercent();
			if (percent != 0)
				rows.Add(new Row(_label, Signed(percent)));
		}

		public void Add ( LocalizationKey _label, float _ratio )
		{
			Add(LocalizationManager.Instance.Get(_label), _ratio);
		}
	}

	public class DamageStep
	{
		public string amount;
		public string label;
		public string value;
		public Tone tone;
	}

	public class DamageLine
	{
		public readonly int baseValue;
		public readonly List<DamageStep> steps = new();
		public int final;

		public DamageLine ( int _baseValue )
		{
			baseValue = _baseValue;
			final = _baseValue;
		}

		public void AddFactor ( float _factor, float _value )
		{
			if (Mathf.Approximately(_factor, 1f))
				return;

			steps.Add(new DamageStep { amount = "x" + _factor.ToString("0.##"), label = LocalizationManager.Instance.Get(LocalizationKey.log_card_step_action), value = _value.ToString("0.#"), tone = _factor > 1f ? Tone.Up : Tone.Down });
		}

		public void AddPercent ( string _label, float _ratio, float _value )
		{
			int percent = _ratio.ToPercent();
			if (percent == 0)
				return;

			steps.Add(new DamageStep { amount = string.Format(LocalizationManager.Instance.Get(LocalizationKey.tooltip_percent), Signed(percent)), label = _label, value = _value.ToString("0.#"), tone = percent > 0 ? Tone.Up : Tone.Down });
		}

		public void AddPercent ( LocalizationKey _label, float _ratio, float _value )
		{
			AddPercent(LocalizationManager.Instance.Get(_label), _ratio, _value);
		}
	}

	public readonly Kind kind;
	public readonly string title;
	public string actor;
	public string target;
	public Sprite icon;
	public Color? accent;

	public string verdict;
	public Tone verdictTone;
	public bool isDamageVerdict;
	public bool isVerdictValue;

	public bool hasRoll;
	public float chance;
	public float? roll;
	public string equation;
	public Tile.TileDirectionType? attackSide;
	public bool hasCover;
	public bool isInterception;
	public readonly List<Column> columns = new();

	public DamageLine damage;

	public AEntityStatus status;
	public bool showDuration;
	public int duration;
	public int remaining;

	public readonly List<Row> facts = new();
	public bool hasHealth;
	public int health;
	public int maxHealth;

	public string description;

	public readonly List<LogCard> steps = new();

	public bool HasBody => hasRoll || columns.Count > 0 || !string.IsNullOrEmpty(equation) || damage != null || status != null || facts.Count > 0 || !string.IsNullOrEmpty(description);
	public bool HasDetails => steps.Count > 0 || HasBody;

	public LogCard ( Kind _kind, string _title )
	{
		kind = _kind;
		title = _title;
	}

	public static LogCard Action ( EntityActionData _action, string _actor, string _target )
	{
		return new LogCard(Kind.Action, _action.GetLocalizedName()) { icon = _action.icon, actor = _actor, target = _target };
	}

	public static LogCard Note ( LocalizationKey _title, string _target )
	{
		return new LogCard(Kind.Note, LocalizationManager.Instance.Get(_title)) { target = _target };
	}

	public static LogCard Miss ( string _actor, string _target )
	{
		LocalizationManager localization = LocalizationManager.Instance;
		return new LogCard(Kind.HitRoll, localization.Get(LocalizationKey.log_card_hit_roll))
		{
			actor = _actor,
			target = _target,
			verdict = localization.Get(LocalizationKey.log_card_miss),
			verdictTone = Tone.Down
		};
	}

	public string Finish ( string _actor, string _action )
	{
		SetActionVerdict();
		string result = Summarize(out bool isGrouped);
		LocalizationManager localization = LocalizationManager.Instance;
		if (string.IsNullOrEmpty(result))
			return string.Format(localization.Get(LocalizationKey.log_action_line), _actor, _action, target);
		return isGrouped ? string.Format(localization.Get(LocalizationKey.log_action_line_groups), _actor, _action, result)
			: string.Format(localization.Get(LocalizationKey.log_action_line_result), _actor, _action, target, result);
	}

	private void SetActionVerdict ()
	{
		int totalDamage = 0;
		bool hasDamage = false;
		bool hasRoll = false;
		bool hasHit = false;
		foreach (LogCard step in steps)
		{
			if (step.kind == Kind.HitRoll)
			{
				hasRoll = true;
				hasHit |= step.verdictTone == Tone.Up;
			}
			else if (step.kind == Kind.Damage && step.damage != null)
			{
				hasDamage = true;
				totalDamage += step.damage.final;
			}
		}

		if (hasDamage)
			SetDamageVerdict(totalDamage);
		else if (hasRoll)
		{
			verdict = LocalizationManager.Instance.Get(hasHit ? LocalizationKey.log_card_hit : LocalizationKey.log_card_miss);
			verdictTone = hasHit ? Tone.Up : Tone.Down;
		}
	}

	private string Summarize ( out bool _isGrouped )
	{
		LocalizationManager localization = LocalizationManager.Instance;
		List<string> targets = new();
		Dictionary<string, List<string>> tokens = new();
		HashSet<string> damagedTargets = new();
		foreach (LogCard step in steps)
			if (step.kind == Kind.Damage)
				damagedTargets.Add(step.target ?? string.Empty);

		foreach (LogCard step in steps)
		{
			string token = step.kind switch
			{
				Kind.HitRoll => step.verdictTone == Tone.Up
					? damagedTargets.Contains(step.target ?? string.Empty) ? null : localization.Get(LocalizationKey.log_card_hit).ToLower()
					: LogConsole.Muted(localization.Get(LocalizationKey.log_card_miss).ToLower()),
				Kind.StatusRoll => step.verdictTone == Tone.Up ? LogConsole.Status(step.status)
					: LogConsole.Muted(step.status.GetLocalizedName() + " " + localization.Get(LocalizationKey.log_card_resisted).ToLower()),
				Kind.Damage => string.Format(localization.Get(LocalizationKey.log_exchange_damage), LogConsole.Value(step.verdict)),
				Kind.Status => step.status != null ? LogConsole.Status(step.status) : step.title,
				Kind.Note => LogConsole.Muted(step.title.ToLower()),
				_ => null
			};
			if (string.IsNullOrEmpty(token))
				continue;

			string key = step.target ?? string.Empty;
			if (!tokens.TryGetValue(key, out List<string> list))
			{
				tokens[key] = list = new();
				targets.Add(key);
			}
			list.Add(token);
		}

		List<string> groups = new(targets.Count);
		_isGrouped = false;
		foreach (string key in targets)
		{
			string joined = string.Join(", ", tokens[key]);
			bool isNamed = key.Length > 0 && (targets.Count > 1 || key != target);
			_isGrouped |= isNamed;
			groups.Add(isNamed ? string.Format(localization.Get(LocalizationKey.log_exchange_target), key, joined) : joined);
		}

		return string.Join(" ; ", groups);
	}

	public static LogCard Roll ( Kind _kind, LocalizationKey _title, string _actor, string _target, float _score, float _roll, bool _isSuccess, LocalizationKey _success, LocalizationKey _failure )
	{
		bool isCertain = _score >= 1f;
		LocalizationManager localization = LocalizationManager.Instance;
		return new LogCard(_kind, localization.Get(_title))
		{
			actor = _actor,
			target = _target,
			hasRoll = true,
			chance = Mathf.Clamp01(_score),
			roll = isCertain ? null : _roll,
			verdict = localization.Get(isCertain ? LocalizationKey.log_card_guaranteed : _isSuccess ? _success : _failure),
			verdictTone = _isSuccess ? Tone.Up : Tone.Down
		};
	}

	public static LogCard Status ( AEntityStatus _status, string _unitName, int _duration, int _remaining )
	{
		return new LogCard(Kind.Status, _status.GetLocalizedName())
		{
			actor = _unitName,
			icon = _status.icon,
			accent = _status.color,
			status = _status,
			showDuration = true,
			duration = _duration,
			remaining = _remaining,
			description = _status.GetLocalizedDescription()
		};
	}

	public Column AddColumn ( ColumnKind _kind, LocalizationKey _title, float _total )
	{
		Column column = new(_kind, LocalizationManager.Instance.Get(_title), _total);
		columns.Add(column);
		return column;
	}

	public DamageLine SetDamage ( int _baseValue )
	{
		damage = new(_baseValue);
		return damage;
	}

	public void AddFact ( LocalizationKey _label, string _value )
	{
		facts.Add(new Row(LocalizationManager.Instance.Get(_label), _value));
	}

	public void SetDamageVerdict ( int _damage )
	{
		verdict = _damage.ToString();
		isVerdictValue = true;
		isDamageVerdict = true;
	}

	public void SetHealth ( int _health, int _maxHealth )
	{
		hasHealth = true;
		health = _health;
		maxHealth = _maxHealth;
		AddFact(LocalizationKey.log_card_health, _health + " / " + _maxHealth);
	}

	public static string Signed ( int _value )
	{
		return (_value > 0 ? "+" : "-") + Mathf.Abs(_value);
	}
}
