using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

public class TickBar : MonoBehaviour
{
	[SerializeField] private CanvasGroup m_group;
	[SerializeField] private Image[] m_segments;
	[SerializeField] private Color m_pastColor = new(.5f, .82f, 1f, .55f);
	[SerializeField] private Color m_currentColor = new(.75f, .93f, 1f, 1f);
	[SerializeField] private Color m_comingColor = new(1f, 1f, 1f, .18f);
	[SerializeField] private float m_fadeDuration = .25f;

	private void Awake ()
	{
		TurnManager.onEndInputPhase += OnResolutionStart;
		TurnManager.onNewRoundStart += Refresh;
		TurnManager.onStartInputPhase += OnResolutionOver;
		m_group.alpha = 0f;
	}

	private void OnDestroy ()
	{
		TurnManager.onEndInputPhase -= OnResolutionStart;
		TurnManager.onNewRoundStart -= Refresh;
		TurnManager.onStartInputPhase -= OnResolutionOver;
		m_group.DOKill();
	}

	private void OnResolutionStart ()
	{
		Refresh();
		Fade(1f);
	}

	private void OnResolutionOver ()
	{
		Fade(0f);
	}

	private void Fade ( float _alpha )
	{
		m_group.DOKill();
		m_group.DOFade(_alpha, m_fadeDuration).SetUpdate(true);
	}

	private void Refresh ()
	{
		for (int tick = 0; tick < m_segments.Length; tick++)
		{
			m_segments[tick].gameObject.SetActive(tick < GameConfig.current.game.actionTokenPerRound);
			m_segments[tick].color = tick < TurnManager.currentTick ? m_pastColor : tick == TurnManager.currentTick ? m_currentColor : m_comingColor;
		}
	}
}
