using Core.camera;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Core.CassetteSelect
{
    public class CassetteInspection : MonoBehaviour
    {
        [Header("Team-System Integration")] [SerializeField]
        private SpotManager spotManager;

        [SerializeField] private CameraSpot owningSpot;
        [SerializeField] private Camera targetCamera;
        [SerializeField] private CassetteSelectController cassetteSelectController;

        [Header("Inspection")] [SerializeField]
        private Transform inspectPoint;

        [SerializeField] private float moveSpeed = 8f;
        [SerializeField] private float rotateSpeed = 0.4f;

        [Header("Lid & Cassette")] [SerializeField]
        private Transform lidTransform;

        [SerializeField] private Transform cassetteTransform;
        [SerializeField] private Transform cassetteInspectPoint;
        [SerializeField] private float openAngle = 90f;
        [SerializeField] private float openSpeed = 5f;

        [Header("UI & Daten")] [SerializeField]
        private RecordInfoUI recordInfoUI;

        [SerializeField] private CassetteInformation cassetteDataProvider;

        private bool isInspecting = false;
        private bool isLidOpen = false;
        private bool isCassetteTaken = false;

        // Ursprungsdaten Case
        private Vector3 oldPos;
        private Quaternion oldRot;
        private Quaternion targetInspectRot;

        // Ursprungsdaten Deckel & Kassette
        private Quaternion closedLidRot;
        private Quaternion openLidRot;
        private Transform oldCassetteParent;
        private Vector3 oldCassetteLocalPos;
        private Quaternion oldCassetteLocalRot;
        private Quaternion targetCassetteRot;

        private void Awake()
        {
            if (targetCamera == null) targetCamera = Camera.main;
            if (spotManager == null) spotManager = FindFirstObjectByType<SpotManager>();
            if (owningSpot == null) owningSpot = GetComponentInParent<CameraSpot>();

            if (recordInfoUI == null)
                recordInfoUI = FindFirstObjectByType<RecordInfoUI>(FindObjectsInactive.Include);

            if (cassetteDataProvider == null)
                cassetteDataProvider = GetComponent<CassetteInformation>();

            if (cassetteSelectController == null)
                cassetteSelectController = FindFirstObjectByType<CassetteSelectController>();
        }

        private void Start()
        {
            oldPos = transform.position;
            oldRot = transform.rotation;

            if (lidTransform != null)
            {
                closedLidRot = lidTransform.localRotation;
                openLidRot = closedLidRot * Quaternion.Euler(0f, 0f, openAngle);
            }

            if (cassetteTransform != null)
            {
                oldCassetteParent = cassetteTransform.parent;
                oldCassetteLocalPos = cassetteTransform.localPosition;
                oldCassetteLocalRot = cassetteTransform.localRotation;
            }
        }

        private void Update()
        {
            // 1. Prüfen, ob wir überhaupt am richtigen CameraSpot sind
            if (!IsOwningSpotActive())
            {
                if (isInspecting) StopInspection();
                return;
            }

            if (Mouse.current == null) return;

            // 2. Linksklick-Logik
            if (Mouse.current.leftButton.wasPressedThisFrame)
            {
                // Wenn nicht am Inspizieren: GlobalInteractionState respektieren (wie RecordBoxSelector)
                if (!isInspecting && GlobalInteractionState.Instance != null &&
                    GlobalInteractionState.Instance.IsInteractionBlocked)
                {
                    return;
                }

                Ray ray = targetCamera.ScreenPointToRay(Mouse.current.position.ReadValue());
                if (Physics.Raycast(ray, out RaycastHit hit))
                {
                    bool hitCassette = cassetteTransform != null &&
                                       (hit.transform == cassetteTransform ||
                                        hit.transform.IsChildOf(cassetteTransform));
                    bool hitCase = hit.transform == transform || hit.transform.IsChildOf(transform);

                    if (!isInspecting && hitCase)
                    {
                        StartInspection();
                    }
                    else if (isInspecting && !isCassetteTaken)
                    {
                        if (isLidOpen && hitCassette)
                        {
                            TakeOutCassette();
                        }
                        else if (hitCase)
                        {
                            isLidOpen = !isLidOpen;
                            if (cassetteSelectController != null)
                                cassetteSelectController.SetLidOpen(isLidOpen);
                        }
                    }
                }
            }

            // 3. Skyrim-Rotation mit rechter Maustaste
            if (isInspecting && Mouse.current.rightButton.isPressed)
            {
                Vector2 delta = Mouse.current.delta.ReadValue();
                Transform cam = targetCamera.transform;

                if (isCassetteTaken)
                {
                    targetCassetteRot = Quaternion.AngleAxis(-delta.x * rotateSpeed, cam.up) * targetCassetteRot;
                    targetCassetteRot = Quaternion.AngleAxis(delta.y * rotateSpeed, cam.right) * targetCassetteRot;
                }
                else
                {
                    targetInspectRot = Quaternion.AngleAxis(-delta.x * rotateSpeed, cam.up) * targetInspectRot;
                    targetInspectRot = Quaternion.AngleAxis(delta.y * rotateSpeed, cam.right) * targetInspectRot;
                }
            }

            // 4. Schrittweises Zurücklegen mit ESC (nur solange inspiziert wird; Spot-Verlassen regelt SpotManager)
            if (isInspecting && Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
            {
                if (isCassetteTaken) PutCassetteBack();
                else StopInspection();
            }

            UpdateTransforms();
        }

        private bool IsOwningSpotActive()
        {
            if (spotManager == null || owningSpot == null) return true;
            return spotManager.IsCurrentSpot(owningSpot);
        }

        private void UpdateTransforms()
        {
            Vector3 goalPos = isInspecting ? inspectPoint.position : oldPos;
            if (isCassetteTaken) goalPos += -targetCamera.transform.up * 3.18f;

            Quaternion goalRot = isInspecting ? targetInspectRot : oldRot;

            transform.position = Vector3.Lerp(transform.position, goalPos, Time.deltaTime * moveSpeed);
            transform.rotation = Quaternion.Slerp(transform.rotation, goalRot, Time.deltaTime * moveSpeed);

            if (lidTransform != null)
            {
                Quaternion goalLid = isLidOpen ? openLidRot : closedLidRot;
                lidTransform.localRotation =
                    Quaternion.Slerp(lidTransform.localRotation, goalLid, Time.deltaTime * openSpeed);
            }

            if (isCassetteTaken && cassetteTransform != null)
            {
                Transform targetPoint = cassetteInspectPoint != null ? cassetteInspectPoint : inspectPoint;
                cassetteTransform.position = Vector3.Lerp(cassetteTransform.position, targetPoint.position,
                    Time.deltaTime * moveSpeed);
                cassetteTransform.rotation = Quaternion.Slerp(cassetteTransform.rotation, targetCassetteRot,
                    Time.deltaTime * moveSpeed);
            }
        }

        public void TakeOutCassette()
        {
            isCassetteTaken = true;
            cassetteTransform.SetParent(null);

            Transform targetPoint = cassetteInspectPoint != null ? cassetteInspectPoint : inspectPoint;
            targetCassetteRot = targetPoint.rotation;
            
            if (cassetteSelectController != null)
                cassetteSelectController.SetCassetteTaken(true);
        }

        public void PutCassetteBack()
        {
            isCassetteTaken = false;
            cassetteTransform.SetParent(oldCassetteParent);
            cassetteTransform.localPosition = oldCassetteLocalPos;
            cassetteTransform.localRotation = oldCassetteLocalRot;
            if (cassetteSelectController != null)
                cassetteSelectController.SetCassetteTaken(false);
        }

        private void StartInspection()
        {
            isInspecting = true;
            targetInspectRot = inspectPoint.rotation;

            if (cassetteSelectController != null)
                cassetteSelectController.RegisterInspection(this);

            if (GlobalInteractionState.Instance != null)
                GlobalInteractionState.Instance.BlockInteractions();
            
            if (cassetteSelectController != null)
            {
                RecordData data = cassetteDataProvider != null ? cassetteDataProvider.GetData() : null;
                cassetteSelectController.RegisterInspection(this, data);
            }
        }

        private void StopInspection()
        {
            if (isCassetteTaken) PutCassetteBack();
            isInspecting = false;
            isLidOpen = false;

            if (cassetteSelectController != null)
                cassetteSelectController.UnregisterInspection(this);

            if (GlobalInteractionState.Instance != null)
                GlobalInteractionState.Instance.UnblockInteractions();
        }
        
        
        public void StopInspectionFromUI() => StopInspection();
    }
}