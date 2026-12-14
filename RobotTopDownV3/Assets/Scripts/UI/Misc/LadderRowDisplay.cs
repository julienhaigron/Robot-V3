using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class LadderRowDisplay : MonoBehaviour
{
	public enum State { Rival, Beaten, Player, Challenger }

	[SerializeField] private BaseButton m_button;
	[SerializeField] private Image m_background;
	[SerializeField] private Image m_outline;
	[SerializeField] private GameObject m_glow;
	[SerializeField] private Image m_corpoIcon;
	[SerializeField] private TextMeshProUGUI m_rankTMP;
	[SerializeField] private TextMeshProUGUI m_nameTMP;
	[SerializeField] private TextMeshProUGUI m_subTMP;
	[SerializeField] private TextMeshProUGUI m_statusTMP;

	[Header("Colors")]
	[SerializeField] private Color m_rivalColor = new(.149f, .149f, .337f, 1f);
	[SerializeField] private Color m_beatenColor = new(.106f, .11f, .227f, 1f);
	[SerializeField] private Color m_playerColor = new(.929f, .929f, .945f, 1f);
	[SerializeField] private Color m_challengerColor = new(.122f, .122f, .271f, 1f);
	[SerializeField] private Color m_textColor = new(.949f, .949f, .98f, 1f);
	[SerializeField] private Color m_mutedTextColor = new(.663f, .671f, .788f, 1f);
	[SerializeField] private Color m_playerTextColor = new(.098f, .106f, .188f, 1f);
	[SerializeField] private Color m_goldColor = new(.91f, .761f, .11f, 1f);
	[SerializeField] private Color m_selectionColor = new(.255f, .882f, 1f, 1f);
	[SerializeField] private Color m_beatenStatusColor = new(.31f, .827f, .31f, 1f);

	private LadderStable m_stable;
	public LadderStable Stable => m_stable;
	private System.Action<LadderRowDisplay> m_onClick;

	private void Awake ()
	{
		m_button.onClick += OnClick;
	}

	public void Init ( LadderStable _stable, int _rank, State _state, string _status, System.Action<LadderRowDisplay> _onClick )
	{
		m_stable = _stable;
		m_onClick = _onClick;
		m_button.SetInteractability(_stable != null);
		gameObject.SetActive(true);

		bool isPlayer = _state == State.Player;
		Color textColor = isPlayer ? m_playerTextColor : _state == State.Beaten ? m_mutedTextColor : m_textColor;
		m_background.color = _state switch
		{
			State.Player => m_playerColor,
			State.Beaten => m_beatenColor,
			State.Challenger => m_challengerColor,
			_ => m_rivalColor
		};

		m_rankTMP.text = _rank.ToString();
		m_rankTMP.color = _state == State.Challenger ? m_goldColor : textColor;
		m_nameTMP.color = textColor;
		m_subTMP.color = _state == State.Challenger ? m_goldColor : isPlayer ? m_playerTextColor : m_mutedTextColor;
		m_statusTMP.color = _state == State.Beaten ? m_beatenStatusColor : isPlayer ? m_playerTextColor : m_selectionColor;
		m_statusTMP.text = _status;
		m_statusTMP.gameObject.SetActive(!string.IsNullOrEmpty(_status));

		if (isPlayer)
		{
			m_nameTMP.text = LocalizationManager.Instance.Get(LocalizationKey.ladder_player_stable);
			m_subTMP.text = LocalizationManager.Instance.Get(LocalizationKey.ladder_player_stable_sub);
			m_corpoIcon.gameObject.SetActive(false);
		}
		else
		{
			m_nameTMP.text = _stable.GetLocalizedName();
			m_subTMP.text = _stable.IsChallenger
				? string.Format(LocalizationManager.Instance.Get(LocalizationKey.ladder_challenger_type), _stable.match.type.GetLocalizedTitle())
				: string.Format(LocalizationManager.Instance.Get(LocalizationKey.ladder_sponsor), EntityEquipmentData.GetLocalizedFactionName(_stable.faction));
			m_corpoIcon.gameObject.SetActive(true);
			m_corpoIcon.sprite = GameAssets.current.ui.corporationsIcons[_stable.faction];
			m_corpoIcon.color = GameAssets.current.ui.corporationsColors[_stable.faction];
		}

		SetSelected(false);
	}

	public void SetSelected ( bool _isSelected )
	{
		m_glow.SetActive(_isSelected);
		if (_isSelected)
			m_outline.color = m_selectionColor;
		else
			m_outline.color = m_stable != null && m_stable.IsChallenger ? m_goldColor : Color.clear;
	}

	public void Hide ()
	{
		gameObject.SetActive(false);
	}

	private void OnClick ()
	{
		m_onClick?.Invoke(this);
	}
}
