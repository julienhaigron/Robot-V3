using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.UI;
using Sirenix.OdinInspector;

public class EntityUIPlugin : EntityPlugin
{
	[SerializeField] private Billboard m_billboard;
	[Title("InGame")]
	[SerializeField] private HealthBar m_healthBar;
	[SerializeField] private ActionPhaseIndicator m_actionPhaseIndicator;
	[SerializeField, FormerlySerializedAs("m_flyingNumberManagerDamage")] private FlyingTextManager m_flyingTextManagerDamage;
	[SerializeField] private Color m_allyAbilityTextColor = new(.18f, .9f, 1f, 1f);
	[SerializeField] private Color m_enemyAbilityTextColor = new(1f, .55f, .26f, 1f);
	[SerializeField] private Color m_damageTextColor = Color.white;
	[SerializeField] private Color m_absorbedTextColor = new(.35f, .85f, 1f);
	[SerializeField] private Color m_healTextColor = new(.45f, 1f, .45f);
	[SerializeField] private string m_missText = "Miss";
	[SerializeField] private Color m_missTextColor = Color.red;
	[SerializeField] private string m_dodgeText = "Esquive";
	[SerializeField] private Color m_dodgeTextColor = new(.3f, .8f, 1f);
	[SerializeField, FormerlySerializedAs("m_immortalText")] private string m_indestructibleText = "Indestructible";
	[SerializeField] private Color m_indestructibleTextColor = new(.65f, .2f, .95f);
	[SerializeField] private RectTransform m_statusDisplayParent;
	[SerializeField] private int m_statusPrefabSpawnAtInitCount;
	[SerializeField] private List<EntityStatusDisplay> m_statusDisplays;
	[SerializeField] private GameObject m_kingMarker;
	[SerializeField] private TargetMarker m_targetMarker;
	[SerializeField] private TMPro.TextMeshProUGUI m_aiTargetCountTMP;
	[Title("Detection")]
	[SerializeField] private Image m_detectionIcon;
	[SerializeField] private Sprite m_opticDetectionSprite;
	[SerializeField] private Sprite m_thermicDetectionSprite;
	[SerializeField] private Sprite m_radarDetectionSprite;
	[SerializeField] private GameObject[] m_detailRoots;

	private bool m_isSelected;
	private bool m_isHovered;

	private void Awake ()
	{
		m_linkedEntity.Equipment.onHealthChangeDamage += OnTakeDamage;
		m_linkedEntity.Equipment.onHeal += OnHeal;
		m_linkedEntity.onStatusAdded += OnStatusAdded;
		m_linkedEntity.onStatusRemoved += OnStatusRemoved;
		PlayerController.onEntitySelected += OnEntitySelected;
		PlayerController.onEntityHovered += OnEntityHovered;
	}

	private void OnDestroy ()
	{
		m_linkedEntity.Equipment.onHealthChangeDamage -= OnTakeDamage;
		m_linkedEntity.Equipment.onHeal -= OnHeal;
		m_linkedEntity.onStatusAdded -= OnStatusAdded;
		m_linkedEntity.onStatusRemoved -= OnStatusRemoved;
		PlayerController.onEntitySelected -= OnEntitySelected;
		PlayerController.onEntityHovered -= OnEntityHovered;
	}

	public override void Init ( EntitySavedData _entityData )
	{
		base.Init(_entityData);

		m_isSelected = false;
		m_isHovered = false;
		m_healthBar.gameObject.SetActive(true);
		m_healthBar.Init(m_linkedEntity.IsAlliedTo(GameManager.Instance.PlayerID), m_linkedEntity.Equipment.CurrentHealth, m_linkedEntity.Equipment.MaxHealth);
		m_actionPhaseIndicator.Init(m_linkedEntity);
		SetKingMarker(false);
		m_targetMarker.Set(TargetMarker.State.None, true);
		SetAITargetCount(0);

		foreach (EntityStatusDisplay display in m_statusDisplays)
			display.Hide();

		for(int i = 0; i < m_statusPrefabSpawnAtInitCount; i++)
			AddStatusDisplay();

		m_billboard.SetRot();
	}

	public void InitHangarMode ( EntitySavedData _entityData )
	{
		m_healthBar.gameObject.SetActive(false);
		m_actionPhaseIndicator.HideImmediate();

		m_billboard.SetRot();
	}

	public void HideUI ()
	{
		gameObject.SetActive(false);
	}

	public void ShowDetection ( bool _isDetected, NeuronalMembraneEquipmentData.VisionTypes _vision )
	{
		gameObject.SetActive(_isDetected);
		if (!_isDetected)
			return;

		bool showsDetails = _vision != NeuronalMembraneEquipmentData.VisionTypes.Radar;
		foreach (GameObject root in m_detailRoots)
			root.SetActive(showsDetails);

		m_detectionIcon.gameObject.SetActive(true);
		m_detectionIcon.color = GameConfig.current.ui.GetVisionColor(_vision);
		m_detectionIcon.sprite = _vision switch
		{
			NeuronalMembraneEquipmentData.VisionTypes.Thermic => m_thermicDetectionSprite,
			NeuronalMembraneEquipmentData.VisionTypes.Radar => m_radarDetectionSprite,
			_ => m_opticDetectionSprite
		};
	}

	public void SetKingMarker ( bool _isKing )
	{
		if (m_kingMarker != null)
			m_kingMarker.SetActive(_isKing);
	}

	public void SetTargetMarker ( TargetMarker.State _state )
	{
		m_targetMarker.Set(_state);
	}

	public void SetAITargetCount ( int _count )
	{
		if (m_aiTargetCountTMP == null)
			return;

		bool isShown = _count > 1;
		m_aiTargetCountTMP.gameObject.SetActive(isShown);
		if (isShown)
			m_aiTargetCountTMP.text = "x" + _count;
	}

	public void ShowText ( string _text, Color? _colorOverride = null )
	{
		m_flyingTextManagerDamage.ShowText(_text, _colorOverride);
	}

	public void ShowAbilityText ( string _abilityName, bool _isAlly )
	{
		ShowText(_abilityName.ToUpperInvariant(), _isAlly ? m_allyAbilityTextColor : m_enemyAbilityTextColor);
	}

	public void ShowMissText ()
	{
		ShowText(m_missText, m_missTextColor);
	}

	public void ShowDodgeText ()
	{
		ShowText(m_dodgeText, m_dodgeTextColor);
	}

	private void OnTakeDamage( EntityEquipmentPlugin.TakeDamageCallback _damageInfo )
	{
		if (m_linkedEntity.Data.FrameData != null && m_linkedEntity.Data.FrameData.isImmortal)
			ShowText(m_indestructibleText, m_indestructibleTextColor);
		else
		{
			if (_damageInfo.absorbedDamage > 0)
				ShowAbsorbedDamage(_damageInfo.absorbedDamage, _damageInfo.absorbingShield);

			if (_damageInfo.ablatedDamage > 0 && GameAssets.current.ui.componentIcons.TryGetValue(EntityEquipmentData.EquipmentType.Armor, out Sprite armorIcon))
				m_flyingTextManagerDamage.ShowNumber(_damageInfo.ablatedDamage, armorIcon, false, false, 1f, m_absorbedTextColor);

			if (_damageInfo.damage > 0 || (_damageInfo.absorbedDamage == 0 && _damageInfo.ablatedDamage == 0))
				m_flyingTextManagerDamage.ShowNumber(_damageInfo.damage, GameAssets.current.ui.damageIcon, false, false, 1f, m_damageTextColor);
		}

		RefreshHealth();

		if (m_linkedEntity.Equipment.CurrentHealth <= 0)
			HideUI();
	}

	private void OnHeal ( int _amount )
	{
		Sprite icon = GameAssets.current.ui.componentIcons.TryGetValue(EntityEquipmentData.EquipmentType.Frame, out Sprite frameIcon) ? frameIcon : GameAssets.current.ui.damageIcon;
		m_flyingTextManagerDamage.ShowNumber(_amount, icon, false, false, 1f, m_healTextColor);
		RefreshHealth();
	}

	public void RefreshHealth ()
	{
		m_healthBar.SetHealth(m_linkedEntity.Equipment.CurrentHealth, m_linkedEntity.Equipment.MaxHealth);
	}

	private void ShowAbsorbedDamage ( int _amount, Shield _shield )
	{
		if (_shield != null && _shield.Data != null && _shield.Data.icon != null)
			m_flyingTextManagerDamage.ShowNumber(_amount, _shield.Data.icon, false, false, 1f, m_absorbedTextColor);
	}

	private void OnEntitySelected ( int? _entityID )
	{
		m_isSelected = _entityID == m_linkedEntity.ID;
		RefreshHealthValue();
	}

	private void OnEntityHovered ( int? _entityID )
	{
		m_isHovered = _entityID == m_linkedEntity.ID;
		RefreshHealthValue();
	}

	private void RefreshHealthValue ()
	{
		m_healthBar.ShowValue(m_isSelected || m_isHovered);
	}

	#region Status

	public void RefreshStatusDurations ()
	{
		foreach (EntityStatusDisplay display in m_statusDisplays)
		{
			if (display.IsActive)
				display.SetDuration(m_linkedEntity.GetRemainingStatusDuration(display.StatusID));
		}
	}

	private void OnStatusAdded ( EntityStatusEnumID _statusID )
	{
		EntityStatusDisplay newStatusDisplay = GetUnactiveStatusDisplay();
		newStatusDisplay.SetStatus(_statusID);
		newStatusDisplay.SetDuration(m_linkedEntity.GetRemainingStatusDuration(_statusID));
	}

	private void OnStatusRemoved ( EntityStatusEnumID _statusID )
	{
		foreach(EntityStatusDisplay display in m_statusDisplays)
		{
			if (display.IsActive && display.StatusID == _statusID)
			{
				display.Hide();
				return;
			}
		}

		Debug.LogError("ERROR : no status display with ID " + _statusID + " found");
	}

	private EntityStatusDisplay AddStatusDisplay ()
	{
		EntityStatusDisplay statusDisplay = Instantiate(GameAssets.current.ui.statusDisplayPrefab, m_statusDisplayParent);
		m_statusDisplays.Add(statusDisplay);
		statusDisplay.Hide();

		return statusDisplay;
	}

	private EntityStatusDisplay GetUnactiveStatusDisplay ()
	{
		foreach(EntityStatusDisplay display in m_statusDisplays)
		{
			if (!display.IsActive)
				return display;
		}

		return AddStatusDisplay();
	}

	#endregion

}
