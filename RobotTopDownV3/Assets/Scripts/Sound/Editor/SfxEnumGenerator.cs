#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;

public static class SfxEnumGenerator
{
	private const string OUTPUT_PATH =
		"Assets/Generated/SfxIdEnumID.cs";

	private static readonly Regex s_member = new(@"^\s*([A-Za-z_][A-Za-z0-9_]*)\s*(?:=\s*(-?\d+))?\s*,?\s*$");

	public static void Generate ( SfxDatabase database )
	{
		if (database == null)
			return;

		Dictionary<string, int> values = ReadExistingValues();
		int nextValue = values.Count == 0 ? 1 : values.Values.Max() + 1;
		values["None"] = 0;

		IEnumerable<string> ids = database.EditorSounds
			.Select(s => Sanitize(s.Id))
			.Where(id => id != "None")
			.Distinct();

		foreach (string id in ids)
		{
			if (!values.ContainsKey(id))
				values[id] = nextValue++;
		}

		StringBuilder builder = new();

		builder.AppendLine("public enum SfxId");
		builder.AppendLine("{");

		foreach (KeyValuePair<string, int> member in values.OrderBy(pair => pair.Value))
			builder.AppendLine($"\t{member.Key} = {member.Value},");

		builder.AppendLine("}");

		File.WriteAllText(OUTPUT_PATH, builder.ToString());

		AssetDatabase.Refresh();
	}

	private static Dictionary<string, int> ReadExistingValues ()
	{
		Dictionary<string, int> values = new();

		if (!File.Exists(OUTPUT_PATH))
			return values;

		int lastValue = -1;

		foreach (string line in File.ReadAllLines(OUTPUT_PATH))
		{
			Match match = s_member.Match(line);
			if (!match.Success)
				continue;

			lastValue = match.Groups[2].Success ? int.Parse(match.Groups[2].Value) : lastValue + 1;
			values[match.Groups[1].Value] = lastValue;
		}

		return values;
	}

	private static string Sanitize ( string id )
	{
		id = Regex.Replace(id, @"[^a-zA-Z0-9_]", "");

		if (string.IsNullOrWhiteSpace(id))
			return "Invalid";

		if (char.IsDigit(id[0]))
			id = "_" + id;

		return id;
	}

	public static void GenerateAndRefresh ( SfxDatabase database )
	{
		Generate(database);

		AssetDatabase.SaveAssets();
		AssetDatabase.Refresh();
	}
}
#endif
