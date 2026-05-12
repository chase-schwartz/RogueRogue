using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Ignitives.MultiplayerEngine
{
	public class InputManager : MonoBehaviour
	{
		[Header("Character Input Values")]
		public Vector2 move;
		public Vector2 look;
		public bool jump;
		public bool sprint;
		public bool interact;
		public bool aim;
		public bool action;
		public bool reload;
		private bool interactPressedThisFrame;

#if ENABLE_INPUT_SYSTEM
		private PlayerInput playerInput;
		private InputAction interactAction;
#endif

        [Header("Movement Settings")]
		public bool analogMovement;

		[Header("Mouse Cursor Settings")]
		public bool cursorLocked = true;
		public bool cursorInputForLook = true;

#if ENABLE_INPUT_SYSTEM
		private void Awake()
		{
			playerInput = GetComponent<PlayerInput>();
			interactAction = playerInput != null ? playerInput.actions.FindAction("Interact", false) : null;
		}

		private void Update()
		{
			PollInteractAction();
		}

		private void PollInteractAction()
		{
			if (interactAction == null) return;

			bool actionIsPressed = interactAction.IsPressed();
			if (actionIsPressed == interact) return;

			InteractInput(actionIsPressed);
		}

		public void OnMove(InputValue value)
		{
			MoveInput(value.Get<Vector2>());
		}

		public void OnLook(InputValue value)
		{
			if(cursorInputForLook)
			{
				LookInput(value.Get<Vector2>());
			}
			else
			{
				ClearLookInput();
			}
		}

		public void OnJump(InputValue value)
		{
			JumpInput(value.isPressed);
		}

		public void OnSprint(InputValue value)
		{
			SprintInput(value.isPressed);
		}

		public void OnInteract(InputValue value)
		{
			InteractInput(value.isPressed);
		}
		public void OnAim(InputValue value)
		{
			aim = value.isPressed;
		}
		public void OnAction(InputValue value)
		{
			action = value.isPressed;
        }
		public void OnReload(InputValue value)
		{
			reload = value.isPressed;
        }
#endif


        public void MoveInput(Vector2 newMoveDirection)
		{
			move = newMoveDirection;
		} 

		public void LookInput(Vector2 newLookDirection)
		{
			look = newLookDirection;
		}

		public Vector2 ConsumeLookDelta(bool isMouse)
		{
			Vector2 lookDelta = look;

			if (isMouse)
			{
				look = Vector2.zero;
			}

			return lookDelta;
		}

		public void ClearLookInput()
		{
			look = Vector2.zero;
		}

		public void SetGameplayCursorState()
		{
			cursorLocked = true;
			cursorInputForLook = true;
			ClearLookInput();
			SetCursorState(cursorLocked);
		}

		public void JumpInput(bool newJumpState)
		{
			jump = newJumpState;
		}

		public void SprintInput(bool newSprintState)
		{
			sprint = newSprintState;
		}

		public void InteractInput(bool newInteractState)
		{
			if (newInteractState && !interact)
			{
				interactPressedThisFrame = true;
			}

			interact = newInteractState;
        }

		public bool ConsumeInteractPressedThisFrame()
		{
			if (!interactPressedThisFrame) return false;

			interactPressedThisFrame = false;
			return true;
		}

		public void ClearInteractInput()
		{
			interact = false;
			interactPressedThisFrame = false;
		}

        public void AimInput(bool newAimState)
		{
			aim = newAimState;
        }
		public void ActionInput(bool newActionState)
        {
			action = newActionState;
        }
		public void ReloadInput(bool newReloadState)
        {
			reload = newReloadState;
        }

        private void OnApplicationFocus(bool hasFocus)
		{
			SetCursorState(cursorLocked);
		}

		private void SetCursorState(bool newState)
		{
			Cursor.visible = !newState;
			Cursor.lockState = newState ? CursorLockMode.Locked : CursorLockMode.None;
		}
	}
	
}
