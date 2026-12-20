using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class SponsorSquadCard : MonoBehaviour
{
	[SerializeField] private BaseButton m_selectBtn;
	[SerializeField] private GameObject m_selectedMark;
	[SerializeField] private Image m_sponsorIcon;
	[SerializeField] private TextMeshProUGUI m_nameTMP;
	[SerializeField] private TextMeshProUGUI m_sponsorTMP;
	[SerializeField] private TextMeshProUGUI m_descriptionTMP;
	[SerializeField] private SponsorSquadUnitRow[] m_unitRows;
	[SerializeField] private TextMeshProUGUI m_energyTMP;

	public Action<GameConfig.SponsorSquad> onSelected;
	public GameConfig.SponsorSquad Squad { get; private set; }

	private void Awake ()
	{
		m_selectBtn.onClick += OnClick;
	}

	private void OnDestroy ()
	{
		m_selectBtn.onClick -= OnClick;
	}

	public void Init ( GameConfig.SponsorSquad _squad )
	{
		Squad = _squad;
		gameObject.SetActive(_squad != null);
		if (_squad == null)
			return;

		LocalizationManager localization = LocalizationManager.Instance;
		m_sponsorIcon.sprite = GameAssets.current.ui.corporationsIcons[_squad.sponsor];
		m_nameTMP.text = localization.Get(_squad.NameKey);
		m_sponsorTMP.text = string.Format(localization.Get(LocalizationKey.sponsor_squad_sponsor), EntityEquipmentData.GetLocalizedFactionName(_squad.sponsor), _squad.corpoCredits);
		m_descriptionTMP.text = localization.Get(_squad.DescriptionKey);
		for (int i = 0; i < m_unitRows.Length; i++)
			m_unitRows[i].Init(i < _squad.units.Length ? _squad.units[i] : null, localization.Get(_squad.GetUnitNameKey(i)));
		m_energyTMP.text = string.Format(localization.Get(LocalizationKey.sponsor_squad_energy), _squad.GetEnergyCost());
	}

	public void SetSelected ( bool _isSelected )
	{
		m_selectedMark.SetActive(_isSelected);
	}

	private void OnClick ()
	{
		onSelected?.Invoke(Squad);
	}
}
