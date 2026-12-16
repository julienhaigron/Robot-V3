using System;
using System.Collections.Generic;
using DG.Tweening;
using Sirenix.OdinInspector;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public enum TutorialPlace { Match, Hub, Hangar, Workshop, MatchSetup, Station, Report }

public sealed class TutorialCard
{
	public TutorialSpeaker speaker;
	public Func<string> title;
	public Func<string> sentence;
	public TutorialGoal goal;
	public IReadOnlyList<TutorialGoal> goals = Array.Empty<TutorialGoal>();
	public LocalizationKey? rule;
	public LocalizationKey? action;
	public bool canSkip;
}

public class TutorialGuide : MonoBehaviour
{
	[Serializable]
	private class GoalLine
	{
		public GameObject root;
		public Image box;
		public GameObject check;
		public TextMeshProUGUI label;
	}

	public Action onAction;
	public Action onSkip;

	[Title("Card")]
	[SerializeField] private CanvasGroup m_group;
	[SerializeField] private RectTransform m_card;
	[SerializeField] private CanvasGroup m_sentenceGroup;
	[SerializeField] private Image m_portrait;
	[SerializeField] private TextMeshProUGUI m_speakerTMP;
	[SerializeField] private TextMeshProUGUI m_counterTMP;
	[SerializeField] private TextMeshProUGUI m_sentenceTMP;
	[SerializeField] private GoalLine[] m_goalLines;
	[SerializeField] private GameObject m_footer;
	[SerializeField] private BaseButton m_ruleBtn;
	[SerializeField] private BaseButton m_actionBtn;
	[SerializeField] private BaseButton m_skipBtn;
	[SerializeField] private SerializableDictionary<TutorialPlace, RectTransform> m_places = new();
	[SerializeField] private SerializableDictionary<TutorialSpeaker, Sprite> m_portraits = new();

	[Title("Look")]
	[SerializeField] private Color m_doneColor = new(.25f, .88f, .76f);
	[SerializeField] private Color m_currentColor = new(.91f, .7f, .23f);
	[SerializeField] private Color m_pendingColor = new(.53f, .59f, .71f);
	[SerializeField] private float m_fadeDuration = .25f;
	[SerializeField] private float m_slideDistance = 28f;
	[SerializeField] private float m_checkPunch = .35f;

	private TutorialCard m_shown;
	private TutorialPlace? m_place;
	private Sequence m_cardMotion;

	private void Awake ()
	{
		m_ruleBtn.onClick += OnClickRule;
		m_actionBtn.onClick += OnClickAction;
		m_skipBtn.onClick += OnClickSkip;
		LocalizationManager.onLanguageChanged += Refresh;
		m_group.alpha = 0f;
	}

	private void OnDestroy ()
	{
		m_ruleBtn.onClick -= OnClickRule;
		m_actionBtn.onClick -= OnClickAction;
		m_skipBtn.onClick -= OnClickSkip;
		LocalizationManager.onLanguageChanged -= Refresh;
		m_cardMotion?.Kill();
	}

	public void Display ( TutorialCard _card )
	{
		if (_card == m_shown)
			return;

		bool wasHidden = m_shown == null;
		m_shown = _card;
		if (_card == null)
		{
			PlayExit();
			return;
		}

		Refresh();
		if (wasHidden)
			PlayEntrance();
		else
			UIMotion.Swap(m_sentenceGroup);
	}

	public void MoveTo ( TutorialPlace _place )
	{
		if (m_place == _place || !m_places.TryGetValue(_place, out RectTransform place))
			return;

		m_place = _place;
		m_card.anchorMin = place.anchorMin;
		m_card.anchorMax = place.anchorMax;
		m_card.pivot = place.pivot;
		m_card.anchoredPosition = place.anchoredPosition;
		if (m_shown != null)
			PlayEntrance();
	}

	public void Refresh ()
	{
		if (m_shown == null)
			return;

		m_portrait.sprite = m_portraits[m_shown.speaker];
		m_speakerTMP.text = m_shown.title();
		m_sentenceTMP.text = m_shown.sentence();
		m_footer.SetActive(m_shown.rule != null || m_shown.action != null);
		m_ruleBtn.gameObject.SetActive(m_shown.rule != null);
		m_skipBtn.gameObject.SetActive(m_shown.canSkip);
		m_actionBtn.gameObject.SetActive(m_shown.action != null);
		if (m_shown.action is { } action)
			m_actionBtn.SetLabel(LocalizationManager.Instance.Get(action));
		RefreshGoals();
		LayoutRebuilder.ForceRebuildLayoutImmediate(m_card);
	}

	private void RefreshGoals ()
	{
		int doneCount = 0;
		bool hasCurrent = false;
		for (int i = 0; i < m_goalLines.Length; i++)
		{
			GoalLine line = m_goalLines[i];
			bool isUsed = i < m_shown.goals.Count;
			line.root.SetActive(isUsed);
			if (!isUsed)
				continue;

			TutorialGoal goal = m_shown.goals[i];
			bool isCurrent = !goal.IsDone && !hasCurrent;
			hasCurrent |= isCurrent;
			doneCount += goal.IsDone ? 1 : 0;

			bool wasChecked = line.check.activeSelf;
			Color color = goal.IsDone ? m_doneColor : isCurrent ? m_currentColor : m_pendingColor;
			line.box.color = color;
			line.label.color = color;
			line.label.text = goal.Label;
			line.check.SetActive(goal.IsDone);
			if (goal.IsDone && !wasChecked && m_group.alpha > 0f)
				PlayCheck(line.box.transform);
		}

		m_counterTMP.text = m_shown.goals.Count > 1 ? Mathf.Min(doneCount + 1, m_shown.goals.Count) + " / " + m_shown.goals.Count : "";
	}

	private void PlayCheck ( Transform _box )
	{
		_box.DOComplete();
		_box.DOPunchScale(Vector3.one * m_checkPunch, m_fadeDuration * 1.4f, 4, .5f).SetUpdate(true).SetLink(_box.gameObject);
		SoundManager.PlayUISafe(SfxId.None, _config => _config.toggleOn);
	}

	private void PlayEntrance ()
	{
		Vector2 rest = m_places[m_place ?? TutorialPlace.Match].anchoredPosition;
		float side = m_card.pivot.x > .5f ? 1f : -1f;
		m_cardMotion?.Kill();
		m_card.gameObject.SetActive(true);
		m_group.alpha = 0f;
		m_card.anchoredPosition = rest + new Vector2(side * m_slideDistance, 0f);
		m_cardMotion = DOTween.Sequence().SetUpdate(true).SetLink(gameObject)
			.Append(m_group.DOFade(1f, m_fadeDuration))
			.Join(m_card.DOAnchorPos(rest, m_fadeDuration).SetEase(Ease.OutCubic));
	}

	private void PlayExit ()
	{
		m_cardMotion?.Kill();
		m_cardMotion = DOTween.Sequence().SetUpdate(true).SetLink(gameObject)
			.Append(m_group.DOFade(0f, m_fadeDuration * .6f))
			.OnComplete(() => m_card.gameObject.SetActive(false));
	}

	private void OnClickRule ()
	{
		if (m_shown?.rule != null)
			CompendiumPopup.OpenRule(m_shown.rule.Value);
	}

	private void OnClickAction ()
	{
		onAction?.Invoke();
	}

	private void OnClickSkip ()
	{
		onSkip?.Invoke();
	}
}
