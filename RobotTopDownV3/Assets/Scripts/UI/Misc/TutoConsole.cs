using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using System;
using Sirenix.OdinInspector;
using DG.Tweening;

public class TutoConsole : MonoBehaviour
{
	[Title("Dependancies")]
	[SerializeField] private GameObject m_dialogueParent;
	[SerializeField] private TextMeshProUGUI m_dialogueTMP;
	[SerializeField] private RectTransform m_dialogueViewport;
	[SerializeField] private TextMeshProUGUI m_characterNameTMP;
	[SerializeField] private Image m_dialogueImg;
	[SerializeField] private BaseButton m_previousBtn;
	[SerializeField] private BaseButton m_nextBtn;
	[SerializeField] private BaseButton m_showBtn;
	[SerializeField] private BaseButton m_hideBtn;
	[SerializeField] private CanvasGroup m_texteCanvasGroup;

	[Title("Parameters")]
	[SerializeField] private float m_charactersPerSecond = 30f;
	[SerializeField] private float m_scrollSpeed = 25f;
	[SerializeField] private float m_scrollEdgePause = 1.5f;
	[SerializeField] private float m_newDialogueBlinkDuration = 1.5f;
	[SerializeField] private int m_newDialogueBlinkCount = 3;
	[SerializeField] private float m_newDialogueBlinkAlpha = .3f;
	[SerializeField] private float m_autoAdvanceDelay = 2.5f;

	private List<TutoDialogueContainer> m_allDialogs = new();
	public List<TutoDialogueContainer> AllDialogs => m_allDialogs;

	[Serializable]
	public class TutoDialogueContainer
	{
		public DialogueData dialogue;
		public string[] highlightedZoneIds;
		public bool isSpotlit;
	}

	private TutoDialogueContainer m_currentDialogueData;
	private int m_currentDialogueIndex = -1;
	private int m_currentLineIndex;
	private Tween m_currentTextTween;
	private RectTransform m_dialogueTextRect;
	private Sequence m_scrollSequence;
	private Tween m_blinkTween;
	private Tween m_autoAdvanceTween;
	private bool m_isBrowsingHistory;

	private void Awake ()
	{
		m_dialogueTextRect = m_dialogueTMP.rectTransform;

		m_previousBtn.onClick += GoToPreviousLineOrDialogue;
		m_nextBtn.onClick += GoToNextLineOrDialogue;
		m_showBtn.onClick += OnClickShow;
		m_hideBtn.onClick += OnClickHide;
	}

	private void OnDestroy ()
	{
		m_scrollSequence?.Kill();
		m_blinkTween?.Kill();
		m_autoAdvanceTween?.Kill();
		m_previousBtn.onClick -= GoToPreviousLineOrDialogue;
		m_nextBtn.onClick -= GoToNextLineOrDialogue;
		m_showBtn.onClick -= OnClickShow;
		m_hideBtn.onClick -= OnClickHide;
	}

	private float GetHiddenTextHeight ()
	{
		if (m_dialogueViewport == null)
			return 0f;

		return Mathf.Max(0f, m_dialogueTMP.preferredHeight - m_dialogueViewport.rect.height);
	}

	private void ResetScroll ()
	{
		m_scrollSequence?.Kill();
		m_scrollSequence = null;

		if (m_dialogueTextRect != null)
			m_dialogueTextRect.anchoredPosition = Vector2.zero;
	}

	private void ScrollToBottom ()
	{
		if (m_dialogueTextRect != null)
			m_dialogueTextRect.anchoredPosition = new Vector2(0f, GetHiddenTextHeight());
	}

	private void BlinkForNewDialogue ()
	{
		if (m_texteCanvasGroup == null || m_newDialogueBlinkDuration <= 0f || m_newDialogueBlinkCount <= 0)
			return;

		StopBlink();

		int loops = m_newDialogueBlinkCount * 2;

		m_blinkTween = m_texteCanvasGroup.DOFade(m_newDialogueBlinkAlpha, m_newDialogueBlinkDuration / loops)
			.SetLoops(loops, LoopType.Yoyo)
			.SetEase(Ease.InOutSine)
			.OnComplete(() =>
			{
				m_blinkTween = null;
				m_texteCanvasGroup.alpha = 1f;
			});
	}

	private void StopBlink ()
	{
		m_blinkTween?.Kill();
		m_blinkTween = null;

		if (m_texteCanvasGroup != null)
			m_texteCanvasGroup.alpha = 1f;
	}

	private void StartScrollLoop ()
	{
		ResetScroll();

		float hiddenHeight = GetHiddenTextHeight();
		if (hiddenHeight <= 1f || m_scrollSpeed <= 0f)
			return;

		m_scrollSequence = DOTween.Sequence();
		m_scrollSequence.AppendInterval(m_scrollEdgePause);
		m_scrollSequence.Append(m_dialogueTextRect.DOAnchorPosY(hiddenHeight, hiddenHeight / m_scrollSpeed).SetEase(Ease.Linear));
		m_scrollSequence.AppendInterval(m_scrollEdgePause);
		m_scrollSequence.AppendCallback(() => m_dialogueTextRect.anchoredPosition = Vector2.zero);
		m_scrollSequence.SetLoops(-1);
	}

	public void Init ()
	{
		m_allDialogs.Clear();
		TutorialHighlightZone.HideAllActive();

		m_currentTextTween?.Kill();
		m_autoAdvanceTween?.Kill();
		m_isBrowsingHistory = false;
		m_currentDialogueData = null;
		m_currentDialogueIndex = -1;
		m_currentLineIndex = 0;

		ResetScroll();
		m_characterNameTMP.text = "";
		m_dialogueTMP.text = "";
		m_dialogueImg.sprite = null;

		RefreshButtons();
		Hide(true);
	}

	private void OnClickShow ()
	{
		Show(false);
	}

	private void OnClickHide ()
	{
		Hide(false);
	}

	public void Show ( bool _isInstant )
	{
		m_dialogueParent.SetActive(true);
		m_showBtn.SetVisible(false, true);
		m_hideBtn.SetVisible(true, true);
	}

	public void Hide ( bool _isInstant )
	{
		StopBlink();
		m_dialogueParent.SetActive(false);
		m_showBtn.SetVisible(m_allDialogs.Count > 0, true);
		m_hideBtn.SetVisible(false, true);
	}

	public TutoDialogueContainer PlayDialogue ( DialogueData _dialogueData, string[] _higlightedZoneIDs = null, bool _isSpotlit = true )
	{
		bool wasCaughtUp = IsCaughtUp();

		TutoDialogueContainer newDialogue = new() { dialogue = _dialogueData, highlightedZoneIds = _higlightedZoneIDs, isSpotlit = _isSpotlit };
		m_allDialogs.Add(newDialogue);

		Show(false);

		if (wasCaughtUp)
			DisplayDialogue(m_allDialogs.Count - 1);
		else
		{
			RefreshButtons();
			if (!m_currentTextTween.IsActive())
				ScheduleAutoAdvance();
		}

		BlinkForNewDialogue();

		return newDialogue;
	}

	public void ReleaseHighlightZones ( TutoDialogueContainer _dialogueContainer )
	{
		if (_dialogueContainer == null)
			return;

		_dialogueContainer.highlightedZoneIds = new string[0];

		if (m_currentDialogueData == _dialogueContainer)
			RefreshHighlightZones();
	}

	private bool IsCaughtUp ()
	{
		if (m_currentDialogueIndex < 0 || m_currentDialogueData == null)
			return true;

		if (m_currentTextTween.IsActive())
			return false;

		return m_currentDialogueIndex == m_allDialogs.Count - 1
			&& m_currentLineIndex >= m_currentDialogueData.dialogue.lines.Count - 1;
	}

	private void DisplayDialogue ( int _dialogueIndex, int _lineIndex = 0 )
	{
		int previousDialogueIndex = m_currentDialogueIndex;

		m_autoAdvanceTween?.Kill();
		m_currentDialogueIndex = Mathf.Clamp(_dialogueIndex, 0, m_allDialogs.Count - 1);
		if (m_currentDialogueIndex == m_allDialogs.Count - 1)
			m_isBrowsingHistory = false;
		m_currentDialogueData = m_allDialogs[m_currentDialogueIndex];
		m_currentLineIndex = Mathf.Clamp(_lineIndex, 0, m_currentDialogueData.dialogue.lines.Count - 1);

		if (previousDialogueIndex != m_currentDialogueIndex)
			RefreshHighlightZones();

		DisplayCurrentLine();
	}

	private void RefreshHighlightZones ()
	{
		TutorialHighlightZone.HideAllActive();

		if (m_currentDialogueData.highlightedZoneIds == null)
			return;

		foreach (string highlightedZoneId in m_currentDialogueData.highlightedZoneIds)
			if (FTUEManager.Instance.TryGetTutorialHighlightZone(highlightedZoneId, out TutorialHighlightZone currentZone))
				currentZone.Show(m_currentDialogueData.isSpotlit);
	}

	private void DisplayCurrentLine ()
	{
		DialogueData.Line line = m_currentDialogueData.dialogue.lines[m_currentLineIndex];

		m_characterNameTMP.text = line.characterName;
		m_dialogueImg.sprite = line.characterSprite;
		m_dialogueTMP.text = "";
		ResetScroll();
		float duration = line.sentence.Length / m_charactersPerSecond;

		m_currentTextTween?.Kill();
		m_currentTextTween = DOTween.To(
			() => 0,
			x => m_dialogueTMP.text = line.sentence.Substring(0, x),
			line.sentence.Length,
			duration)
			.SetEase(Ease.Linear)
			.OnStart(() => m_dialogueTMP.text = "")
			.OnUpdate(ScrollToBottom)
			.OnComplete(() =>
			{
				m_dialogueTMP.text = line.sentence;
				m_dialogueTMP.ForceMeshUpdate();
				StartScrollLoop();
				ScheduleAutoAdvance();
			}
		);

		RefreshButtons();
	}

	private void ScheduleAutoAdvance ()
	{
		m_autoAdvanceTween?.Kill();

		if (m_isBrowsingHistory || m_currentDialogueIndex >= m_allDialogs.Count - 1)
			return;

		m_autoAdvanceTween = DOVirtual.DelayedCall(m_autoAdvanceDelay, GoToNextLineOrDialogue);
	}

	private void RefreshButtons ()
	{
		bool hasDialogue = m_currentDialogueIndex >= 0 && m_currentDialogueData != null;

		bool canGoPrevious = hasDialogue
			&& (m_currentLineIndex > 0 || m_currentDialogueIndex > 0);

		bool canGoNext = hasDialogue
			&& (m_currentLineIndex < m_currentDialogueData.dialogue.lines.Count - 1
			|| m_currentDialogueIndex < m_allDialogs.Count - 1);

		m_previousBtn.SetInteractability(canGoPrevious);
		m_nextBtn.SetInteractability(canGoNext);
	}

	public void GoToPreviousLineOrDialogue ()
	{
		if (m_currentDialogueIndex < 0)
			return;

		m_autoAdvanceTween?.Kill();
		m_isBrowsingHistory = true;

		if (m_currentTextTween.IsActive())
			m_currentTextTween.Complete();
		else if (m_currentLineIndex > 0)
			DisplayDialogue(m_currentDialogueIndex, m_currentLineIndex - 1);
		else if (m_currentDialogueIndex > 0)
			DisplayDialogue(m_currentDialogueIndex - 1, m_allDialogs[m_currentDialogueIndex - 1].dialogue.lines.Count - 1);
	}

	public void GoToNextLineOrDialogue ()
	{
		if (m_currentDialogueIndex < 0)
			return;

		m_autoAdvanceTween?.Kill();

		if (m_currentTextTween.IsActive())
			m_currentTextTween.Complete();
		else if (m_currentLineIndex < m_currentDialogueData.dialogue.lines.Count - 1)
			DisplayDialogue(m_currentDialogueIndex, m_currentLineIndex + 1);
		else if (m_currentDialogueIndex < m_allDialogs.Count - 1)
			DisplayDialogue(m_currentDialogueIndex + 1);
	}
}
