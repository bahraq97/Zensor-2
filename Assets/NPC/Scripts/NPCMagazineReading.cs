using System.Collections;
using Unity.Cinemachine;
using UnityEngine;

/// <summary>
/// Lets the player read an NPC's magazine during a conversation.
/// The dialogue window is hidden, the camera moves to the magazine, and the readable
/// <see cref="MagazineReaderUI"/> appears after the camera blend. When the reader closes,
/// the camera moves back and the conversation continues at the return node.
/// </summary>
/// <remarks>
/// Connect <see cref="OpenMagazine"/> to an entry in the NPC's <see cref="NPCDialogueEvents"/> component.
/// The conversation stays active the whole time, so the NPC interaction, the dialogue camera
/// and the global interaction block remain in place until the player closes the conversation.
/// </remarks>
public class NPCMagazineReading : MonoBehaviour
{
    /// <summary>Readable magazine UI from the MagazineReader prefab.</summary>
    [Header("References")]
    [Tooltip("MagazineReaderUI component of the MagazineReader prefab in the scene.")]
    [SerializeField] private MagazineReaderUI reader;

    /// <summary>Camera that looks at the 3D magazine. It is only enabled while reading.</summary>
    [Tooltip("Cinemachine camera pointing at the 3D magazine. Leave empty to open the magazine without a camera move.")]
    [SerializeField] private CinemachineCamera magazineCamera;
	[SerializeField] private NPCAnimationController animationController;
    private Animator animator;

    /// <summary>Dialogue node shown after the magazine is closed.</summary>
    [Header("Dialogue")]
    [Tooltip("Dialogue node shown after the magazine is closed.")]
    [SerializeField] private string returnNodeId = "hub";

    /// <summary>
    /// Maximum time in seconds to wait for the camera blend before the magazine opens anyway.
    /// The brain's default blend is 1 second, so 3 seconds leaves enough room for slower blends.
    /// </summary>
    [Header("Timing")]
    [Tooltip("Maximum seconds to wait for the camera blend before the magazine opens anyway.")]
    [SerializeField] private float maxBlendWait = 3f;

    /// <summary>Priority above the dialogue camera (100) and the spot cameras (10).</summary>
    private const int MagazineCameraPriority = 110;

    /// <summary>Whether the magazine is currently being opened or read.</summary>
    private bool isReading;

    /// <summary>Dialogue window whose conversation was suspended for reading.</summary>
    private NPCDialogueWindow suspendedWindow;

    /// <summary>Running coroutine that waits for the camera blend.</summary>
    private Coroutine openRoutine;

    /// <summary>Prepares the magazine camera so it is inactive until reading starts.</summary>
    private void Awake()
    {
        if (animationController == null)
        {
            animationController = GetComponent<NPCAnimationController>();
        }
        animator = GetComponentInChildren<Animator>();
        
        if (magazineCamera != null)
        {
            magazineCamera.Priority = MagazineCameraPriority;
            magazineCamera.enabled = false;
        }
    }

    /// <summary>Listens for the reader being closed by its button or the Esc key.</summary>
    private void OnEnable()
    {
        if (reader != null)
            reader.OnClosed.AddListener(HandleReaderClosed);
    }

    /// <summary>Stops listening to the reader.</summary>
    private void OnDisable()
    {
        if (reader != null)
            reader.OnClosed.RemoveListener(HandleReaderClosed);
        
        if (animator != null)
            animator.speed = 1f;
    }

    /// <summary>
    /// Hides the conversation, moves the camera to the magazine and opens the reader after the blend.
    /// Connect this method to the "magazine" entry of <see cref="NPCDialogueEvents"/>.
    /// </summary>
    public void OpenMagazine()
    {
        if (isReading)
            return;

        if (reader == null)
        {
            Debug.LogWarning("NPCMagazineReading: reader is not assigned.", this);
            return;
        }

        isReading = true;
		animationController?.SetInteracting(false);

        suspendedWindow = NPCDialogueWindow.Instance;
        if (suspendedWindow != null)
            suspendedWindow.SuspendConversation();

        if (magazineCamera != null)
            magazineCamera.enabled = true;

        openRoutine = StartCoroutine(OpenAfterCameraBlend());
    }

    /// <summary>Waits until the camera has arrived at the magazine and then shows the reader.</summary>
    /// <returns>An enumerator used by Unity as a coroutine.</returns>
    private IEnumerator OpenAfterCameraBlend()
    {
        // The Cinemachine brain switches to the new camera in its next update.
        yield return null;

        CinemachineBrain brain = Camera.main != null
            ? Camera.main.GetComponent<CinemachineBrain>()
            : null;

        float waited = 0f;

        while (magazineCamera != null &&
               brain != null &&
               brain.IsBlending &&
               waited < maxBlendWait)
        {
            waited += Time.deltaTime;
            yield return null;
        }

        openRoutine = null;
        if (animator != null) animator.speed = 0f;
        reader.Open();
    }

    /// <summary>Moves the camera back and continues the conversation at the return node.</summary>
    private void HandleReaderClosed()
    {
        if (!isReading)
            return;

        isReading = false;

        if (openRoutine != null)
        {
            StopCoroutine(openRoutine);
            openRoutine = null;
        }

        if (magazineCamera != null)
            magazineCamera.enabled = false;

        if (animator != null) 
            animator.speed = 1f;
        
        animationController?.SetInteracting(true);
        
        if (suspendedWindow != null)
            suspendedWindow.ResumeConversation(returnNodeId);
        

        suspendedWindow = null;
    }
}
