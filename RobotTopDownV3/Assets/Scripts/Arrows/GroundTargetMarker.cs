using UnityEngine;

public class GroundTargetMarker : MonoBehaviour
{
	[SerializeField] private SpriteRenderer m_ring;
	[SerializeField] private SpriteRenderer m_rule;
	[SerializeField] private SpriteRenderer m_limit;
	[SerializeField] private Sprite m_candidateSprite;
	[SerializeField] private Sprite m_designatedSprite;
	[SerializeField] private Sprite m_strictSprite;
	[SerializeField] private Sprite m_fallbackSprite;
	[SerializeField] private Color m_color = new(1f, .66f, .23f, 1f);
	[SerializeField] private Color m_limitColor = new(1f, .3f, .3f, 1f);
	[SerializeField, Range(0f, 1f)] private float m_previewAlpha = .55f;

	private TargetMarker.State m_state = TargetMarker.State.None;
	private bool m_hasRule;
	private bool m_hasLimit;
	private bool m_isShown = true;

	public void Set ( TargetMarker.State _state, bool _isStrict, bool _isAtLimit )
	{
		m_state = _state;
		m_hasRule = _state == TargetMarker.State.Designated;
		m_hasLimit = _isAtLimit && (_state == TargetMarker.State.Designated || _state == TargetMarker.State.Preview);

		Color color = m_hasLimit ? m_limitColor : m_color;
		if (_state == TargetMarker.State.Preview)
			color.a *= m_previewAlpha;

		m_ring.sprite = _state == TargetMarker.State.Candidate ? m_candidateSprite : m_designatedSprite;
		m_rule.sprite = _isStrict ? m_strictSprite : m_fallbackSprite;
		m_ring.color = color;
		m_rule.color = color;
		m_limit.color = color;
		ApplyVisibility();
	}

	public void SetShown ( bool _isShown )
	{
		m_isShown = _isShown;
		ApplyVisibility();
	}

	private void ApplyVisibility ()
	{
		bool isVisible = m_isShown && m_state != TargetMarker.State.None;
		m_ring.enabled = isVisible;
		m_rule.enabled = isVisible && m_hasRule;
		m_limit.enabled = isVisible && m_hasLimit;
	}
}
