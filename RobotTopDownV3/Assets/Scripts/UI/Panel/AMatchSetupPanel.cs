using TMPro;

public abstract class AMatchSetupPanel : AUIPanel
{
	protected static void RefreshStartButton ( BaseButton _button, TMP_Text _label )
	{
		string refusal = GameDatas.current.currentPlayerSave.GetSquadRefusal();
		_button.SetInteractability(refusal == null);
		if (refusal != null)
			_label.text = LogConsole.Paint(refusal, GestureFeedback.RefusalColor);
	}
}
