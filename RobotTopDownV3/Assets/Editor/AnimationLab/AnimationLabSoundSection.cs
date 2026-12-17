using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

public class AnimationLabSoundSection : AnimationLabSection
{
	private const string c_actionKey = "AnimationLab.SoundAction";
	private const float c_waveHeight = 44f;

	private enum Source { Preparation, Charge, Perform, Hit, Cooldown, Effect }

	private class Entry
	{
		public string label;
		public Source source;
		public SfxId sound;
		public GameObject effectPrefab;
	}

	private string m_actionName = EditorPrefs.GetString(c_actionKey, "");
	private readonly HashSet<string> m_open = new();

	public override string Key => "Sounds";
	public override string Title => "Sons";
	public override string Help => "Sons : pour l'action choisie, chaque son qu'elle déclenche (départ ou frappe, impact, sons de ses effets). « Réglage commun » change le son partout où il sert : volume, hauteur, début et durée dans le fichier, fondu de fin, variations, voix, priorité, musique qui baisse. « Pour cette action » ne change que cette action : décalage (négatif = avant l'impact, pour la mêlée), recadrage, volume et hauteur, muet. ▶ fait écouter le son seul, « Effets et sons de l'action » les joue sans l'animation ; les sections Attaque et Tir les font entendre en situation. « Enregistrer » écrit la base de sons et l'action.";

	public override void Reset ()
	{
		m_open.Clear();
	}

	public override void Draw ( AnimationLabContext _context )
	{
		List<EntityActionData> actions = AnimationLabAssets.GetKnownActions(_context.HeldOption?.data, _context.actions);
		if (actions.Count == 0)
		{
			EditorGUILayout.HelpBox("Mets une pièce dans la main jouée pour régler les sons de ses actions.", MessageType.Info);
			return;
		}

		int index = Mathf.Max(0, actions.FindIndex(action => action.name == m_actionName));
		EntityActionData selected = actions[EditorGUILayout.Popup("Action", index, actions.Select(action => action.name).ToArray())];
		if (selected.name != m_actionName)
		{
			m_actionName = selected.name;
			EditorPrefs.SetString(c_actionKey, m_actionName);
		}

		AnimationLabFeedback feedback = _context.rig.Feedback;
		if (GUILayout.Button(new GUIContent("▶ Effets et sons de l'action", "Joue les effets et les sons de l'action, sans l'animation ; en mêlée, l'impact arrive après le délai d'impact de l'action.")))
			feedback.PlayLater(selected.type == EntityActionData.ActionType.MeleeAttack ? selected.performAnimationHitDelay : 0f, selected, _context.rig.weaponVisuals[_context.hand]);

		foreach (Entry entry in EntriesOf(selected))
			DrawEntry(selected, entry, feedback);
	}

	private static List<Entry> EntriesOf ( EntityActionData _action )
	{
		List<Entry> entries = new()
		{
			new Entry { label = "Début de préparation (son de l'action)", source = Source.Preparation, sound = _action.onPreparationSFXID },
			new Entry { label = "Charge, finit au tir (son de l'action)", source = Source.Charge, sound = _action.onChargeSFXID },
			new Entry { label = _action.type == EntityActionData.ActionType.MeleeAttack ? "Frappe (son de l'action)" : "Départ (son de l'action)", source = Source.Perform, sound = _action.onPerformSingleAttackSFXID },
			new Entry { label = "Impact du projectile (son de l'action)", source = Source.Hit, sound = _action.onSingleAttackHitSFXID },
			new Entry { label = "Refroidissement (son de l'action)", source = Source.Cooldown, sound = _action.onCooldownSFXID }
		};

		AddEffect(entries, "Effet de départ", _action.onPerformVFXPool);
		AddEffect(entries, "Effet d'impact", _action.onSingleAttackHitVFXPool);
		AddEffect(entries, "Traînée", _action.movementTrailPool);
		if (_action.spellVfxPrefab != null)
			AddEffect(entries, "Sort", _action.spellVfxPrefab);
		return entries;
	}

	private static void AddEffect ( List<Entry> _entries, string _label, PoolData _pool )
	{
		if (_pool != null && _pool.baseElement != null)
			AddEffect(_entries, _label, _pool.baseElement.gameObject);
	}

	private static void AddEffect ( List<Entry> _entries, string _label, GameObject _prefab )
	{
		EffectSound effect = _prefab.GetComponentInChildren<EffectSound>(true);
		if (effect != null)
			_entries.Add(new Entry { label = _label + " (" + _prefab.name + ", partagé)", source = Source.Effect, sound = effect.Sound, effectPrefab = _prefab });
	}

	private void DrawEntry ( EntityActionData _action, Entry _entry, AnimationLabFeedback _feedback )
	{
		EditorGUILayout.Space(4f);
		EditorGUILayout.BeginVertical(EditorStyles.helpBox);
		EditorGUILayout.BeginHorizontal();
		string key = _action.name + "/" + _entry.label;
		bool isOpen = m_open.Contains(key);
		bool open = EditorGUILayout.Foldout(isOpen, _entry.label, true);
		if (open != isOpen)
		{
			if (open)
				m_open.Add(key);
			else
				m_open.Remove(key);
		}

		SfxId chosen = (SfxId)EditorGUILayout.EnumPopup(_entry.sound, GUILayout.Width(170f));
		GUI.enabled = chosen != SfxId.None;
		if (GUILayout.Button(new GUIContent("▶", "Écouter ce son avec ses réglages"), GUILayout.Width(28f)))
			_feedback.Audition(chosen, _action.FindSoundTweak(chosen));
		GUI.enabled = true;
		EditorGUILayout.EndHorizontal();

		if (chosen != _entry.sound)
			ChangeSound(_action, _entry, chosen);

		SfxData sound = _feedback.FindSound(chosen);
		if (open && sound != null)
		{
			DrawShared(sound);
			DrawTweak(_action, chosen, sound);
			if (GUILayout.Button("Enregistrer les réglages de ce son"))
			{
				AnimationLabAssets.SaveSounds(sound, _action);
				GUIUtility.ExitGUI();
			}
		}

		EditorGUILayout.EndVertical();
	}

	private static void ChangeSound ( EntityActionData _action, Entry _entry, SfxId _sound )
	{
		if (_entry.source == Source.Effect)
		{
			if (EditorUtility.DisplayDialog("Son d'effet partagé", "Le son de « " + _entry.effectPrefab.name + " » change pour toutes les actions qui utilisent cet effet. Continuer ?", "Changer", "Annuler"))
				AnimationLabAssets.SaveEffectSound(_entry.effectPrefab, _sound);
			GUIUtility.ExitGUI();
			return;
		}

		Undo.RecordObject(_action, "Son de l'action");
		switch (_entry.source)
		{
			case Source.Preparation: _action.onPreparationSFXID = _sound; break;
			case Source.Charge: _action.onChargeSFXID = _sound; break;
			case Source.Perform: _action.onPerformSingleAttackSFXID = _sound; break;
			case Source.Hit: _action.onSingleAttackHitSFXID = _sound; break;
			case Source.Cooldown: _action.onCooldownSFXID = _sound; break;
		}
		EditorUtility.SetDirty(_action);
	}

	private static void DrawShared ( SfxData _sound )
	{
		EditorGUILayout.LabelField("Réglage commun du son", EditorStyles.boldLabel);
		AudioClip clip = _sound.Clip;
		int takes = 1 + (_sound.Variants?.Length ?? 0);
		EditorGUILayout.LabelField(takes + (takes > 1 ? " prises" : " prise") + (clip != null ? ", " + clip.length.ToString("0.00") + " s pour la première" : ""), EditorStyles.miniLabel);
		if (clip != null)
			DrawWave(clip, _sound.ClipStart, _sound.ClipDuration);

		EditorGUI.BeginChangeCheck();
		float volume = EditorGUILayout.Slider("Volume", _sound.Volume, 0f, 1f);
		float pitch = EditorGUILayout.Slider("Hauteur", _sound.Pitch, .5f, 2f);
		float start = EditorGUILayout.Slider(new GUIContent("Début", "Secondes sautées au début du fichier."), _sound.ClipStart, 0f, clip != null ? clip.length : 5f);
		float duration = EditorGUILayout.Slider(new GUIContent("Durée", "Secondes jouées depuis le début ; 0 = jusqu'au bout."), _sound.ClipDuration, 0f, clip != null ? clip.length : 5f);
		float fadeOut = EditorGUILayout.Slider(new GUIContent("Fondu de fin", "Secondes de fondu avant la coupe."), _sound.FadeOut, 0f, 1f);
		float pitchJitter = EditorGUILayout.Slider(new GUIContent("Variation de hauteur", "Écart aléatoire à chaque lecture."), _sound.PitchJitter, 0f, .3f);
		float volumeJitter = EditorGUILayout.Slider(new GUIContent("Variation de volume", "Baisse aléatoire à chaque lecture."), _sound.VolumeJitter, 0f, .5f);
		int maxVoices = EditorGUILayout.IntSlider(new GUIContent("Voix max", "Nombre de lectures simultanées de ce son ; 0 = sans limite."), _sound.MaxVoices, 0, 8);
		float minInterval = EditorGUILayout.Slider(new GUIContent("Écart minimum", "Secondes minimum entre deux lectures."), _sound.MinInterval, 0f, .5f);
		int priority = EditorGUILayout.IntSlider(new GUIContent("Priorité", "Quand toutes les voix jouent, un son prioritaire prend la place d'un moins prioritaire."), _sound.Priority, 0, 10);
		bool ducks = EditorGUILayout.Toggle(new GUIContent("Baisse la musique", "La musique baisse un instant sous ce son."), _sound.Ducks);
		if (!EditorGUI.EndChangeCheck())
			return;

		_sound.Volume = volume;
		_sound.Pitch = pitch;
		_sound.ClipStart = start;
		_sound.ClipDuration = duration;
		_sound.FadeOut = fadeOut;
		_sound.PitchJitter = pitchJitter;
		_sound.VolumeJitter = volumeJitter;
		_sound.MaxVoices = maxVoices;
		_sound.MinInterval = minInterval;
		_sound.Priority = priority;
		_sound.Ducks = ducks;
	}

	private static void DrawTweak ( EntityActionData _action, SfxId _sound, SfxData _data )
	{
		EditorGUILayout.Space(2f);
		EditorGUILayout.LabelField("Pour cette action seulement", EditorStyles.boldLabel);
		ActionSoundTweak tweak = _action.FindSoundTweak(_sound);
		bool hasTweak = EditorGUILayout.Toggle(new GUIContent("Réglage propre", "Sinon l'action joue le son avec le réglage commun."), tweak != null);
		if (hasTweak != (tweak != null))
		{
			Undo.RecordObject(_action, "Réglage de son de l'action");
			_action.soundTweaks ??= new List<ActionSoundTweak>();
			if (hasTweak)
				_action.soundTweaks.Add(new ActionSoundTweak { sound = _sound });
			else
				_action.soundTweaks.Remove(tweak);
			EditorUtility.SetDirty(_action);
			return;
		}

		if (tweak == null)
			return;

		AudioClip clip = _data.Clip;
		EditorGUI.BeginChangeCheck();
		bool mute = EditorGUILayout.Toggle("Muet", tweak.mute);
		float delay = EditorGUILayout.Slider(new GUIContent("Décalage", "Secondes après le moment du son ; négatif = avant l'impact (mêlée)."), tweak.delay, -1f, 2f);
		bool overrideTrim = EditorGUILayout.Toggle(new GUIContent("Recadrer", "Début et durée propres à cette action."), tweak.overrideTrim);
		float start = tweak.clipStart;
		float duration = tweak.clipDuration;
		if (overrideTrim)
		{
			if (clip != null)
				DrawWave(clip, tweak.clipStart, tweak.clipDuration);
			start = EditorGUILayout.Slider("Début", tweak.clipStart, 0f, clip != null ? clip.length : 5f);
			duration = EditorGUILayout.Slider("Durée", tweak.clipDuration, 0f, clip != null ? clip.length : 5f);
		}

		float volume = EditorGUILayout.Slider("Volume ×", tweak.volume, 0f, 2f);
		float pitch = EditorGUILayout.Slider("Hauteur ×", tweak.pitch, .5f, 2f);
		if (!EditorGUI.EndChangeCheck())
			return;

		Undo.RecordObject(_action, "Réglage de son de l'action");
		tweak.mute = mute;
		tweak.delay = delay;
		tweak.overrideTrim = overrideTrim;
		tweak.clipStart = start;
		tweak.clipDuration = duration;
		tweak.volume = volume;
		tweak.pitch = pitch;
		EditorUtility.SetDirty(_action);
	}

	private static void DrawWave ( AudioClip _clip, float _start, float _duration )
	{
		Rect rect = GUILayoutUtility.GetRect(0f, c_waveHeight, GUILayout.ExpandWidth(true));
		EditorGUI.DrawRect(rect, AnimationLabGUI.Background);
		Texture2D wave = AssetPreview.GetAssetPreview(_clip);
		if (wave != null)
			GUI.DrawTexture(rect, wave, ScaleMode.StretchToFill);
		else if (AssetPreview.IsLoadingAssetPreview(_clip.GetInstanceID()))
			HandleUtility.Repaint();

		float length = Mathf.Max(.01f, _clip.length);
		float end = _duration > 0f ? Mathf.Min(length, _start + _duration) : length;
		AnimationLabGUI.Marker(rect.x + rect.width * _start / length, rect, AnimationLabGUI.EntryColor);
		AnimationLabGUI.Marker(rect.x + rect.width * end / length, rect, AnimationLabGUI.ExitColor);
	}
}
