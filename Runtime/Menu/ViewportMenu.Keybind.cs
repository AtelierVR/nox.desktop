using UnityEngine;

namespace Nox.Desktop.Menu {
	public partial class ViewportMenu {
		private bool _mainDown;
		private float _mainDownTime;
		private bool _longPressFired;
		private bool _suppressToggle;
		private bool _radialWasOpen;

		private void UpdateInput() {
			SyncNameplate(_menu != null && _menu.Active || IsRadialOpen);

			var isOpen = IsRadialOpen;
			if (isOpen != _radialWasOpen) {
				_radialWasOpen = isOpen;
				RefreshInputState();
			}

			if (!_mainDown || _longPressFired)
				return;

			if (Time.time - _mainDownTime >= LongPressDuration)
				OpenRadial();
		}

		private void OnKey(string key, float @new, float old) {
			if (key != "main")
				return;

			if (@new > 0.5f && old <= 0.5f) {
				if (IsRadialOpen) {
					_suppressToggle = true;
					CloseRadial();
					return;
				}

				_suppressToggle = false;
				_mainDown       = true;
				_mainDownTime   = Time.time;
				_longPressFired = false;
			} else if (@new <= 0.5f && old > 0.5f) {
				_mainDown = false;

				if (_suppressToggle) {
					_suppressToggle = false;
					return;
				}

				if (_longPressFired) {
					_longPressFired = false;
					return;
				}

				ToggleMenu();
			}
		}

		private void OpenRadial() {
			if (RadialMenu == null)
				return;

			if (_menu != null && _menu.Active)
				return;

			_longPressFired   = true;
			RadialMenu.Active = true;
			RefreshInputState();
		}

		private void CloseRadial() {
			if (RadialMenu == null)
				return;

			RadialMenu.Active = false;
			RefreshInputState();
		}
	}
}
