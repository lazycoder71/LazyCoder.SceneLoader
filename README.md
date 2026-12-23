<p align="center">
  <a>
    <img alt="Made With Unity" src="https://img.shields.io/badge/made%20with-Unity-57b9d3.svg?logo=Unity">
  </a>
  <a>
    <img alt="License" src="https://img.shields.io/github/license/lazycoder71/LazyCoder.SceneLoader?logo=github">
  </a>
  <a>
    <img alt="Last Commit" src="https://img.shields.io/github/last-commit/lazycoder71/LazyCoder.SceneLoader?logo=Mapbox&color=orange">
  </a>
  <a>
    <img alt="Repo Size" src="https://img.shields.io/github/repo-size/lazycoder71/LazyCoder.SceneLoader?logo=VirtualBox">
  </a>
  <a>
    <img alt="Last Release" src="https://img.shields.io/github/v/release/lazycoder71/LazyCoder.SceneLoader?include_prereleases&logo=Dropbox&color=yellow">
  </a>
</p>

# Installation

1. Open the Package Manager from Window > Package Manager.
2. Click the "+" button > Add package from git URL.
3. Enter the following URL:

```
https://github.com/lazycoder71/LazyCoder.SceneLoader.git
```

Requires [LazyCoder.Core](https://github.com/lazycoder71/LazyCoder.Core), which also provides its inspector attributes. Add it the same way, before this package:

```
https://github.com/lazycoder71/LazyCoder.Core.git
```

# Usage

Change scene behind the cover (the prefab in `SceneLoaderSos`):

```csharp
SceneLoaderHelper.Load("Game");
```

Keep the cover up until the scene is ready, from the new scene's `Awake`. The task starts after the scene's `Start` methods; tasks run together and are dropped after the prefab's `Load Task Timeout`:

```csharp
SceneLoaderHelper.AddLoadTask(token => UniTask.WaitUntil(() => _isReady, cancellationToken: token));
```

Wait for something before the new scene wakes up (not for asset loads, Unity queues those behind the scene):

```csharp
SceneLoaderHelper.Load("Game", token => WaitForRemoteConfigAsync(token));
```
