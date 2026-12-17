using System;
using UnityEngine;
using DG.Tweening;

public class ToolEquipment : MonoBehaviour
{
	protected ToolEquipmentData m_data;
	public ToolEquipmentData Data => m_data;
	protected Entity m_user;
	public Entity LinkedEntity => m_user;
	private string m_id;
	public string ID => m_id;
	private EquipmentView m_view;
	public EquipmentView View => m_view;
	public Transform LaunchPoint => m_view != null ? m_view.Motion.Muzzle : transform;

	private void Awake ()
	{
		TryGetComponent(out m_view);
	}

	public virtual void Init ( Entity _user, ToolEquipmentData _data, string _id )
	{
		m_user = _user;
		m_data = _data;
		m_id = _id;
	}

	public virtual void PerformAction ( SpecialAction _specialAction, Action _onPerformEnd )
	{
		DOVirtual.DelayedCall(GameConfig.current.game.actionDuration, () => _onPerformEnd?.Invoke());
	}
}
