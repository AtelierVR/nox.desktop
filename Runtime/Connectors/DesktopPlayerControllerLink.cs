using Nox.Desktop.Runtime;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using Logger = Nox.CCK.Utils.Logger;

namespace Nox.Desktop.Connectors {
	public class DesktopPlayerControllerLink : MonoBehaviour {
		[Header("Player Reference")]
		public DesktopPlayer player;

		[Header("Input Settings")]
		[Tooltip("Movement deadzone to prevent drift")]
		public float movementDeadzone = 0.1f;

		[Tooltip("Turn deadzone to prevent drift")]
		public float turnDeadzone = 0.1f;

		[Tooltip("Mouse sensitivity for looking around")]
		public float mouseSensitivity = 0.5f;

		[Tooltip("Maximum look angle up/down")]
		public float maxLookAngle = 90f;

		[Tooltip("Mouse input deadzone")]
		public float mouseDeadzone = 0.1f;

		[Header("Auto Jump Settings")]
		[Tooltip("Delay between auto jumps after landing")]
		public float autoJumpDelay = 0.3f;

		[Header("Double Jump to Fly Settings")]
		[Tooltip("Time window to detect double jump")]
		public float doubleJumpWindow = 0.3f;

		[Tooltip("Enable double jump to fly feature")]
		public bool enableDoubleJumpToFly = true;

		// Private fields
		private float verticalRotation;
		private bool jumpPressed;
		private bool sprintPressed;
		private bool menuPressed;

		// Auto jump state variables
		private bool isAutoJumping;
		private bool wasGrounded = true;
		private float autoJumpTimer;

		// Double jump to fly variables
		private float lastJumpTime;
		private int jumpCount;

		public bool canInput = true;

		/// <summary>
		/// Whether the mouse may drive the player: no menu is open, and the window of the game has the focus.
		/// </summary>
		public bool CanPlay
			=> canInput && !DesktopInput.Blocked;

		/// <summary>
		/// Whether the mouse may turn the view: the player can play, and the cursor is still locked to the game.
		/// The editor releases the cursor as soon as the Game view loses the focus, which is what stops the camera
		/// from turning on the moves of the mouse made over another window.
		/// </summary>
		public bool CanLook
			=> CanPlay && Cursor.lockState == CursorLockMode.Locked;

		private void Start() {
			if (!player) {
				player = GetComponent<DesktopPlayer>();
				if (!player)
					Logger.LogError("No DesktopPlayer found!");
			}

			// The focus message is not sent at startup: start from what the window says.
			DesktopInput.SetFocused(Application.isFocused);

			// Lock cursor to center of screen for FPS-style look
			Cursor.lockState = CursorLockMode.Locked;

			// The camera keeps the rotation written in the scene until the mouse is moved vertically, which
			// leaves it looking into the head of the avatar: apply the look rotation once, so the view starts
			// level with the body.
			if (player && player.headCamera)
				player.headCamera.transform.localRotation = Quaternion.Euler(verticalRotation, 0f, 0f);
		}

		private void Update() {
			if (!player) return;

			DesktopInput.SetFocused(Application.isFocused);

#if UNITY_EDITOR
			var mouse = Mouse.current;
			if (CanPlay && Cursor.lockState != CursorLockMode.Locked
				&& mouse != null && mouse.leftButton.wasPressedThisFrame)
				Cursor.lockState = CursorLockMode.Locked;
#endif

			HandleMouseLook();
			HandleJumpInput();
			HandleCrouchInput();
			HandleSprintInput();
		}

		private void FixedUpdate() {
			if (!player) return;

			// Also apply movement in FixedUpdate for physics consistency like XRHandPlayerControllerLink
			var moveInput = GetMovementInput();
			player.Move(new Vector2(moveInput.x, moveInput.z), true, true);

			// Handle flying direction if flying
			if (player.IsFlying()) player.Fly(new Vector3(0, moveInput.y, 0));
		}

		private Vector3 GetMovementInput() {
			if (!CanPlay) return Vector3.zero;

			// Use the existing Keybindings.GetMovement() method
			var input = Keybindings.GetMovement();

			// Apply deadzone (sqrMagnitude avoids sqrt)
			if (input.sqrMagnitude < movementDeadzone * movementDeadzone)
				input = Vector3.zero;

			return input;
		}

		private void HandleMouseLook() {
			// Block mouse look if menu is open, if the window lost the focus, or if the cursor is not locked to
			// the game: the camera must not turn on a delta the mouse built while the game was not listening.
			if (!CanLook) return;

			// Get mouse input using new Input System
			var mouse = InputSystem.GetDevice<Mouse>();
			if (mouse == null) return;

			var mouseDelta = mouse.delta.ReadValue();

			// Apply deadzone to prevent micro-movements
			if (Mathf.Abs(mouseDelta.x) < mouseDeadzone)
				mouseDelta.x = 0f;

			if (Mathf.Abs(mouseDelta.y) < mouseDeadzone)
				mouseDelta.y = 0f;

			// Apply sensitivity
			mouseDelta *= mouseSensitivity;

			// Apply horizontal rotation to player
			if (Mathf.Abs(mouseDelta.x) > 0) {
				player.transform.Rotate(0, mouseDelta.x, 0, Space.Self);
			}

			// Apply vertical rotation to camera
			if (Mathf.Abs(mouseDelta.y) > 0) {
				verticalRotation -= mouseDelta.y;
				verticalRotation = Mathf.Clamp(verticalRotation, -maxLookAngle, maxLookAngle);
				player.headCamera.transform.localRotation = Quaternion.Euler(verticalRotation, 0, 0);
			}
		}

		private void HandleJumpInput() {
			// Block jump input if menu is open, or the window lost the focus
			if (!CanPlay) return;

			var jumpCurrentlyPressed = Keybindings.IsPressed("jump");
			var isGrounded = player.IsGrounded();
			if (jumpCurrentlyPressed && !jumpPressed) {
				if (enableDoubleJumpToFly) {
					var timeSinceLastJump = Time.time - lastJumpTime;

					if (player.IsFlying()) {
						// If already flying, check for double jump to disable flying
						if (jumpCount == 1 && timeSinceLastJump <= doubleJumpWindow) {
							// Double jump while flying - disable flying
							player.ToggleFlying();
							jumpCount = 0;
							isAutoJumping = false;
						} else {
							// First jump while flying - just track it
							jumpCount = 1;
							lastJumpTime = Time.time;
						}
					} else {
						// Not flying - normal double jump to fly logic
						if (jumpCount == 0 || (isGrounded && timeSinceLastJump > doubleJumpWindow)) {
							// First jump or grounded reset
							player.Jump();
							jumpCount = 1;
							lastJumpTime = Time.time;
							isAutoJumping = true;
							autoJumpTimer = 0f;
						} else if (jumpCount == 1 && timeSinceLastJump <= doubleJumpWindow && !isGrounded) {
							// Second jump within window while in air - enable flying
							player.ToggleFlying();
							jumpCount = 2;
							isAutoJumping = false; // Stop auto jumping when flying
						}
					}
				} else {
					// Normal jump when double jump disabled
					player.Jump();
					isAutoJumping = true;
					autoJumpTimer = 0f;
				}
			}

			// Reset auto jumping when jump key is released
			if (!jumpCurrentlyPressed && jumpPressed) {
				isAutoJumping = false;
				autoJumpTimer = 0f;
			}

			// If the player is grounded, start delay for auto jump
			if (isGrounded && isAutoJumping && !player.IsFlying())
				autoJumpTimer += Time.deltaTime;

			// If the player is grounded and auto jump timer has elapsed, perform an auto jump
			if (isGrounded && isAutoJumping && autoJumpTimer >= autoJumpDelay && !player.IsFlying()) {
				player.Jump();
				autoJumpTimer = 0f;
			} // Reset jump count when grounded and disable flying if touching ground

			if (isGrounded && !wasGrounded) {
				jumpCount = 0;
				// Disable flying when touching ground
				if (player.IsFlying()) {
					player.ToggleFlying();
					isAutoJumping = false;
				}
			}

			jumpPressed = jumpCurrentlyPressed;
			wasGrounded = isGrounded;
		}

		private void HandleCrouchInput() {
			// Block crouch input if menu is open, or the window lost the focus
			if (!CanPlay) return;

			var crouchPressed = Keybindings.IsPressed("crouch");
			// Only crouch if not flying
			if (!player.IsFlying())
				player.SetCrouching(crouchPressed);
		}

		private void HandleSprintInput() {
			// Block sprint input if menu is open, or the window lost the focus
			if (!CanPlay) return;

			var sprintCurrentlyPressed = Keybindings.IsPressed("sprint");
			player.SetSprinting(sprintCurrentlyPressed);
			sprintPressed = sprintCurrentlyPressed;
		}

		/// <summary>
		/// Check if an InputField (or similar text input component) is currently selected
		/// </summary>
		private bool IsInputFieldSelected() {
			// Check if EventSystem exists
			if (EventSystem.current == null) return false;

			// Get the currently selected GameObject
			var selectedObject = EventSystem.current.currentSelectedGameObject;
			if (selectedObject == null) return false;

			// Check if it's an InputField
			var inputField = selectedObject.GetComponent<InputField>();
			if (inputField != null && inputField.isFocused) return true;

			// Check for TextMeshPro InputField (if using TMP) using reflection to avoid dependency
			var tmpInputField = selectedObject.GetComponent("TMPro.TMP_InputField");
			if (tmpInputField != null) {
				var isFocusedProperty = tmpInputField.GetType().GetProperty("isFocused");
				if (isFocusedProperty != null && (bool)isFocusedProperty.GetValue(tmpInputField)) return true;
			}

			return false;
		}

		private void OnApplicationFocus(bool hasFocus) {
			DesktopInput.SetFocused(hasFocus);

#if !UNITY_EDITOR
			if (hasFocus && CanPlay)
				Cursor.lockState = CursorLockMode.Locked;
#endif
		}
	}
}
