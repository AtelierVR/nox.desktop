using System.Threading;
using Cysharp.Threading.Tasks;
using Nox.Desktop.Connectors;
using Nox.Desktop.Runtime;
using Nox.UI;
using UnityEngine;
using Logger = Nox.CCK.Utils.Logger;

namespace Nox.Desktop.Menu {
	[AddComponentMenu("Nox/Desktop/Menu/Viewport Menu")]
	public partial class ViewportMenu : MonoBehaviour {
		[Header("Standard Menu")]
		public RectTransform Container;
		public GameObject ContainerParent;

		[Header("Radial Menu")]
		public IRadialMenu RadialMenu;
		public RectTransform RadialContainer;
		public GameObject RadialContainerParent;

		[Header("Input")]
		public DesktopPlayerControllerLink ControllerLink;
		public float LongPressDuration = 0.4f;

		[Header("Links")]
		[SerializeField] private DesktopController _controller;

		private IMenu _menu;

		public IMenu Menu
			=> _menu;

		public async UniTask<bool> Generate(CancellationToken cancellationToken = default) {
			if (Container != null) {
				_menu = await Client.UiAPI.Make(this, cancellationToken);

				if (_menu == null)
					Logger.LogError("Failed to create menu");
				else
					_menu.Active = false;
			}

			if (RadialContainer != null) {
				RadialMenu = await Client.UiAPI.MakeRadial(this, cancellationToken);

				if (RadialMenu == null) {
					Logger.LogError("Failed to create radial menu");
				} else {
					SetupRadialMenu(RadialMenu);
					RadialMenu.Active = false;
				}
			}

			Keybindings.KeyEvent.AddListener(OnKey);

			return true;
		}

		public void Dispose() {
			Keybindings.KeyEvent.RemoveListener(OnKey);
			_menu?.Dispose();
			_menu = null;
			RadialMenu?.Dispose();
			RadialMenu = null;
			ReleaseCamera();
		}

		private void Update() {
			UpdateCamera();
			UpdateInput();
		}
	}
}
