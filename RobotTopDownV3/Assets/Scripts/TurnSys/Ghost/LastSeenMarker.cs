using TMPro;
using UnityEngine;

public class LastSeenMarker : MonoBehaviour
{
	[SerializeField] private GhostEntity m_ghost;
	[SerializeField] private GameObject m_labelRoot;
	[SerializeField] private TMP_Text m_label;

	private EntitySkinPlugin m_skin;
	private int m_lastSeenRound;
	private Tile m_tile;
	public Tile Tile => m_tile;

	public void Init ( Entity _entity )
	{
		m_skin = _entity.Skin;
		m_ghost.Init(_entity);
	}

	public void Show ( Tile _tile, int _orientation, int _lastSeenRound )
	{
		m_tile = _tile;
		m_lastSeenRound = _lastSeenRound;
		m_ghost.ShowAtPositionAndOrientation(_tile, _orientation);
		m_ghost.PlaySweep(true, m_skin.ConcealDuration, m_skin.RevealHeight);
		m_labelRoot.SetActive(true);
		RefreshLabel();
	}

	public void Hide ( bool _isAnimated )
	{
		m_tile = null;
		if (_isAnimated)
		{
			m_labelRoot.SetActive(false);
			m_ghost.PlaySweep(false, m_skin.RevealDuration, m_skin.RevealHeight);
			return;
		}

		m_ghost.StopSweep();
		m_ghost.Hide();
	}

	public void RefreshLabel ()
	{
		int rounds = TurnManager.Instance.RoundCount - m_lastSeenRound;
		m_label.text = rounds <= 0 ? LocalizationManager.Instance.Get(LocalizationKey.fow_last_seen_now)
			: rounds == 1 ? LocalizationManager.Instance.Get(LocalizationKey.fow_last_seen_round)
			: string.Format(LocalizationManager.Instance.Get(LocalizationKey.fow_last_seen_rounds), rounds);
	}
}
