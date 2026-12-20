using System;
using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;

public class RevealSweep
{
	private static readonly int s_frontID = Shader.PropertyToID("_RevealFront");
	private static readonly int s_sideID = Shader.PropertyToID("_RevealSide");
	private const float c_noFront = 100000f;

	private readonly IReadOnlyList<Renderer> m_renderers;
	private readonly Transform m_base;
	private readonly Action<bool> m_onEnd;
	private readonly MaterialPropertyBlock m_block = new();
	private Tween m_tween;
	private float m_progress;
	private float m_side;
	private float m_height;
	private bool m_isShowing;

	public bool IsConcealing => m_tween != null && !m_isShowing;

	public RevealSweep ( IReadOnlyList<Renderer> _renderers, Transform _base, Action<bool> _onEnd )
	{
		m_renderers = _renderers;
		m_base = _base;
		m_onEnd = _onEnd;
	}

	public void Play ( bool _isShowing, float _duration, float _height )
	{
		if (m_tween == null)
		{
			m_side = _isShowing ? 1f : -1f;
			m_progress = 0f;
		}

		m_tween?.Kill();
		m_isShowing = _isShowing;
		m_height = _height;
		float target = (m_side > 0f) == _isShowing ? 1f : 0f;
		ApplyFront();
		m_tween = DOTween.To(() => m_progress, SetProgress, target, Mathf.Abs(target - m_progress) * _duration)
			.SetEase(Ease.InOutSine).SetLink(m_base.gameObject).OnComplete(End);
	}

	public void Stop ()
	{
		m_tween?.Kill();
		m_tween = null;
		SetFront(c_noFront, 1f);
	}

	private void End ()
	{
		Stop();
		m_onEnd?.Invoke(m_isShowing);
	}

	private void SetProgress ( float _progress )
	{
		m_progress = _progress;
		ApplyFront();
	}

	private void ApplyFront ()
	{
		SetFront(m_base.position.y + m_progress * m_height, m_side);
	}

	private void SetFront ( float _front, float _side )
	{
		foreach (Renderer renderer in m_renderers)
		{
			if (renderer == null)
				continue;

			renderer.GetPropertyBlock(m_block);
			m_block.SetFloat(s_frontID, _front);
			m_block.SetFloat(s_sideID, _side);
			renderer.SetPropertyBlock(m_block);
		}
	}
}
