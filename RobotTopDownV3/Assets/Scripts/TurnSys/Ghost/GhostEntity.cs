using FIMSpace.FProceduralAnimation;
using UnityEngine;

public class GhostEntity : AGhost
{
	[SerializeField] private Material m_hologramMaterial;
	public static Material DefaultHologram => GameAssets.current.game.baseGhost != null ? GameAssets.current.game.baseGhost.m_hologramMaterial : null;

	public void Init ( Entity _linkedEntity )
	{
		GameObject source = _linkedEntity.Skin.GhostSource;
		if (source == null)
			return;

		GameObject skin = Instantiate(source, m_visual);

		if (skin.TryGetComponent(out LegsAnimator legsAnimator))
			legsAnimator.Initialize_BaseTransform(m_visual);

		if (m_hologramMaterial == null)
			return;

		foreach (Renderer renderer in skin.GetComponentsInChildren<Renderer>(true))
		{
			if (renderer is MeshRenderer || renderer is SkinnedMeshRenderer)
				EntitySkinPlugin.OverrideMaterials(renderer, m_hologramMaterial);
		}
	}
}
