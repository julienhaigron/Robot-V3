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

	public bool IsChallenger => !string.IsNullOrEmpty(challengerId);
	public ChallengerData Challenger => ProceduralMatchGenerator.FindChallenger(challengerId);
	public MissionData Mission => match.GetMissionData();

	public string GetLocalizedName ()
	{
		return LocalizationManager.Instance.Get(nameKey);
	}
}

[Serializable]
public class DivisionLadder
{
	public enum Result { None, Stay, Climb, Promotion }

	public int division;
	public int playerRank;
	public List<LadderStable> stables = new();
	public List<string> usedNameKeys = new();
	public bool isChallengeLaunched;

	public bool IsStarted => division > 0;
	public GameConfig.DivisionRules Rules => GetRules(division);
	public bool IsFinished => IsStarted && Rules == null;
	public int StableCount => stables.Count + 1;
	public LadderStable Opponent => playerRank >= 2 && playerRank - 2 < stables.Count ? stables[playerRank - 2] : null;
	public float Progress => StableCount <= 1 ? 1f : (StableCount - playerRank) / (float)(StableCount - 1);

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

	public void Start ( int _division )
	{
		division = _division;
		stables.Clear();
		isChallengeLaunched = false;
		playerRank = 1;

		GameConfig.DivisionRules rules = Rules;
		if (rules == null)
			return;

		for (int i = rules.challengerIds.Count - 1; i >= 0; i--)
		{
			ChallengerData challenger = ProceduralMatchGenerator.FindChallenger(rules.challengerIds[i]);
			GameDatas.ProceduralMatchData match = challenger == null ? null : ProceduralMatchGenerator.GenerateChallengerMatch(challenger, rules);
			if (match == null)
			{
				Debug.LogWarning("Challenger " + rules.challengerIds[i] + " cannot join the ladder of division " + _division + ": missing data or maps.");
				continue;
			}

			stables.Add(new LadderStable { nameKey = challenger.NameKey, challengerId = challenger.id, faction = match.GetMissionData().GetDominantFaction(), match = match });
		}

		for (int i = 0; i < rules.rivalCount; i++)
		{
			float strength = rules.rivalCount <= 1 ? 1f : 1f - i / (float)(rules.rivalCount - 1);
			int unitCount = Mathf.RoundToInt(Mathf.Lerp(rules.rivalUnits.x, rules.rivalUnits.y, strength));
			int maxEnergy = Mathf.RoundToInt(Mathf.Lerp(rules.rivalEnergy.x, rules.rivalEnergy.y, strength));
			EntityEquipmentData.EntityFaction faction = GameDatas.PlayerSave.DayData.ShopFactions[UnityEngine.Random.Range(0, GameDatas.PlayerSave.DayData.ShopFactions.Length)];
			GameDatas.ProceduralMatchData match = ProceduralMatchGenerator.GenerateRivalMatch(rules, unitCount, maxEnergy, faction);
			if (match != null)
				stables.Add(new LadderStable { nameKey = PickRivalName(), faction = faction, match = match });
		}

		playerRank = StableCount;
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
		return rules != null ? LocalizationManager.Instance.Get(rules.nameKey) : LocalizationManager.Instance.Get(LocalizationKey.ladder_descent);
	}

	public string GetResultText ( bool _isWin )
	{
		LocalizationManager localization = LocalizationManager.Instance;
		return Preview(_isWin) switch
		{
			Result.Stay => string.Format(localization.Get(LocalizationKey.ladder_result_stay), FormatRank(playerRank)),
			Result.Climb => string.Format(localization.Get(LocalizationKey.ladder_result_climb), FormatRank(playerRank), FormatRank(playerRank - 1)),
			Result.Promotion => string.Format(localization.Get(LocalizationKey.ladder_result_promotion), GetDivisionName(division + 1)),
			_ => ""
		};
	}

	public string GetBriefingLabel ()
	{
		LadderStable opponent = Opponent;
		if (!isChallengeLaunched || opponent == null)
			return null;

		LocalizationManager localization = LocalizationManager.Instance;
		return opponent.IsChallenger
			? string.Format(localization.Get(LocalizationKey.briefing_challenger), opponent.GetLocalizedName())
			: string.Format(localization.Get(LocalizationKey.briefing_ladder_challenge), FormatRank(playerRank), FormatRank(playerRank - 1));
	}

	public string GetStandingText ()
	{
		return IsStarted && !IsFinished ? GetDivisionName(division) + " \u00B7 " + FormatRank(playerRank) : IsFinished ? LocalizationManager.Instance.Get(LocalizationKey.ladder_complete) : "";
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
		isChallengeLaunched = false;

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
				if (result == Result.Promotion)
				{
					if (Rules.promotionEvent != null)
						_save.pendingDayEventName = Rules.promotionEvent.name;
					Start(division + 1);
				}
				break;
		}

		return result;
	}
}
