using System.Collections;
using Interaction.util.ColorReveal;
using UnityEngine;

/// <summary>
/// Runs the concert of the band: starts it after a delay, plays the song, keeps the animations on the beat
/// and lets every musician pause while their instrument is not heard. The band is in color during the concert.
/// </summary>
/// <remarks>
/// Place this component on the object that contains all band members. Every child with a
/// <see cref="BandMusician"/> belongs to the band, so nobody has to be assigned by hand.
/// The player is never blocked and can move around during the concert.
/// Without music or timing files the band still plays, with a constant tempo and without pauses.
/// </remarks>
public class BandConcert : MonoBehaviour
{
    /// <summary>
    /// When the counted time and the AudioSource differ by more than this many seconds, the time jumps to the AudioSource.
    /// Smaller differences are corrected smoothly.
    /// </summary>
    private const float MaxTimeDifference = 0.1f;

    /// <summary>How fast small differences to the AudioSource are corrected.</summary>
    private const float TimeCorrectionSpeed = 5f;

    /// <summary>Seconds before the end of the clip from which a stopped AudioSource counts as finished.</summary>
    private const float EndTolerance = 1f;

    /// <summary>Seconds from the start of the scene until the concert begins.</summary>
    [Header("Start")]
    [Tooltip("Seconds until the concert starts by itself.")]
    [SerializeField, Min(0f)] private float startDelay = 60f;

    /// <summary>When false, the concert only starts through <see cref="StartConcert"/>.</summary>
    [Tooltip("Turn off to start the concert only through a button or another script.")]
    [SerializeField] private bool startAutomatically = true;

    /// <summary>AudioSource with the song.</summary>
    [Header("Song")]
    [Tooltip("AudioSource with the song. Turn off 'Play On Awake' and 'Loop'.")]
    [SerializeField] private AudioSource music;

    /// <summary>JSON file that says when which instrument is heard.</summary>
    [Tooltip("JSON file that says when which instrument is heard.")]
    [SerializeField] private TextAsset instrumentFile;

    /// <summary>JSON file with the time of every beat.</summary>
    [Tooltip("JSON file with the time of every beat.")]
    [SerializeField] private TextAsset beatFile;

    /// <summary>Gaps shorter than this are ignored.</summary>
    [Header("Pauses")]
    [Tooltip("A musician only stops when their instrument is silent for at least this many seconds.")]
    [SerializeField, Min(0f)] private float shortestPause = 2f;

    /// <summary>Time to get ready before the instrument sets in.</summary>
    [Tooltip("Seconds by which the musicians start moving before their instrument is heard.")]
    [SerializeField, Min(0f)] private float leadTime = 0.3f;

    /// <summary>All musicians below this object.</summary>
    private BandMusician[] _musicians;

    /// <summary>Color effects of all musicians and instruments below this object.</summary>
    private ColorRevealToggle[] _colorToggles;

    /// <summary>Sections and beats of the song.</summary>
    private ConcertTiming _timing;

    /// <summary>Position in the song in seconds.</summary>
    private float _songTime;

    /// <summary>The countdown that is running right now, or null.</summary>
    private Coroutine _countdown;

    /// <summary>True while the concert is running.</summary>
    public bool IsPlaying { get; private set; }

    /// <summary>Finds the musicians and reads the timing files.</summary>
    private void Awake()
    {
        _musicians = GetComponentsInChildren<BandMusician>();
        _colorToggles = GetComponentsInChildren<ColorRevealToggle>();
        _timing = new ConcertTiming(instrumentFile, beatFile, shortestPause, leadTime);

        if (_musicians.Length == 0)
            Debug.LogWarning($"{nameof(BandConcert)} on {name} found no musicians in its children.", this);

        if (instrumentFile == null)
            return;

        foreach (BandMusician musician in _musicians)
        {
            if (!_timing.HasInstrument(musician.Instrument))
                Debug.LogWarning($"{musician.name}: instrument '{musician.Instrument}' is not in {instrumentFile.name}, so they never pause.", musician);
        }
    }

    /// <summary>Starts the countdown.</summary>
    private void Start()
    {
        if (startAutomatically && !IsPlaying)
            _countdown = StartCoroutine(StartAfterDelay());
    }

    /// <summary>Moves the band along with the song.</summary>
    private void Update()
    {
        if (!IsPlaying)
            return;

        if (HasSongEnded())
        {
            StopConcert();
            return;
        }

        UpdateSongTime();
        UpdateMusicians();
    }

    /// <summary>Waits for the delay and then starts the concert.</summary>
    private IEnumerator StartAfterDelay()
    {
        yield return new WaitForSeconds(startDelay);
        _countdown = null;
        StartConcert();
    }

    /// <summary>
    /// Starts the song and the band. Does nothing when the concert is already running,
    /// so the countdown and a button cannot start it twice.
    /// </summary>
    [ContextMenu("Start Concert")]
    public void StartConcert()
    {
        // _musicians is null in Edit Mode, where the context menu can be clicked too.
        if (IsPlaying || _musicians == null)
            return;

        CancelCountdown();
        IsPlaying = true;
        _songTime = 0f;

        if (HasSong())
        {
            music.time = 0f;
            music.Play();
        }

        foreach (BandMusician musician in _musicians)
            musician.SetConcert(true);

        SetColored(true);
        UpdateMusicians();
    }

    /// <summary>Stops the song and sends the band back to idle. Also stops a countdown that is still running.</summary>
    [ContextMenu("Stop Concert")]
    public void StopConcert()
    {
        CancelCountdown();

        if (!IsPlaying)
            return;

        IsPlaying = false;

        if (music != null)
            music.Stop();

        foreach (BandMusician musician in _musicians)
        {
            musician.SetPlaying(false);
            musician.SetConcert(false);
        }

        SetColored(false);
    }

    /// <summary>Fades the whole band including the instruments into color or back to gray.</summary>
    /// <param name="isColored">True to keep the band in color.</param>
    private void SetColored(bool isColored)
    {
        foreach (ColorRevealToggle colorToggle in _colorToggles)
            colorToggle.SetStayColored(isColored);
    }

    /// <summary>
    /// Counts the song time. The AudioSource only updates its time in small steps, which would make the movements jerky.
    /// So the time is counted here and only pulled towards the AudioSource.
    /// </summary>
    private void UpdateSongTime()
    {
        if (!HasSong())
        {
            _songTime += Time.deltaTime;
            return;
        }

        // Paused, for example because the window lost the focus.
        if (!music.isPlaying)
            return;

        _songTime += Time.deltaTime;
        float difference = music.time - _songTime;

        if (Mathf.Abs(difference) > MaxTimeDifference)
            _songTime = music.time;
        else
            _songTime += difference * Mathf.Clamp01(TimeCorrectionSpeed * Time.deltaTime);
    }

    /// <summary>Sends the current beat to all musicians and lets them play or pause.</summary>
    private void UpdateMusicians()
    {
        float beat = _timing.GetBeat(_songTime);

        foreach (BandMusician musician in _musicians)
        {
            musician.SetBeat(beat);
            musician.SetPlaying(_timing.IsHeard(musician.Instrument, _songTime));
        }
    }

    /// <summary>Whether a song is assigned.</summary>
    private bool HasSong()
    {
        return music != null && music.clip != null;
    }

    /// <summary>Whether the song has played to its end. The AudioSource stops by itself then.</summary>
    private bool HasSongEnded()
    {
        return HasSong() && !music.isPlaying && _songTime > music.clip.length - EndTolerance;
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
