using System;
using UnityEngine;

namespace Core.CassetteSelect
{
    public enum CassetteState
    {
        Browsing,
        CaseInspecting,
        CaseLidOpen,
        CassetteTaken,
        InfoOpen
    }

    public class CassetteSelectController : MonoBehaviour
    {
        public CassetteState CurrentState { get; private set; } = CassetteState.Browsing;
        public CassetteInspection CurrentInspectedCassette { get; private set; }
        public RecordData CurrentData { get; private set; }

        public bool IsInspectingAnyCassette => CurrentInspectedCassette != null;

        public event Action<CassetteState, CassetteState> StateChanged;

        private CassetteState _stateBeforeInfo = CassetteState.CaseInspecting;

        public void RegisterInspection(CassetteInspection cassette, RecordData data = null)
        {
            CurrentInspectedCassette = cassette;
            CurrentData = data;
            ChangeState(CassetteState.CaseInspecting);
        }

        public void UnregisterInspection(CassetteInspection cassette)
        {
            if (CurrentInspectedCassette != cassette) return;

            CurrentInspectedCassette = null;
            CurrentData = null;
            ChangeState(CassetteState.Browsing);
        }

        public void SetLidOpen(bool isOpen)
        {
            if (CurrentState == CassetteState.InfoOpen || CurrentState == CassetteState.CassetteTaken) return;
            ChangeState(isOpen ? CassetteState.CaseLidOpen : CassetteState.CaseInspecting);
        }

        public void SetCassetteTaken(bool isTaken)
        {
            if (CurrentState == CassetteState.InfoOpen) return;
            ChangeState(isTaken ? CassetteState.CassetteTaken : CassetteState.CaseLidOpen);
        }

        public void OpenInfo()
        {
            if (CurrentState == CassetteState.Browsing || CurrentState == CassetteState.InfoOpen) return;
            _stateBeforeInfo = CurrentState;
            ChangeState(CassetteState.InfoOpen);
        }

        public void CloseInfo()
        {
            if (CurrentState != CassetteState.InfoOpen) return;
            ChangeState(_stateBeforeInfo);
        }

        public void CloseSelection()
        {
            if (CurrentInspectedCassette != null)
            {
                CurrentInspectedCassette.StopInspectionFromUI();
            }
        }

        public void OpenInfoFromButton() => OpenInfo();
        public void CloseInfoFromButton() => CloseInfo();
        public void ContinueBrowsingFromButton() => CloseSelection();

        private void ChangeState(CassetteState nextState)
        {
            if (CurrentState == nextState) return;
            CassetteState previous = CurrentState;
            CurrentState = nextState;
            StateChanged?.Invoke(previous, nextState);
        }
    }
}