using System.Collections.Generic;
using UnityEngine;
using System;
using DG.Tweening;

public class SoundManager : Singleton<SoundManager>
{
	private sealed class Voice
	{
		public AudioSource source;
		public SfxId id;
		public SfxData data;
		public SoundChannel channel;
		public float pitch;
		public float volume;
		public float startTime;
		public bool isPositional;
		public Vector3 position;
		public Transform follow;
		public bool hasFollow;
		public int handle;
		public float fade;
		public float fadeSpeed;
		public float windowStart;
		public float windowEnd;
		public float windowFade;

		public bool IsFree => !source.isPlaying;
		public bool IsStealable => !source.loop;
	}

	[SerializeField]
	private SfxDatabase database;
	[SerializeField]
	private UISoundConfig uiSounds;
	[SerializeField]
	private int poolSize = 32;
	[SerializeField]
	private float musicFadeDuration = 1f;

	[Header("Placement")]
	[SerializeField, Range(0f, 1f)]
	private float panWidth = .75f;
	[SerializeField, Range(0f, 1f)]
	private float offscreenVolume = .5f;

	[Header("Loops")]
	[SerializeField]
	private float loopFadeOut = .25f;

	[Header("Music ducking")]
	[SerializeField, Range(0f, 1f)]
	private float duckVolume = .55f;
	[SerializeField]
	private float duckAttack = .06f;
	[SerializeField]
	private float duckRelease = .9f;

	private readonly List<Voice> voices = new();
	private readonly Dictionary<SfxId, SfxData> lookup = new();
	private readonly Dictionary<SfxId, float> lastPlayTimes = new();
	private readonly Dictionary<int, Voice> owned = new();
	private readonly List<Pending> pendings = new();
	private int nextHandle = 1;

	private struct Pending
	{
		public SfxId id;
		public Vector3 position;
		public Transform follow;
		public ActionSoundTweak tweak;
		public float due;
		public int handle;
		public bool loop;
	}

	private AudioSource musicSource;
	private SfxId currentMusicId = SfxId.None;
	private float currentMusicClipVolume = 1f;
	private float musicFade = 1f;
	private float musicDuck = 1f;
	private Tween musicTween;
	private Tween duckTween;

	public static Action<SoundChannel> onChannelVolumeChanged;
	public static Action onMasterVolumeChanged;

	public UISoundConfig UISounds => uiSounds;

	public float MasterVolume => GameDatas.current.app.masterVolume;

	public override void Awake ()
	{
		base.Awake();
		BuildLookup();
		CreatePool();
		CreateMusicSource();
	}

	private void Start ()
	{
		ApplyMasterVolume();
		GameDatas.onAfterLoad += ApplyMasterVolume;
	}

	private void OnDestroy ()
	{
		GameDatas.onAfterLoad -= ApplyMasterVolume;
		musicTween?.Kill();
		duckTween?.Kill();
	}

	private void Update ()
	{
		StartDuePendings();

		float deltaTime = Time.unscaledDeltaTime;

		foreach (Voice voice in voices)
		{
			if (voice.IsFree)
				continue;

			if (voice.handle != 0 && voice.hasFollow && voice.follow == null)
				Stop(voice.handle);

			if (voice.fadeSpeed > 0f)
			{
				voice.fade -= voice.fadeSpeed * deltaTime;
				if (voice.fade <= 0f)
				{
					voice.source.Stop();
					continue;
				}
			}

			if (!FollowWindow(voice))
				continue;

			if (voice.follow != null)
				voice.position = voice.follow.position;

			Refresh(voice);
		}
	}

	#region Init

	private void BuildLookup ()
	{
		lookup.Clear();

		foreach (var sound in database.Sounds)
		{
			if (Enum.TryParse(sound.Id, out SfxId id))
			{
				if (lookup.ContainsKey(id))
				{
					Debug.LogWarning($"Duplicate SFX Id : {sound.Id}");
					continue;
				}

				lookup.Add(id, sound);
			}
		}
	}

	private void CreatePool ()
	{
		for (int i = 0; i < poolSize; i++)
		{
			GameObject go = new($"AudioSource_{i}");

			go.transform.SetParent(transform);

			AudioSource source = go.AddComponent<AudioSource>();
			source.playOnAwake = false;

			voices.Add(new Voice { source = source });
		}
	}

	private void CreateMusicSource ()
	{
		GameObject go = new("MusicSource");

		go.transform.SetParent(transform);

		musicSource = go.AddComponent<AudioSource>();
		musicSource.playOnAwake = false;
		musicSource.loop = true;
		musicSource.spatialBlend = 0f;
	}

	#endregion

	#region Volumes

	public float GetChannelVolume ( SoundChannel _channel )
	{
		GameDatas.App app = GameDatas.current.app;

		switch (_channel)
		{
			case SoundChannel.Music: return app.musicVolume;
			case SoundChannel.UI: return app.uiVolume;
			default: return app.sfxVolume;
		}
	}

	public void SetChannelVolume ( SoundChannel _channel, float _volume, bool _save = true )
	{
		GameDatas.App app = GameDatas.current.app;
		_volume = Mathf.Clamp01(_volume);

		switch (_channel)
		{
			case SoundChannel.Music: app.musicVolume = _volume; break;
			case SoundChannel.UI: app.uiVolume = _volume; break;
			default: app.sfxVolume = _volume; break;
		}

		if (_channel == SoundChannel.Music)
			RefreshMusicVolume();

		onChannelVolumeChanged?.Invoke(_channel);

		if (_save)
			SaveVolumes();
	}

	public void SetMasterVolume ( float _volume, bool _save = true )
	{
		GameDatas.current.app.masterVolume = Mathf.Clamp01(_volume);
		ApplyMasterVolume();

		onMasterVolumeChanged?.Invoke();

		if (_save)
			SaveVolumes();
	}

	public void SaveVolumes ()
	{
		if (ApplicationManager.Instance != null)
			ApplicationManager.Instance.SaveApplication();
	}

	private void ApplyMasterVolume ()
	{
		AudioListener.volume = Mathf.Clamp01(GameDatas.current.app.masterVolume);
	}

	#endregion

	#region Sfx

	public void Play ( SfxId _id )
	{
		StartVoice(_id, null, null, null, false);
	}

	public void Play ( SfxId _id, SoundChannel _channel )
	{
		StartVoice(_id, _channel, null, null, false);
	}

	public void PlayUI ( SfxId _id )
	{
		StartVoice(_id, SoundChannel.UI, null, null, false);
	}

	public void PlayAt ( SfxId _id, Vector3 _position )
	{
		PlayAt(_id, _position, null);
	}

	public void PlayAt ( SfxId _id, Vector3 _position, ActionSoundTweak _tweak )
	{
		PlayAfter(_id, _position, 0f, _tweak);
	}

	public void PlayAfter ( SfxId _id, Vector3 _position, float _delay, ActionSoundTweak _tweak )
	{
		if (_id == SfxId.None || _tweak != null && _tweak.mute)
			return;

		float delay = Mathf.Max(0f, _delay + (_tweak != null ? _tweak.delay : 0f));
		if (delay > 0f)
		{
			pendings.Add(new Pending { id = _id, position = _position, tweak = _tweak, due = Time.time + delay });
			return;
		}

		StartVoice(_id, null, _position, null, false, _tweak, 0);
	}

	public int PlayOwned ( SfxId _id, Vector3 _position, float _delay, ActionSoundTweak _tweak )
	{
		if (_id == SfxId.None || _tweak != null && _tweak.mute)
			return 0;

		int handle = nextHandle++;
		float delay = Mathf.Max(0f, _delay + (_tweak != null ? _tweak.delay : 0f));
		if (delay > 0f)
		{
			pendings.Add(new Pending { id = _id, position = _position, tweak = _tweak, due = Time.time + delay, handle = handle });
			return handle;
		}

		Voice voice = StartVoice(_id, null, _position, null, false, _tweak, handle);
		return voice == null ? 0 : handle;
	}

	public int StartLoop ( SfxId _id, Transform _follow, ActionSoundTweak _tweak = null )
	{
		if (_follow == null || _id == SfxId.None || _tweak != null && _tweak.mute)
			return 0;

		int handle = nextHandle++;
		float delay = ActionSoundTweak.DelayOf(_tweak);
		if (delay > 0f)
		{
			pendings.Add(new Pending { id = _id, follow = _follow, tweak = _tweak, due = Time.time + delay, handle = handle, loop = true });
			return handle;
		}

		Voice voice = StartVoice(_id, null, _follow.position, _follow, true, _tweak, handle);
		return voice == null ? 0 : handle;
	}

	public int StartLoop ( SfxId _id )
	{
		Voice voice = StartVoice(_id, null, null, null, true, null, nextHandle++);
		return voice == null ? 0 : voice.handle;
	}

	public void Stop ( int _handle )
	{
		if (_handle == 0)
			return;

		pendings.RemoveAll(pending => pending.handle == _handle);
		if (!owned.Remove(_handle, out Voice voice) || voice.IsFree)
			return;

		voice.handle = 0;
		voice.source.loop = false;
		voice.follow = null;
		voice.hasFollow = false;
		voice.fadeSpeed = loopFadeOut > 0f ? 1f / loopFadeOut : float.MaxValue;
	}

	public float LengthOf ( SfxId _id, ActionSoundTweak _tweak )
	{
		return _id != SfxId.None && lookup.TryGetValue(_id, out SfxData sound) ? sound.LengthOf(_tweak) : 0f;
	}

	public static void PlayAtSafe ( SfxId _id, Vector3 _position, ActionSoundTweak _tweak = null )
	{
		if (_id == SfxId.None || Instance == null)
			return;

		Instance.PlayAt(_id, _position, _tweak);
	}

	public static void PlayUISafe ( SfxId _id )
	{
		if (_id == SfxId.None || Instance == null)
			return;

		Instance.PlayUI(_id);
	}

	public static void PlayUISafe ( SfxId _override, Func<UISoundConfig, SfxId> _default, bool _useDefault = true )
	{
		if (_override != SfxId.None)
		{
			PlayUISafe(_override);
			return;
		}

		if (!_useDefault || Instance == null || Instance.uiSounds == null)
			return;

		PlayUISafe(_default(Instance.uiSounds));
	}

	private void StartDuePendings ()
	{
		for (int i = pendings.Count - 1; i >= 0; i--)
		{
			Pending pending = pendings[i];
			if (Time.time < pending.due)
				continue;

			pendings.RemoveAt(i);
			if (!pending.loop)
				StartVoice(pending.id, null, pending.position, null, false, pending.tweak, pending.handle);
			else if (pending.follow != null)
				StartVoice(pending.id, null, pending.follow.position, pending.follow, true, pending.tweak, pending.handle);
		}
	}

	private Voice StartVoice ( SfxId _id, SoundChannel? _channelOverride, Vector3? _position, Transform _follow, bool _loop, ActionSoundTweak _tweak = null, int _handle = 0 )
	{
		if (_id == SfxId.None)
			return null;

		if (!lookup.TryGetValue(_id, out SfxData sound))
		{
			Debug.LogWarning($"Missing SFX : {_id}");
			return null;
		}

		SoundChannel channel = _channelOverride ?? sound.Channel;

		if (channel == SoundChannel.Music)
		{
			PlayMusic(_id);
			return null;
		}

		AudioClip clip = sound.PickClip();
		if (clip == null)
			return null;

		float now = Time.unscaledTime;
		if (sound.MinInterval > 0f && lastPlayTimes.TryGetValue(_id, out float lastTime) && now - lastTime < sound.MinInterval)
			return null;

		Voice voice = TakeVoice(_id, sound);
		if (voice == null)
			return null;

		if (voice.handle != 0)
			owned.Remove(voice.handle);

		lastPlayTimes[_id] = now;

		voice.id = _id;
		voice.data = sound;
		voice.channel = channel;
		voice.pitch = sound.PickPitch() * (_tweak != null ? _tweak.pitch : 1f);
		voice.volume = sound.PickVolume() * (_tweak != null ? _tweak.volume : 1f);
		voice.startTime = now;
		voice.isPositional = _position.HasValue;
		voice.position = _position ?? Vector3.zero;
		voice.follow = _follow;
		voice.hasFollow = _follow != null;
		voice.fade = 1f;
		voice.fadeSpeed = 0f;
		voice.handle = _handle != 0 ? _handle : _loop ? nextHandle++ : 0;

		if (voice.handle != 0)
			owned[voice.handle] = voice;

		sound.GetWindow(clip, _tweak, out voice.windowStart, out voice.windowEnd);
		voice.windowFade = Mathf.Min(sound.FadeOut, (voice.windowEnd - voice.windowStart) * .5f);
		voice.source.clip = clip;
		voice.source.loop = _loop;
		Refresh(voice);
		voice.source.Play();
		voice.source.time = voice.windowStart;

		if (sound.Ducks)
			DuckMusic();

		return voice;
	}

	private Voice TakeVoice ( SfxId _id, SfxData _sound )
	{
		Voice free = null;
		Voice oldestSame = null;
		Voice weakest = null;
		int sameCount = 0;

		foreach (Voice voice in voices)
		{
			if (voice.IsFree)
			{
				free ??= voice;
				continue;
			}

			if (voice.id == _id)
			{
				sameCount++;
				if (voice.IsStealable && (oldestSame == null || voice.startTime < oldestSame.startTime))
					oldestSame = voice;
			}

			if (voice.IsStealable && voice.data.Priority <= _sound.Priority && IsWeaker(voice, weakest))
				weakest = voice;
		}

		if (_sound.MaxVoices > 0 && sameCount >= _sound.MaxVoices)
			return oldestSame;

		return free ?? weakest;
	}

	private static bool FollowWindow ( Voice _voice )
	{
		AudioSource source = _voice.source;
		if (source.clip == null || _voice.windowEnd >= source.clip.length - .005f && _voice.windowFade <= 0f)
			return true;

		float position = source.time;
		if (position >= _voice.windowEnd - .005f)
		{
			if (source.loop)
			{
				source.time = _voice.windowStart;
				return true;
			}

			source.Stop();
			return false;
		}

		return true;
	}

	private float WindowFadeOf ( Voice _voice )
	{
		if (_voice.windowFade <= 0f || _voice.source.loop || _voice.source.clip == null)
			return 1f;

		return Mathf.Clamp01((_voice.windowEnd - _voice.source.time) / _voice.windowFade);
	}

	private static bool IsWeaker ( Voice _voice, Voice _than )
	{
		if (_than == null)
			return true;

		if (_voice.data.Priority != _than.data.Priority)
			return _voice.data.Priority < _than.data.Priority;

		return _voice.startTime < _than.startTime;
	}

	private void Refresh ( Voice _voice )
	{
		float volume = _voice.volume * GetChannelVolume(_voice.channel) * _voice.fade * WindowFadeOf(_voice);
		float pan = 0f;

		if (_voice.isPositional && TryGetScreenPlacement(_voice.position, out pan, out float attenuation))
			volume *= attenuation;

		AudioSource source = _voice.source;
		source.volume = volume;
		source.panStereo = pan;
		source.pitch = _voice.channel == SoundChannel.UI ? _voice.pitch : _voice.pitch * Time.timeScale;
	}

	private bool TryGetScreenPlacement ( Vector3 _position, out float _pan, out float _attenuation )
	{
		_pan = 0f;
		_attenuation = 1f;

		Camera camera = CameraManager.Instance != null ? CameraManager.Instance.Camera : null;
		if (camera == null)
			return false;

		Vector3 viewport = camera.WorldToViewportPoint(_position);
		if (viewport.z <= 0f)
		{
			_attenuation = offscreenVolume;
			return true;
		}

		Vector2 offset = new Vector2(viewport.x - .5f, viewport.y - .5f) * 2f;
		_pan = Mathf.Clamp(offset.x, -1f, 1f) * panWidth;
		_attenuation = Mathf.Lerp(1f, offscreenVolume, Mathf.InverseLerp(.8f, 1.6f, offset.magnitude));
		return true;
	}

	#endregion

	#region Music

	public void PlayMusic ( SfxId _id, bool _fade = true )
	{
		if (_id == SfxId.None)
		{
			StopMusic(_fade);
			return;
		}

		if (_id == currentMusicId && musicSource.isPlaying)
			return;

		if (!lookup.TryGetValue(_id, out SfxData sound) || sound.Clip == null)
		{
			Debug.LogWarning($"Missing music : {_id}");
			return;
		}

		currentMusicId = _id;
		musicTween?.Kill();

		float duration = _fade ? musicFadeDuration : 0f;

		if (duration <= 0f)
		{
			StartMusicClip(sound, 1f);
			return;
		}

		if (!musicSource.isPlaying)
		{
			StartMusicClip(sound, 0f);
			musicTween = FadeMusic(1f, duration);
			return;
		}

		musicTween = FadeMusic(0f, duration * .5f).OnComplete(() =>
		{
			StartMusicClip(sound, 0f);
			musicTween = FadeMusic(1f, duration * .5f);
		});
	}

	public void StopMusic ( bool _fade = true )
	{
		currentMusicId = SfxId.None;
		musicTween?.Kill();

		if (!_fade || musicFadeDuration <= 0f || !musicSource.isPlaying)
		{
			ClearMusicClip();
			return;
		}

		musicTween = FadeMusic(0f, musicFadeDuration).OnComplete(ClearMusicClip);
	}

	private void StartMusicClip ( SfxData _sound, float _fade )
	{
		currentMusicClipVolume = _sound.Volume;
		musicFade = _fade;

		musicSource.clip = _sound.Clip;
		musicSource.pitch = _sound.Pitch;
		RefreshMusicVolume();
		musicSource.Play();
	}

	private void ClearMusicClip ()
	{
		musicSource.Stop();
		musicSource.clip = null;
	}

	private Tween FadeMusic ( float _target, float _duration )
	{
		return DOTween.To(() => musicFade, _value =>
		{
			musicFade = _value;
			RefreshMusicVolume();
		}, _target, _duration).SetUpdate(true);
	}

	private void DuckMusic ()
	{
		duckTween?.Kill();
		duckTween = DOTween.Sequence()
			.Append(DOTween.To(() => musicDuck, SetMusicDuck, duckVolume, duckAttack))
			.Append(DOTween.To(() => musicDuck, SetMusicDuck, 1f, duckRelease))
			.SetUpdate(true);
	}

	private void SetMusicDuck ( float _value )
	{
		musicDuck = _value;
		RefreshMusicVolume();
	}

	private void RefreshMusicVolume ()
	{
		musicSource.volume = currentMusicClipVolume * GetChannelVolume(SoundChannel.Music) * musicFade * musicDuck;
	}

	#endregion
}
