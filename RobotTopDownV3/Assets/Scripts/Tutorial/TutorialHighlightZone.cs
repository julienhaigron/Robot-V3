using System.Collections.Generic;
using UnityEngine;

public class TutorialHighlightZone : MonoBehaviour
{
	private static readonly Dictionary<string, TutorialHighlightZone> s_zones = new();
	private static readonly List<TutorialHighlightZone> s_activeHighlightZones = new();
	public static IReadOnlyList<TutorialHighlightZone> ActiveHighlightZones => s_activeHighlightZones;

	[SerializeField] private string m_id;
	public string ID => m_id;
	[Tooltip("Frames what the active children cover instead of the whole rectangle.")]
	[SerializeField] private bool m_fitsChildren;

	public bool IsVisible => s_activeHighlightZones.Contains(this) && gameObject.activeInHierarchy;
	public bool IsSpotlit { get; private set; }

	public Rect WorldRect
	{
		get
		{
			RectTransform rectTransform = (RectTransform)transform;
			Rect? covered = null;
			foreach (RectTransform child in rectTransform)
			{
				if (!m_fitsChildren || !child.gameObject.activeSelf)
					continue;

				Rect rect = child.GetWorldRect();
				covered = covered is not { } other ? rect
					: Rect.MinMaxRect(Mathf.Min(rect.xMin, other.xMin), Mathf.Min(rect.yMin, other.yMin), Mathf.Max(rect.xMax, other.xMax), Mathf.Max(rect.yMax, other.yMax));
			}

			return covered ?? rectTransform.GetWorldRect();
		}
	}

	private void Awake ()
	{
		Register();
	}

	private void OnDestroy ()
	{
		Unregister();
		s_activeHighlightZones.Remove(this);
	}

	public void SetId ( string _id )
	{
		if (m_id == _id)
			return;

		Unregister();
		m_id = _id;
		Register();
	}

	private void Register ()
	{
		if (!string.IsNullOrEmpty(m_id))
			s_zones[m_id] = this;
	}

	private void Unregister ()
	{
		if (!string.IsNullOrEmpty(m_id) && s_zones.TryGetValue(m_id, out TutorialHighlightZone zone) && zone == this)
			s_zones.Remove(m_id);
	}

	public static void ShowOnly ( string[] _ids, bool _isSpotlit )
	{
		for (int i = s_activeHighlightZones.Count - 1; i >= 0; i--)
			if (System.Array.IndexOf(_ids, s_activeHighlightZones[i].ID) < 0)
				s_activeHighlightZones.RemoveAt(i);

		foreach (string id in _ids)
			if (s_zones.TryGetValue(id, out TutorialHighlightZone zone) && zone.gameObject.activeInHierarchy)
				zone.Show(_isSpotlit);
	}

	private void Show ( bool _isSpotlit )
	{
		IsSpotlit = _isSpotlit;
		if (s_activeHighlightZones.Contains(this))
			return;

		s_activeHighlightZones.Add(this);
		CollapsibleFolder folder = GetComponentInParent<CollapsibleFolder>();
		if (folder != null)
			folder.SetCollapsed(false, false);
	}
}
