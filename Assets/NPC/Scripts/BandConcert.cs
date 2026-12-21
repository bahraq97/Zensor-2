using System.Collections;
using UnityEngine;

/// <summary>
/// Starts and stops the concert for the whole band. The concert begins by itself after a delay,
/// or earlier when something else calls <see cref="StartConcert"/>, for example a start button.
/// </summary>
/// <remarks>
/// Place this component on the object that contains all band members. Every child with a
/// <see cref="BandMusicianPose"/> belongs to the band, so nobody has to be assigned by hand.
/// The player is never blocked and can move around during the concert.
/// </remarks>
public class BandConcert : MonoBehaviour
{
    /// <summary>Seconds from the start of the scene until the concert begins.</summary>
    [Header("Start")]
    [Tooltip("Seconds until the concert starts by itself.")]
    [SerializeField, Min(0f)] private float startDelay = 60f;

    /// <summary>When false, the concert only starts through <see cref="StartConcert"/>.</summary>
    [Tooltip("Turn off to start the concert only through a button or another script.")]
    [SerializeField] private bool startAutomatically = true;

    /// <summary>Song of the concert. Can stay empty as long as only the animations are needed.</summary>
    [Header("Music")]
    [Tooltip("Optional. Plays the song when the concert starts. Turn off 'Play On Awake' on the AudioSource.")]
    [SerializeField] private AudioSource music;

    /// <summary>All musicians below this object.</summary>
    private BandMusicianPose[] _musicians;

    /// <summary>The countdown that is running right now, or null.</summary>
    private Coroutine _countdown;

    /// <summary>True while the band is playing.</summary>
    public bool IsPlaying { get; private set; }

    /// <summary>Finds the musicians.</summary>
    private void Awake()
    {
        _musicians = GetComponentsInChildren<BandMusicianPose>();

        if (_musicians.Length == 0)
            Debug.LogWarning($"{nameof(BandConcert)} on {name} found no musicians in its children.", this);
    }

    /// <summary>Starts the countdown.</summary>
    private void Start()
    {
        if (startAutomatically && !IsPlaying)
            _countdown = StartCoroutine(StartAfterDelay());
    }

    /// <summary>Waits for the delay and then starts the concert.</summary>
    private IEnumerator StartAfterDelay()
    {
        yield return new WaitForSeconds(startDelay);
        _countdown = null;
        StartConcert();
    }

    /// <summary>
    /// Lets the whole band play. Does nothing when the concert is already running,
    /// so the countdown and a button cannot start it twice.
    /// </summary>
    [ContextMenu("Start Concert")]
    public void StartConcert()
    {
        // _musicians is null in Edit Mode, where the context menu can be clicked too.
        if (IsPlaying || _musicians == null)
            return;

        CancelCountdown();
        SetPlaying(true);

        if (music != null)
            music.Play();
    }

    /// <summary>Sends the band back to idle. Also stops a countdown that is still running.</summary>
    [ContextMenu("Stop Concert")]
    public void StopConcert()
    {
        CancelCountdown();

        if (!IsPlaying)
            return;

        SetPlaying(false);

        if (music != null)
            music.Stop();
    }

    /// <summary>Switches all musicians between idle and playing.</summary>
    /// <param name="isPlaying">True to play, false to go back to idle.</param>
    private void SetPlaying(bool isPlaying)
    {
        IsPlaying = isPlaying;

        foreach (BandMusicianPose musician in _musicians)
            musician.SetPlaying(isPlaying);
    }

    /// <summary>Stops the countdown if it is running.</summary>
    private void CancelCountdown()
    {
        if (_countdown == null)
            return;

        StopCoroutine(_countdown);
        _countdown = null;
    }
}
