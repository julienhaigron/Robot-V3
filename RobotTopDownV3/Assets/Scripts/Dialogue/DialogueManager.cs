using UnityEngine;
using System.Collections;
using System.Collections.Generic;
using Sirenix.OdinInspector;
using TMPro;
using System;
using UnityEngine.UI;
using DG.Tweening;

public class DialogueManager : Singleton<DialogueManager>
{
	[Title("Dependancies")]
	[SerializeField] private GameObject m_dialogueParent;
	[SerializeField] private TextMeshProUGUI m_dialogueTMP;
	[SerializeField] private TextMeshProUGUI m_characterNameTMP;
	[SerializeField] private TextMeshProUGUI m_lineCountTMP;
	[SerializeField] private GameObject m_portraitGO;
	[SerializeField] private Image m_dialogueImg;
	[SerializeField] private BaseButton m_shipDialogueButton;

	[Title("Parameters")]
	[SerializeField] private float m_charactersPerSecond = 30f;

	private DialogueData m_currentDialogueData;
	private Action m_onDialogueEnded;
	private bool m_isTextAnimationOn = false;
	private int m_currentLineIndex;
	private Tween m_currentTextTween;

	public bool IsPlaying => m_currentDialogueData != null;

	public override void Awake ()
	{
		base.Awake();
		m_shipDialogueButton.onClick += OnClickSkipDialogue;
		m_dialogueParent.SetActive(false);
	}

	private void OnDestroy ()
	{
		m_shipDialogueButton.onClick -= OnClickSkipDialogue;
	}

	public void PlayDialogue ( DialogueData _dialogueData, Action _onDialogueEnded )
	{
		if (_dialogueData == null || _dialogueData.lines.Count == 0)
		{
			_onDialogueEnded?.Invoke();
			return;
		}

		m_currentTextTween?.Kill();

		m_currentDialogueData = _dialogueData;
		m_onDialogueEnded = _onDialogueEnded;
		m_currentLineIndex = 0;

		m_dialogueParent.SetActive(true);

		DisplayCurrentLine();
	}

	private void DisplayCurrentLine ()
	{
		DialogueData.Line line = m_currentDialogueData.lines[m_currentLineIndex];
		string sentence = FormatSentence(line.sentence);

		m_characterNameTMP.text = line.characterName;
		m_lineCountTMP.text = m_currentDialogueData.lines.Count > 1 ? (m_currentLineIndex + 1) + " / " + m_currentDialogueData.lines.Count : "";
		m_portraitGO.SetActive(line.characterSprite != null);
		m_dialogueImg.sprite = line.characterSprite;

		m_dialogueTMP.text = sentence;
		m_dialogueTMP.maxVisibleCharacters = 0;
		m_isTextAnimationOn = true;

		m_currentTextTween?.Kill();
		m_currentTextTween = DOTween.To(
			() => m_dialogueTMP.maxVisibleCharacters,
			count => m_dialogueTMP.maxVisibleCharacters = count,
			sentence.Length,
			sentence.Length / m_charactersPerSecond)
			.SetEase(Ease.Linear)
			.OnComplete(() => m_isTextAnimationOn = false);
	}

	private static string FormatSentence ( string _sentence )
	{
		string playerName = GameDatas.current.currentPlayerSave?.saveName ?? "";
		return LocalizationManager.Instance.Get(_sentence).Replace("[Pseudo]", playerName);
	}

	private void OnClickSkipDialogue ()
	{
		if (m_currentDialogueData == null)
			return;

		if (m_isTextAnimationOn)
		{
			m_currentTextTween.Complete();
			return;
		}

		m_currentLineIndex++;

		if (m_currentLineIndex >= m_currentDialogueData.lines.Count)
		{
			EndDialogue();
			return;
		}

		DisplayCurrentLine();
	}

	private void EndDialogue ()
	{
		m_currentTextTween?.Kill();

		m_dialogueParent.SetActive(false);

		m_currentDialogueData = null;

		Action previousAction = m_onDialogueEnded;
		m_onDialogueEnded = null;
		previousAction?.Invoke();
	}
}
