using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Connects game events from dialogue files to actions in the scene.
/// A dialogue line =&gt; event:magazine calls the entry named "magazine" on the NPC that is speaking.
/// </summary>
/// <remarks>
/// Place this component on the NPC root or on any child of it.
/// The connected action is responsible for the conversation: it can suspend and resume it through
/// <see cref="NPCDialogueWindow.SuspendConversation"/> and <see cref="NPCDialogueWindow.ResumeConversation"/>,
/// or close it through <see cref="NPCDialogueWindow.CloseConversation"/>.
/// </remarks>
public class NPCDialogueEvents : MonoBehaviour
{
    /// <summary>One named event and the actions it runs.</summary>
    [Serializable]
    public class DialogueEvent
    {
        /// <summary>Name used in the dialogue file after event:, for example "magazine". Not case-sensitive.</summary>
        [Tooltip("Name used in the dialogue file after 'event:', for example 'magazine'. Not case-sensitive.")]
        public string eventName;

        /// <summary>Actions that run when the event is triggered.</summary>
        [Tooltip("Actions that run when the event is triggered.")]
        public UnityEvent onTriggered;
    }

    /// <summary>All events this NPC can react to.</summary>
    [Tooltip("Events this NPC can react to. Each name must match the dialogue file, e.g. '=> event:magazine'.")]
    [SerializeField] private List<DialogueEvent> events = new List<DialogueEvent>();

    /// <summary>Runs the actions of the event with the given name.</summary>
    /// <param name="eventName">The event name from the dialogue file.</param>
    /// <returns>True when a matching event was found.</returns>
    public bool Trigger(string eventName)
    {
        if (string.IsNullOrWhiteSpace(eventName))
            return false;

        foreach (DialogueEvent dialogueEvent in events)
        {
            if (dialogueEvent == null ||
                !string.Equals(dialogueEvent.eventName?.Trim(), eventName.Trim(), StringComparison.OrdinalIgnoreCase))
                continue;

            dialogueEvent.onTriggered?.Invoke();
            return true;
        }

        return false;
    }
}
