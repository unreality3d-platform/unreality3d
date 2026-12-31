using System.Collections;
using U3D.Net;
using UnityEngine;
using UnityEngine.Events;

namespace U3D
{
    /// <summary>
    /// Lets a player push, pull or rotate an object along the ground.
    ///
    /// All three acts share a single drive: the mover's machine simulates the object
    /// against real geometry and publishes where it ended up, and every other machine
    /// follows that. When the drive ends the object is handed to the world with whatever
    /// velocity it had, so it rolls on and settles in the same place everywhere.
    ///
    /// Direction follows the player's actual movement. Walking forward pushes; walking
    /// backward pulls. Walking around the object turns it with the player. Speed is the player's own movement
    /// speed, so a sprinting player shoves harder. Move Resistance sets the Rigidbody's
    /// mass, which determines how other objects react on collision.
    ///
    /// Push requires the player to be touching the object. Pull requires only that the
    /// player stay within range — touching is not needed, because the player walks away
    /// from the object to drag it. Rotate follows the player's position around the object,
    /// so it works the same with a mouse, touch or a headset, and looking around has no
    /// effect on it.
    ///
    /// An object that can neither be pushed nor pulled is kinematic while driven, so a
    /// player walking into it can't shove it or knock it over.
    ///
    /// OnMoveStart and OnMoveEnd fire on every machine — wire sounds and effects there.
    /// OnSleep and OnImpact fire on every machine from that machine's own physics.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    [RequireComponent(typeof(Collider))]
    [RequireComponent(typeof(NetRigidbody))]
    public class U3DMovable : NetComponent, IU3DInteractable
    {
        [Header("Movement")]
        [Tooltip("Allow pushing the object by walking forward into it.")]
        [SerializeField] private bool canPush = true;

        [Tooltip("Allow pulling the object by walking backward while engaged.")]
        [SerializeField] private bool canPull = true;

        [Tooltip("Higher values make this object harder to move. Adjusts this object's Rigidbody mass.")]
        [SerializeField] private float moveResistance = 5f;

        [Header("Rotation")]
        [Tooltip("Allow turning the object by walking around it while engaged. With Can Push and Can Pull both off, the object turns in place and can't be shoved or knocked over.")]
        [SerializeField] private bool canRotate = false;

        [Tooltip("Local-space axis the object rotates around. (0,1,0) turns it like a turntable as the player walks around it. (1,0,0) tips it as the player walks toward or away from it.")]
        [SerializeField] private Vector3 rotationAxis = Vector3.up;

        [Header("Interaction Settings")]
        [Tooltip("Maximum distance from the object before the drive auto-disengages.")]
        [SerializeField] private float maxMoveDistance = 5f;

        [Tooltip("When enabled, this object is permanently destroyed when it falls out of world bounds instead of respawning. Requires a U3DDestroyable component on this object.")]
        [SerializeField] private bool destroyOnOutOfBounds = false;

        [Header("Optional Label")]
        [Tooltip("Assign a U3DWorldspaceUI in your scene to show a label near this object. Edit the text on that object directly. At runtime the label tracks this object's position so it travels with it.")]
        public U3DWorldspaceUI labelUI;

        [Header("Events")]
        [Tooltip("Fired on EVERY player's machine when anyone starts moving this object.")]
        public UnityEvent OnMoveStart;

        [Tooltip("Fired on EVERY player's machine when movement of this object ends.")]
        public UnityEvent OnMoveEnd;

        [Tooltip("Fired on every machine when a moving object hits something.")]
        public UnityEvent OnImpact;

        [Tooltip("Fired on every machine when the object comes to rest after movement.")]
        public UnityEvent OnSleep;

        [Tooltip("Called when object is reset due to world bounds violation")]
        public UnityEvent OnWorldBoundsReset;

        [HideInInspector]
        [SerializeField] private float worldBoundsFloor = -50f;
        [HideInInspector]
        [SerializeField] private float worldBoundsRadius = 1000f;
        [HideInInspector]
        [SerializeField] private float boundsCheckInterval = 1f;

        /// <summary>
        /// Slack added to the contact test, on top of the player's own radius and the
        /// object's horizontal extent. The character controller stops the player a little
        /// short of a surface, so a test with no tolerance never passes.
        /// </summary>
        private const float ContactTolerance = 0.15f;

        /// <summary>
        /// Closer to the pivot than this, a small step is a large change of angle, so a
        /// player standing on the object would spin it. Turning pauses until they move out.
        /// </summary>
        private const float MinimumTurnRadius = 0.25f;

        /// <summary>
        /// The most an object can turn in one physics step, in degrees. A larger change
        /// means the player was moved, such as by a portal, rather than walked.
        /// </summary>
        private const float MaxTurnPerStep = 45f;

        private const float MinimumTipHeight = 0.5f;
        private const float MinimumMass = 0.1f;

        private NetRigidbody _motion;
        private Rigidbody _rb;
        private Collider _bodyCollider;
        private U3DGrabbable _grabbable;
        private bool _referencesCached;

        private Camera _playerCamera;
        private Transform _playerTransform;
        private U3DPlayerController _playerController;
        private CharacterController _playerCharacter;

        private bool _isInRange;
        private bool _isDriveActive;

        private bool _animPushing;
        private bool _animPulling;

        private Vector3 _lastPlayerPosition;
        private Vector3 _lastPlayerOffset;
        private bool _hasTurnReference;
        private float _tipHeight = MinimumTipHeight;

        private NetRigidbody.MotionState _lastMotionState = NetRigidbody.MotionState.Resting;
        private bool _labelHidden;
        private Coroutine _boundsCheckCoroutine;
        private bool _warnedAboutMissingDestroyable;

        private void Awake()
        {
            CacheReferences();
        }

        /// <summary>
        /// Called from Awake and again from OnNetSpawn, because Unity delays Awake on an
        /// object that is inactive when the scene starts and the session spawns it anyway.
        /// Only the first call does anything.
        /// </summary>
        private void CacheReferences()
        {
            if (_referencesCached) return;
            _referencesCached = true;

            _motion = GetComponent<NetRigidbody>();
            _rb = GetComponent<Rigidbody>();
            _bodyCollider = GetComponent<Collider>();
            _grabbable = GetComponent<U3DGrabbable>();
        }

        /// <summary>
        /// Update does not run while this object is hidden, so a move that started and
        /// ended in that time was never seen by TrackMotionState. A reveal during a move
        /// leaves the label to TrackMotionState, starting from the state the object is in.
        /// </summary>
        private void OnEnable()
        {
            if (!_labelHidden) return;

            if (_motion.State == NetRigidbody.MotionState.Resting) ShowLabel();
            else _lastMotionState = _motion.State;
        }

        private void Start()
        {
            FindPlayerComponents();
            ApplyResistanceToMass();
            LinkLabelUI();
            StartBoundsMonitoring();
        }

        protected override void OnNetSpawn()
        {
            CacheReferences();

            _lastMotionState = _motion.State;

            _motion.DriveBegan += HandleDriveBegan;
            _motion.DriveEnded += HandleDriveEnded;
            _motion.Resetting += HandleMotionResetting;
        }

        protected override void OnNetDespawn()
        {
            _motion.DriveBegan -= HandleDriveBegan;
            _motion.DriveEnded -= HandleDriveEnded;
            _motion.Resetting -= HandleMotionResetting;
        }

        /// <summary>
        /// Tell the assigned label to track this object's position from here on. The label
        /// is not reparented — it stays where the creator placed it in the hierarchy and
        /// simply follows this transform.
        /// </summary>
        private void LinkLabelUI()
        {
            if (labelUI == null) return;
            labelUI.BeginFollowing(transform);
        }

        private void Update()
        {
            UpdatePlayerProximity();
            TrackMotionState();

            if (_isDriveActive && !_isInRange) EndDrive();
        }

        /// <summary>
        /// The label is hidden while the object is moving and comes back when it has
        /// actually stopped, and coming to rest is what OnSleep means. Both are derived
        /// from the object's own motion state rather than sent, so they happen on every
        /// machine without a message.
        /// </summary>
        private void TrackMotionState()
        {
            NetRigidbody.MotionState state = _motion.State;
            if (state == _lastMotionState) return;

            bool wasMoving = _lastMotionState == NetRigidbody.MotionState.Free
                          || _lastMotionState == NetRigidbody.MotionState.Driven
                          || _lastMotionState == NetRigidbody.MotionState.Settling;

            _lastMotionState = state;

            if (state != NetRigidbody.MotionState.Resting || !wasMoving) return;

            ShowLabel();
            SharedEvent.Invoke(OnSleep);
        }

        // Movement

        /// <summary>
        /// Moves the object each physics step while the drive is active, using the player's
        /// actual movement direction rather than a fixed camera axis, so the object follows
        /// wherever the player walks.
        ///
        /// Push requires the player to be touching the object — without that the crate
        /// reaches full speed in one step, outruns the player and can be shoved from across
        /// the room. Pull requires only that the player stay within range, because the
        /// player walks away from the object to drag it; the tight contact test that push
        /// uses breaks for pull, where the distance increases by design.
        ///
        /// An object that turns but can't be pushed or pulled skips the movement half.
        /// </summary>
        private void FixedUpdate()
        {
            if (!_isDriveActive) return;
            if (_grabbable != null && _grabbable.IsGrabbed) return;
            if (_motion.State != NetRigidbody.MotionState.Driven) return;
            if (!_motion.HasAuthority) return;

            ApplyRotation();

            if (IsHeldInPlace) SetAnimationState(true, false);
            else ApplyMovement();
        }

        /// <summary>
        /// Whether this object stays where it is while driven, because neither kind of
        /// movement is allowed.
        /// </summary>
        private bool IsHeldInPlace => !canPush && !canPull;

        private Vector3 WorldRotationAxis => _rb.rotation * rotationAxis.normalized;

        private static bool IsMostlyVertical(Vector3 axis) => Mathf.Abs(axis.y) > 0.7f;

        /// <summary>
        /// Turns the object by how far the player has walked since the last physics step.
        ///
        /// Around an upright axis, the object turns by the same angle the player has moved
        /// around it. Around a level axis, it tips as if the player were pushing or pulling
        /// its top edge.
        /// </summary>
        private void ApplyRotation()
        {
            if (!canRotate || _playerTransform == null || rotationAxis == Vector3.zero) return;

            Vector3 playerPosition = _playerTransform.position;
            Vector3 offset = playerPosition - _rb.position;
            offset.y = 0f;

            Vector3 step = playerPosition - _lastPlayerPosition;
            Vector3 previousOffset = _lastPlayerOffset;
            bool hadReference = _hasTurnReference;

            _lastPlayerPosition = playerPosition;
            _lastPlayerOffset = offset;

            Vector3 axis = WorldRotationAxis;
            float angle;

            if (IsMostlyVertical(axis))
            {
                _hasTurnReference = offset.sqrMagnitude > MinimumTurnRadius * MinimumTurnRadius;
                if (!hadReference || !_hasTurnReference) return;

                angle = Vector3.SignedAngle(previousOffset, offset, Vector3.up) * Mathf.Sign(axis.y);
            }
            else
            {
                _hasTurnReference = true;
                if (!hadReference) return;

                step.y = 0f;
                Vector3 tipDirection = Vector3.Cross(axis, Vector3.up).normalized;
                angle = Vector3.Dot(step, tipDirection) / _tipHeight * Mathf.Rad2Deg;
            }

            if (Mathf.Abs(angle) > MaxTurnPerStep) return;

            if (!_rb.isKinematic)
                _rb.angularVelocity -= Vector3.Project(_rb.angularVelocity, axis);

            if (angle == 0f) return;

            _rb.MoveRotation(_rb.rotation * Quaternion.AngleAxis(angle, rotationAxis.normalized));
        }

        private void ApplyMovement()
        {
            if (_playerController == null || _playerCamera == null)
            {
                FindPlayerComponents();
                if (_playerController == null || _playerCamera == null) return;
            }

            if (!_playerController.IsMoving)
            {
                StopHorizontalMotion();
                SetAnimationState(true, false);
                return;
            }

            Vector3 playerVelocity = _playerCharacter != null
                ? _playerCharacter.velocity
                : Vector3.zero;

            Vector3 flatVelocity = new Vector3(playerVelocity.x, 0f, playerVelocity.z);
            if (flatVelocity.sqrMagnitude < 0.01f)
            {
                StopHorizontalMotion();
                SetAnimationState(true, false);
                return;
            }

            float playerSpeed = _playerController.CurrentSpeed;
            if (playerSpeed < 0.1f)
            {
                StopHorizontalMotion();
                SetAnimationState(true, false);
                return;
            }

            // Forward/backward is determined by projecting movement onto camera forward.
            Vector3 cameraForward = _playerCamera.transform.forward;
            cameraForward.y = 0f;
            if (cameraForward.sqrMagnitude < 0.01f)
            {
                StopHorizontalMotion();
                return;
            }
            cameraForward.Normalize();

            bool movingForward = Vector3.Dot(flatVelocity.normalized, cameraForward) > 0f;

            Vector3 moveVelocity = flatVelocity.normalized * playerSpeed;

            // On an object that also turns, walking around it only turns it. Only the part of
            // the player's movement toward or away from it pushes or pulls.
            if (canRotate && IsMostlyVertical(WorldRotationAxis))
            {
                Vector3 toObject = _rb.position - _playerTransform.position;
                toObject.y = 0f;
                toObject.Normalize();

                float approach = Vector3.Dot(moveVelocity, toObject);
                movingForward = approach >= -0.1f * playerSpeed;
                moveVelocity = toObject * (movingForward ? Mathf.Max(0f, approach) : approach);
            }

            if (movingForward)
            {
                if (!canPush)
                {
                    StopHorizontalMotion();
                    SetAnimationState(true, false);
                    return;
                }

                if (!IsTouchingPlayer())
                {
                    StopHorizontalMotion();
                    SetAnimationState(true, false);
                    return;
                }

                SetAnimationState(true, false);
            }
            else
            {
                if (!canPull)
                {
                    StopHorizontalMotion();
                    SetAnimationState(true, false);
                    return;
                }

                // Pull needs only max-distance proximity, which Update enforces by ending
                // the drive when the player leaves range. No touch contact required.
                SetAnimationState(false, true);
            }

            _rb.linearVelocity = new Vector3(moveVelocity.x, _rb.linearVelocity.y, moveVelocity.z);
        }

        /// <summary>
        /// Whether the player is close enough to the object to be pushing it rather than
        /// walking near it. Used for push only — pull uses the broader range check instead.
        ///
        /// Measured the way NetRigidbody's player clearance measures the same question:
        /// the player's own radius plus the object's horizontal extent plus a little
        /// tolerance, horizontally only, so standing on the crate is not touching it. A
        /// guessed distance cannot work — the character controller stops the player at a
        /// distance the controller decides, and a test tighter than that never passes.
        /// </summary>
        private bool IsTouchingPlayer()
        {
            if (_playerTransform == null || _bodyCollider == null) return false;

            float playerRadius = _playerCharacter != null ? _playerCharacter.radius : 0.5f;
            float threshold = playerRadius + ComputeHorizontalExtent() + ContactTolerance;

            Vector3 playerPosition = _playerTransform.position;
            Vector3 objectPosition = transform.position;

            float dx = playerPosition.x - objectPosition.x;
            float dz = playerPosition.z - objectPosition.z;

            return (dx * dx) + (dz * dz) <= threshold * threshold;
        }

        /// <summary>
        /// Half the object's width at its widest horizontal axis, so a long crate is
        /// reachable from its end rather than only from its centre.
        /// </summary>
        private float ComputeHorizontalExtent()
        {
            if (_bodyCollider == null) return 0f;

            Vector3 extents = _bodyCollider.bounds.extents;
            return Mathf.Max(extents.x, extents.z);
        }

        /// <summary>
        /// Stops the object where it is without leaving the driven state, so a player who
        /// pauses keeps hold of it. Vertical motion is untouched, so a crate pushed off a
        /// ledge still falls.
        /// </summary>
        private void StopHorizontalMotion()
        {
            if (_rb == null || _rb.isKinematic) return;

            Vector3 velocity = _rb.linearVelocity;
            if (velocity.x == 0f && velocity.z == 0f) return;

            _rb.linearVelocity = new Vector3(0f, velocity.y, 0f);
        }

        // Drive management

        /// <summary>
        /// Takes the object and begins driving it.
        ///
        /// Not refused when somebody else is already driving. A crate belongs to the world
        /// rather than to a hand, so it can be taken mid-drive the same way a grabbable can
        /// be taken from one — the claim arbitrates, and the previous driver's drive ends on
        /// their own machine when authority moves.
        /// </summary>
        private void StartDrive()
        {
            if (!CanStartDrive()) return;
            if (!Entity.RequestAuthority()) return;

            _isDriveActive = true;
            SetAnimationState(true, false);

            _hasTurnReference = false;
            if (_bodyCollider != null)
                _tipHeight = Mathf.Max(MinimumTipHeight, _bodyCollider.bounds.max.y - transform.position.y);

            _motion.Drive();

            // Drive makes the body dynamic. An object that stays in place must not be, or the
            // player's own capsule can shove it and knock it over.
            if (IsHeldInPlace && _motion.State == NetRigidbody.MotionState.Driven)
                _rb.isKinematic = true;
        }

        /// <summary>
        /// Ends the drive and hands the object to the world carrying whatever velocity it
        /// has, so it rolls on and settles rather than stopping dead. Every machine runs
        /// that tail itself from the release. An object held in place has no velocity to
        /// carry, so it settles where it is.
        ///
        /// A machine that cannot publish stops driving and changes nothing else. Resting
        /// the object here would freeze this copy while every other machine goes on moving
        /// it, with nothing on the wire to correct it.
        /// </summary>
        private void EndDrive()
        {
            if (!_isDriveActive) return;

            _isDriveActive = false;
            SetAnimationState(false, false);

            if (!IsLive || Entity == null || !_motion.HasAuthority) return;

            if (IsHeldInPlace)
                _motion.PublishRest(transform.position, transform.rotation);
            else
                _motion.ReleaseToWorld(_rb.linearVelocity, _rb.angularVelocity);
        }

        /// <summary>
        /// Someone has started driving this object, on every machine including the
        /// driver's, so a creator's start event reaches everybody from one place.
        /// </summary>
        private void HandleDriveBegan(NetRigidbody motion, PeerId driver)
        {
            HideLabel();
            SharedEvent.Invoke(OnMoveStart, cause: driver);
        }

        /// <summary>
        /// The drive has ended, however it ended — the driver letting go, a release
        /// landing, or authority moving elsewhere. Derived from the motion state rather
        /// than sent, so it cannot disagree with what the object is actually doing.
        /// </summary>
        private void HandleDriveEnded(NetRigidbody motion)
        {
            if (_isDriveActive)
            {
                _isDriveActive = false;
                SetAnimationState(false, false);
            }

            SharedEvent.Invoke(OnMoveEnd);
        }

        private void SetAnimationState(bool pushing, bool pulling)
        {
            if (pushing == _animPushing && pulling == _animPulling) return;
            _animPushing = pushing;
            _animPulling = pulling;
            if (_playerController == null) return;
            _playerController.SetPushingState(pushing);
            _playerController.SetPullingState(pulling);
        }

        // Labels

        private void HideLabel()
        {
            if (labelUI == null || _labelHidden) return;
            labelUI.gameObject.SetActive(false);
            _labelHidden = true;
        }

        private void ShowLabel()
        {
            if (labelUI == null || !_labelHidden) return;
            labelUI.gameObject.SetActive(true);
            _labelHidden = false;
        }

        // Proximity

        private void UpdatePlayerProximity()
        {
            if (_playerTransform == null)
            {
                FindPlayerComponents();
                return;
            }

            float distanceToPlayer = Vector3.Distance(transform.position, _playerTransform.position);
            _isInRange = distanceToPlayer <= maxMoveDistance;
        }

        private void FindPlayerComponents()
        {
            U3DPlayerController controller = U3DPlayerController.FindLocalPlayer();
            if (controller != null)
            {
                _playerTransform = controller.transform;
                _playerController = controller;
                _playerCamera = controller.GetComponentInChildren<Camera>();
                _playerCharacter = controller.CharacterController;
            }
            else
            {
                _playerTransform = null;
                _playerController = null;
                _playerCamera = null;
                _playerCharacter = null;
            }

            if (_playerCamera == null) _playerCamera = Camera.main;
        }

        // World bounds

        private void StartBoundsMonitoring()
        {
            if (_boundsCheckCoroutine == null)
                _boundsCheckCoroutine = StartCoroutine(MonitorWorldBounds());
        }

        private IEnumerator MonitorWorldBounds()
        {
            while (true)
            {
                yield return new WaitForSeconds(boundsCheckInterval);

                if (_grabbable != null && _grabbable.IsGrabbed) continue;
                if (!IsLive || Session == null || Entity == null) continue;

                if (Entity.IsOwned)
                {
                    if (!Entity.HasAuthority) continue;
                }
                else if (!Session.IsReporter)
                {
                    continue;
                }

                bool needsReset = transform.position.y < worldBoundsFloor
                    || Vector3.Distance(Vector3.zero, transform.position) > worldBoundsRadius;

                if (!needsReset) continue;

                if (destroyOnOutOfBounds)
                {
                    U3DDestroyable destroyable = GetComponent<U3DDestroyable>();
                    if (destroyable == null)
                    {
                        if (!_warnedAboutMissingDestroyable)
                        {
                            _warnedAboutMissingDestroyable = true;
                            Debug.LogWarning($"'{name}' has Destroy On Out Of Bounds switched on but no U3D Destroyable component, so it fell out of the world and cannot be removed or returned. Add U3D Destroyable to it, or switch Destroy On Out Of Bounds off.", this);
                        }
                        continue;
                    }

                    destroyable.RequestDestroy();
                    continue;
                }

                ResetToSpawn();
            }
        }

        /// <summary>
        /// Puts the object back where it started, on every machine, and reports a world
        /// bounds recovery. The reset itself lives on the motion component, which every
        /// object that can be sent home carries; what belongs here is this component's own
        /// creator event.
        /// </summary>
        // PORT: OnWorldBoundsReset fires only on the peer that performed the reset, unlike
        // OnMoveStart and OnSleep. Deriving it from a settle is not possible — a settle
        // after a reset and a settle after a push are the same message. F30
        public void ResetToSpawn()
        {
            if (!_motion.ResetToAuthored()) return;

            OnWorldBoundsReset?.Invoke();
        }

        /// <summary>
        /// The object is being sent home. Let go of it first, so an active drive is not
        /// still writing velocity into a body that is about to be placed.
        /// </summary>
        private void HandleMotionResetting(NetRigidbody motion)
        {
            if (_isDriveActive) EndDrive();
        }

        /// <summary>
        /// Ends the drive and stops the object where it is.
        /// </summary>
        public void StopMoving()
        {
            if (_isDriveActive) EndDrive();
        }

        private void OnCollisionEnter(Collision collision)
        {
            NetRigidbody.MotionState state = _motion.State;
            if (state != NetRigidbody.MotionState.Free && state != NetRigidbody.MotionState.Driven) return;
            if (collision.relativeVelocity.magnitude <= 1.5f) return;

            // Each machine works out hits on its own copy. The owner's is the one that counts.
            SharedEvent.Invoke(OnImpact, sender: Entity != null ? Entity.Owner : PeerId.None);
        }

        /// <summary>
        /// Apply Move Resistance value to Rigidbody mass. Called on Start and whenever the
        /// value changes in the Inspector.
        /// </summary>
        private void ApplyResistanceToMass()
        {
            if (_rb != null) _rb.mass = Mathf.Max(MinimumMass, moveResistance);
        }

        // IU3DInteractable

        public void OnInteract()
        {
            if (_isDriveActive) EndDrive();
            else StartDrive();
        }

        public void OnPlayerEnterRange() { }
        public void OnPlayerExitRange() { }

        public bool CanInteract()
        {
            if (_isDriveActive) return true;
            return CanStartDrive();
        }

        public string GetInteractionPrompt()
        {
            if (_grabbable != null && _grabbable.IsGrabbed) return "Cannot move while grabbed";
            if (_isDriveActive) return "Release";
            return "Move";
        }

        private bool CanStartDrive()
        {
            if (_grabbable != null && _grabbable.IsGrabbed) return false;
            if (!_isInRange) return false;
            if (!IsLive || Entity == null || Session == null) return false;
            return Entity.CanTake(Session.LocalPeer);
        }

        // Public API

        public bool IsDriveActive => _isDriveActive;
        public bool IsInRange => _isInRange;

        private void OnDestroy()
        {
            if (_boundsCheckCoroutine != null) StopCoroutine(_boundsCheckCoroutine);

            if (_isDriveActive && _playerController != null)
            {
                _playerController.SetPushingState(false);
                _playerController.SetPullingState(false);
            }
        }

        private void OnValidate()
        {
            if (moveResistance <= 0f)
                Debug.LogWarning("U3DMovable: Move Resistance should be greater than 0");

            if (maxMoveDistance <= 0f)
                Debug.LogWarning("U3DMovable: Max move distance should be positive");

            if (canRotate && rotationAxis == Vector3.zero)
                Debug.LogWarning("U3DMovable: Rotation Axis can't be zero");

            if (_rb == null) _rb = GetComponent<Rigidbody>();
            ApplyResistanceToMass();
        }
    }
}
