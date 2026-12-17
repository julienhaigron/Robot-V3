using UnityEngine;
using System;

[Serializable]
public class SfxData
{
    public string Id;
    public SfxCategory Category;
    public SoundChannel Channel = SoundChannel.Sfx;
    public AudioClip Clip;
    public AudioClip[] Variants;

    [Range(0f, 1f)]
    public float Volume = 1f;

    [Range(0.5f, 2f)]
    public float Pitch = 1f;

    [Min(0f)]
    public float ClipStart;

    [Min(0f)]
    public float ClipDuration;

    [Min(0f)]
    public float FadeOut;

    [Range(0f, 0.3f)]
    public float PitchJitter;

    [Range(0f, 0.5f)]
    public float VolumeJitter;

    [Min(0)]
    public int MaxVoices;

    [Min(0f)]
    public float MinInterval;

    public int Priority;

    public bool Ducks;

    public AudioClip PickClip ()
    {
        int variantCount = Variants == null ? 0 : Variants.Length;
        if (variantCount == 0)
            return Clip;

        int index = UnityEngine.Random.Range(Clip == null ? 0 : -1, variantCount);
        return index < 0 ? Clip : Variants[index];
    }

    public float PickPitch ()
    {
        return Pitch * (1f + UnityEngine.Random.Range(-PitchJitter, PitchJitter));
    }

    public float PickVolume ()
    {
        return Volume * (1f - UnityEngine.Random.Range(0f, VolumeJitter));
    }

    public float LengthOf ( ActionSoundTweak _tweak )
    {
        if (Clip == null)
            return 0f;

        GetWindow(Clip, _tweak, out float start, out float end);
        return (end - start) / Mathf.Max(.05f, Pitch * (_tweak != null ? _tweak.pitch : 1f));
    }

    public void GetWindow ( AudioClip _clip, ActionSoundTweak _tweak, out float _start, out float _end )
    {
        bool isOwn = _tweak == null || !_tweak.overrideTrim;
        float start = isOwn ? ClipStart : _tweak.clipStart;
        float duration = isOwn ? ClipDuration : _tweak.clipDuration;
        _start = Mathf.Clamp(start, 0f, Mathf.Max(0f, _clip.length - .01f));
        _end = duration > 0f ? Mathf.Min(_clip.length, _start + duration) : _clip.length;
    }
}

public enum SfxCategory
{
    UI,
    Combat,
    Character,
    Environment,
    Ambience,
    Misc
}
