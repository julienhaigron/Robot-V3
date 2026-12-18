using UnityEngine;

public class GhostItem : AGhost
{
	public void Init ( AItemData _itemData )
	{
		Instantiate(_itemData.itemPrefab, m_visual);
	}
}
