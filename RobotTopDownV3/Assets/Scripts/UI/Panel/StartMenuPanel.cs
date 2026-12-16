using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using System.Linq;
using Sirenix.OdinInspector;
using TMPro;

public class StartMenuPanel : AUIPanel
{
	[Title("Start")]
	[SerializeField] private Transform m_startModeParent;
	[SerializeField] private BaseButton m_newGameBtn;
	[SerializeField] private BaseButton m_loadGameBtn;
	[SerializeField] private BaseButton m_continueBtn;
	[SerializeField] private BaseButton m_optionBtn;
	[SerializeField] private BaseButton m_quitBtn;
	[SerializeField] private TextMeshProUGUI m_lastSaveStepTMP;
	[SerializeField] private TextMeshProUGUI m_lastSaveCycleTMP;

	private static string GetSaveSummary ( GameDatas.PlayerSave _save )
	{
		string cycle = string.Format(LocalizationManager.Instance.Get(LocalizationKey.hub_cycle), _save.cycleCount + 1);
		string standing = _save.ladder.GetStandingText();
		return string.IsNullOrEmpty(standing) ? cycle : cycle + "\n" + standing;
	}
	[SerializeField] private Vector3 m_firstBtnPosition;
	[SerializeField] private Vector2 m_firstBtnSize;
	[SerializeField] private Vector3 m_newGameBtnPosition;
	[SerializeField] private Vector2 m_newGameBtnSize;

	[Title("Load save")]
	[SerializeField] private Transform m_saveBtnsParent;
	[SerializeField] SaveButton[] m_savesBtns;
	[SerializeField] private BaseButton m_returnFromLoadButton;

	[Title("New save")]
	[SerializeField] private Transform m_newSaveModeParent;
	[SerializeField] private NewGameForm m_newGameForm;
	[SerializeField] private BaseButton m_returnFromNewSave;
	[SerializeField] private GameObject m_menuBackground;
	[SerializeField] private PrologueView m_prologue;

	[Title("Multiplayer")]
	[SerializeField] private BaseButton m_multiplayerModeBtn;

	public enum StartMenuDisplayMode { Start, LoadSave, NewSave, Prologue }
	[SerializeField] private StartMenuDisplayMode m_currentDisplayMode = StartMenuDisplayMode.Start;

	private void Awake ()
	{
		m_newGameBtn.onClick += OnClickNewSaveBtn;
		m_loadGameBtn.onClick += OnClickLoadSaveBtn;
		m_continueBtn.onClick += OnClickContinueBtn;
		m_optionBtn.onClick += OnClickOptionBtn;
		m_quitBtn.onClick += OnClickQuitBtn;
		m_multiplayerModeBtn.onClick += OnClickMultiModeBtn;
		m_returnFromLoadButton.onClick += OnClickReturn;
		m_returnFromNewSave.onClick += OnClickReturn;
		m_newGameForm.onConfirmed += OnNewGameConfirmed;
		SaveButton.onSaveListChanged += OnSaveListChanged;
	}

	private void OnDestroy ()
	{
		m_newGameBtn.onClick -= OnClickNewSaveBtn;
		m_loadGameBtn.onClick -= OnClickLoadSaveBtn;
		m_continueBtn.onClick -= OnClickContinueBtn;
		m_optionBtn.onClick -= OnClickOptionBtn;
		m_quitBtn.onClick -= OnClickQuitBtn;
		m_multiplayerModeBtn.onClick -= OnClickMultiModeBtn;
		m_returnFromLoadButton.onClick -= OnClickReturn;
		m_returnFromNewSave.onClick -= OnClickReturn;
		m_newGameForm.onConfirmed -= OnNewGameConfirmed;
		SaveButton.onSaveListChanged -= OnSaveListChanged;
	}

	private void OnSaveListChanged ()
	{
		ChangeDisplayMode(GameDatas.current.hasAnySave ? StartMenuDisplayMode.LoadSave : StartMenuDisplayMode.Start, true);
	}

	private void ChangeDisplayMode(StartMenuDisplayMode _displayMode, bool _isInstant )
	{
		m_saveBtnsParent.gameObject.SetActive(false);
		m_startModeParent.gameObject.SetActive(false);
		m_newSaveModeParent.gameObject.SetActive(false);
		m_continueBtn.gameObject.SetActive(false);
		m_menuBackground.SetActive(_displayMode != StartMenuDisplayMode.Prologue);
		m_prologue.gameObject.SetActive(_displayMode == StartMenuDisplayMode.Prologue);

		m_currentDisplayMode = _displayMode;

		switch (_displayMode)
		{
			case StartMenuDisplayMode.Start:
				m_startModeParent.gameObject.SetActive(true);
				m_newGameBtn.gameObject.SetActive(GameDatas.current.playerSaves.Count < m_savesBtns.Length);
				if (GameDatas.current.hasAnySave)
				{
					m_loadGameBtn.gameObject.SetActive(true);
					m_continueBtn.gameObject.SetActive(true);
					(m_newGameBtn.transform as RectTransform).anchoredPosition = m_newGameBtnPosition;
					(m_newGameBtn.transform as RectTransform).sizeDelta = m_newGameBtnSize;
				}
				else
				{
					m_loadGameBtn.gameObject.SetActive(false);
					m_continueBtn.gameObject.SetActive(false);
					(m_newGameBtn.transform as RectTransform).anchoredPosition = m_firstBtnPosition;
					(m_newGameBtn.transform as RectTransform).sizeDelta = m_firstBtnSize;
				}
				m_lastSaveStepTMP.text = GameDatas.current.hasAnySave ? GameDatas.current.currentPlayerSave.saveName : "";
				m_lastSaveCycleTMP.text = GameDatas.current.hasAnySave ? GetSaveSummary(GameDatas.current.currentPlayerSave) : "";
				break;
			case StartMenuDisplayMode.LoadSave:
				m_saveBtnsParent.gameObject.SetActive(true);
				for (int i = 0; i < m_savesBtns.Length; i++)
				{
					if (GameDatas.current.playerSaves.Count > i)
					{
						m_savesBtns[i].gameObject.SetActive(true);
						m_savesBtns[i].Init(GameDatas.current.playerSaves[i] != null, i);
					}
					else
						m_savesBtns[i].gameObject.SetActive(false);
				}
				break;
			case StartMenuDisplayMode.NewSave:
				m_newSaveModeParent.gameObject.SetActive(true);
				break;
		}
	}

	protected override void OnShowStarted ()
	{
		base.OnShowStarted();

		CameraManager.Instance.ShowStartScreen();
		ChangeDisplayMode(StartMenuDisplayMode.Start, true);
	}

	private void OnClickLoadSaveBtn ()
	{
		ChangeDisplayMode(StartMenuDisplayMode.LoadSave, false);
	}

	private void OnClickContinueBtn ()
	{
		GameManager.Instance.LoadSaveAndGoToHub(GameDatas.current.game.lastPlayerSaveSelectedID);
	}

	private void OnClickNewSaveBtn ()
	{
		ChangeDisplayMode(StartMenuDisplayMode.NewSave, false);
	}

	private void OnNewGameConfirmed ( string _playerName, bool _hasTutorials )
	{
		GameDatas datas = GameDatas.current;
		int saveID = datas.playerSaves.Count;
		datas.game.lastPlayerSaveSelectedID = saveID;
		datas.app.showTips = _hasTutorials;
		datas.CreateSave(_playerName, _hasTutorials);
		ApplicationManager.Instance.SaveApplication();

		ChangeDisplayMode(StartMenuDisplayMode.Prologue, false);
		m_prologue.Play(() => GameManager.Instance.LoadSaveAndGoToHub(saveID));
	}

	private void OnClickOptionBtn ()
	{
		UIManager.Instance.OpenPopup<OptionPopup>();
	}

	private void OnClickQuitBtn ()
	{
		Application.Quit();
	}

	private void OnClickReturn ()
	{
		switch (m_currentDisplayMode)
		{
			case StartMenuDisplayMode.Start:
				//no effect, btn isnt visible
				break;
			case StartMenuDisplayMode.LoadSave:
				ChangeDisplayMode(StartMenuDisplayMode.Start, false);
				break;
			case StartMenuDisplayMode.NewSave:
				ChangeDisplayMode(StartMenuDisplayMode.Start, false);
				break;
		}
	}


	//multi

	private void OnClickMultiModeBtn ()
	{
		GameManager.Instance.CurrentGameMode = GameManager.GameMode.Online;
		Close();
		UIManager.Instance.OpenPanel<LobbySelectionPanel>();
	}
}
