using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Cysharp.Threading.Tasks;
using Nox.Avatars;
using Nox.Avatars.Parameters;
using Nox.Avatars.Players;
using Nox.Avatars.Scale;
using Nox.Assets;
using Nox.CCK.Mods.Events;
using Nox.CCK.Network.Assets;
using Nox.CCK.Utils;
using Nox.Desktop.Runtime;
using Nox.Network.Assets;
using Nox.Users;
using UnityEngine;
using UnityEngine.Events;
using Logger = Nox.CCK.Utils.Logger;

namespace Nox.Desktop.Connectors {
	public class AvatarLoaderConnector : MonoBehaviour {
		public DesktopController Controller;

		/// <summary>
		/// Raised when the avatar of this connector is replaced and its descriptor is ready to be read.
		/// Lets the connectors that follow the avatar rebind without waiting for the mod event pipeline.
		/// </summary>
		public readonly UnityEvent<IRuntimeAvatar> AvatarChanged = new();

		private IRuntimeAvatar _runtime;
		private CancellationTokenSource _context;
		private EventSubscription _onUserUpdate;
		private Dictionary<string, object> _parameters;

		private void Awake()
			=> _parameters = new Dictionary<string, object> {
				["source"] = Controller,
				["desktop"] = true,
				["local"] = true
			};

		public void StartUserTracking()
			=> _onUserUpdate = Client.CoreAPI.EventAPI.Subscribe("user_update", OnUserUpdate);


		/// <summary>
		/// Releases the connector and completes once its avatar is really gone: disposing an avatar writes
		/// its last values, and the table they go to is unloaded with the mods right after.
		/// </summary>
		public UniTask Dispose() {
			Client.CoreAPI.EventAPI.Unsubscribe(_onUserUpdate);
			_onUserUpdate = null;

			_context?.Cancel();
			_context?.Dispose();
			_context = null;

			var runtime = _runtime;
			_runtime = null;

			return runtime != null
				? runtime.Dispose()
				: UniTask.CompletedTask;
		}

		public IRuntimeAvatar GetAvatar()
			=> _runtime;

		private void OnUserUpdate(EventData context) {
			if (!context.TryGet(0, out ICurrentUser user) || user == null)
				return;
			LoadAvatarFromUser(user);
		}

		public void LoadAvatarFromUser(ICurrentUser user) {
			if (user?.Avatar.IsValid() != true) {
				LoadSavedAvatar();
				return;
			}

			// A user update (presence, display, ...) must not reload the avatar when the announced
			// identifier is already the one loaded.
			if (_runtime != null && user.Avatar.Equals(_runtime.Identifier))
				return;

			SetAvatar(user.Avatar).Forget();
		}

		/// <summary>
		/// Avatar kept in the configuration by the avatar mod: without a session there is no account to read,
		/// and the local player would otherwise keep the loading avatar.
		/// </summary>
		private void LoadSavedAvatar() {
			var config = Config.Load();
			var raw = config.Get<string>(new[] { "avatar", "id" });

			if (string.IsNullOrEmpty(raw))
				return;

			var identifier = Identifier.Parse(raw);
			if (!identifier.IsValid())
				return;

			if (_runtime != null && identifier.Equals(_runtime.Identifier))
				return;

			SetAvatar(identifier, cachedHash: config.Get<string>(new[] { "avatar", "hash" })).Forget();
		}

		public async UniTask<bool> SetAvatar(IRuntimeAvatar runtime) {
			Logger.LogDebug("Setting avatar for DesktopController");

			if (!this || !gameObject) {
				Logger.LogError("AvatarLoaderConnector has been destroyed, cannot set avatar");
				return false;
			}

			if (runtime == _runtime)
				return true;

			var old = _runtime;
			_runtime = runtime;

			if (_runtime == null) {
				Logger.LogWarning("Setting avatar to null, removing current avatar.");
				_runtime = old;
				return false;
			}

			var descriptor = _runtime.Descriptor;
			if (descriptor == null) {
				Logger.LogError("Avatar descriptor is null, cannot set avatar.");
				_runtime = old;
				return false;
			}

			var root = descriptor.Anchor;
			if (!root) {
				Logger.LogError("Avatar descriptor root is null, cannot set avatar.");
				_runtime = old;
				return false;
			}

			root.name += $" {runtime.Identifier.ToString()} Desktop";

			if (old != null)
				await old.Dispose();

			if (!this)
				return false;

			Logger.LogDebug($"Attaching avatar to {runtime.Descriptor}", runtime.Descriptor.Anchor);
			root.transform.SetParent(transform, false);
			root.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);

			Controller.ResolveEyes();

			var scaleModule = _runtime.Descriptor.GetModules<IScaleAvatarModule>().FirstOrDefault();
			Controller.player.minMaxHeight = new Vector2(
				Controller.player.minMaxHeight.x,
				scaleModule?.Height ?? 1.7f
			);

			var parameterModule = _runtime.Descriptor
				?.GetModules<IParameterModule>()
				.FirstOrDefault();

			if (parameterModule == null) {
				Logger.LogWarning("Avatar has no parameter module, cannot configure tracking parameters.");
				root.SetActive(true);
				AvatarChanged.Invoke(_runtime);
				Client.CoreAPI.EventAPI.Emit("controller_avatar_changed", this, _runtime);
				return true;
			}

			var animator = _runtime.Descriptor?.Animator;
			if (animator && !animator.runtimeAnimatorController) {
				Logger.LogDebug("Waiting for Animator to be ready...");
				await UniTask.WaitUntil(() => animator.runtimeAnimatorController);
			}

			var parameters = parameterModule.GetParameters() ?? Array.Empty<IParameter>();
			foreach (var param in parameters)
				switch (param.Name) {
					case "Rig/Ik/Head/Target":
					case "Tracking/LeftHand/Active":
					case "Tracking/RightHand/Active":
					case "Tracking/LeftFoot/Active":
					case "Tracking/RightFoot/Active":
					case "Tracking/RightToes/Active":
					case "Tracking/LeftToes/Active":
						param.Value = false;
						break;

					case "Rig/Ik/Spine/PositionWeight":
					case "Rig/Ik/Spine/HintWeight":
						param.Value = 0f;
						break;

					case "Tracking/Head/Active":
					case "IsLocal":
						param.Value = true;
						break;
				}

			root.SetActive(true);
			AvatarChanged.Invoke(_runtime);
			Client.CoreAPI.EventAPI.Emit("controller_avatar_changed", this, _runtime);
			return true;
		}

		public async UniTask<IRuntimeAvatar> SetAvatar(
			Identifier identifier,
			Action<string, float> onProgress = null,
			bool forceReload = false,
			string cachedHash = null
		) {
			Logger.LogDebug($"Loading avatar for identifier {identifier.ToString() ?? "null"}");

			if (!this || !gameObject)
				return null;

			var playerAvatar = Client.SessionAPI.TryGet(Client.SessionAPI.Current, out var session)
				? session.LocalPlayer as ILocalPlayerAvatar
				: null;

			if (!identifier.IsValid()) {
				Logger.LogWarning($"Invalid avatar identifier: {identifier.ToString() ?? "null"}");
				if (playerAvatar != null)
					await playerAvatar.OnAvatarFailed(new NullReferenceException("Invalid avatar identifier"));
				return null;
			}

			// _runtime est null tant qu'aucun avatar n'a été chargé (proxy fraîchement créé).
			if (!forceReload && _runtime != null
				&& _runtime.Arguments.ContainsKey("error")
				&& identifier.Equals(_runtime.Identifier)) {
				Logger.LogDebug("Avatar identifier matches current avatar, no need to load.");
				if (playerAvatar != null)
					await playerAvatar.OnAvatarReady();
				return _runtime;
			}

			_context?.Cancel();
			_context = new CancellationTokenSource();

			var hash = cachedHash != null && Client.AvatarAPI.HasInCache(cachedHash)
				? cachedHash
				: null;
			IAssetFile asset = null;

			if (hash == null) {
				asset = await Client.AvatarAPI.ResolveBundle(identifier, _context.Token);

				if (_context.IsCancellationRequested)
					return null;

				if (asset == null) {
					Logger.LogWarning($"Avatar asset not found for identifier {identifier.ToString()}");
					var err = await Client.AvatarAPI.LoadError(_parameters);
					err.Identifier = identifier;
					err.Arguments.Add("error", new[] { "asset_not_found" });
					await SetAvatar(err);
					if (playerAvatar != null)
						await playerAvatar.OnAvatarFailed(new NullReferenceException("Avatar asset not found"));
					return null;
				}

				hash = asset.CacheKey();
			}

			if (!Client.AvatarAPI.HasInCache(hash)) {
				var download = Client.AvatarAPI.DownloadToCache(
					new IdentifierCache(identifier, asset),
					progress: p => onProgress?.Invoke($"Downloading avatar {identifier.ToString()}", p),
					token: _context.Token
				);
				await download.Start();
				if (_context.IsCancellationRequested)
					return null;
			}

			var avatar = await Client.AvatarAPI.LoadFromCache(
				hash,
				_parameters,
				progress: p => onProgress?.Invoke($"Loading avatar {identifier.ToString()}", p),
				token: _context.Token
			);
			if (_context.IsCancellationRequested)
				return null;

			if (avatar == null && asset != null && Client.AvatarAPI.HasInCache(hash)) {
				Logger.LogWarning($"Corrupt cache entry for avatar {identifier.ToString()}, re-downloading...");
				Client.AvatarAPI.RemoveFromCache(hash);
				var reDownload = Client.AvatarAPI.DownloadToCache(
					new IdentifierCache(identifier, asset),
					progress: p => onProgress?.Invoke($"Re-downloading avatar {identifier.ToString()}", p),
					token: _context.Token
				);
				await reDownload.Start();
				if (_context.IsCancellationRequested)
					return null;
				avatar = await Client.AvatarAPI.LoadFromCache(
					hash,
					_parameters,
					progress: p => onProgress?.Invoke($"Loading avatar {identifier.ToString()}", p),
					token: _context.Token
				);
				if (_context.IsCancellationRequested)
					return null;
			}

			if (avatar == null) {
				Logger.LogError($"Failed to load avatar from cache for identifier {identifier.ToString()}");
				var err = await Client.AvatarAPI.LoadError(_parameters);
				err.Identifier = identifier;
				err.Arguments.Add("error", new[] { "load_failed" });
				await SetAvatar(err);
				if (playerAvatar != null)
					await playerAvatar.OnAvatarFailed(new Exception("Failed to load avatar from cache"));
				return null;
			}

			Logger.LogDebug($"Avatar loaded: {identifier.ToString()}");
			avatar.Identifier = identifier;
			avatar.Owner = Client.UserAPI?.Current?.Identifier
				?? Identifier.Invalid;
			await SetAvatar(avatar);
			if (playerAvatar != null)
				await playerAvatar.OnAvatarReady();
			return avatar;
		}

		public async UniTask<IRuntimeAvatar> ReloadAvatar(Action<string, float> onProgress = null) {
			var identifier = _runtime?.Identifier ?? Identifier.Invalid;
			if (!identifier.IsValid()) {
				Logger.LogWarning("Cannot reload avatar: current avatar identifier is invalid.");
				return null;
			}

			return await SetAvatar(identifier, onProgress, true);
		}
	}
}
