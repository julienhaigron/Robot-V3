using UnityEngine;

public class LobbyDisplay : MonoBehaviour
{
    [SerializeField] private TMPro.TextMeshProUGUI m_title;
    [SerializeField] private BaseButton m_joinBtn;

    private System.Action m_onJoin;

    private void Awake ()
    {
        m_joinBtn.onClick += OnClickJoin;
    }

    private void OnDestroy ()
    {
        m_joinBtn.onClick -= OnClickJoin;
    }

    public void Setup ( string _lobbyName, System.Action _onJoin )
    {
        m_title.text = _lobbyName;
        m_onJoin = _onJoin;
    }

    private void OnClickJoin ()
    {
        m_onJoin?.Invoke();
    }
}
