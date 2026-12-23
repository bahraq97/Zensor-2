using UnityEngine;

/// <summary>
/// One member of the band: which instrument they play and how their clip fits to the beat.
/// Controlled by <see cref="BandConcert"/>.
/// </summary>
/// <remarks>
/// The playing clips do not run on their own time. Their position is set from the beat of the song in every frame
/// (Animator parameter PlayTime, used as Motion Time of the Playing state). This way they follow every change of tempo
/// and cannot drift away from the music.
/// </remarks>
public class BandMusician : MonoBehaviour
{
    /// <summary>True while the instrument of this musician is heard.</summary>
    private static readonly int IsPlayingHash = Animator.StringToHash("IsPlaying");

    /// <summary>True during the whole concert. Only the singer has it, because he keeps moving between his lines.</summary>
    private static readonly int IsConcertHash = Animator.StringToHash("IsConcert");

    /// <summary>Position in the playing clip, from 0 to 1.</summary>
    private static readonly int PlayTimeHash = Animator.StringToHash("PlayTime");

    [Tooltip("Animator of the character model. Found in the children when empty.")]
    [SerializeField] private Animator animator;

    [Tooltip("Name of the instrument as written in the instrument file of the song, for example 'schlagzeug'.")]
    [SerializeField] private string instrument;

    [Tooltip("Number of beats in one run of the playing clip. Half the value makes the movement twice as fast.")]
    [SerializeField, Min(1)] private int beatsPerLoop = 8;

    [Tooltip("Shifts the clip against the music, in beats. Use it when the hits come too early or too late.")]
    [SerializeField, Range(-1f, 1f)] private float beatOffset;

    private bool _hasConcertParameter;

    /// <summary>Pose of the musician. Moves them along with the beat during a pause.</summary>
    private BandMusicianPose _pose;

    private bool _isConcert;
    private bool _isPlaying;
    private float _beat;

    /// <summary>Name of the instrument in the instrument file.</summary>
    public string Instrument => instrument;

    /// <summary>Finds the Animator and the pose.</summary>
    private void Awake()
    {
        _pose = GetComponent<BandMusicianPose>();

        if (animator == null)
            animator = GetComponentInChildren<Animator>();

        if (animator == null)
        {
            Debug.LogError($"{nameof(BandMusician)} on {name} needs a child with an Animator.", this);
            return;
        }

        foreach (AnimatorControllerParameter parameter in animator.parameters)
        {
            if (parameter.nameHash == IsConcertHash)
                _hasConcertParameter = true;
        }
    }

    /// <summary>Tells the musician that the concert begins or ends.</summary>
    /// <param name="isConcert">True while the concert is running.</param>
    public void SetConcert(bool isConcert)
    {
        _isConcert = isConcert;
        UpdateGroove();

        if (animator != null && _hasConcertParameter)
            animator.SetBool(IsConcertHash, isConcert);
    }

    /// <summary>Lets the musician play or pause.</summary>
    /// <param name="isPlaying">True while the instrument is heard.</param>
    public void SetPlaying(bool isPlaying)
    {
        _isPlaying = isPlaying;
        UpdateGroove();

        if (animator != null)
            animator.SetBool(IsPlayingHash, isPlaying);
    }

    /// <summary>Moves the playing clip to the current beat.</summary>
    /// <param name="beat">Beat position in the song, see <see cref="ConcertTiming.GetBeat"/>.</param>
    public void SetBeat(float beat)
    {
        _beat = beat;
        UpdateGroove();

        if (animator != null)
            animator.SetFloat(PlayTimeHash, Mathf.Repeat((beat + beatOffset) / beatsPerLoop, 1f));
    }

    /// <summary>
    /// Lets the musician move along with the beat while the concert is running but their instrument pauses.
    /// The singer does not need this, because his clip keeps running during the whole concert.
    /// </summary>
    private void UpdateGroove()
    {
        if (_pose != null)
            _pose.SetGroove(_isConcert && !_isPlaying && !_hasConcertParameter, _beat);
    }
}
