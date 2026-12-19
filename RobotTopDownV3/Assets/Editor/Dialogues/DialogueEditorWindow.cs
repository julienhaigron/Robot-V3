using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

public class DialogueEditorWindow : EditorWindow
{
	private sealed class Section
	{
		public readonly string title;
		public readonly bool hasScenes;
		public readonly string[] keyPrefixes;

		public Section ( string _title, bool _hasScenes, params string[] _keyPrefixes )
		{
			title = _title;
			hasScenes = _hasScenes;
			keyPrefixes = _keyPrefixes;
		}

		public bool Owns ( string _key ) => keyPrefixes.Any(_key.StartsWith);
	}

	private static readonly Section[] s_sections =
	{
		new("Intro", false, "prologue/", "newgame/"),
		new("FTUE", false, "tuto/"),
		new("Conseils", false, "tip/"),
		new("Scénario", true, "story/"),
		new("Descente", false, "descent/"),
		new("Événements", false, "event/", "event_effect/"),
	};

	private const string DatabasePath = "Assets/Objects/Localization/LocalizationDatabase.asset";
	private const string DialogueFolder = "Assets/Objects/Dialogues";
	private const string ScenePrefix = "Story_";

	private LocalizationDatabase m_database;
	private Dictionary<string, LocalizationEntry> m_entries = new();
	private List<DialogueData> m_scenes = new();
	private readonly HashSet<string> m_openGroups = new();
	private int m_sectionIndex;
	private string m_search = "";
	private Vector2 m_scroll;

	[MenuItem("Tools/Dialogues")]
	public static void Open ()
	{
		GetWindow<DialogueEditorWindow>("Dialogues");
	}

	private void OnEnable ()
	{
		Reload();
		Undo.undoRedoPerformed += Repaint;
	}

	private void OnDisable ()
	{
		Undo.undoRedoPerformed -= Repaint;
	}

	private void OnFocus ()
	{
		Reload();
	}

	private void Reload ()
	{
		m_database = AssetDatabase.LoadAssetAtPath<LocalizationDatabase>(DatabasePath);
		m_entries = m_database == null ? new() : m_database.entries.GroupBy(_entry => _entry.key).ToDictionary(_group => _group.Key, _group => _group.First());
		m_scenes = AssetDatabase.FindAssets("t:DialogueData", new[] { DialogueFolder })
			.Select(AssetDatabase.GUIDToAssetPath).OrderBy(_path => _path)
			.Select(AssetDatabase.LoadAssetAtPath<DialogueData>).Where(_scene => _scene != null).ToList();
	}

	private void OnGUI ()
	{
		if (m_database == null)
		{
			EditorGUILayout.HelpBox("Base de localisation introuvable : " + DatabasePath, MessageType.Error);
			return;
		}

		DrawToolbar();
		Section section = s_sections[m_sectionIndex];
		m_scroll = EditorGUILayout.BeginScrollView(m_scroll);
		if (section.hasScenes)
			DrawScenes();
		DrawKeyGroups(section);
		EditorGUILayout.EndScrollView();
	}

	private void DrawToolbar ()
	{
		EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);
		m_sectionIndex = GUILayout.Toolbar(m_sectionIndex, s_sections.Select(_section => _section.title).ToArray(), EditorStyles.toolbarButton);
		GUILayout.FlexibleSpace();
		m_search = GUILayout.TextField(m_search, EditorStyles.toolbarSearchField, GUILayout.Width(220));
		using (new EditorGUI.DisabledScope(!IsDirty))
		{
			if (GUILayout.Button("Enregistrer", EditorStyles.toolbarButton, GUILayout.Width(90)))
				Save();
		}
		EditorGUILayout.EndHorizontal();
	}

	private bool IsDirty => EditorUtility.IsDirty(m_database) || m_scenes.Any(EditorUtility.IsDirty);

	private void Save ()
	{
		AssetDatabase.SaveAssetIfDirty(m_database);
		foreach (DialogueData scene in m_scenes)
			AssetDatabase.SaveAssetIfDirty(scene);
	}

	private void DrawScenes ()
	{
		foreach (DialogueData scene in m_scenes)
		{
			if (!MatchesSearch(scene.name) && !scene.lines.Any(_line => MatchesSearch(_line.characterName) || MatchesEntry(_line.sentence)))
				continue;

			if (!DrawGroupHeader("scene:" + scene.name, scene.name + "  (" + scene.lines.Count + " répliques)"))
				continue;

			EditorGUI.indentLevel++;
			for (int i = 0; i < scene.lines.Count; i++)
				DrawSceneLine(scene, i);

			if (GUILayout.Button("Ajouter une réplique", GUILayout.Width(160)))
				AddLine(scene);
			EditorGUI.indentLevel--;
			EditorGUILayout.Space();
		}
	}

	private void DrawSceneLine ( DialogueData _scene, int _index )
	{
		DialogueData.Line line = _scene.lines[_index];
		EditorGUILayout.BeginVertical(EditorStyles.helpBox);
		EditorGUILayout.BeginHorizontal();
		EditorGUILayout.LabelField("#" + (_index + 1), GUILayout.Width(40));
		string speaker = EditorGUILayout.TextField(line.characterName, GUILayout.Width(120));
		Sprite sprite = (Sprite)EditorGUILayout.ObjectField(line.characterSprite, typeof(Sprite), false, GUILayout.Width(160));
		bool isLeft = EditorGUILayout.ToggleLeft("À gauche", line.isSpriteOnLeft, GUILayout.Width(80));
		GUILayout.FlexibleSpace();
		bool moveUp = GUILayout.Button("▲", GUILayout.Width(24)) && _index > 0;
		bool moveDown = GUILayout.Button("▼", GUILayout.Width(24)) && _index < _scene.lines.Count - 1;
		bool remove = GUILayout.Button("✕", GUILayout.Width(24));
		EditorGUILayout.EndHorizontal();

		if (speaker != line.characterName || sprite != line.characterSprite || isLeft != line.isSpriteOnLeft)
		{
			Undo.RecordObject(_scene, "Edit dialogue line");
			line.characterName = speaker;
			line.characterSprite = sprite;
			line.isSpriteOnLeft = isLeft;
			EditorUtility.SetDirty(_scene);
		}

		string key = EditorGUILayout.DelayedTextField("Clé", line.sentence);
		if (key != line.sentence)
		{
			Undo.RecordObject(_scene, "Edit dialogue key");
			line.sentence = key;
			EditorUtility.SetDirty(_scene);
		}

		DrawEntryTexts(line.sentence);
		EditorGUILayout.EndVertical();

		if (moveUp || moveDown || remove)
		{
			Undo.RecordObject(_scene, "Reorder dialogue lines");
			_scene.lines.RemoveAt(_index);
			if (!remove)
				_scene.lines.Insert(moveUp ? _index - 1 : _index + 1, line);
			EditorUtility.SetDirty(_scene);
			GUIUtility.ExitGUI();
		}
	}

	private void AddLine ( DialogueData _scene )
	{
		DialogueData.Line previous = _scene.lines.Count > 0 ? _scene.lines[^1] : null;
		string key = CreateEntry("story/" + _scene.name.Replace(ScenePrefix, "").ToLowerInvariant());

		Undo.RecordObject(_scene, "Add dialogue line");
		_scene.lines.Add(new DialogueData.Line
		{
			characterName = previous?.characterName,
			characterSprite = previous?.characterSprite,
			isSpriteOnLeft = previous != null && previous.isSpriteOnLeft,
			sentence = key
		});
		EditorUtility.SetDirty(_scene);
	}

	private string CreateEntry ( string _baseKey )
	{
		int suffix = 1;
		string key = _baseKey;
		while (m_entries.ContainsKey(key))
			key = _baseKey + "_" + ++suffix;

		Undo.RecordObject(m_database, "Add localization key");
		int insertIndex = m_database.entries.FindLastIndex(_entry => _entry.key.StartsWith(_baseKey));
		LocalizationEntry entry = new() { key = key, values = m_database.languages.Select(_ => "").ToList() };
		m_database.entries.Insert(insertIndex < 0 ? m_database.entries.Count : insertIndex + 1, entry);
		m_entries[key] = entry;
		EditorUtility.SetDirty(m_database);
		return key;
	}

	private void DrawKeyGroups ( Section _section )
	{
		HashSet<string> sceneKeys = _section.hasScenes ? m_scenes.SelectMany(_scene => _scene.lines).Select(_line => _line.sentence).ToHashSet() : new();
		IEnumerable<IGrouping<string, LocalizationEntry>> groups = m_database.entries
			.Where(_entry => _section.Owns(_entry.key) && !sceneKeys.Contains(_entry.key) && MatchesEntry(_entry.key))
			.GroupBy(GetGroupName);

		foreach (IGrouping<string, LocalizationEntry> group in groups)
		{
			string title = _section.hasScenes ? "Hors scène : " + group.Key : group.Key;
			if (!DrawGroupHeader("keys:" + group.Key, title + "  (" + group.Count() + ")"))
				continue;

			EditorGUI.indentLevel++;
			foreach (LocalizationEntry entry in group)
			{
				EditorGUILayout.BeginVertical(EditorStyles.helpBox);
				EditorGUILayout.SelectableLabel(entry.key, EditorStyles.miniBoldLabel, GUILayout.Height(16));
				DrawEntryTexts(entry.key);
				EditorGUILayout.EndVertical();
			}
			EditorGUI.indentLevel--;
		}
	}

	private static string GetGroupName ( LocalizationEntry _entry )
	{
		string name = _entry.key.Substring(_entry.key.IndexOf('/') + 1);
		int separator = name.IndexOf('_');
		return _entry.key.Substring(0, _entry.key.IndexOf('/') + 1) + (separator > 0 ? name.Substring(0, separator) : name);
	}

	private bool DrawGroupHeader ( string _id, string _title )
	{
		bool isOpen = m_openGroups.Contains(_id) || !string.IsNullOrEmpty(m_search);
		bool open = EditorGUILayout.Foldout(isOpen, _title, true, EditorStyles.foldoutHeader);
		if (open != isOpen && string.IsNullOrEmpty(m_search))
		{
			if (open)
				m_openGroups.Add(_id);
			else
				m_openGroups.Remove(_id);
		}
		return open;
	}

	private void DrawEntryTexts ( string _key )
	{
		if (string.IsNullOrEmpty(_key) || !m_entries.TryGetValue(_key, out LocalizationEntry entry))
		{
			EditorGUILayout.HelpBox("Clé absente de la base de localisation.", MessageType.Warning);
			return;
		}

		for (int i = 0; i < m_database.languages.Count; i++)
		{
			string current = i < entry.values.Count ? entry.values[i] : "";
			EditorGUILayout.LabelField(m_database.languages[i].ToString(), EditorStyles.miniLabel);
			string edited = EditorGUILayout.TextArea(current, EditorStyles.textArea);
			if (edited == current)
				continue;

			Undo.RecordObject(m_database, "Edit dialogue text");
			while (entry.values.Count <= i)
				entry.values.Add("");
			entry.values[i] = edited;
			EditorUtility.SetDirty(m_database);
		}
	}

	private bool MatchesSearch ( string _text )
	{
		return string.IsNullOrEmpty(m_search) || (!string.IsNullOrEmpty(_text) && _text.IndexOf(m_search, System.StringComparison.OrdinalIgnoreCase) >= 0);
	}

	private bool MatchesEntry ( string _key )
	{
		if (string.IsNullOrEmpty(m_search) || MatchesSearch(_key))
			return true;

		return _key != null && m_entries.TryGetValue(_key, out LocalizationEntry entry) && entry.values.Any(MatchesSearch);
	}
}
