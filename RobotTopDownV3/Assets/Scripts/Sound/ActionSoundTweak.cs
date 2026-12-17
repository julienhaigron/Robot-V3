using System;
using UnityEngine;

[Serializable]
public class ActionSoundTweak
{
	public SfxId sound = SfxId.None;
	public bool mute;
	[Range(-1f, 2f)] public float delay;
	public bool overrideTrim;
	[Min(0f)] public float clipStart;
	[Min(0f)] public float clipDuration;
	[Range(0f, 2f)] public float volume = 1f;
	[Range(.5f, 2f)] public float pitch = 1f;

	public static float DelayOf ( ActionSoundTweak _tweak )
	{
		return _tweak == null ? 0f : Mathf.Max(0f, _tweak.delay);
	}
}
