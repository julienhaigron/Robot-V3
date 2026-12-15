using System;
using UnityEngine;
using Sirenix.OdinInspector;

[CreateAssetMenu(fileName = "PylonWallSettings", menuName = "ScriptableObject/PylonWallSettings")]
public class PylonWallSettings : ScriptableObject
{
	public static Action onChanged;

	public enum Style
	{
		Sketch,
		Organ,
		Mixed
	}

	public enum RiseOrder
	{
		FromPlayers,
		FromCenter,
		WallByWall,
		Random
	}

	public enum RiseMotion
	{
		Spring,
		Heavy,
		Piston
	}

	[Title("Shape")]
	public Style style = Style.Mixed;
	[Range(0f, 0.6f)] public float heightVariation = 0.35f;
	[Range(0f, 1f)] public float secondaryDensity = 0.7f;
	[Range(0f, 0.15f)] public float seam = 0.05f;
	public int seed = 93476;
	[Min(0.1f)] public float wallHeight = 2f;
	[Min(0.1f)] public float coverHeight = 1f;

	[Title("Ripple", "First wave: every tile bobs like a water drop ripple")]
	[Range(0.3f, 4f)] public float rippleSpread = 1.4f;
	[Range(0f, 0.2f)] public float rippleAmplitude = 0.12f;
	[Range(0.5f, 4f)] public float rippleFrequency = 1.8f;
	[Range(0.1f, 1f)] public float rippleDamping = 0.35f;

	[Title("Rise", "Second wave: walls rise and holes open")]
	[Range(0f, 3f)] public float riseDelay = 1f;
	public RiseOrder order = RiseOrder.FromCenter;
	public RiseMotion motion = RiseMotion.Spring;
	[Range(0.2f, 1.2f)] public float columnDuration = 0.55f;
	[Range(0.3f, 4f)] public float waveSpread = 1.6f;
	[Range(0.1f, 1.5f)] public float sinkDuration = 0.45f;
	public PoolData dustPool;

	[Title("Holes")]
	[Range(0.3f, 6f)] public float voidDepth = 1f;
	public Material voidMaterial;

	[Title("Floor and objectives", "One neutral floor for every tile; zones and control points drawn by the objective overlay")]
	public Material floorMaterial;
	public Material objectiveMaterial;
	public TMPro.TextMeshPro objectiveLabelPrefab;

	[Title("Shake", "Played only in the missions that tick shakeOnWallRise")]
	[Range(0f, 0.5f)] public float shakeAmplitude = 0.12f;
	[Range(1f, 40f)] public float shakeFrequency = 18f;

	[Title("Rendering")]
	public Material wallMaterial;
	public Material coverMaterial;
	[Tooltip("Walls a map marks as fixed (indestructible). Falls back to the wall material.")]
	public Material fixedWallMaterial;
	public Mesh shaftMesh;
	public Mesh capMesh;
	[Range(0.02f, 0.3f)] public float capHeight = 0.12f;

	private void OnValidate ()
	{
		onChanged?.Invoke();
	}

	[Button, DisableInEditorMode]
	private void ReplayRise ( bool _shake = false )
	{
		PylonWalls.Rise(_shake);
	}
}
