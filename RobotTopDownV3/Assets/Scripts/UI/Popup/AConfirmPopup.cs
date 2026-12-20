using TMPro;
using UnityEngine;

public abstract class AConfirmPopup : AUIPopup
{
	[Header("General")]
	[SerializeField] protected BaseButton m_cancelBtn;
	[SerializeField] protected BaseButton m_confirmBtn;
	[SerializeField] protected TextMeshProUGUI m_descriptionTMP;

	private void Awake ()
	{
		m_cancelBtn.onClick += OnClickCancel;
		m_confirmBtn.onClick += OnClickConfirm;
	}

	private void OnDestroy ()
	{
		m_cancelBtn.onClick -= OnClickCancel;
		m_confirmBtn.onClick -= OnClickConfirm;
	}

	protected abstract void OnClickConfirm ();

	protected virtual void OnClickCancel ()
	{
		Close();
	}
}
