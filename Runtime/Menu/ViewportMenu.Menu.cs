using Nox.CCK.Nameplate;
using Nox.CCK.UI;
using Nox.CCK.Utils;
using Nox.Desktop.Runtime;
using Nox.UI;
using UnityEngine;
using Keys = Nox.CCK.Nameplate.Constants;

namespace Nox.Desktop.Menu {
	public partial class ViewportMenu : IMenuProvider, IRadialMenuProvider {
		private bool? _nameplateVisible;

		RectTransform IMenuProvider.Container
			=> Container;

		bool IMenuProvider.Active {
			get => ContainerParent != null && ContainerParent.activeSelf;
			set => ContainerParent?.SetActive(value);
		}

		RectTransform IRadialMenuProvider.Container
			=> RadialContainer;

		bool IRadialMenuProvider.Active {
			get => RadialContainerParent != null && RadialContainerParent.activeSelf;
			set => RadialContainerParent?.SetActive(value);
		}

		private bool IsRadialOpen
			=> RadialMenu != null && RadialMenu.Active;

		private void ToggleMenu() {
			if (_menu == null)
				return;

			_menu.Active = !_menu.Active;
			RefreshInputState();
		}

		private void RefreshInputState() {
			var standardOpen = _menu != null && _menu.Active;
			var radialOpen   = RadialMenu != null && RadialMenu.Active;
			var anyOpen      = standardOpen || radialOpen;

			if (radialOpen && !standardOpen) {
				Cursor.lockState = CursorLockMode.None;
				Cursor.visible   = false;
			} else {
				Cursor.lockState = anyOpen
					? CursorLockMode.None
					: CursorLockMode.Locked;
				Cursor.visible   = standardOpen;
			}

			if (ControllerLink != null)
				ControllerLink.canInput = !anyOpen;

			DesktopInput.SetMenuOpen(anyOpen);

			SyncNameplate(anyOpen);
		}

		private void SyncNameplate(bool visible) {
			if (_nameplateVisible == visible)
				return;

			var plate = _controller?.Nameplate;
			if (plate == null || !plate.IsAlive())
				return;

			_nameplateVisible = visible;
			plate.Set(Keys.VISIBLE, visible);
		}

		private void SetupRadialMenu(IRadialMenu radial) {
			if (radial is not Component component)
				return;

			var viewport = component.GetOrAddComponent<RadialViewportProvider>();
			viewport.center = RadialContainer;
			radial.Selection = viewport;
		}
	}
}
