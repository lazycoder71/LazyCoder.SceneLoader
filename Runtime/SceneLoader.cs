using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using LazyCoder.Inspector;
using UnityEngine.Events;
using Cysharp.Threading.Tasks;
using System.Threading;
using LazyCoder.Core;

namespace LazyCoder.SceneLoader
{
    public class SceneLoader : MonoSingleton<SceneLoader>
    {
        private static readonly float s_loadSceneProgressMax = 0.7f;
        private static readonly float s_loadTaskProgressMax = 0.95f;

        [Title("Event")]
        [SerializeField] private UnityEvent _eventFadeInStart;
        [SerializeField] private UnityEvent _eventFadeInEnd;
        [SerializeField] private UnityEvent _eventFadeOutStart;
        [SerializeField] private UnityEvent _eventFadeOutEnd;

        [SerializeField] private UnityEvent<float> _onLoadProgress;

        [Title("Config")]
        [SerializeField] private float _fadeInDuration;
        [SerializeField] private float _fadeOutDuration;
        [SerializeField] private float _loadMinDuration;

        [Tooltip("Longest wait, in seconds, for the tasks before the scene is activated, and again for those the scene added. Past it the load carries on without them.")]
        [SerializeField] private float _loadTaskTimeout = 10f;

        private readonly List<Func<CancellationToken, UniTask>> _loadTasks = new();

        private bool _isTransiting = false;
        private bool _isAcceptingTasks = false;

        private float _progress;

        protected override bool PersistAcrossScenes { get { return true; } }

        private async UniTaskVoid LoadAsync(AsyncOperation asyncOperation, Func<CancellationToken, UniTask> beforeActivation,
            CancellationToken cancellationToken)
        {
            GameObjectCached.SetActive(true);

            _isTransiting = true;
            _isAcceptingTasks = true;
            _loadTasks.Clear();

            // Progress event at 0
            _progress = 0f;
            _onLoadProgress?.Invoke(0f);

            // Fade in start
            _eventFadeInStart?.Invoke();

            // Wait for fade in duration
            await UniTask.WaitForSeconds(_fadeInDuration, true, cancellationToken: cancellationToken);

            // Fade in end
            _eventFadeInEnd?.Invoke();

            if (beforeActivation != null)
                await WaitForTasks(new[] { RunTask(beforeActivation) }, cancellationToken);

            // Wait for scene load complete or min duration passed
            await WaitForSceneLoadedOrMinDuration(asyncOperation, cancellationToken: cancellationToken);

            // Fade out start
            _eventFadeOutStart?.Invoke();

            // Wait for fade out duration
            await UniTask.WaitForSeconds(_fadeOutDuration, true, cancellationToken: cancellationToken);

            _eventFadeOutEnd?.Invoke();

            _isTransiting = false;
        }

        private async UniTask WaitForSceneLoadedOrMinDuration(AsyncOperation handle, CancellationToken cancellationToken)
        {
            var progress = Progress.CreateOnlyValueChanged<float>(x => SetProgress(x * s_loadSceneProgressMax));

            float timeStartLoading = Time.unscaledTime;

            handle.allowSceneActivation = true;

            await handle.ToUniTask(progress, cancellationToken: cancellationToken);

            await Resources.UnloadUnusedAssets().ToUniTask(cancellationToken: cancellationToken);

            await WaitForSceneTasks(cancellationToken);

            float progressStart = _progress;

            float timeRemain = _loadMinDuration - (Time.unscaledTime - timeStartLoading);

            float time = 0f;

            while (time < timeRemain)
            {
                time += Time.unscaledDeltaTime;

                await UniTask.Yield(cancellationToken);

                SetProgress(Mathf.Lerp(progressStart, 1f, time / timeRemain));
            }

            SetProgress(1f);
        }

        private async UniTask WaitForSceneTasks(CancellationToken cancellationToken)
        {
            if (_loadTasks.Count > 0)
            {
                // The scene's Start methods have all run by the next frame, so tasks can look at what they spawned
                await UniTask.NextFrame(cancellationToken);
            }

            // A task may add more of them
            while (_loadTasks.Count > 0)
            {
                int completed = 0;
                int count = _loadTasks.Count;
                float progressStart = _progress;

                var running = new Func<CancellationToken, UniTask>[count];

                for (int i = 0; i < count; i++)
                {
                    Func<CancellationToken, UniTask> run = RunTask(_loadTasks[i]);

                    running[i] = async token =>
                    {
                        await run(token);

                        SetProgress(Mathf.Lerp(progressStart, s_loadTaskProgressMax, (float)++completed / count));
                    };
                }

                _loadTasks.Clear();

                await WaitForTasks(running, cancellationToken);
            }

            _isAcceptingTasks = false;
        }

        /// <summary>
        /// Runs the tasks together until they are all done or the timeout passes, whichever comes first.
        /// </summary>
        private async UniTask WaitForTasks(Func<CancellationToken, UniTask>[] tasks, CancellationToken cancellationToken)
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            using var timer = timeout.CancelAfterSlim(TimeSpan.FromSeconds(_loadTaskTimeout), DelayType.Realtime);

            var running = new UniTask[tasks.Length];

            for (int i = 0; i < tasks.Length; i++)
                running[i] = tasks[i](timeout.Token);

            // Attached on top of handing out the token, so a task that ignores it cannot hold the load either
            await UniTask.WhenAll(running).AttachExternalCancellation(timeout.Token).SuppressCancellationThrow();

            cancellationToken.ThrowIfCancellationRequested();

            if (timeout.IsCancellationRequested)
                LzDebug.LogWarning<SceneLoader>($"Load tasks still running after {_loadTaskTimeout}s, carrying on without them");
        }

        /// <summary>
        /// Wraps a task so its failure is logged instead of leaving the load stuck halfway.
        /// </summary>
        private static Func<CancellationToken, UniTask> RunTask(Func<CancellationToken, UniTask> task)
        {
            return async token =>
            {
                try
                {
                    await task(token);
                }
                catch (OperationCanceledException)
                {
                    // Timed out or the loader is gone, WaitForTasks deals with both
                }
                catch (Exception e)
                {
                    LzDebug.LogError<SceneLoader>($"Load task failed: {e}");
                }
            };
        }

        // Never goes back, a task that outlived its timeout may still report
        private void SetProgress(float progress)
        {
            if (progress <= _progress)
                return;

            _progress = progress;
            _onLoadProgress?.Invoke(progress);
        }

        #region Public

        public void Load(string sceneName)
        {
            Load(sceneName, null);
        }

        public void Load(int sceneBuildIndex)
        {
            Load(sceneBuildIndex, null);
        }

        /// <param name="beforeActivation">Waited for behind the cover before the scene wakes up. Not for loading assets:
        /// Unity holds them back until the scene, already loading, is activated.</param>
        public void Load(string sceneName, Func<CancellationToken, UniTask> beforeActivation)
        {
            if (_isTransiting)
            {
                LzDebug.Log<SceneLoader>("A scene is transiting, can't execute load scene command!");
                return;
            }

            AsyncOperation asyncOperation = SceneManager.LoadSceneAsync(sceneName);
            asyncOperation.allowSceneActivation = false;

            LoadAsync(asyncOperation, beforeActivation, this.GetCancellationTokenOnDestroy()).Forget();
        }

        /// <inheritdoc cref="Load(string, Func{CancellationToken, UniTask})"/>
        public void Load(int sceneBuildIndex, Func<CancellationToken, UniTask> beforeActivation)
        {
            if (_isTransiting)
            {
                LzDebug.Log<SceneLoader>("A scene is transiting, can't execute load scene command!");
                return;
            }

            AsyncOperation asyncOperation = SceneManager.LoadSceneAsync(sceneBuildIndex);
            asyncOperation.allowSceneActivation = false;

            LoadAsync(asyncOperation, beforeActivation, this.GetCancellationTokenOnDestroy()).Forget();
        }

        /// <summary>
        /// Holds the cover up until the task is done, on top of the scene load. Call from the loaded scene's Awake or
        /// OnEnable; the task starts once its Start methods have run. Ignored when no load is waiting for tasks.
        /// </summary>
        public void AddLoadTask(Func<CancellationToken, UniTask> task)
        {
            if (task != null && _isAcceptingTasks)
                _loadTasks.Add(task);
        }

        #endregion
    }

    public static class SceneLoaderHelper
    {
        private static bool _isInitialized = false;

        private static void LazyInit()
        {
            if (_isInitialized)
                return;

            SceneLoaderSos.Prefab.Create();

            _isInitialized = true;
        }

        public static void Load(int sceneBuildIndex)
        {
            LazyInit();

            SceneLoader.Instance.Load(sceneBuildIndex);
        }

        public static void Load(string sceneName)
        {
            LazyInit();

            SceneLoader.Instance.Load(sceneName);
        }

        /// <inheritdoc cref="SceneLoader.Load(int, Func{CancellationToken, UniTask})"/>
        public static void Load(int sceneBuildIndex, Func<CancellationToken, UniTask> beforeActivation)
        {
            LazyInit();

            SceneLoader.Instance.Load(sceneBuildIndex, beforeActivation);
        }

        /// <inheritdoc cref="SceneLoader.Load(string, Func{CancellationToken, UniTask})"/>
        public static void Load(string sceneName, Func<CancellationToken, UniTask> beforeActivation)
        {
            LazyInit();

            SceneLoader.Instance.Load(sceneName, beforeActivation);
        }

        /// <inheritdoc cref="SceneLoader.AddLoadTask"/>
        /// <remarks>Safe in a scene that was opened directly, without the loader: the task is not run.</remarks>
        public static void AddLoadTask(Func<CancellationToken, UniTask> task)
        {
            if (SceneLoader.HasInstance)
                SceneLoader.Instance.AddLoadTask(task);
        }

        public static void Reload()
        {
            LazyInit();

            SceneLoader.Instance.Load(SceneManager.GetActiveScene().buildIndex);
        }
    }
}