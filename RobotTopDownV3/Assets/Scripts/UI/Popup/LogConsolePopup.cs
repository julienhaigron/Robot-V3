using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class LogConsolePopup : AUIPopup
{
	[SerializeField] private TextMeshProUGUI m_console;
	[SerializeField] private ScrollRect m_scrollRect;

	//[SerializeField] private 

	[SerializeField] private BaseButton m_forceWin;
	[SerializeField] private BaseButton m_forceDraw;
	[SerializeField] private BaseButton m_forceLoose;
	[SerializeField] private BaseButton m_repairEverything;
	[SerializeField] private BaseButton m_unlockCompendium;
	[SerializeField] private BaseButton m_addWeaponsAndTools;

	private List<LogConsole.LogEventType> m_visibleEventType = new();

	private void Awake ()
	{
		m_visibleEventType.Add(LogConsole.LogEventType.PreGame);
		m_visibleEventType.Add(LogConsole.LogEventType.InputPhase);
		m_visibleEventType.Add(LogConsole.LogEventType.ActionConflict);
		m_visibleEventType.Add(LogConsole.LogEventType.DebugSys);

		LogConsole.onLogAdded += OnLogAdded;
		m_forceWin.onClick += OnClickForceWin;
		m_forceDraw.onClick += OnClickForceDraw;
		m_forceLoose.onClick += OnClickForceLoose;
		m_repairEverything.onClick += OnClickRepairEverything;
		m_unlockCompendium.onClick += OnClickUnlockCompendium;
		m_addWeaponsAndTools.onClick += OnClickAddWeaponsAndTools;
	}

	protected override void OnShowFinished ()
	{
		base.OnShowFinished();
		m_console.text = "";
		m_scrollRect.verticalScrollbar.value = 0f;

		foreach(LogConsole.Log log in LogConsole.Instance.AllLogs)
		{
			m_console.text += log.ToString();
		}
	}

	private void OnLogAdded ( LogConsole.Log _newLog )
	{
		if(m_visibleEventType.Contains(_newLog.eventType))
			m_console.text += _newLog.ToString();
	}

	private void OnClickForceWin ()
	{
		TurnManager.Instance.EndLevel(EndLevelPopup.GameResult.Win);
	}

	private void OnClickForceDraw ()
	{
		TurnManager.Instance.EndLevel(EndLevelPopup.GameResult.Draw);
	}

	private void OnClickForceLoose ()
	{
		TurnManager.Instance.EndLevel(EndLevelPopup.GameResult.Loose);
	}

	private void OnClickRepairEverything ()
	{
		GameDatas.current.currentPlayerSave.RepairEverything();
		LogConsole.AddLog("Repaired every unit and every inventory component", LogConsole.LogEventType.DebugSys);
	}

	private void OnClickUnlockCompendium ()
	{
		Compendium.DiscoverAllComponents();
		LogConsole.AddLog("Unlocked every component of the compendium", LogConsole.LogEventType.DebugSys);
	}

	private void OnClickAddWeaponsAndTools ()
	{
		GameDatas.PlayerSave save = GameDatas.current.currentPlayerSave;
		if (save == null)
			return;

		int added = 0;
		foreach (EntityEquipmentData data in GameAssets.current.equipments.Values)
		{
			if (!Compendium.IsListed(data) || data.GetEquipmentType() is not (EntityEquipmentData.EquipmentType.Weapon or EntityEquipmentData.EquipmentType.Tool))
				continue;

			save.AddComponentToInventory(data);
			added++;
		}
		LogConsole.AddLog("Added " + added + " weapons and tools to the inventory", LogConsole.LogEventType.DebugSys);
	}
}
