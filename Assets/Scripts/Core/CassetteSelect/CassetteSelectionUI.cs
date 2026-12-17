using Core.CassetteSelect;
using TMPro;
using UnityEngine;

namespace Core.CassetteSelect
{
    public class CassetteSelectionUI : MonoBehaviour
    {
        [SerializeField] private CassetteSelectController controller;
        [SerializeField] private RecordInfoUI recordInfoUI;

        [Header("Buttons")] [SerializeField] private GameObject infoButton;
        [SerializeField] private GameObject closeInfoButton;
        [SerializeField] private GameObject browseMoreButton;

        [Header("Guidance")] [SerializeField] private GameObject guidanceRoot;
        [SerializeField] private TMP_Text primaryHintText;
        [SerializeField] private TMP_Text secondaryHintText;

        [SerializeField] private string openLidHint = "Linksklick -> Deckel öffnen";
        [SerializeField] private string takeOutCassetteHint = "Linksklick auf Kassette -> Herausnehmen";
        [SerializeField] private string putBackHint = "ESC -> Kassette zurücklegen";
        [SerializeField] private string rotateHint = "Rechte Maustaste halten + Maus bewegen -> Drehen";

        private void OnEnable()
        {
            if (controller == null)
                controller = FindFirstObjectByType<CassetteSelectController>();

            ResolveRecordInfoUI();

            if (controller == null)
            {
                Debug.LogWarning("CassetteSelectionUI: CassetteSelectController reference is missing.", this);
                return;
            }

            controller.StateChanged += OnStateChanged;
            ApplyState(controller.CurrentState, controller.CurrentState);
        }

        private void OnDisable()
        {
            if (controller != null)
                controller.StateChanged -= OnStateChanged;
        }

        private void OnStateChanged(CassetteState previousState, CassetteState nextState)
        {
            ApplyState(previousState, nextState);
        }

        private void ApplyState(CassetteState previousState, CassetteState state)
        {
            bool isInspecting = state == CassetteState.CaseInspecting ||
                                state == CassetteState.CaseLidOpen ||
                                state == CassetteState.CassetteTaken;
            bool isInfoOpen = state == CassetteState.InfoOpen;

            ResolveRecordInfoUI();

            SetVisible(infoButton, isInspecting);
            SetVisible(closeInfoButton, isInfoOpen);
            SetVisible(browseMoreButton, isInspecting);
            UpdateGuidance(state);

            if (recordInfoUI == null)
            {
                if (isInfoOpen)
                    Debug.LogWarning("CassetteSelectionUI: RecordInfoUI reference is missing.", this);
                return;
            }

            if (isInfoOpen)
            {
                recordInfoUI.ShowData(controller.CurrentData);
            }
            else if (previousState == CassetteState.InfoOpen)
            {
                // Nur schließen, wenn wir selbst das Panel geöffnet hatten
                recordInfoUI.Hide();
            }
        }

        private void UpdateGuidance(CassetteState state)
        {
            bool shouldShow = state == CassetteState.CaseInspecting ||
                              state == CassetteState.CaseLidOpen ||
                              state == CassetteState.CassetteTaken;

            SetVisible(guidanceRoot, shouldShow);
            if (!shouldShow) return;

            if (primaryHintText != null)
            {
                primaryHintText.text = state switch
                {
                    CassetteState.CaseInspecting => openLidHint,
                    CassetteState.CaseLidOpen => takeOutCassetteHint,
                    CassetteState.CassetteTaken => putBackHint,
                    _ => string.Empty
                };
            }

            if (secondaryHintText != null)
                secondaryHintText.text = rotateHint;
        }

        private static void SetVisible(GameObject target, bool visible)
        {
            if (target != null && target.activeSelf != visible)
                target.SetActive(visible);
        }

        private void ResolveRecordInfoUI()
        {
            if (recordInfoUI == null)
                recordInfoUI = FindFirstObjectByType<RecordInfoUI>(FindObjectsInactive.Include);
        }
    }
}