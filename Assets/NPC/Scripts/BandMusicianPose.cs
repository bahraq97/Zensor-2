using System;
using UnityEngine;

/// <summary>
/// Corrects the pose of a band member after the Animator has run: puts the hands on the instrument,
/// closes the fingers around it, straightens the back while the musician is waiting
/// and lets them move along with the beat during a pause.
/// </summary>
/// <remarks>
/// The Mixamo clips were made for another body and without an instrument, so the hands never end up
/// exactly on the strings. This component keeps the movement of the body from the clip and only
/// replaces the arms and fingers.
///
/// To move a hand, move its target (LeftHandTarget / RightHandTarget) below the instrument mount in the prefab.
/// The position of the target is the wrist, not the finger tips.
/// Whether the musician plays is stored in the Animator parameter IsPlaying. <see cref="BandMusician"/> switches it.
/// </remarks>
[DefaultExecutionOrder(100)]
public class BandMusicianPose : MonoBehaviour
{
    /// <summary>Settings for one hand.</summary>
    [Serializable]
    private class HandSettings
    {
        /// <summary>Wrist position and rotation on the instrument. Empty: the arm follows the clip.</summary>
        [Tooltip("Wrist position and rotation on the instrument. Leave empty to let the arm follow the animation clip.")]
        public Transform target;

        /// <summary>Direction the elbow points to, relative to the character (X right, Y up, Z forward).</summary>
        [Tooltip("Direction the elbow points to, relative to the character (X right, Y up, Z forward).")]
        public Vector3 elbowDirection = Vector3.down;

        /// <summary>
        /// How far the hand may follow the movement of the clip while playing, in meters along the axes of the instrument.
        /// X goes across the strings, Y along the neck.
        /// </summary>
        [Tooltip("How far the hand follows the clip while playing, in meters. X: across the strings (strumming), Y: along the neck.")]
        public Vector3 playMovement;

        /// <summary>
        /// Local rotations of the 15 finger bones, from thumb to little finger with three bones each.
        /// Empty: the fingers follow the clip.
        /// </summary>
        [Tooltip("Local rotations of the 15 finger bones (thumb to little finger). Leave empty to let the fingers follow the clip.")]
        public Quaternion[] fingerRotations = Array.Empty<Quaternion>();
    }

    /// <summary>Bones and running values of one hand.</summary>
    private class HandState
    {
        public Transform upperArm;
        public Transform forearm;
        public Transform hand;
        public Transform[] fingers;

        /// <summary>Hand rotation of the untouched model, used to measure how far the wrist is twisted.</summary>
        public Quaternion restRotation;

        /// <summary>Slowly following average of the hand position in the clip, relative to the instrument.</summary>
        public Vector3 averagePosition;
        public bool hasAverage;

        /// <summary>Forearm rotation written in the last frame, used to notice that the Animator did not run.</summary>
        public Quaternion writtenForearm;
        public bool hasWritten;
    }

    /// <summary>Bones of one leg.</summary>
    private class LegState
    {
        public Transform thigh;
        public Transform calf;
        public Transform foot;
    }

    /// <summary>Number of finger bones per hand.</summary>
    private const int FingerBoneCount = 15;

    /// <summary>Seconds to change between the waiting and the playing pose. Matches the transitions in the Animator Controllers.</summary>
    private const float BlendDuration = 0.4f;

    /// <summary>Seconds to fade the movement during a pause in and out.</summary>
    private const float GrooveBlendDuration = 0.8f;

    /// <summary>Forward part of the knee direction in meters. Decides where the knee goes when the leg is almost straight.</summary>
    private const float KneeForwardBias = 0.02f;

    /// <summary>Speed at which the average hand position follows the clip. Lower values keep more of the movement.</summary>
    private const float AverageSpeed = 1.5f;

    /// <summary>Part of the wrist twist that is taken over by the forearm, so the skin at the wrist does not collapse.</summary>
    private const float ForearmTwistShare = 0.5f;

    /// <summary>Arms and legs are never stretched completely, because a straight limb snaps visibly.</summary>
    private const float MaxStretch = 0.999f;

    /// <summary>Animator parameter that switches between waiting and playing.</summary>
    private static readonly int IsPlayingHash = Animator.StringToHash("IsPlaying");

    [Header("References")]
    [Tooltip("Animator of the character model. Found in the children when empty.")]
    [SerializeField] private Animator animator;

    [Header("Hands")]
    [SerializeField] private HandSettings leftHand = new HandSettings();
    [SerializeField] private HandSettings rightHand = new HandSettings();

    [Header("Instrument")]
    [Tooltip("Empty object on the chest that carries the instrument. Only needed for guitar and bass.")]
    [SerializeField] private Transform instrumentMount;

    [Tooltip("Shifts the instrument while playing, in meters along its own axes (X up, Y along the neck, Z away from the body).")]
    [SerializeField] private Vector3 playingMountOffset;

    [Header("Posture")]
    [Tooltip("Tilts the upper body forward while waiting, in degrees. Used to let the drummer sit up straight.")]
    [SerializeField, Range(-30f, 30f)] private float idleSpineTilt;

    [Header("Moving along during a pause")]
    [Tooltip("Beats for one bounce and nod. 1 moves on every beat, 2 on every second beat.")]
    [SerializeField, Min(0.5f)] private float grooveBeats = 2f;

    [Tooltip("How far the hips go down, in meters. The feet stay on the floor. Use 0 for seated musicians.")]
    [SerializeField, Range(0f, 0.06f)] private float grooveBounce = 0.022f;

    [Tooltip("How far the head nods, in degrees.")]
    [SerializeField, Range(0f, 20f)] private float grooveNod = 7f;

    [Tooltip("How far the upper body leans forward on the beat, in degrees.")]
    [SerializeField, Range(0f, 10f)] private float grooveLean = 2f;

    [Tooltip("How far the upper body sways to each side, in degrees.")]
    [SerializeField, Range(0f, 10f)] private float grooveSway = 2.5f;

    private HandState _left;
    private HandState _right;
    private LegState _leftLeg;
    private LegState _rightLeg;

    private Transform _hips;
    private Transform _spine;
    private Transform _head;

    // Values written in the last frame, used to notice that the Animator did not run.
    private Quaternion _writtenSpine;
    private Vector3 _writtenHips;
    private bool _hasWrittenBody;

    /// <summary>Position of the mount in the prefab, which is the waiting pose.</summary>
    private Vector3 _idleMountPosition;

    /// <summary>0 while waiting, 1 while playing.</summary>
    private float _playBlend;

    /// <summary>0 while standing still, 1 while moving along with the beat.</summary>
    private float _grooveBlend;

    /// <summary>Whether the musician should move along with the beat.</summary>
    private bool _isGrooving;

    /// <summary>Current beat position in the song.</summary>
    private float _beat;

    /// <summary>Collects all bones. Runs before the Animator, so the hands still have the rotation of the model.</summary>
    private void Awake()
    {
        if (animator == null)
            animator = GetComponentInChildren<Animator>();

        if (animator == null || !animator.isHuman)
        {
            Debug.LogError($"{nameof(BandMusicianPose)} on {name} needs a child with a Humanoid Animator.", this);
            enabled = false;
            return;
        }

        _left = CreateHandState(HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm,
            HumanBodyBones.LeftHand, HumanBodyBones.LeftThumbProximal);
        _right = CreateHandState(HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm,
            HumanBodyBones.RightHand, HumanBodyBones.RightThumbProximal);

        _hips = animator.GetBoneTransform(HumanBodyBones.Hips);
        _spine = animator.GetBoneTransform(HumanBodyBones.Spine);
        _head = animator.GetBoneTransform(HumanBodyBones.Head);

        _leftLeg = CreateLegState(HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot);
        _rightLeg = CreateLegState(HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot);

        if (instrumentMount != null)
            _idleMountPosition = instrumentMount.localPosition;
    }

    /// <summary>Lets the musician move along with the beat, for example while their instrument pauses.</summary>
    /// <param name="isGrooving">True to move along, false to stand still.</param>
    /// <param name="beat">Beat position in the song, see <see cref="ConcertTiming.GetBeat"/>.</param>
    public void SetGroove(bool isGrooving, float beat)
    {
        _isGrooving = isGrooving;
        _beat = beat;
    }

    /// <summary>Applies all corrections. LateUpdate runs after the Animator has written the bones.</summary>
    private void LateUpdate()
    {
        float targetBlend = animator.GetBool(IsPlayingHash) ? 1f : 0f;
        _playBlend = Mathf.MoveTowards(_playBlend, targetBlend, Time.deltaTime / BlendDuration);

        float targetGroove = _isGrooving ? 1f : 0f;
        _grooveBlend = Mathf.MoveTowards(_grooveBlend, targetGroove, Time.deltaTime / GrooveBlendDuration);

        // The order matters: the hips carry the chest, the instrument hangs on the chest and the hands follow the instrument.
        MoveBody();
        MoveInstrument();
        ApplyHand(leftHand, _left);
        ApplyHand(rightHand, _right);
    }

    /// <summary>Finds the bones of one leg.</summary>
    private LegState CreateLegState(HumanBodyBones thigh, HumanBodyBones calf, HumanBodyBones foot)
    {
        return new LegState
        {
            thigh = animator.GetBoneTransform(thigh),
            calf = animator.GetBoneTransform(calf),
            foot = animator.GetBoneTransform(foot)
        };
    }

    /// <summary>Finds the bones of one arm.</summary>
    /// <param name="upperArm">Upper arm bone.</param>
    /// <param name="forearm">Forearm bone.</param>
    /// <param name="hand">Hand bone.</param>
    /// <param name="firstFinger">First thumb bone. The other 14 finger bones follow directly in the enum.</param>
    /// <returns>The bones of the arm.</returns>
    private HandState CreateHandState(HumanBodyBones upperArm, HumanBodyBones forearm, HumanBodyBones hand, HumanBodyBones firstFinger)
    {
        HandState state = new HandState
        {
            upperArm = animator.GetBoneTransform(upperArm),
            forearm = animator.GetBoneTransform(forearm),
            hand = animator.GetBoneTransform(hand),
            fingers = new Transform[FingerBoneCount]
        };

        state.restRotation = state.hand.localRotation;

        for (int i = 0; i < FingerBoneCount; i++)
            state.fingers[i] = animator.GetBoneTransform(firstFinger + i);

        return state;
    }

    /// <summary>
    /// Moves hips, back and head: straightens the back while waiting and moves everything with the beat during a pause.
    /// The feet stay where they are and the head keeps looking in the same direction, it only nods.
    /// </summary>
    private void MoveBody()
    {
        float wave = GetBeatWave() * _grooveBlend;
        float down = grooveBounce * wave;
        float nod = grooveNod * wave;
        float forward = idleSpineTilt * (1f - _playBlend) + grooveLean * wave;
        float side = grooveSway * _grooveBlend * Mathf.Sin(Mathf.PI * _beat / grooveBeats);

        if (_grooveBlend <= 0f && Mathf.Approximately(forward, 0f))
        {
            _hasWrittenBody = false;
            return;
        }

        // The Animator does not write the bones while the character is invisible. Without this check the body
        // would sink and tilt further in every frame. Equals compares exactly, == would allow small differences.
        if (_hasWrittenBody && _spine.localRotation.Equals(_writtenSpine) && _hips.localPosition.Equals(_writtenHips))
            return;

        Transform body = animator.transform;
        Vector3 leftFoot = _leftLeg.foot.position;
        Vector3 rightFoot = _rightLeg.foot.position;
        Quaternion leftFootRotation = _leftLeg.foot.rotation;
        Quaternion rightFootRotation = _rightLeg.foot.rotation;
        Quaternion leftThighRotation = _leftLeg.thigh.rotation;
        Quaternion rightThighRotation = _rightLeg.thigh.rotation;
        Quaternion headRotation = _head.rotation;

        _hips.position -= body.up * down;
        _spine.rotation = Quaternion.AngleAxis(side, body.forward) * Quaternion.AngleAxis(forward, body.right) * _spine.rotation;
        _head.rotation = Quaternion.AngleAxis(nod, body.right) * headRotation;

        // The thighs hang below the spine bone in the Rocketbox models, so they have moved with the back.
        _leftLeg.thigh.rotation = leftThighRotation;
        _rightLeg.thigh.rotation = rightThighRotation;
        PlaceFoot(_leftLeg, leftFoot, leftFootRotation);
        PlaceFoot(_rightLeg, rightFoot, rightFootRotation);

        _writtenSpine = _spine.localRotation;
        _writtenHips = _hips.localPosition;
        _hasWrittenBody = true;
    }

    /// <summary>Bends one leg so that the foot is back at its old position.</summary>
    /// <param name="leg">Bones of the leg.</param>
    /// <param name="footPosition">Position of the foot before the body moved.</param>
    /// <param name="footRotation">Rotation of the foot before the body moved.</param>
    private void PlaceFoot(LegState leg, Vector3 footPosition, Quaternion footRotation)
    {
        // The knee keeps its direction. Only an almost straight leg needs the hint to bend forward.
        Vector3 kneeDirection = Vector3.ProjectOnPlane(leg.calf.position - leg.thigh.position, footPosition - leg.thigh.position);
        kneeDirection += animator.transform.forward * KneeForwardBias;

        BendLimb(leg.thigh, leg.calf, leg.foot, footPosition, kneeDirection);
        leg.foot.rotation = footRotation;
    }

    /// <summary>
    /// Height of the movement on the current beat: 1 at the lowest point, 0 in between.
    /// The lowest point lies on the odd beats, where the snare drum is.
    /// </summary>
    private float GetBeatWave()
    {
        return 0.5f + 0.5f * Mathf.Cos(2f * Mathf.PI * (_beat - 1f) / grooveBeats);
    }

    /// <summary>Moves the instrument between its waiting and its playing position.</summary>
    private void MoveInstrument()
    {
        if (instrumentMount == null)
            return;

        instrumentMount.localPosition = _idleMountPosition +
                                        instrumentMount.localRotation * (playingMountOffset * _playBlend);
    }

    /// <summary>Puts one hand on its target and closes the fingers.</summary>
    /// <param name="settings">Settings of the hand.</param>
    /// <param name="state">Bones of the hand.</param>
    private void ApplyHand(HandSettings settings, HandState state)
    {
        if (settings.target != null)
        {
            // Same reason as in MoveBody: do nothing when the Animator did not run.
            if (state.hasWritten && state.forearm.localRotation == state.writtenForearm)
                return;

            Vector3 targetPosition = settings.target.position + GetPlayMovement(settings, state);
            ReachTarget(state, targetPosition, settings.target.rotation, animator.transform.TransformDirection(settings.elbowDirection));

            state.writtenForearm = state.forearm.localRotation;
            state.hasWritten = true;
        }

        if (settings.fingerRotations == null || settings.fingerRotations.Length != FingerBoneCount)
            return;

        for (int i = 0; i < FingerBoneCount; i++)
        {
            if (state.fingers[i] != null)
                state.fingers[i].localRotation = settings.fingerRotations[i];
        }
    }

    /// <summary>
    /// Takes the movement of the hand in the clip, for example strumming, and limits it to the allowed range.
    /// Only the movement around the average position is used, so it does not matter where exactly the clip puts the hand.
    /// </summary>
    /// <param name="settings">Settings of the hand.</param>
    /// <param name="state">Bones of the hand, still in the pose of the clip.</param>
    /// <returns>Offset in world space.</returns>
    private Vector3 GetPlayMovement(HandSettings settings, HandState state)
    {
        Transform space = settings.target.parent;

        if (space == null || settings.playMovement == Vector3.zero)
            return Vector3.zero;

        Vector3 position = space.InverseTransformPoint(state.hand.position);

        if (!state.hasAverage)
        {
            state.averagePosition = position;
            state.hasAverage = true;
        }

        state.averagePosition = Vector3.Lerp(state.averagePosition, position, 1f - Mathf.Exp(-AverageSpeed * Time.deltaTime));

        Vector3 offset = position - state.averagePosition;
        Vector3 limit = settings.playMovement;
        offset.x = Mathf.Clamp(offset.x, -limit.x, limit.x);
        offset.y = Mathf.Clamp(offset.y, -limit.y, limit.y);
        offset.z = Mathf.Clamp(offset.z, -limit.z, limit.z);

        return space.TransformVector(offset * _playBlend);
    }

    /// <summary>Puts the hand on its target and distributes the twist of the wrist.</summary>
    /// <param name="state">Bones of the arm.</param>
    /// <param name="targetPosition">Wrist position in world space.</param>
    /// <param name="targetRotation">Hand rotation in world space.</param>
    /// <param name="elbowDirection">Direction for the elbow in world space.</param>
    private static void ReachTarget(HandState state, Vector3 targetPosition, Quaternion targetRotation, Vector3 elbowDirection)
    {
        BendLimb(state.upperArm, state.forearm, state.hand, targetPosition, elbowDirection);
        TwistForearm(state, targetRotation);
        state.hand.rotation = targetRotation;
    }

    /// <summary>
    /// Two-bone IK for arms and legs: bends the upper and the lower bone so that the end reaches the target.
    /// The position of the joint follows from the law of cosines, because both lengths and the distance are known.
    /// </summary>
    /// <param name="upper">Upper arm or thigh.</param>
    /// <param name="lower">Forearm or calf.</param>
    /// <param name="end">Hand or foot.</param>
    /// <param name="targetPosition">Position for the end in world space.</param>
    /// <param name="jointDirection">Direction for the elbow or knee in world space.</param>
    private static void BendLimb(Transform upper, Transform lower, Transform end, Vector3 targetPosition, Vector3 jointDirection)
    {
        Vector3 start = upper.position;
        Vector3 joint = lower.position;
        float upperLength = Vector3.Distance(start, joint);
        float lowerLength = Vector3.Distance(joint, end.position);

        Vector3 toTarget = targetPosition - start;
        Vector3 direction = toTarget.normalized;
        float distance = Mathf.Clamp(
            toTarget.magnitude,
            Mathf.Abs(upperLength - lowerLength) + 0.0001f,
            (upperLength + lowerLength) * MaxStretch
        );

        // Distance from the start to the point below the joint, and height of the joint above the line to the target.
        float along = (distance * distance + upperLength * upperLength - lowerLength * lowerLength) / (2f * distance);
        float height = Mathf.Sqrt(Mathf.Max(0f, upperLength * upperLength - along * along));

        Vector3 bend = Vector3.ProjectOnPlane(jointDirection, direction).normalized;
        Vector3 newJoint = start + direction * along + bend * height;
        Vector3 newEnd = start + direction * distance;

        upper.rotation = Quaternion.FromToRotation(joint - start, newJoint - start) * upper.rotation;
        lower.rotation = Quaternion.FromToRotation(end.position - lower.position, newEnd - lower.position) * lower.rotation;
    }

    /// <summary>Turns the forearm around its own axis, so it takes over a part of the wrist rotation.</summary>
    /// <param name="state">Bones of the arm.</param>
    /// <param name="handRotation">Final hand rotation in world space.</param>
    private static void TwistForearm(HandState state, Quaternion handRotation)
    {
        Vector3 axis = state.hand.localPosition.normalized;
        Quaternion difference = Quaternion.Inverse(state.forearm.rotation) * handRotation * Quaternion.Inverse(state.restRotation);

        // Only the part of the rotation around the forearm axis.
        float projection = difference.x * axis.x + difference.y * axis.y + difference.z * axis.z;
        float angle = Mathf.DeltaAngle(0f, 2f * Mathf.Atan2(projection, difference.w) * Mathf.Rad2Deg);

        state.forearm.rotation *= Quaternion.AngleAxis(angle * ForearmTwistShare, axis);
    }
}
