using System;
using UnityEngine;

/// <summary>
/// Corrects the pose of a band member after the Animator has run: puts the hands on the instrument,
/// closes the fingers around it and straightens the back while the musician is waiting.
/// </summary>
/// <remarks>
/// The Mixamo clips were made for another body and without an instrument, so the hands never end up
/// exactly on the strings. This component keeps the movement of the body from the clip and only
/// replaces the arms and fingers.
///
/// To move a hand, move its target (LeftHandTarget / RightHandTarget) below the instrument mount in the prefab.
/// The position of the target is the wrist, not the finger tips.
/// Whether the musician plays is stored in the Animator parameter IsPlaying. <see cref="BandConcert"/> switches it for the whole band.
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

    /// <summary>Number of finger bones per hand.</summary>
    private const int FingerBoneCount = 15;

    /// <summary>Seconds to change between the waiting and the playing pose. Matches the transitions in the Animator Controllers.</summary>
    private const float BlendDuration = 0.4f;

    /// <summary>Speed at which the average hand position follows the clip. Lower values keep more of the movement.</summary>
    private const float AverageSpeed = 1.5f;

    /// <summary>Part of the wrist twist that is taken over by the forearm, so the skin at the wrist does not collapse.</summary>
    private const float ForearmTwistShare = 0.5f;

    /// <summary>The arm is never stretched completely, because a straight arm snaps visibly.</summary>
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

    private HandState _left;
    private HandState _right;

    private Transform _spine;
    private Transform _head;
    private Transform _leftThigh;
    private Transform _rightThigh;
    private Quaternion _writtenSpine;
    private bool _hasWrittenSpine;

    /// <summary>Position of the mount in the prefab, which is the waiting pose.</summary>
    private Vector3 _idleMountPosition;

    /// <summary>0 while waiting, 1 while playing.</summary>
    private float _playBlend;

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

        _spine = animator.GetBoneTransform(HumanBodyBones.Spine);
        _head = animator.GetBoneTransform(HumanBodyBones.Head);
        _leftThigh = animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
        _rightThigh = animator.GetBoneTransform(HumanBodyBones.RightUpperLeg);

        if (instrumentMount != null)
            _idleMountPosition = instrumentMount.localPosition;
    }

    /// <summary>Switches the musician between idle and playing.</summary>
    /// <param name="isPlaying">True to play, false to go back to idle.</param>
    public void SetPlaying(bool isPlaying)
    {
        if (animator != null)
            animator.SetBool(IsPlayingHash, isPlaying);
    }

    /// <summary>Applies all corrections. LateUpdate runs after the Animator has written the bones.</summary>
    private void LateUpdate()
    {
        float targetBlend = animator.GetBool(IsPlayingHash) ? 1f : 0f;
        _playBlend = Mathf.MoveTowards(_playBlend, targetBlend, Time.deltaTime / BlendDuration);

        // The order matters: the instrument hangs on the chest and the hands follow the instrument.
        TiltSpine();
        MoveInstrument();
        ApplyHand(leftHand, _left);
        ApplyHand(rightHand, _right);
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
    /// Tilts the upper body forward while waiting. The thighs hang below the spine bone in the Rocketbox models,
    /// so their rotation is restored afterwards. The head keeps looking in the same direction.
    /// </summary>
    private void TiltSpine()
    {
        float angle = idleSpineTilt * (1f - _playBlend);

        if (Mathf.Approximately(angle, 0f))
        {
            _hasWrittenSpine = false;
            return;
        }

        // The Animator does not write the bones while the character is invisible. Without this check
        // the tilt would be added again in every frame.
        if (_hasWrittenSpine && _spine.localRotation == _writtenSpine)
            return;

        Quaternion headRotation = _head.rotation;
        Quaternion leftThighRotation = _leftThigh.rotation;
        Quaternion rightThighRotation = _rightThigh.rotation;

        _spine.rotation = Quaternion.AngleAxis(angle, animator.transform.right) * _spine.rotation;

        _head.rotation = headRotation;
        _leftThigh.rotation = leftThighRotation;
        _rightThigh.rotation = rightThighRotation;

        _writtenSpine = _spine.localRotation;
        _hasWrittenSpine = true;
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
            // Same reason as in TiltSpine: do nothing when the Animator did not run.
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

    /// <summary>
    /// Two-bone IK: bends shoulder and elbow so that the wrist reaches the target.
    /// The elbow position follows from the law of cosines, because both arm lengths and the distance are known.
    /// </summary>
    /// <param name="state">Bones of the arm.</param>
    /// <param name="targetPosition">Wrist position in world space.</param>
    /// <param name="targetRotation">Hand rotation in world space.</param>
    /// <param name="elbowDirection">Direction for the elbow in world space.</param>
    private static void ReachTarget(HandState state, Vector3 targetPosition, Quaternion targetRotation, Vector3 elbowDirection)
    {
        Vector3 shoulder = state.upperArm.position;
        Vector3 elbow = state.forearm.position;
        float upperLength = Vector3.Distance(shoulder, elbow);
        float lowerLength = Vector3.Distance(elbow, state.hand.position);

        Vector3 toTarget = targetPosition - shoulder;
        Vector3 direction = toTarget.normalized;
        float distance = Mathf.Clamp(
            toTarget.magnitude,
            Mathf.Abs(upperLength - lowerLength) + 0.0001f,
            (upperLength + lowerLength) * MaxStretch
        );

        // Distance from the shoulder to the point below the elbow, and height of the elbow above the line to the target.
        float along = (distance * distance + upperLength * upperLength - lowerLength * lowerLength) / (2f * distance);
        float height = Mathf.Sqrt(Mathf.Max(0f, upperLength * upperLength - along * along));

        Vector3 bend = Vector3.ProjectOnPlane(elbowDirection, direction).normalized;
        Vector3 newElbow = shoulder + direction * along + bend * height;
        Vector3 newWrist = shoulder + direction * distance;

        state.upperArm.rotation = Quaternion.FromToRotation(elbow - shoulder, newElbow - shoulder) * state.upperArm.rotation;

        Vector3 currentForearm = state.hand.position - state.forearm.position;
        state.forearm.rotation = Quaternion.FromToRotation(currentForearm, newWrist - state.forearm.position) * state.forearm.rotation;

        TwistForearm(state, targetRotation);
        state.hand.rotation = targetRotation;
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
