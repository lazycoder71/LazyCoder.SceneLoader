using LazyCoder.Gui;
using Alchemy.Inspector;
using UnityEngine;

namespace LazyCoder.SceneLoader
{
    public class SceneLoaderButton : GuiButton
    {
        [System.Serializable]
        private enum Behaviour
        {
            Reload,
            Load,
        }

        [System.Serializable]
        private enum SceneType
        {
            BuildIndex,
            String,
        }

        [SerializeField] private Behaviour _behaviour;

        [HideIf(nameof(IsReload))]
        [SerializeField] private SceneType _sceneType;

        [HideIf(nameof(HidesBuildIndex))]
        [SerializeField] private int _sceneBuildIndex;

        [HideIf(nameof(HidesSceneName))]
        [SerializeField] private string _sceneName;

        // Inspector conditions: Alchemy's HideIf takes a member name, not an expression.
        private bool IsReload => _behaviour == Behaviour.Reload;
        private bool HidesBuildIndex => IsReload || _sceneType == SceneType.String;
        private bool HidesSceneName => IsReload || _sceneType == SceneType.BuildIndex;

        public override void Button_OnClick()
        {
            base.Button_OnClick();

            switch (_behaviour)
            {
                case Behaviour.Reload:
                    SceneLoaderHelper.Reload();
                    break;

                case Behaviour.Load:
                    LoadScene();
                    break;
            }
        }

        private void LoadScene()
        {
            switch (_sceneType)
            {
                case SceneType.BuildIndex:
                    SceneLoaderHelper.Load(_sceneBuildIndex);
                    break;
                case SceneType.String:
                    SceneLoaderHelper.Load(_sceneName);
                    break;
            }
        }
    }
}
