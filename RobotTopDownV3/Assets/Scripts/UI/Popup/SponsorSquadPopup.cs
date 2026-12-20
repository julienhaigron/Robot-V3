using System;
using UnityEngine;

public class SponsorSquadPopup : AUIPopup
{
	[SerializeField] private SponsorSquadCard[] m_cards;
	[SerializeField] private BaseButton m_confirmBtn;

	private Action m_onJoined;
	private GameConfig.SponsorSquad m_selected;

	private void Awake ()
	{
		m_confirmBtn.onClick += OnClickConfirm;
		foreach (SponsorSquadCard card in m_cards)
			card.onSelected += Select;
		LocalizationManager.onLanguageChanged += Refresh;
	}

	private void OnDestroy ()
	{
		m_confirmBtn.onClick -= OnClickConfirm;
		foreach (SponsorSquadCard card in m_cards)
			card.onSelected -= Select;
		LocalizationManager.onLanguageChanged -= Refresh;
	}

	public void Init ( Action _onJoined )
	{
		m_onJoined = _onJoined;
		Refresh();
		Select(null);
	}

	private void Refresh ()
	{
		GameConfig.SponsorSquad[] squads = GameConfig.current.game.sponsorSquads;
		for (int i = 0; i < m_cards.Length; i++)
			m_cards[i].Init(i < squads.Length ? squads[i] : null);
	}

	private void Select ( GameConfig.SponsorSquad _squad )
	{
		m_selected = _squad;
		foreach (SponsorSquadCard card in m_cards)
			card.SetSelected(_squad != null && card.Squad == _squad);
		m_confirmBtn.SetInteractability(_squad != null);
	}

	private void OnClickConfirm ()
	{
		if (m_selected == null)
			return;

		GameDatas.current.currentPlayerSave.JoinSponsor(m_selected);
		ApplicationManager.Instance.SaveApplication();
		UIManager.Instance.GetPanel<SoloHubPanel>().RefreshVisual();
		Action onJoined = m_onJoined;
		m_onJoined = null;
		Close();
		onJoined?.Invoke();
	}
}
