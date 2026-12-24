using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class MapSceneBuilder
{
	private const string k_sceneFolder = "Assets/Scenes/Maps";
	private const string k_templateScene = "Assets/Editor/Grid/MapTemplate.unity";

	[MenuItem("Tools/LD/Construire les maps")]
	private static void BuildMissingScenes () => Build(false);

	[MenuItem("Tools/LD/Reconstruire toutes les scènes des maps")]
	private static void RebuildAllScenes ()
	{
		if (EditorUtility.DisplayDialog("Reconstruire les maps", "Toutes les scènes des maps qui ont des types de match seront régénérées depuis leur GridData. Les retouches faites à la main dans ces scènes seront perdues.", "Reconstruire", "Annuler"))
			Build(true);
	}

	private static void Build ( bool _rebuildExisting )
	{
		if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
			return;

		string previousScene = SceneManager.GetActiveScene().path;
		HashSet<string> storyMapPaths = new(FindAsset<GameConfig>()?.game.GetStoryMaps().Select(AssetDatabase.GetAssetPath) ?? Enumerable.Empty<string>());
		List<string> mapPaths = AssetDatabase.FindAssets("t:GridData")
			.Select(AssetDatabase.GUIDToAssetPath)
			.Where(path => HasMatchTypes(LoadMap(path)) || storyMapPaths.Contains(path))
			.OrderBy(Path.GetFileNameWithoutExtension)
			.ToList();

		int built = 0;
		try
		{
			for (int i = 0; i < mapPaths.Count; i++)
			{
				string scenePath = GetScenePath(mapPaths[i]);
				bool exists = File.Exists(scenePath);
				if (exists && !_rebuildExisting)
					continue;

				EditorUtility.DisplayProgressBar("Construction des maps", Path.GetFileNameWithoutExtension(mapPaths[i]), (float)i / mapPaths.Count);
				if (BuildScene(mapPaths[i], scenePath, exists))
					built++;
			}
		}
		finally
		{
			EditorUtility.ClearProgressBar();
		}

		List<string> playablePaths = mapPaths.Where(path => File.Exists(GetScenePath(path))).ToList();
		AddToBuildSettings(playablePaths);
		RegisterMatchTypes(playablePaths.Select(LoadMap).ToList());

		if (!string.IsNullOrEmpty(previousScene) && File.Exists(previousScene))
			EditorSceneManager.OpenScene(previousScene);

		Debug.Log("LD : " + built + " scène(s) construite(s), " + playablePaths.Count + " maps dans le tirage des matchs et dans les Build Settings.");
	}

	private static GridData LoadMap ( string _path ) => AssetDatabase.LoadAssetAtPath<GridData>(_path);

	private static T FindAsset<T> () where T : UnityEngine.Object => AssetDatabase.FindAssets("t:" + typeof(T).Name)
		.Select(guid => AssetDatabase.LoadAssetAtPath<T>(AssetDatabase.GUIDToAssetPath(guid)))
		.FirstOrDefault(asset => asset != null);

	private static bool HasMatchTypes ( GridData _map ) => _map != null && _map.matchTypes != null && _map.matchTypes.Count > 0;

	private static string GetScenePath ( string _mapPath ) => k_sceneFolder + "/" + Path.GetFileNameWithoutExtension(_mapPath) + ".unity";

	private static bool BuildScene ( string _mapPath, string _scenePath, bool _exists )
	{
		if (!_exists && !AssetDatabase.CopyAsset(k_templateScene, _scenePath))
		{
			Debug.LogError("LD : impossible de copier la scène modèle " + k_templateScene + " vers " + _scenePath + ".");
			return false;
		}

		Scene scene = EditorSceneManager.OpenScene(_scenePath, OpenSceneMode.Single);
		GridManager grid = ComponentTestLabMap.FindGrid(scene);
		if (grid == null)
		{
			Debug.LogError("LD : pas de GridManager dans " + _scenePath + ".");
			return false;
		}

		SerializedObject serializedGrid = new(grid);
		serializedGrid.FindProperty("m_gridData").objectReferenceValue = LoadMap(_mapPath);
		serializedGrid.ApplyModifiedPropertiesWithoutUndo();
		grid.GenerateGrid();
		EditorSceneManager.MarkSceneDirty(scene);
		return EditorSceneManager.SaveScene(scene);
	}

	private static void AddToBuildSettings ( List<string> _mapPaths )
	{
		List<EditorBuildSettingsScene> scenes = EditorBuildSettings.scenes.ToList();
		foreach (string mapPath in _mapPaths)
		{
			string scenePath = GetScenePath(mapPath);
			if (!scenes.Any(scene => string.Equals(scene.path, scenePath, StringComparison.OrdinalIgnoreCase)))
				scenes.Add(new EditorBuildSettingsScene(scenePath, true));
		}

		EditorBuildSettings.scenes = scenes.ToArray();
	}

	private static void RegisterMatchTypes ( List<GridData> _maps )
	{
		GameAssets assets = FindAsset<GameAssets>();
		if (assets == null)
		{
			Debug.LogError("LD : GameAssets introuvable, le tirage des matchs n'a pas été mis à jour.");
			return;
		}

		foreach (MissionData.MissionType type in Enum.GetValues(typeof(MissionData.MissionType)))
			assets.game.mapsPerMissionType[type] = new MapList { maps = _maps.Where(map => map.matchTypes.Contains(type)).ToList() };

		EditorUtility.SetDirty(assets);
		AssetDatabase.SaveAssetIfDirty(assets);
	}
}
