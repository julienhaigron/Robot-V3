using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class SquadUnitFullMicroDisplay : MonoBehaviour
{
	[SerializeField] private TextMeshProUGUI m_nameTMP;
	[SerializeField] private HealthBar m_healthBar;
	[SerializeField] private Image m_mainFactionIconImg;
	[SerializeField] private TextMeshProUGUI m_mainFactionPercentageTMP;
	[SerializeField] private EntityStatusDisplay[] m_statusDisplays;
	[SerializeField] private UnitStatBlock m_statBlock;
	[SerializeField] private SpecialAbilityGaugeView m_abilityView;

	private void Awake ()
	{
		PlayerController.onEntitySelected += OnEntitySelected;
		PlayerController.onEntityHovered += OnEntityHovered;
	}

	private void OnDestroy ()
	{
		PlayerController.onEntitySelected -= OnEntitySelected;
		PlayerController.onEntityHovered -= OnEntityHovered;
	}

	private void OnEntitySelected (int? _entityID)
	{
		RefreshVisual(_entityID);
	}

	private void OnEntityHovered ( int? _entityID )
	{
		PlayerController player = PlayerController.Instance;
		Entity selectedEntity = player == null ? null : player.SelectedEntity;
		RefreshVisual(_entityID.HasValue && (player == null || !player.IsTargeting) ? _entityID : selectedEntity == null ? null : selectedEntity.ID);
	}

	private void RefreshVisual ( int? _entityID )
	{
		if (_entityID == null || !_entityID.HasValue)
			return;

		Entity entity = GameManager.Instance.GetEntityFromID(_entityID.Value);
		m_nameTMP.text = entity.Data.name;
		m_healthBar.Init(entity.IsAlliedTo(GameManager.Instance.PlayerID), entity.Equipment.CurrentHealth, entity.Equipment.MaxHealth);
		m_healthBar.ShowValue(true);
		FrameEquipmentData.EntityFaction mainFaction = entity.Data.GetDominentFaction(out float percentage);
		m_mainFactionPercentageTMP.text = (percentage*100f).ToString() + "%" ;
		m_mainFactionIconImg.sprite = GameAssets.current.ui.corporationsIcons[mainFaction];

		bool areStatsVisible = entity.AreStatsVisibleToLocalPlayer;
		m_statBlock.Init(entity.Data, areStatsVisible);
		m_abilityView.Bind(entity, areStatsVisible);

		for (int i = 0; i < m_statusDisplays.Length; i++)
		{
			if (entity.Status.Count <= i)
				m_statusDisplays[i].Hide();
			else
			{
				m_statusDisplays[i].SetStatus(entity.Status[i]);
				m_statusDisplays[i].SetDuration(entity.GetRemainingStatusDuration(entity.Status[i]));
			}
		}
	}
}
