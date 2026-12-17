using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

[Serializable]
public class LadderStable
{
	public string nameKey;
	public string challengerId = "";
	public EntityEquipmentData.EntityFaction faction;
	public int losses;
	public GameDatas.ProceduralMatchData match = new();
	public bool isZenith;
	public string sceneName = "";
	public string launchLabelKey = "";

	public bool IsChallenger => !string.IsNullOrEmpty(challengerId);
	public bool IsBoss => IsChallenger || isZenith;
	public ChallengerData Challenger => ProceduralMatchGenerator.FindChallenger(challengerId);
	public MissionData Mission
	{
		get
		{
			MissionData mission = match.GetMissionData();
			mission.SetSponsor(faction);
			return mission;
		}
	}

	public string GetLocalizedName ()
	{
		return LocalizationManager.Instance.Get(nameKey);
	}

	public string GetIdentityText ()
	{
		LocalizationManager localization = LocalizationManager.Instance;
		return isZenith ? string.Format(localization.Get(LocalizationKey.ladder_zenith_team), match.type.GetLocalizedTitle())
			: IsChallenger ? string.Format(localization.Get(LocalizationKey.ladder_challenger_type), match.type.GetLocalizedTitle())
			: string.Format(localization.Get(LocalizationKey.ladder_sponsor), EntityEquipmentData.GetLocalizedFactionName(faction));
	}
}

[Serializable]
public class DivisionLadder
{
	public enum Result { None, Stay, Climb, Promotion }

	private const int ThirdPlace = 3;

	public int division;
	public int playerRank;
	public List<LadderStable> stables = new();
	public List<string> usedNameKeys = new();
	public bool isChallengeLaunched;
	public bool isExhibitionLaunched;
	public bool exhibitionDue;
	[System.NonSerialized] public Result lastResult;
	[System.NonSerialized] public int lastResultRank;
	[System.NonSerialized] public int lastResultDivision;

	public bool IsStarted => division > 0;
	public GameConfig.DivisionRules Rules => GetRules(division);
	public bool IsFinished => IsStarted && Rules == null;
	public int StableCount => stables.Count + 1;
	public LadderStable Opponent => playerRank >= 2 && playerRank - 2 < stables.Count ? stables[playerRank - 2] : null;
	public float Progress => StableCount <= 1 ? 1f : (StableCount - playerRank) / (float)(StableCount - 1);
	public bool IsDescent => Rules != null && Rules.IsDescent;
	public int DescentLevel => StableCount - playerRank;
	public bool IsBigMatchLaunched => isExhibitionLaunched || (isChallengeLaunched && Opponent != null && (IsDescent || Opponent.IsBoss));

	public static GameConfig.DivisionRules GetRules ( int _division )
	{
		GameConfig.DivisionRules[] divisions = GameConfig.current.game.divisions;
		return divisions != null && _division >= 1 && _division <= divisions.Length ? divisions[_division - 1] : null;
	}

	public static GameConfig.DivisionRules GetRulesOrFirst ( int _division )
	{
		GameConfig.DivisionRules[] divisions = GameConfig.current.game.divisions;
		return divisions == null || divisions.Length == 0 ? null : divisions[Mathf.Clamp(_division - 1, 0, divisions.Length - 1)];
	}

	public int GetRank ( LadderStable _stable )
	{
		int index = stables.IndexOf(_stable);
		return index < 0 ? -1 : index < playerRank - 1 ? index + 1 : index + 2;
	}

	public bool IsBeaten ( LadderStable _stable )
	{
		return stables.IndexOf(_stable) >= playerRank - 1;
	}

	public void Start ( int _division, GameDatas.PlayerSave _save )
	{
		division = _division;
		stables.Clear();
		isChallengeLaunched = false;
		exhibitionDue = false;
		playerRank = 1;

		GameConfig.DivisionRules rules = Rules;
		if (rules == null)
			return;

		if (rules.IsDescent)
			AddDescentRungs(rules, _save);
		else
		{
			AddChallengers(rules);
			AddRivals(rules);
		}

		playerRank = StableCount;
		_save.QueueStoryScene(rules.arrivalScene);
	}

	private void AddChallengers ( GameConfig.DivisionRules _rules )
	{
		for (int i = _rules.challengerIds.Count - 1; i >= 0; i--)
		{
			ChallengerData challenger = ProceduralMatchGenerator.FindChallenger(_rules.challengerIds[i]);
			GameDatas.ProceduralMatchData match = challenger == null ? null : ProceduralMatchGenerator.GenerateChallengerMatch(challenger, _rules);
			if (match == null)
			{
				Debug.LogWarning("Challenger " + _rules.challengerIds[i] + " cannot join the ladder of division " + division + ": missing data or maps.");
				continue;
			}

			stables.Add(new LadderStable { nameKey = challenger.NameKey, challengerId = challenger.id, faction = match.GetMissionData().GetDominantFaction(), match = match });
		}
	}

	private void AddRivals ( GameConfig.DivisionRules _rules )
	{
		for (int i = 0; i < _rules.rivalCount; i++)
		{
			float strength = _rules.rivalCount <= 1 ? 1f : 1f - i / (float)(_rules.rivalCount - 1);
			int unitCount = Mathf.RoundToInt(Mathf.Lerp(_rules.rivalUnits.x, _rules.rivalUnits.y, strength));
			int maxEnergy = Mathf.RoundToInt(Mathf.Lerp(_rules.rivalEnergy.x, _rules.rivalEnergy.y, strength));
			EntityEquipmentData.EntityFaction faction = GameDatas.PlayerSave.DayData.ShopFactions[UnityEngine.Random.Range(0, GameDatas.PlayerSave.DayData.ShopFactions.Length)];
			GameDatas.ProceduralMatchData match = ProceduralMatchGenerator.GenerateRivalMatch(_rules, unitCount, maxEnergy, faction);
			if (match != null)
				stables.Add(new LadderStable { nameKey = PickRivalName(), faction = faction, match = match });
		}
	}

	private void AddDescentRungs ( GameConfig.DivisionRules _rules, GameDatas.PlayerSave _save )
	{
		for (int i = _rules.descentRungs.Count - 1; i >= 0; i--)
		{
			GameConfig.ZenithMatchRules rung = _rules.descentRungs[i];
			GameDatas.ProceduralMatchData match = ProceduralMatchGenerator.GenerateZenithMatch(rung, _rules, _save);
			if (match == null)
			{
				Debug.LogWarning("Descente rung " + rung.nameKey + " cannot be generated: no map for " + rung.type + ".");
				continue;
			}

			stables.Add(new LadderStable
			{
				nameKey = rung.nameKey,
				isZenith = true,
				sceneName = rung.briefing != null ? rung.briefing.name : "",
				launchLabelKey = rung.launchLabelKey ?? "",
				faction = match.GetMissionData().GetDominantFaction(),
				match = match
			});
		}
	}

	private string PickRivalName ()
	{
		List<string> keys = GameConfig.current.game.rivalNameKeys.Where(key => !string.IsNullOrEmpty(key)).ToList();
		List<string> fresh = keys.Where(key => !usedNameKeys.Contains(key) && stables.All(stable => stable.nameKey != key)).ToList();
		string pick = fresh.Count > 0 ? fresh[UnityEngine.Random.Range(0, fresh.Count)] : keys.Count > 0 ? keys[UnityEngine.Random.Range(0, keys.Count)] : "";
		usedNameKeys.Add(pick);
		return pick;
	}

	public static string FormatRank ( int _rank )
	{
		return string.Format(LocalizationManager.Instance.Get(LocalizationKey.ladder_rank), _rank);
	}

	public static string GetDivisionName ( int _division )
	{
		GameConfig.DivisionRules rules = GetRules(_division);
		return LocalizationManager.Instance.Get(rules != null ? rules.nameKey : LocalizationKey.ladder_complete.ToKey());
	}

	public string GetResultText ( bool _isWin )
	{
		return FormatResult(Preview(_isWin), playerRank, division);
	}

	public string GetLastResultText ()
	{
		return FormatResult(lastResult, lastResultRank, lastResultDivision);
	}

	private static string FormatResult ( Result _result, int _rank, int _division )
	{
		LocalizationManager localization = LocalizationManager.Instance;
		GameConfig.DivisionRules rules = GetRules(_division);
		if (rules != null && rules.IsDescent)
		{
			int level = rules.descentRungs.Count + 2 - _rank;
			return _result switch
			{
				Result.Stay => string.Format(localization.Get(LocalizationKey.descent_result_stop), level, rules.descentRungs.Count),
				Result.Climb => string.Format(localization.Get(LocalizationKey.descent_result_climb), level, rules.descentRungs.Count),
				Result.Promotion => localization.Get(LocalizationKey.descent_result_champion),
				_ => ""
			};
		}

		return _result switch
		{
			Result.Stay => string.Format(localization.Get(LocalizationKey.ladder_result_stay), FormatRank(_rank)),
			Result.Climb => string.Format(localization.Get(LocalizationKey.ladder_result_climb), FormatRank(_rank), FormatRank(_rank - 1)),
			Result.Promotion => string.Format(localization.Get(LocalizationKey.ladder_result_promotion), GetDivisionName(_division + 1)),
			_ => ""
		};
	}

	public string GetNextChallengeText ( GameDatas.PlayerSave _save )
	{
		LadderStable opponent = Opponent;
		if (opponent == null)
			return "";

		LocalizationManager localization = LocalizationManager.Instance;
		if (_save.CanChallenge)
			return IsDescent ? string.Format(localization.Get(LocalizationKey.descent_today), opponent.GetLocalizedName())
				: string.Format(localization.Get(LocalizationKey.ladder_today_challenge), opponent.GetLocalizedName(), FormatRank(playerRank - 1));
		return string.Format(localization.Get(LocalizationKey.ladder_next_challenge_on), GameConfig.current.game.rankingFirstDay + 1, opponent.GetLocalizedName());
	}

	public string GetBriefingLabel ()
	{
		LocalizationManager localization = LocalizationManager.Instance;
		if (isExhibitionLaunched)
			return localization.Get(LocalizationKey.briefing_exhibition);

		LadderStable opponent = Opponent;
		if (!isChallengeLaunched || opponent == null)
			return null;

		return IsDescent ? string.Format(localization.Get(LocalizationKey.briefing_descent), DescentLevel + 1, StableCount - 1)
			: opponent.IsChallenger ? string.Format(localization.Get(LocalizationKey.briefing_challenger), opponent.GetLocalizedName())
			: string.Format(localization.Get(LocalizationKey.briefing_ladder_challenge), FormatRank(playerRank), FormatRank(playerRank - 1));
	}

	public string GetStandingText ()
	{
		if (!IsStarted)
			return "";
		if (IsFinished)
			return LocalizationManager.Instance.Get(LocalizationKey.ladder_complete);

		string position = IsDescent ? string.Format(LocalizationManager.Instance.Get(LocalizationKey.descent_level), DescentLevel, StableCount - 1) : FormatRank(playerRank);
		return GetDivisionName(division) + " \u00B7 " + position;
	}

	public Result Preview ( bool _isWin )
	{
		if (!isChallengeLaunched || Opponent == null)
			return Result.None;

		return !_isWin ? Result.Stay : playerRank - 1 > 1 ? Result.Climb : Result.Promotion;
	}

	public Result Resolve ( bool _isWin, GameDatas.PlayerSave _save )
	{
		Result result = Preview(_isWin);
		LadderStable opponent = Opponent;
		GameConfig.DivisionRules rules = Rules;
		isChallengeLaunched = false;
		isExhibitionLaunched = false;
		lastResult = result;
		lastResultRank = playerRank;
		lastResultDivision = division;

		switch (result)
		{
			case Result.Stay:
				opponent.losses++;
				break;
			case Result.Climb:
			case Result.Promotion:
				if (opponent.IsChallenger)
					_save.MarkChallengerBeaten(opponent.challengerId);
				playerRank--;
				if (result == Result.Climb && playerRank == ThirdPlace)
				{
					exhibitionDue = rules.HasExhibition;
					_save.QueueStoryScene(rules.thirdPlaceScene);
				}
				if (result == Result.Promotion)
				{
					if (rules.promotionEvent != null)
						_save.pendingDayEventName = rules.promotionEvent.name;
					_save.QueueStoryScene(rules.promotionScene);
					_save.pendingEnding = rules.IsDescent;
					Start(division + 1, _save);
				}
				break;
		}

		return result;
	}
}
