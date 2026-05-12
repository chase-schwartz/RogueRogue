#if UNITY_SERVICES || STEAM_SERVICES
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Ignitives.MultiplayerEngine
{
    [RequireComponent(typeof(CharacterController))]
    [RequireComponent(typeof(PlayerInput))]
    public class ThirdPersonController : MonoBehaviour
    {
        [Header("Player")]
        [Tooltip("Move speed of the character in m/s")]
        public float MoveSpeed = 3.0f;

        [Tooltip("Sprint speed of the character in m/s")]
        public float SprintSpeed = 5.335f;

        [Tooltip("How fast the character turns to face movement direction")]
        [Range(0.0f, 0.3f)]
        public float RotationSmoothTime = 0.12f;

        [Tooltip("Acceleration and deceleration")]
        public float SpeedChangeRate = 10.0f;

        public AudioClip LandingAudioClip;
        public AudioClip[] FootstepAudioClips;
        [Range(0, 1)] public float FootstepAudioVolume = 0.5f;

        [Space(10)]
        [Tooltip("The height the player can jump")]
        public float JumpHeight = 1.2f;

        [Tooltip("The character uses its own gravity value. The engine default is -9.81f")]
        public float Gravity = -15.0f;

        [Space(10)]
        [Tooltip("Time required to pass before being able to jump again. Set to 0f to instantly jump again")]
        public float JumpTimeout = 0.50f;

        [Tooltip("Time required to pass before entering the fall state. Useful for walking down stairs")]
        public float FallTimeout = 0.15f;

        [Header("Player Grounded")]
        [Tooltip("If the character is grounded or not. Not part of the CharacterController built in grounded check")]
        public bool Grounded = true;

        [Tooltip("Useful for rough ground")]
        public float GroundedOffset = -0.14f;

        [Tooltip("The radius of the grounded check. Should match the radius of the CharacterController")]
        public float GroundedRadius = 0.28f;

        [Tooltip("What layers the character uses as ground")]
        public LayerMask GroundLayers;

        [Header("Cinemachine")]
        [Tooltip("The follow target set in the Cinemachine Virtual Camera that the camera will follow")]
        public GameObject CinemachineCameraTarget;

        [Tooltip("How far in degrees can you move the camera horizontally")]
        public CinemachineCamera cinemachineVirtualCamera;

        [Tooltip("How far in degrees can you move the camera up")]
        public float TopClamp = 80.0f;

        [Tooltip("How far in degrees can you move the camera down")]
        public float BottomClamp = -30.0f;

        [Tooltip("Additional degress to override the camera. Useful for fine tuning camera position when locked")]
        public float CameraAngleOverride = 0.0f;

        [Tooltip("For locking the camera position on all axis")]
        public bool LockCameraPosition = false;

        [Header("Look")]
        [SerializeField] private float mouseSensitivity = 0.12f;
        [SerializeField, Range(0.1f, 1f)] private float aimMouseSensitivityMultiplier = 0.6f;
        [SerializeField] private float gamepadLookSensitivity = 300f;

        [Header("ZOOOOOMM")]
        [SerializeField] private int zooooommCollisionDamage = 20;
        [SerializeField] private float zooooommCollisionCooldown = 0.5f;
        [SerializeField] private float zooooommMinHorizontalSpeed = 6f;
        [SerializeField] private float zooooommFloorNormalThreshold = 0.25f;
        [SerializeField] private float zooooommMinHitHeightAboveFeet = 0.35f;

        [Header("Movement FX")]
        [SerializeField] private GameObject highJumpEffectPrefab;
        [SerializeField] private GameObject highLandingEffectPrefab;
        [SerializeField] private float highJumpMultiplierThreshold = 1.5f;
        [SerializeField] private float landingAirTimeThreshold = 0.75f;
        [SerializeField] private float landingDownwardVelocityThreshold = -12f;
        [SerializeField] private float movementEffectLifetime = 2f;

        // cinemachine
        private float _cinemachineTargetYaw;
        private float _cinemachineTargetPitch;
        private float _recoilPitchRecoveryRemaining;
        private float _recoilPitchRecoveryRate = 1.25f;

        // player
        private float _speed;
        private float _animationBlend;
        private float _targetRotation = 0.0f;
        private float _rotationVelocity;
        private float _verticalVelocity;
        private float _terminalVelocity = 53.0f;
        private bool rotateOnMove = true;

        // timeout deltatime
        private float _jumpTimeoutDelta;
        private float _fallTimeoutDelta;

        // animation IDs
        private int _animIDSpeed;
        private int _animIDGrounded;
        private int _animIDJump;
        private int _animIDFreeFall;
        private int _animIDMotionSpeed;

        private PlayerInput _playerInput;
        private Animator _animator;
        private CharacterController _controller;
        private InputManager _input;
        private GameObject _mainCamera;
        private PlayerUpgradeState _upgradeState;
        private WeaponManager _weaponManager;

        private const float _threshold = 0.01f;

        private bool _hasAnimator;
        private bool cameraEnabledForOwner;
        private bool spectateFollowActive;
        private int _extraJumpsRemaining;
        private float nextZooooommCollisionDamageTime;
        private bool _headStartRootAnchorActive;
        private Vector3 _headStartRootAnchorPosition;
        private float _airborneTime;
        private float _maxAirborneDownwardVelocity;

        private bool IsCurrentDeviceMouse
        {
            get
            {
                return _playerInput.currentControlScheme == "KeyboardMouse";
            }
        }


        private void Awake()
        {
            // get a reference to our main camera
            if (_mainCamera == null)
            {
                _mainCamera = GameObject.FindGameObjectWithTag("MainCamera");
            }
        }

        private void Start()
        {
            SetCameraActiveForOwner(cameraEnabledForOwner);

            _cinemachineTargetYaw = CinemachineCameraTarget.transform.rotation.eulerAngles.y;

            _hasAnimator = TryGetComponent(out _animator);
            _controller = GetComponent<CharacterController>();
            _input = GetComponent<InputManager>();
            _playerInput = GetComponent<PlayerInput>();
            _upgradeState = GetComponent<PlayerUpgradeState>();
            _weaponManager = GetComponent<WeaponManager>();

            AssignAnimationIDs();

            // reset our timeouts on start
            _jumpTimeoutDelta = JumpTimeout;
            _fallTimeoutDelta = FallTimeout;
            _maxAirborneDownwardVelocity = 0f;
        }

        public void SetCameraActiveForOwner(bool isOwner)
        {
            cameraEnabledForOwner = isOwner;

            if (cinemachineVirtualCamera == null) return;

            if (isOwner && CinemachineCameraTarget != null)
            {
                if (!spectateFollowActive)
                {
                    cinemachineVirtualCamera.Follow = CinemachineCameraTarget.transform;
                }

                cinemachineVirtualCamera.transform.SetParent(null);
                cinemachineVirtualCamera.enabled = true;
            }
            else
            {
                cinemachineVirtualCamera.enabled = false;
            }
        }

        public void SetSpectateFollowTarget(Transform target)
        {
            if (cinemachineVirtualCamera == null || target == null) return;

            spectateFollowActive = true;
            cinemachineVirtualCamera.transform.SetParent(null);
            cinemachineVirtualCamera.Follow = target;
            cinemachineVirtualCamera.enabled = true;
        }

        public void RestoreCameraFollowTarget()
        {
            spectateFollowActive = false;
            if (cinemachineVirtualCamera == null || CinemachineCameraTarget == null) return;

            cinemachineVirtualCamera.Follow = CinemachineCameraTarget.transform;
            cinemachineVirtualCamera.transform.SetParent(null);
            cinemachineVirtualCamera.enabled = cameraEnabledForOwner;
        }

        public void ResetMovementState()
        {
            _speed = 0f;
            _animationBlend = 0f;
            _rotationVelocity = 0f;
            _verticalVelocity = 0f;
            _headStartRootAnchorActive = false;
            _jumpTimeoutDelta = JumpTimeout;
            _fallTimeoutDelta = FallTimeout;
        }

        public void ApplyRecoilAimKick(Vector2 recoilDelta, float recoveryScale = 0f, float recoveryRate = 1.25f)
        {
            if (!cameraEnabledForOwner || spectateFollowActive || LockCameraPosition) return;

            _cinemachineTargetYaw += recoilDelta.x;
            _cinemachineTargetPitch -= recoilDelta.y;
            if (recoilDelta.y > 0f && recoveryScale > 0f)
            {
                _recoilPitchRecoveryRemaining += recoilDelta.y * recoveryScale;
                _recoilPitchRecoveryRate = Mathf.Max(0f, recoveryRate);
            }
            _cinemachineTargetYaw = ClampAngle(_cinemachineTargetYaw, float.MinValue, float.MaxValue);
            _cinemachineTargetPitch = ClampAngle(_cinemachineTargetPitch, BottomClamp, TopClamp);

            if (CinemachineCameraTarget != null)
            {
                CinemachineCameraTarget.transform.rotation = Quaternion.Euler(_cinemachineTargetPitch + CameraAngleOverride,
                    _cinemachineTargetYaw, 0.0f);
            }
        }

        private void Update()
        {
            JumpAndGravity();
            GroundedCheck();
            Move();
        }

        private void LateUpdate()
        {
            CameraRotation();
        }

        private void AssignAnimationIDs()
        {
            _animIDSpeed = Animator.StringToHash("Speed");
            _animIDGrounded = Animator.StringToHash("Grounded");
            _animIDJump = Animator.StringToHash("Jump");
            _animIDFreeFall = Animator.StringToHash("FreeFall");
            _animIDMotionSpeed = Animator.StringToHash("MotionSpeed");
        }

        private void GroundedCheck()
        {
            bool wasGrounded = Grounded;

            // set sphere position, with offset
            Vector3 spherePosition = new Vector3(transform.position.x, transform.position.y - GroundedOffset,
                transform.position.z);
            Grounded = Physics.CheckSphere(spherePosition, GroundedRadius, GroundLayers,
                QueryTriggerInteraction.Ignore);

            TrackLandingFx(wasGrounded);

            // update animator if using character
            if (_hasAnimator)
            {
                _animator.SetBool(_animIDGrounded, Grounded);
            }
        }

        private void CameraRotation()
        {
            Vector2 lookDelta = _input.ConsumeLookDelta(IsCurrentDeviceMouse);

            // if there is an input and camera position is not fixed
            if (lookDelta.sqrMagnitude >= _threshold && !LockCameraPosition)
            {
                //Don't multiply mouse input by Time.deltaTime;
                float deltaTimeMultiplier = IsCurrentDeviceMouse ? 1.0f : Time.deltaTime;
                float sensitivity = IsCurrentDeviceMouse
                    ? mouseSensitivity * (_input.aim ? aimMouseSensitivityMultiplier : 1f)
                    : gamepadLookSensitivity;

                float lookPitchDelta = lookDelta.y * deltaTimeMultiplier * sensitivity;
                _cinemachineTargetYaw += lookDelta.x * deltaTimeMultiplier * sensitivity;
                _cinemachineTargetPitch += lookPitchDelta;
                if (lookPitchDelta > 0f)
                {
                    _recoilPitchRecoveryRemaining = Mathf.Max(0f, _recoilPitchRecoveryRemaining - lookPitchDelta);
                }
            }
            else if (_recoilPitchRecoveryRemaining > 0f && !LockCameraPosition)
            {
                float recoveryDelta = Mathf.Min(_recoilPitchRecoveryRemaining, _recoilPitchRecoveryRate * Time.deltaTime);
                _cinemachineTargetPitch += recoveryDelta;
                _recoilPitchRecoveryRemaining -= recoveryDelta;
            }

            // clamp our rotations so our values are limited 360 degrees
            _cinemachineTargetYaw = ClampAngle(_cinemachineTargetYaw, float.MinValue, float.MaxValue);
            _cinemachineTargetPitch = ClampAngle(_cinemachineTargetPitch, BottomClamp, TopClamp);

            // Cinemachine will follow this target
            CinemachineCameraTarget.transform.rotation = Quaternion.Euler(_cinemachineTargetPitch + CameraAngleOverride,
                _cinemachineTargetYaw, 0.0f);
        }

        private void Move()
        {
            bool movementRooted = IsHeadStartRooted;
            if (movementRooted)
            {
                EnsureHeadStartRootAnchor();
                transform.position = _headStartRootAnchorPosition;
                _speed = 0f;
                _animationBlend = 0f;

                if (_hasAnimator)
                {
                    _animator.SetFloat(_animIDSpeed, 0f);
                    _animator.SetFloat(_animIDMotionSpeed, 0f);
                }

                return;
            }

            ReleaseHeadStartRootAnchor();

            // set target speed based on move speed, sprint speed and if sprint is pressed
            float targetSpeed = _input.sprint ? EffectiveSprintSpeed : EffectiveMoveSpeed;

            // a simplistic acceleration and deceleration designed to be easy to remove, replace, or iterate upon

            // note: Vector2's == operator uses approximation so is not floating point error prone, and is cheaper than magnitude
            // if there is no input, set the target speed to 0
            if (_input.move == Vector2.zero) targetSpeed = 0.0f;

            // a reference to the players current horizontal velocity
            float currentHorizontalSpeed = new Vector3(_controller.velocity.x, 0.0f, _controller.velocity.z).magnitude;

            float speedOffset = 0.1f;
            float inputMagnitude = _input.analogMovement ? _input.move.magnitude : 1f;

            // accelerate or decelerate to target speed
            if (currentHorizontalSpeed < targetSpeed - speedOffset ||
                currentHorizontalSpeed > targetSpeed + speedOffset)
            {
                // creates curved result rather than a linear one giving a more organic speed change
                // note T in Lerp is clamped, so we don't need to clamp our speed
                _speed = Mathf.Lerp(currentHorizontalSpeed, targetSpeed * inputMagnitude,
                    Time.deltaTime * SpeedChangeRate);

                // round speed to 3 decimal places
                _speed = Mathf.Round(_speed * 1000f) / 1000f;
            }
            else
            {
                _speed = targetSpeed;
            }

            _animationBlend = Mathf.Lerp(_animationBlend, targetSpeed, Time.deltaTime * SpeedChangeRate);
            if (_animationBlend < 0.01f) _animationBlend = 0f;

            // normalise input direction
            Vector3 inputDirection = new Vector3(_input.move.x, 0.0f, _input.move.y).normalized;

            // note: Vector2's != operator uses approximation so is not floating point error prone, and is cheaper than magnitude
            // if there is a move input rotate player when the player is moving
            if (_input.move != Vector2.zero)
            {
                _targetRotation = Mathf.Atan2(inputDirection.x, inputDirection.z) * Mathf.Rad2Deg +
                                  _mainCamera.transform.eulerAngles.y;
                float rotation = Mathf.SmoothDampAngle(transform.eulerAngles.y, _targetRotation, ref _rotationVelocity,
                    RotationSmoothTime);

                if (rotateOnMove)
                {
                    // rotate to face input direction relative to camera position
                    transform.rotation = Quaternion.Euler(0.0f, rotation, 0.0f);
                }
            }


            Vector3 targetDirection = Quaternion.Euler(0.0f, _targetRotation, 0.0f) * Vector3.forward;

            // move the player
            _controller.Move(targetDirection.normalized * (_speed * Time.deltaTime) +
                             new Vector3(0.0f, _verticalVelocity, 0.0f) * Time.deltaTime);

            // update animator if using character
            if (_hasAnimator)
            {
                _animator.SetFloat(_animIDSpeed, _animationBlend);
                _animator.SetFloat(_animIDMotionSpeed, inputMagnitude);
            }
        }

        private void JumpAndGravity()
        {
            if (IsHeadStartRooted)
            {
                EnsureHeadStartRootAnchor();
                transform.position = _headStartRootAnchorPosition;
                _verticalVelocity = 0f;
                _input.jump = false;

                if (_hasAnimator)
                {
                    _animator.SetBool(_animIDJump, false);
                    _animator.SetBool(_animIDFreeFall, false);
                }

                return;
            }

            ReleaseHeadStartRootAnchor();

            bool appliedJumpThisFrame = false;

            if (Grounded)
            {
                // reset the fall timeout timer
                _fallTimeoutDelta = FallTimeout;

                // update animator if using character
                if (_hasAnimator)
                {
                    _animator.SetBool(_animIDJump, false);
                    _animator.SetBool(_animIDFreeFall, false);
                }

                // stop our velocity dropping infinitely when grounded
                if (_verticalVelocity < 0.0f)
                {
                    _verticalVelocity = -2f;
                }

                _extraJumpsRemaining = EffectiveExtraJumps;

                // Jump
                if (_input.jump && _jumpTimeoutDelta <= 0.0f)
                {
                    ApplyJumpVelocity();
                    appliedJumpThisFrame = true;
                    _input.jump = false;

                    // update animator if using character
                    if (_hasAnimator)
                    {
                        _animator.SetBool(_animIDJump, true);
                    }
                }

                // jump timeout
                if (_jumpTimeoutDelta >= 0.0f)
                {
                    _jumpTimeoutDelta -= Time.deltaTime;
                }
            }
            else
            {
                // reset the jump timeout timer
                _jumpTimeoutDelta = JumpTimeout;

                // fall timeout
                if (_fallTimeoutDelta >= 0.0f)
                {
                    _fallTimeoutDelta -= Time.deltaTime;
                }
                else
                {
                    // update animator if using character
                    if (_hasAnimator)
                    {
                        _animator.SetBool(_animIDFreeFall, true);
                    }
                }

                if (_input.jump)
                {
                    if (_extraJumpsRemaining > 0)
                    {
                        ApplyJumpVelocity();
                        appliedJumpThisFrame = true;
                        _extraJumpsRemaining--;

                        if (_hasAnimator)
                        {
                            _animator.SetBool(_animIDJump, true);
                            _animator.SetBool(_animIDFreeFall, false);
                        }
                    }

                    _input.jump = false;
                }
            }

            // apply gravity over time if under terminal (multiply by delta time twice to linearly speed up over time)
            if (!appliedJumpThisFrame && _verticalVelocity < _terminalVelocity)
            {
                _verticalVelocity += EffectiveGravity * Time.deltaTime;
            }
        }

        private void ApplyJumpVelocity()
        {
            _verticalVelocity = 0f;
            _verticalVelocity = Mathf.Sqrt(EffectiveJumpHeight * -2f * EffectiveGravity);
            TryPlayHighJumpEffect();
        }

        private void TrackLandingFx(bool wasGrounded)
        {
            if (!Grounded)
            {
                _airborneTime += Time.deltaTime;
                _maxAirborneDownwardVelocity = Mathf.Min(_maxAirborneDownwardVelocity, _verticalVelocity);
                return;
            }

            if (!wasGrounded && ShouldPlayLandingEffect())
            {
                SpawnMovementEffect(highLandingEffectPrefab);
            }

            _airborneTime = 0f;
            _maxAirborneDownwardVelocity = 0f;
        }

        private bool ShouldPlayLandingEffect()
        {
            return _airborneTime >= landingAirTimeThreshold ||
                   _maxAirborneDownwardVelocity <= landingDownwardVelocityThreshold;
        }

        private void TryPlayHighJumpEffect()
        {
            if (JumpHeight <= 0f) return;

            float jumpMultiplier = EffectiveJumpHeight / JumpHeight;
            if (jumpMultiplier < highJumpMultiplierThreshold) return;

            SpawnMovementEffect(highJumpEffectPrefab);
        }

        private void SpawnMovementEffect(GameObject effectPrefab)
        {
            if (!cameraEnabledForOwner) return;
            if (effectPrefab == null) return;

            GameObject effect = Instantiate(effectPrefab, transform.position, Quaternion.identity);
            foreach (ParticleSystem particleSystem in effect.GetComponentsInChildren<ParticleSystem>())
            {
                particleSystem.Play(true);
            }
            Destroy(effect, Mathf.Max(0.1f, movementEffectLifetime));
        }

        private void EnsureHeadStartRootAnchor()
        {
            if (_headStartRootAnchorActive) return;

            _headStartRootAnchorActive = true;
            _headStartRootAnchorPosition = transform.position;
        }

        private void ReleaseHeadStartRootAnchor()
        {
            _headStartRootAnchorActive = false;
        }

        private static float ClampAngle(float lfAngle, float lfMin, float lfMax)
        {
            if (lfAngle < -360f) lfAngle += 360f;
            if (lfAngle > 360f) lfAngle -= 360f;
            return Mathf.Clamp(lfAngle, lfMin, lfMax);
        }

        public void SetCameraRotateSensitivity(float value)
        {
            // Kept for compatibility with existing weapon code. Look sensitivity is now local-input driven.
        }

        public void SetRotateOnMove(bool value)
        {
            rotateOnMove = value;
        }

        private float EffectiveMoveSpeed => MoveSpeed * (_upgradeState != null ? _upgradeState.MoveSpeedMultiplierValue * _upgradeState.ZoomMoveSpeedMultiplierValue : 1f) * HeldWeaponMoveSpeedMultiplier;
        private float EffectiveSprintSpeed => SprintSpeed * (_upgradeState != null ? _upgradeState.SprintSpeedMultiplierValue * _upgradeState.ZoomMoveSpeedMultiplierValue : 1f) * HeldWeaponMoveSpeedMultiplier;
        private float EffectiveJumpHeight => JumpHeight * (_upgradeState != null ? _upgradeState.JumpHeightMultiplierValue : 1f);
        private float EffectiveGravity => Gravity * (_upgradeState != null ? _upgradeState.GravityMultiplierValue : 1f);
        private int EffectiveExtraJumps => _upgradeState != null ? _upgradeState.ExtraJumpsValue : 0;
        private bool IsHeadStartRooted => _upgradeState != null && _upgradeState.HeadStartRootedValue;
        private float HeldWeaponMoveSpeedMultiplier => _weaponManager != null && _weaponManager.shooterWeapon != null
            ? _weaponManager.shooterWeapon.HeldMoveSpeedMultiplier
            : 1f;

        private void OnControllerColliderHit(ControllerColliderHit hit)
        {
            if (!ShouldApplyZooooommCollisionDamage(hit)) return;

            nextZooooommCollisionDamageTime = Time.time + zooooommCollisionCooldown;

            HealthManager healthManager = GetComponent<HealthManager>();
            if (healthManager == null) return;

            healthManager.RequestZooooommSelfDamage(hit.point, zooooommCollisionDamage);
        }

        private bool ShouldApplyZooooommCollisionDamage(ControllerColliderHit hit)
        {
            if (_upgradeState == null || _upgradeState.ZoomMoveSpeedMultiplierValue <= 1f) return false;
            if (!enabled || Time.time < nextZooooommCollisionDamageTime) return false;
            if (hit.normal.y > zooooommFloorNormalThreshold) return false;
            if (_input == null || _input.move.sqrMagnitude <= 0.01f) return false;
            if (IsLowStepOrFloorSeamHit(hit)) return false;

            Vector3 horizontalVelocity = new Vector3(_controller.velocity.x, 0f, _controller.velocity.z);
            return horizontalVelocity.magnitude >= zooooommMinHorizontalSpeed;
        }

        private bool IsLowStepOrFloorSeamHit(ControllerColliderHit hit)
        {
            if (_controller == null) return false;

            float controllerBottom = transform.position.y + _controller.center.y - (_controller.height * 0.5f);
            float lowContactCutoff = controllerBottom + Mathf.Max(_controller.stepOffset + 0.05f, zooooommMinHitHeightAboveFeet);
            return hit.point.y <= lowContactCutoff;
        }

        private void OnDrawGizmosSelected()
        {
            Color transparentGreen = new Color(0.0f, 1.0f, 0.0f, 0.35f);
            Color transparentRed = new Color(1.0f, 0.0f, 0.0f, 0.35f);

            if (Grounded) Gizmos.color = transparentGreen;
            else Gizmos.color = transparentRed;

            // when selected, draw a gizmo in the position of, and matching radius of, the grounded collider
            Gizmos.DrawSphere(
                new Vector3(transform.position.x, transform.position.y - GroundedOffset, transform.position.z),
                GroundedRadius);
        }

        private void OnFootstep(AnimationEvent animationEvent)
        {
            if (animationEvent.animatorClipInfo.weight > 0.5f)
            {
                if (FootstepAudioClips.Length > 0)
                {
                    var index = Random.Range(0, FootstepAudioClips.Length);
                    AudioSource.PlayClipAtPoint(FootstepAudioClips[index], transform.TransformPoint(_controller.center), FootstepAudioVolume);
                }
            }
        }

        private void OnLand(AnimationEvent animationEvent)
        {
            if (animationEvent.animatorClipInfo.weight > 0.5f)
            {
                AudioSource.PlayClipAtPoint(LandingAudioClip, transform.TransformPoint(_controller.center), FootstepAudioVolume);
            }
        }
    }
}
#endif
