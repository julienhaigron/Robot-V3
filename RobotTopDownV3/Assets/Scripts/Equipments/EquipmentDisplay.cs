using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public sealed class EquipmentDisplay
{
	private sealed class Piece
	{
		public EquipmentView view;
		public EquipmentSpots spots;
	}

	private readonly EntitySkinPlugin m_skin;
	private readonly Dictionary<string, Piece> m_pieces = new();
	private Piece m_used;

	public EquipmentDisplay ( Entity _entity )
	{
		m_skin = _entity.Skin;
		_entity.onStartPerformAction += OnStartAction;
		_entity.onEndPerformAction += OnEndAction;
	}

	public void Add ( string _id, Component _equipment, bool _isOffSide )
	{
		if (!_equipment.TryGetComponent(out EquipmentView view))
			return;

		Piece piece = new() { view = view, spots = view.GetSpots(_isOffSide) };
		view.Bind(m_skin);
		view.SetShown(!m_pieces.Values.Any(other => other.view.IsShown && (other.spots & piece.spots) != 0), true);
		m_pieces[_id] = piece;
		RefreshHold();
	}

	private void OnStartAction ( AEntityAction _action )
	{
		if (string.IsNullOrEmpty(_action.linkedEquipmentId) || !m_pieces.TryGetValue(_action.linkedEquipmentId, out Piece piece))
			return;

		foreach (Piece other in m_pieces.Values)
		{
			if (other != piece && (other.spots & piece.spots) != 0)
				other.view.SetShown(false);
		}

		piece.view.SetShown(true);
		piece.view.SetWorking(true);
		m_used = piece;
		RefreshHold();
	}

	private void OnEndAction ()
	{
		m_used?.view.SetWorking(false);
		m_used = null;
	}

	private void RefreshHold ()
	{
		if (m_skin.IK != null)
			m_skin.IK.Hold(m_pieces.Values.FirstOrDefault(piece => piece.view.IsShown && piece.view.HasHoldPose)?.view);
	}
}
