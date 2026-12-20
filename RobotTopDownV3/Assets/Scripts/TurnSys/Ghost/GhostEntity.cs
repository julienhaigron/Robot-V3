using System.Collections.Generic;
using FIMSpace.FProceduralAnimation;
using TMPro;
using UnityEngine;

public class GhostEntity : AGhost
{
	private static readonly int s_opacityID = Shader.PropertyToID("_Opacity");

	[SerializeField] private Material m_hologramMaterial;

	[Header("Action badge")]
	[SerializeField] private GameObject m_badge;
	[SerializeField] private SpriteRenderer m_badgeIcon;
	[SerializeField] private SpriteRenderer m_badgeRing;
	[SerializeField] private TextMeshPro m_badgeTick;
	[SerializeField] private SpriteRenderer[] m_badgeSprites;
	[SerializeField] private float m_badgeHeight = 3.35f;
	[SerializeField] private float m_badgeStackSpacing = 1.1f;
	[SerializeField] private float m_iconSize = .44f;
	[SerializeField, Range(0f, 1f)] private float m_dimmedOpacity = .5f;

	private readonly List<Renderer> m_hologramRenderers = new();
	private MaterialPropertyBlock m_block;

	public static Material DefaultHologram => GameAssets.current.game.baseGhost != null ? GameAssets.current.game.baseGhost.m_hologramMaterial : null;

	public void Init ( Entity _linkedEntity )
	{
		GameObject source = _linkedEntity.Skin.GhostSource;
		if (source == null)
			return;

		GameObject skin = Instantiate(source, m_visual);

		if (skin.TryGetComponent(out LegsAnimator legsAnimator))
			legsAnimator.Initialize_BaseTransform(m_visual);

		if (m_hologramMaterial == null)
			return;

		foreach (Renderer renderer in skin.GetComponentsInChildren<Renderer>(true))
		{
			if (renderer is MeshRenderer || renderer is SkinnedMeshRenderer)
			{
				EntitySkinPlugin.OverrideMaterials(renderer, m_hologramMaterial);
				m_hologramRenderers.Add(renderer);
			}
		}
	}

	public void ShowBadge ( Sprite _icon, int _tick, Color _ringColor, int _stack )
	{
		m_badge.transform.localPosition = Vector3.up * (m_badgeHeight + _stack * m_badgeStackSpacing);
		m_badge.SetActive(true);
		m_badgeIcon.sprite = _icon;
		if (_icon != null)
			m_badgeIcon.transform.localScale = Vector3.one * (m_iconSize / Mathf.Max(_icon.bounds.size.x, _icon.bounds.size.y, .01f));
		m_badgeRing.color = _ringColor;
		m_badgeTick.SetText("{0}", _tick);
	}

	public void SetLook ( bool _showsHologram, bool _isDimmed )
	{
		m_visual.gameObject.SetActive(_showsHologram);
		SetOpacity(_isDimmed ? m_dimmedOpacity : 1f);
	}

	private void SetOpacity ( float _factor )
	{
		if (m_hologramMaterial != null)
		{
			m_block ??= new MaterialPropertyBlock();
			float opacity = m_hologramMaterial.GetFloat(s_opacityID) * _factor;
			foreach (Renderer renderer in m_hologramRenderers)
			{
				renderer.GetPropertyBlock(m_block);
				m_block.SetFloat(s_opacityID, opacity);
				renderer.SetPropertyBlock(m_block);
			}
		}

		foreach (SpriteRenderer sprite in m_badgeSprites)
		{
			Color color = sprite.color;
			color.a = _factor;
			sprite.color = color;
		}
		m_badgeTick.alpha = _factor;
	}
}
