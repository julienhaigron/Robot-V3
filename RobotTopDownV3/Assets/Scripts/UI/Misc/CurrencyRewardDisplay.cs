using UnityEngine;
using TMPro;
using UnityEngine.UI;

public class CurrencyRewardDisplay : ARewardDisplay
{
    [SerializeField] private TextMeshProUGUI m_valueTMP;
    [SerializeField] private Image m_icon;
	[SerializeField] private TextMeshProUGUI m_priceTMP;

	private CurrencyType m_currencyType;
	public CurrencyType CurrencyType => m_currencyType;
	private ulong m_value;
	public ulong Value => m_value;

	public static void InitAll ( CurrencyRewardDisplay[] _displays, MissionData.RewardSet _rewardSet, System.Action _onSelected, bool _isSelected )
	{
		CurrencyRewardDisplay corpoDisplay = _displays[^1];
		for (int i = 0; i < _displays.Length - 1; i++)
		{
			if (i >= _rewardSet.creditAmounts.Count)
			{
				_displays[i].Hide();
				continue;
			}

			_displays[i].Show();
			_displays[i].Init(CurrencyType.SoftCurrency, _rewardSet.creditAmounts[i], true, _onSelected);
			_displays[i].SetIsSelected(_isSelected);
		}

		if (_rewardSet.corpoCredits == 0)
		{
			corpoDisplay.Hide();
			return;
		}

		corpoDisplay.Show();
		corpoDisplay.Init(_rewardSet.corpoCurrency, _rewardSet.corpoCredits, true, _onSelected, true);
	}

	public void Init ( CurrencyType _type, ulong _value, bool _displaySuffix, System.Action _onSelected, bool _isLockedOnSelected = false )
	{
		if (!GameAssets.current.currencies.ContainsKey(_type))
			return;

		m_currencyType = _type;
		m_value = _value;
        m_valueTMP.text = _value.ToString() + (_displaySuffix ? GameAssets.current.currencies[_type].suffix : "");
        m_icon.sprite = GameAssets.current.currencies[_type].icon;
		m_priceTMP.text = (_type == CurrencyType.SoftCurrency ? MissionData.creditPointValue : 0).ToString();
		InitSelection(_onSelected, _isLockedOnSelected);
	}
}
