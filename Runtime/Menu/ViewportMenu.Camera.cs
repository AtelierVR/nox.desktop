using System;
using Nox.Camera;
using Nox.CCK.Camera;
using Nox.CCK.Language;
using Nox.CCK.Sources;
using Nox.CCK.Utils;
using Nox.Desktop.Runtime;
using UnityEngine;
using UnityEngine.Events;

namespace Nox.Desktop.Menu {
	public partial class ViewportMenu : ICameraMenu, ICameraDetails, ICameraLens {
		[Header("Camera")]
		[SerializeField, Tooltip("Camera the camera page renders through.")]
		private UnityEngine.Camera _cameraView;

		[SerializeField, Tooltip("Player the camera view follows. Defaults to the player of the controller.")]
		private DesktopPlayer _player;

		[SerializeField, Tooltip("Width of the texture the camera view renders into.")]
		private int _cameraWidth = 1280;

		[SerializeField, Tooltip("Height of the texture the camera view renders into.")]
		private int _cameraHeight = 720;

		private readonly CameraTexture _cameraTexture = new();

		private readonly UnityEvent<bool> _enabledChanged = new();

		private readonly UnityEvent<ICameraDetails> _detailsChanged = new();

		private bool _cameraEnabled;

		private float? _nearClipPlane;

		private string _cameraProfile = CameraOrientation.Behind.Value;

		private DesktopPlayer Player
			=> _player != null
				? _player
				: _player = _controller != null ? _controller.player : null;

		private UnityEngine.Camera HeadCamera
			=> Player != null && Player.headCamera != null
				? Player.headCamera
				: UnityEngine.Camera.main;

		string ICamera.Id
			=> CameraIds.Menu;

		Language ICameraDetails.Name
			=> Language.Literal("Menu");

		ResourceTextureSource ICameraDetails.Icon
			=> "ui:icons/camera_menu.png";

		UnityEngine.Camera ICamera.Camera
			=> _cameraView;

		RenderTexture ICamera.Texture
			=> _cameraTexture.Texture;

		bool ICamera.Enabled {
			get => _cameraEnabled;
			set {
				if (_cameraEnabled == value)
					return;

				_cameraEnabled = value;
				_enabledChanged.Invoke(value);
			}
		}

		UnityEvent<RenderTexture> ICamera.TextureChanged
			=> _cameraTexture.Changed;

		UnityEvent<RenderTexture> ICamera.TextureRendered
			=> _cameraTexture.Rendered;

		UnityEvent<bool> ICamera.EnabledChanged
			=> _enabledChanged;

		UnityEvent<ICameraDetails> ICameraDetails.OnDetailsChanged
			=> _detailsChanged;

		string[] ICameraProfile.Profiles
			=> new[] { CameraOrientation.Behind.Value };

		string ICameraProfile.CurrentProfile {
			get => _cameraProfile;
			set => _cameraProfile = value;
		}

		Transform ICameraMenu.Frame
			=> transform;

		float ICameraLens.FieldOfView {
			get => CameraLens.FieldOfView(_cameraView);
			set => CameraLens.SetFieldOfView(_cameraView, value);
		}

		bool ICameraLens.Physical {
			get => CameraLens.Physical(_cameraView);
			set => CameraLens.SetPhysical(_cameraView, value);
		}

		float ICameraLens.Iso {
			get => CameraLens.Iso(_cameraView);
			set => CameraLens.SetIso(_cameraView, value);
		}

		float ICameraLens.Aperture {
			get => CameraLens.Aperture(_cameraView);
			set => CameraLens.SetAperture(_cameraView, value);
		}

		float ICameraLens.Shutter {
			get => CameraLens.Shutter(_cameraView);
			set => CameraLens.SetShutter(_cameraView, value);
		}

		float ICameraLens.Focus {
			get => CameraLens.Focus(_cameraView);
			set => CameraLens.SetFocus(_cameraView, value);
		}

		float ICameraLens.Focal {
			get => CameraLens.Focal(_cameraView);
			set => CameraLens.SetFocal(_cameraView, value);
		}

		float ICameraLens.Near {
			get => CameraLens.Near(_cameraView);
			set {
				_nearClipPlane = value;
				CameraLens.SetNear(_cameraView, value);
			}
		}

		float ICameraLens.Far {
			get => CameraLens.Far(_cameraView);
			set => CameraLens.SetFar(_cameraView, value);
		}

		float ICameraLens.SensorWidth {
			get => CameraLens.SensorWidth(_cameraView);
			set => CameraLens.SetSensorWidth(_cameraView, value);
		}

		float ICameraLens.SensorHeight {
			get => CameraLens.SensorHeight(_cameraView);
			set => CameraLens.SetSensorHeight(_cameraView, value);
		}

		private void UpdateCamera() {
			var head = HeadCamera;

			if (head != null && _cameraView != null) {
				Follow(head);
				_cameraView.nearClipPlane = _nearClipPlane ?? head.nearClipPlane;
			}

			var path = _menu != null && _menu.Active && _menu.Tabs != null && _menu.Tabs.Length > 0
				? _menu.Tabs[0]?.Context?.Path
				: null;

			var page     = string.Equals(path, CameraPages.Camera, StringComparison.OrdinalIgnoreCase);
			var recorded = CameraRecording.IsRecording(((ICamera)this).Id);

			((ICamera)this).Enabled = page || recorded;
		}

		private void OnEnable() {
			BeforeRender.Subscribe(RenderCamera, BeforeRenderPhase.Draw);
			CameraChop.RegisterCamera(_cameraView);
		}

		private void OnDisable() {
			BeforeRender.Unsubscribe(RenderCamera);
			CameraChop.UnregisterCamera(_cameraView);
		}

		/// <summary>
		/// Draws the preview from the frame itself rather than from <see cref="UpdateCamera"/>: the controller turns the
		/// head after <c>Update</c> and the avatar rig places it after <c>LateUpdate</c>, so rendering there showed the
		/// pose of the previous frame. <see cref="Application.onBeforeRender"/> runs once the transforms of the frame
		/// are final, right before the cameras draw it.
		/// </summary>
		private void RenderCamera() {
			if (!_cameraEnabled || _cameraView == null)
				return;

			var head = HeadCamera;

			if (head == null)
				return;

			Follow(head);

			_cameraTexture.Ensure(_cameraWidth, _cameraHeight);
			_cameraTexture.Render(_cameraView);
		}

		/// <summary>
		/// The view is a child of the head camera: keeping its local pose at the origin makes it follow the head
		/// exactly, whatever the controller and the avatar rig write on that head after this update. Copying the world
		/// pose instead only held for the instant it was written, so the view drifted every time the head turned.
		/// </summary>
		private void Follow(UnityEngine.Camera head) {
			var view = _cameraView.transform;

			if (view.parent == head.transform) {
				view.localPosition = Vector3.zero;
				view.localRotation = Quaternion.identity;

				return;
			}

			view.SetPositionAndRotation(head.transform.position, head.transform.rotation);
		}

		private void ReleaseCamera()
			=> _cameraTexture.Release();
	}
}
