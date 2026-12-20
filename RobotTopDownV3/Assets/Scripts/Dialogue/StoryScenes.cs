public static class StoryScenes
{
	public static void PlayPending ()
	{
		GameDatas.PlayerSave save = GameDatas.current.currentPlayerSave;
		if (save == null || DialogueManager.Instance.IsPlaying || save.IsTutorialPhase)
			return;

		if (save.pendingStoryScenes.Count > 0)
		{
			string sceneName = save.pendingStoryScenes[0];
			save.pendingStoryScenes.RemoveAt(0);
			DialogueManager.Instance.PlayDialogue(GameConfig.current.game.FindStoryScene(sceneName), PlayPending);
		}
		else if (save.IsSponsorSquadDue)
			UIManager.Instance.OpenPopup<SponsorSquadPopup>()?.Init(PlayPending);
		else if (save.pendingEnding)
			UIManager.Instance.OpenPopup<EndingPopup>().ShowCrusher();
	}
}
