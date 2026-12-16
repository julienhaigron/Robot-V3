using UnityEngine;
using System;

public class DialogueTask : Task
{
    private readonly DialogueData dialogue;

    public DialogueTask ( string _description, Func<TaskManager.TaskContext, bool> _startPredicate, DialogueData _dialogue )
        : base(_description, _startPredicate)
    {
        this.dialogue = _dialogue;
    }

    protected override void OnStart ( TaskManager.TaskContext _context )
    {
        if (_context.UI.currentPanel is InGamePanel inGamePanel)
        {
            inGamePanel.TutoConsole.PlayDialogue(dialogue);
            Complete();
            return;
        }

        _context.Dialogue.PlayDialogue(dialogue, Complete);
    }

    protected override void OnStop ()
    {
        DialogueManager.Instance.StopDialogue(dialogue);
    }
}
