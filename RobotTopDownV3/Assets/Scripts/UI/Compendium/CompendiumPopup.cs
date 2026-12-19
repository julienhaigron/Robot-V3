using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class CompendiumPopup : AUIPopup
{
	[Serializable]
	private struct CategoryTab
	{
		public Compendium.Category category;
		public BaseButton button;
		public GameObject underline;
	}

	[Header("Compendium")]
	[SerializeField] private BaseButton m_closeBtn;
	[SerializeField] private CategoryTab[] m_tabs;

	[Header("List")]
	[SerializeField] private CompendiumEntryView m_entryPrefab;
	[SerializeField] private CompendiumGroupView m_groupPrefab;
	[SerializeField] private RectTransform m_listContent;
	[SerializeField] private ScrollRect m_listScroll;
	[SerializeField] private TextMeshProUGUI m_countTMP;

	[Header("Sheet")]
	[SerializeField] private Image m_sheetIcon;
	[SerializeField] private Sprite m_lockedIcon;
	[SerializeField] private TextMeshProUGUI m_sheetTitleTMP;
	[SerializeField] private TextMeshProUGUI m_sheetSubtitleTMP;
	[SerializeField] private TextMeshProUGUI m_sheetBodyTMP;
	[SerializeField] private ScrollRect m_sheetScroll;
	[SerializeField] private Color m_lockedColor = new(.45f, .47f, .58f, 1f);

	[Header("Actions")]
	[SerializeField] private CompendiumActionView m_actionViewPrefab;
	[SerializeField] private RectTransform m_actionViewContainer;

	private readonly List<CompendiumEntryView> m_views = new();
	private readonly List<CompendiumGroupView> m_groupViews = new();
	private readonly List<CompendiumActionView> m_actionViews = new();
	private readonly HashSet<int> m_openGroups = new();
	private readonly Dictionary<Compendium.Category, Compendium.Entry> m_selection = new();
	private Compendium.Category m_category = Compendium.Category.Rules;
	private List<Compendium.Entry> m_entries = new();
	private int m_sibling;

	private void Awake ()
	{
		m_closeBtn.onClick += OnClickClose;
		foreach (CategoryTab tab in m_tabs)
		{
			Compendium.Category category = tab.category;
			tab.button.onClick += () => SetCategory(category);
		}
		LocalizationManager.onLanguageChanged += OnLanguageChanged;
	}

	private void OnDestroy ()
	{
		m_closeBtn.onClick -= OnClickClose;
		LocalizationManager.onLanguageChanged -= OnLanguageChanged;
	}

	protected override void OnShowStarted ()
	{
		Compendium.DiscoverOwned();
		Refresh(true);
		base.OnShowStarted();
	}

	public static void OpenRule ( LocalizationKey _title )
	{
		UIManager.Instance.OpenPopup<CompendiumPopup>().Select(Compendium.Category.Rules, LocalizationManager.Instance.Get(_title));
	}

	private void Select ( Compendium.Category _category, string _title )
	{
		m_category = _category;
		m_selection[_category] = Compendium.GetEntries(_category).Find(entry => entry.Title == _title);
		Refresh(true);
	}

	private void OnClickClose ()
	{
		UIManager.Instance.ClosePopup<CompendiumPopup>();
	}

	private void OnLanguageChanged ()
	{
		if (IsVisible)
			Refresh(false);
	}

	private void SetCategory ( Compendium.Category _category )
	{
		if (m_category == _category)
			return;

		m_category = _category;
		Refresh(true);
	}

	private void Refresh ( bool _resetScroll )
	{
		m_entries = Compendium.GetEntries(m_category);
		foreach (CategoryTab tab in m_tabs)
		{
			bool isSelected = tab.category == m_category;
			tab.button.SetInteractability(!isSelected);
			tab.underline.SetActive(isSelected);
		}

		Compendium.Entry selected = GetSelection();
		if (_resetScroll && selected != null && selected.GroupKey >= 0)
			m_openGroups.Add(selected.GroupKey);
		RefreshList(selected);

		m_countTMP.gameObject.SetActive(m_category != Compendium.Category.Rules);
		m_countTMP.text = string.Format(LocalizationManager.Instance.Get(LocalizationKey.compendium_count), Compendium.CountDiscovered(m_entries), m_entries.Count);
		if (_resetScroll)
		{
			LayoutRebuilder.ForceRebuildLayoutImmediate(m_listScroll.content);
			m_listScroll.verticalNormalizedPosition = 1f;
		}
		ShowSheet(selected);
	}

	private void RefreshList ( Compendium.Entry _selected )
	{
		m_sibling = 0;
		int entryCount = 0;
		int groupCount = 0;
		for (int i = 0; i < m_entries.Count; i++)
		{
			Compendium.Entry entry = m_entries[i];
			if (entry.GroupKey >= 0 && (i == 0 || m_entries[i - 1].GroupKey != entry.GroupKey))
			{
				List<Compendium.Entry> members = m_entries.Skip(i).TakeWhile(_entry => _entry.GroupKey == entry.GroupKey).ToList();
				GroupView(groupCount++).Bind(entry.GroupKey, entry.GroupTitle, Compendium.CountDiscovered(members), members.Count, m_openGroups.Contains(entry.GroupKey));
			}
			if (entry.GroupKey < 0 || m_openGroups.Contains(entry.GroupKey))
				EntryView(entryCount++).Bind(entry, entry == _selected);
		}

		HideFrom(m_views, entryCount);
		HideFrom(m_groupViews, groupCount);
	}

	private CompendiumEntryView EntryView ( int _index )
	{
		if (_index == m_views.Count)
		{
			CompendiumEntryView view = Instantiate(m_entryPrefab, m_listContent);
			view.onClicked += OnEntryClicked;
			m_views.Add(view);
		}
		return Place(m_views[_index]);
	}

	private CompendiumGroupView GroupView ( int _index )
	{
		if (_index == m_groupViews.Count)
		{
			CompendiumGroupView view = Instantiate(m_groupPrefab, m_listContent);
			view.onClicked += OnGroupClicked;
			m_groupViews.Add(view);
		}
		return Place(m_groupViews[_index]);
	}

	private T Place<T> ( T _view ) where T : Component
	{
		_view.gameObject.SetActive(true);
		_view.transform.SetSiblingIndex(m_sibling++);
		return _view;
	}

	private static void HideFrom<T> ( List<T> _views, int _count ) where T : Component
	{
		for (int i = _count; i < _views.Count; i++)
			_views[i].gameObject.SetActive(false);
	}

	private void OnGroupClicked ( CompendiumGroupView _view )
	{
		if (!m_openGroups.Remove(_view.Key))
			m_openGroups.Add(_view.Key);
		RefreshList(GetSelection());
	}

	private Compendium.Entry GetSelection ()
	{
		if (m_selection.TryGetValue(m_category, out Compendium.Entry entry) && m_entries.Contains(entry))
			return entry;

		entry = m_entries.Find(_entry => _entry.IsDiscovered);
		if (entry == null && m_entries.Count > 0)
			entry = m_entries[0];
		m_selection[m_category] = entry;
		return entry;
	}

	private void OnEntryClicked ( CompendiumEntryView _view )
	{
		m_selection[m_category] = _view.Entry;
		foreach (CompendiumEntryView view in m_views)
			if (view.gameObject.activeSelf)
				view.SetSelected(view == _view);
		ShowSheet(_view.Entry);
	}

	private void ShowSheet ( Compendium.Entry _entry )
	{
		bool hasEntry = _entry != null;
		m_sheetTitleTMP.gameObject.SetActive(hasEntry);
		m_sheetSubtitleTMP.gameObject.SetActive(hasEntry);
		m_sheetBodyTMP.gameObject.SetActive(hasEntry);
		m_sheetIcon.gameObject.SetActive(false);
		bool isKnown = hasEntry && _entry.IsDiscovered;
		ShowActions(isKnown ? _entry.Actions.ToList() : new List<EntityActionData>());
		if (!hasEntry)
			return;

		LocalizationManager localization = LocalizationManager.Instance;
		Sprite icon = isKnown ? _entry.Icon : m_lockedIcon;
		m_sheetIcon.gameObject.SetActive(icon != null);
		m_sheetIcon.sprite = icon;
		m_sheetIcon.color = isKnown ? _entry.IconColor : m_lockedColor;
		m_sheetTitleTMP.text = isKnown ? _entry.Title : localization.Get(LocalizationKey.compendium_locked_name);
		m_sheetSubtitleTMP.text = isKnown ? _entry.Subtitle : localization.Get(LocalizationKey.compendium_locked_title);
		m_sheetBodyTMP.text = isKnown ? _entry.Body : localization.Get(_entry.LockedHint);
		LayoutRebuilder.ForceRebuildLayoutImmediate(m_sheetScroll.content);
		m_sheetScroll.verticalNormalizedPosition = 1f;
	}

	private void ShowActions ( List<EntityActionData> _actions )
	{
		while (m_actionViews.Count < _actions.Count)
			m_actionViews.Add(Instantiate(m_actionViewPrefab, m_actionViewContainer));

		HashSet<string> explained = new();
		for (int i = 0; i < m_actionViews.Count; i++)
		{
			bool isUsed = i < _actions.Count;
			m_actionViews[i].gameObject.SetActive(isUsed);
			if (isUsed)
				m_actionViews[i].Bind(_actions[i], explained);
		}
		m_actionViewContainer.gameObject.SetActive(_actions.Count > 0);
	}
}
