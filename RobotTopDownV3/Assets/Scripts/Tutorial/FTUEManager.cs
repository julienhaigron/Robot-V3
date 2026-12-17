using System;
using System.Collections.Generic;
using Sirenix.OdinInspector;
using UnityEngine;
using static TutorialContext;

public class FTUEManager : Singleton<FTUEManager>
{
	public const int FIRST_DAMAGE_DAY = 2;
	public const int RECYCLER_DAY = 2;
	public const int REPAIR_DAY = 3;

	[Title("Content")]
	[SerializeField] private MissionData m_day0MissionData;
	[SerializeField] private MissionData[] m_tutorialMissions;
	[SerializeField] private UnitPreset[] playerStartingSquadUnits;

	[Title("Guide")]
	[SerializeField] private TutorialGuide m_guide;
	[SerializeField] private float m_refreshInterval = .1f;
	[SerializeField] private float m_lineBaseDuration = 2f;
	[SerializeField] private float m_charactersPerSecond = 15f;
	[SerializeField] private float m_lessonEndDelay = 1.2f;
	[SerializeField] private float m_tipDuration = 20f;

	private readonly TutorialWatch m_watch = new();
	private List<TutorialLesson> m_lessons = new();
	private List<TutorialTip> m_tips = new();
	private TutorialLesson m_lesson;
	private TutorialCard m_card;
	private float m_cardEnd;
	private float m_nextRefresh;

	private static bool IsGuideAllowed
	{
		get
		{
			UIManager ui = UIManager.Instance;
			return ui.currentPanel != null && ui.currentPanel is not StartMenuPanel && (ui.activePopup == null || ui.activePopup is ReturnToHubPopup)
				&& !LoadingManager.Instance.IsLoading && !ui.MatchBriefing.IsShown && !GameManager.Instance.IsOnline && !DialogueManager.Instance.IsPlaying;
		}
	}

	private void Start ()
	{
		m_guide.onAction += OnGuideAction;
		m_guide.onSkip += OnGuideSkip;
		m_watch.Listen();
	}

	private void OnDestroy ()
	{
		m_watch.Stop();
	}

	#region Content

	public MissionData GetMission ( int _dayCount )
	{
		return _dayCount < 0 ? m_day0MissionData : _dayCount < m_tutorialMissions.Length ? m_tutorialMissions[_dayCount] : null;
	}

	public MissionData GetTodayMission ()
	{
		return Save.IsTutorialPhase ? GetMission(Save.dayCount) : null;
	}

	public void StartSave ()
	{
		if (!Save.didStartTuto)
		{
			foreach (UnitPreset unitPreset in playerStartingSquadUnits)
				unitPreset.AddToUnits(true);

			Save.dayCount = -1;
			Save.didStartTuto = true;
			if (!Save.IsTutorialPhase)
				SkipTutorials(new());
		}

		if (Save.IsIntroPending)
			Save.seenGuides.Clear();

		CloseCard();
		m_lessons = TutorialLessons.Build(m_watch);
		m_tips = TutorialTips.Build(m_watch);
	}

	public string SkipTutorials ( List<GameDatas.PlayerSave.DayData.RecyclingComponentData> _recycledComponents )
	{
		int firstRealDay = GameConfig.current.game.rankingFirstDay, today = Save.dayCount;
		for (int day = today; day < firstRealDay; day++)
			GetMission(day).GiveAllRewards();

		Save.hasTutorials = false;
		return Save.PassDays(firstRealDay - today, _recycledComponents);
	}

	#endregion

	#region Guide

	private void Update ()
	{
		if (Time.unscaledTime < m_nextRefresh)
			return;

		m_nextRefresh = Time.unscaledTime + m_refreshInterval;
		bool isAllowed = IsGuideAllowed;
		TutorialLesson lesson = isAllowed ? m_lessons.Find(candidate => !Save.seenGuides.Contains(candidate.id) && candidate.isOpen()) : null;
		if (lesson != m_lesson)
		{
			CloseCard();
			m_lesson = lesson;
			if (lesson != null)
				ShowStep();
		}

		if (m_lesson != null)
			RefreshLesson();
		else if (m_card != null && (!isAllowed || IsResolving || Time.unscaledTime >= m_cardEnd))
			CloseCard();
		else if (m_card == null && isAllowed && GameDatas.current.app.showTips)
			ShowTip(m_tips.Find(candidate => !Save.seenGuides.Contains(candidate.id) && candidate.isTriggered()));

		TutorialGoal goal = m_lesson == null || m_lesson.CurrentLine != null || IsResolving ? null : m_lesson.CurrentGoal;
		TutorialHighlightZone.ShowOnly(goal == null ? Array.Empty<string>() : goal.Zones, goal is { IsOnBoard: false });
		m_guide.MoveTo(GetPlace());
		m_guide.Display(IsResolving && m_lesson is { CurrentLine: null, CurrentGoal: not null } ? null : m_card);
	}

	private void RefreshLesson ()
	{
		if (m_lesson.Refresh(IsMatchPlayed ? Turn.RoundCount : 0) && m_lesson.CurrentLine == null)
			ShowStep();
		else if (Time.unscaledTime >= m_cardEnd && m_lesson.CurrentLine != null)
			ShowNextLine();
		else if (Time.unscaledTime >= m_cardEnd && m_lesson.CurrentGoal == null)
			FinishLesson();
	}

	private void ShowStep ()
	{
		if (m_lesson.CurrentLine is { } line)
		{
			m_card = new TutorialCard { speaker = line.speaker, title = () => GetName(line.speaker), sentence = () => LocalizationManager.Instance.Get(line.key), action = LocalizationKey.tuto_next };
			m_cardEnd = Time.unscaledTime + m_lineBaseDuration + m_card.sentence().Length / m_charactersPerSecond;
			return;
		}

		m_cardEnd = Time.unscaledTime + m_lessonEndDelay;
		TutorialGoal goal = m_lesson.CurrentGoal;
		if (goal == null || m_card?.goal == goal)
			m_guide.Refresh();
		else
			m_card = new TutorialCard
			{
				speaker = TutorialSpeaker.Ida,
				title = () => GetName(TutorialSpeaker.Ida),
				sentence = () => goal.Sentence,
				goal = goal,
				goals = m_lesson.goals,
				rule = m_lesson.Rule,
				action = goal.CanBeAcknowledged ? LocalizationKey.tuto_understood : null,
				canSkip = true
			};
	}

	private void ShowNextLine ()
	{
		m_lesson.NextLine();
		ShowStep();
	}

	private void FinishLesson ()
	{
		Save.seenGuides.Add(m_lesson.id);
		CloseCard();
	}

	private void ShowTip ( TutorialTip _tip )
	{
		if (_tip == null)
			return;

		Save.seenGuides.Add(_tip.id);
		m_cardEnd = Time.unscaledTime + m_tipDuration;
		m_card = new TutorialCard { speaker = TutorialSpeaker.Tip, title = () => _tip.Title, sentence = () => _tip.Sentence, rule = _tip.rule, action = LocalizationKey.tuto_understood };
	}

	private void CloseCard ()
	{
		m_lesson = null;
		m_card = null;
	}

	private void OnGuideAction ()
	{
		if (m_lesson == null)
			CloseCard();
		else if (m_lesson.CurrentLine != null)
			ShowNextLine();
		else
		{
			m_lesson.CurrentGoal?.Finish();
			ShowStep();
		}

		m_nextRefresh = 0f;
	}

	private void OnGuideSkip ()
	{
		FinishLesson();
		m_nextRefresh = 0f;
	}

	private static string GetName ( TutorialSpeaker _speaker )
	{
		return LocalizationManager.Instance.Get("speaker/" + _speaker.ToString().ToLowerInvariant());
	}

	private static TutorialPlace GetPlace ()
	{
		if (UIManager.Instance.activePopup is ReturnToHubPopup)
			return TutorialPlace.Report;

		return Panel switch
		{
			InGamePanel => TutorialPlace.Match,
			HangarPanel => TutorialPlace.Hangar,
			EntityConfigPanel or ClassementPanel => TutorialPlace.Workshop,
			AMatchSetupPanel => TutorialPlace.MatchSetup,
			RecyclePanel or RepairStationPanel or ShopPanel => TutorialPlace.Station,
			_ => TutorialPlace.Hub
		};
	}

	#endregion
}
