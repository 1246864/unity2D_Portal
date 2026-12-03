using System.Collections;
using System.Collections.Generic;
using Platformer;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;

namespace GameCore
{
    /// <summary>
    /// 常驻 Core 场景的唯一关卡编排入口。
    /// 通用对象始终属于 Core，纯关卡只通过场景名被 Additive 加载和卸载。
    /// </summary>
    [DefaultExecutionOrder(-1000)]
    [DisallowMultipleComponent]
    public sealed class CoreSceneController : MonoBehaviour
    {
        [Header("常驻通用对象")]
        [InspectorName("管理的玩家")]
        [Tooltip("常驻核心场景的玩家；总控负责冻结、出生点重置和启停")]
        [SerializeField] PlayerController2D player;
        [InspectorName("玩家输入与主相机总控")]
        [Tooltip("常驻核心场景的玩家输入与相机控制组件；转场时保持相机渲染")]
        [SerializeField] PlayerControlManager playerControl;
        [InspectorName("管理的传送门对")]
        [Tooltip("常驻核心场景的传送门对；切关时清理门、子弹和旧地形引用")]
        [SerializeField] PortalPair portalPair;
        [InspectorName("其他通用预制体根对象")]
        [Tooltip("除玩家、主相机和传送门对外，需要随关卡统一启停的通用预制体根对象")]
        [SerializeField] GameObject[] additionalCommonObjects = new GameObject[0];

        [Header("静态关卡列表（场景资源路径）")]
        [InspectorName("关卡场景路径列表")]
        [Tooltip("按顺序填写构建设置中的场景资源路径；兼容旧场景名。玩家到达出口后进入列表中的下一关")]
        [SerializeField] string[] levelSceneNames =
        {
            "Assets/Scenes/GameCore/PrototypeLevel01.unity",
            "Assets/Scenes/GameCore/PrototypeLevel02.unity",
            "Assets/Scenes/GameCore/PrototypeLevel03.unity"
        };
        [InspectorName("启动时加载第一关")]
        [Tooltip("进入播放模式后自动加载关卡场景名列表中的第一关")]
        [SerializeField] bool loadFirstLevelOnStart = true;

        readonly List<CoreLevelExit> _levelExits = new List<CoreLevelExit>();
        Scene _currentLevel;
        string _currentLevelName;
        int _currentLevelIndex = -1;
        bool _transitioning;
        bool _loadingOverlayVisible;
        int _showLoadingTextAtFrame;
        Texture2D _loadingFrame;
        GUIStyle _loadingTextStyle;

        public string CurrentLevelName => _currentLevelName;
        public int CurrentLevelIndex => _currentLevelIndex;
        public bool IsTransitioning => _transitioning;
        public bool HasLoadedLevel => _currentLevel.IsValid() && _currentLevel.isLoaded;

        void Awake()
        {
            // 主摄像机始终保留渲染；启动时只隔离玩家、门对和关卡业务对象。
            SetGameplayObjectsActive(false);
        }

        void Start()
        {
            if (loadFirstLevelOnStart) LoadLevel(0);
        }

        void OnDestroy()
        {
            UnsubscribeLevelExits();
            ReleaseLoadingFrame();
        }

        /// <summary>按列表索引加载关卡。</summary>
        public void LoadLevel(int index)
        {
            if (index < 0 || levelSceneNames == null || index >= levelSceneNames.Length)
            {
                Debug.LogError($"[GameCore] 关卡索引越界：{index}。", this);
                return;
            }

            LoadLevel(levelSceneNames[index]);
        }

        /// <summary>卸载当前关卡后，按场景资源路径或旧场景名 Additive 加载并进入目标关卡。</summary>
        public void LoadLevel(string sceneName)
        {
            if (_transitioning) return;
            if (string.IsNullOrWhiteSpace(sceneName))
            {
                Debug.LogError("[GameCore] 关卡场景名不能为空。", this);
                return;
            }

            StartCoroutine(LoadLevelRoutine(sceneName.Trim()));
        }

        public void ReloadCurrentLevel()
        {
            if (_transitioning) return;
            if (!string.IsNullOrEmpty(_currentLevelName)) LoadLevel(_currentLevelName);
            else if (levelSceneNames != null && levelSceneNames.Length > 0) LoadLevel(0);
        }

        /// <summary>出口调用：进入列表下一关；末关出口卸载关卡并冻结通用对象。</summary>
        public void LoadNextLevel()
        {
            if (_transitioning) return;
            if (_currentLevelIndex < 0 || levelSceneNames == null)
            {
                Debug.LogWarning("[GameCore] 当前关卡不在关卡列表中，无法确定下一关。", this);
                return;
            }

            int nextIndex = _currentLevelIndex + 1;
            if (nextIndex < levelSceneNames.Length) LoadLevel(nextIndex);
            else UnloadCurrentLevel();
        }

        public void UnloadCurrentLevel()
        {
            if (_transitioning) return;
            StartCoroutine(UnloadCurrentLevelRoutinePublic());
        }

        /// <summary>统一控制玩家、主相机、门对以及其他通用根对象的启停。</summary>
        public void SetCommonObjectsActive(bool active)
        {
            if (playerControl != null) playerControl.gameObject.SetActive(active);
            SetGameplayObjectsActive(active);
        }

        /// <summary>转场只关闭业务对象，主摄像机所在对象始终留在 Core 中渲染。</summary>
        void SetGameplayObjectsActive(bool active)
        {
            if (player != null) player.gameObject.SetActive(active);
            if (portalPair != null) portalPair.gameObject.SetActive(active);

            if (additionalCommonObjects == null) return;
            foreach (GameObject commonObject in additionalCommonObjects)
            {
                if (commonObject != null) commonObject.SetActive(active);
            }
        }

        IEnumerator LoadLevelRoutine(string sceneName)
        {
            _transitioning = true;
            yield return CaptureLastGameplayFrame();
            PrepareCommonObjectsForTransition();
            // 截图遮挡至少实际渲染一帧，再卸载旧关卡。
            yield return null;
            yield return UnloadCurrentLevelRoutine();

            Scene level = FindLoadedScene(sceneName);
            if (!level.isLoaded)
            {
                AsyncOperation load = SceneManager.LoadSceneAsync(sceneName, LoadSceneMode.Additive);
                if (load == null)
                {
                    Debug.LogError($"[GameCore] 无法加载场景，请检查 Build Settings：{sceneName}。", this);
                    FinishTransition();
                    yield break;
                }

                yield return load;
                level = FindLoadedScene(sceneName);
            }

            if (!level.IsValid() || !level.isLoaded)
            {
                Debug.LogError($"[GameCore] 场景加载完成后无效：{sceneName}。", this);
                FinishTransition();
                yield break;
            }

            CoreLevelContext context = FindLevelContext(level);
            if (context == null || context.SpawnPoint == null || context.LevelExit == null)
            {
                Debug.LogError(
                    $"[GameCore] {sceneName} 缺少完整的 LevelEndpoints 预制体（CoreLevelContext、SpawnPoint 或 LevelExit）。",
                    this);
                _currentLevel = level;
                _currentLevelName = sceneName;
                _currentLevelIndex = FindLevelIndex(sceneName);
                yield return UnloadCurrentLevelRoutine();
                FinishTransition();
                yield break;
            }

            _currentLevel = level;
            _currentLevelName = sceneName;
            _currentLevelIndex = FindLevelIndex(sceneName);
            SceneManager.SetActiveScene(level);
            SubscribeLevelExits(level);

            // 激活后 Awake 才建立玩家动作系统和门组；随后同帧完成重置，不留给旧状态运行机会。
            SetGameplayObjectsActive(true);
            if (player == null || playerControl == null || portalPair == null)
            {
                Debug.LogError("[GameCore] 玩家、PlayerControlManager 和 PortalPair 引用必须全部配置。", this);
                yield return UnloadCurrentLevelRoutine();
                SetGameplayObjectsActive(false);
                FinishTransition();
                yield break;
            }

            player.FreezeForLevelTransition();
            yield return portalPair.WarmUpPortalViews();
            portalPair.StartLevel(ResolveTerrain(level, context));
            playerControl.ResetForLevel();
            playerControl.ResetPlayerForLevelPreservingCameraOffset(
                context.SpawnPoint.position, context.FallLimitY);
            player.ResumeForLevel();

            FinishTransition();
        }

        IEnumerator UnloadCurrentLevelRoutinePublic()
        {
            _transitioning = true;
            yield return CaptureLastGameplayFrame();
            PrepareCommonObjectsForTransition();
            // 截图遮挡至少实际渲染一帧，再卸载旧关卡。
            yield return null;
            yield return UnloadCurrentLevelRoutine();
            FinishTransition();
        }

        IEnumerator CaptureLastGameplayFrame()
        {
            _loadingOverlayVisible = false;
            ReleaseLoadingFrame();

            // 必须等本帧渲染完成，且尚未隐藏玩家、门对和灯光，才能得到真实游戏画面。
            yield return new WaitForEndOfFrame();
            int width = Screen.width;
            int height = Screen.height;
            _loadingFrame = new Texture2D(width, height, TextureFormat.RGB24, false);
            _loadingFrame.ReadPixels(new Rect(0f, 0f, width, height), 0, 0);
            _loadingFrame.Apply();
            _loadingOverlayVisible = true;
            _showLoadingTextAtFrame = Time.frameCount + 30;
        }

        void FinishTransition()
        {
            _transitioning = false;
            _loadingOverlayVisible = false;
            ReleaseLoadingFrame();
        }

        void ReleaseLoadingFrame()
        {
            if (_loadingFrame == null) return;
            Destroy(_loadingFrame);
            _loadingFrame = null;
        }

        void PrepareCommonObjectsForTransition()
        {
            if (player != null) player.FreezeForLevelTransition();
            if (playerControl != null) playerControl.PrepareForLevelTransition();
            if (portalPair != null) portalPair.PrepareForLevelTransition();
            SetGameplayObjectsActive(false);
        }

        void OnGUI()
        {
            if (!_transitioning || !_loadingOverlayVisible) return;

            int previousDepth = GUI.depth;
            Color previousColor = GUI.color;
            GUI.depth = -1000;
            Rect screenRect = new Rect(0f, 0f, Screen.width, Screen.height);

            if (_loadingFrame != null)
            {
                // 主线程加载期间不做画面加工，只覆盖未经修改的最后一帧。
                GUI.color = Color.white;
                GUI.DrawTexture(screenRect, _loadingFrame, ScaleMode.StretchToFill);
            }

            if (Time.frameCount < _showLoadingTextAtFrame)
            {
                GUI.color = previousColor;
                GUI.depth = previousDepth;
                return;
            }

            if (_loadingTextStyle == null)
            {
                _loadingTextStyle = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.LowerLeft,
                    fontSize = 16,
                    fontStyle = FontStyle.Normal
                };
            }

            GUI.color = Color.white;
            GUI.Label(
                new Rect(14f, Screen.height - 34f, 180f, 24f),
                "加载中",
                _loadingTextStyle);

            GUI.color = previousColor;
            GUI.depth = previousDepth;
        }

        IEnumerator UnloadCurrentLevelRoutine()
        {
            UnsubscribeLevelExits();
            if (_currentLevel.IsValid() && _currentLevel.isLoaded)
            {
                if (gameObject.scene.IsValid() && gameObject.scene.isLoaded)
                    SceneManager.SetActiveScene(gameObject.scene);

                AsyncOperation unload = SceneManager.UnloadSceneAsync(_currentLevel);
                if (unload != null) yield return unload;
            }

            _currentLevel = default;
            _currentLevelName = null;
            _currentLevelIndex = -1;
        }

        static Scene FindLoadedScene(string sceneNameOrPath)
        {
            Scene byPath = SceneManager.GetSceneByPath(sceneNameOrPath);
            return byPath.IsValid() ? byPath : SceneManager.GetSceneByName(sceneNameOrPath);
        }

        static CoreLevelContext FindLevelContext(Scene level)
        {
            CoreLevelContext result = null;
            foreach (GameObject root in level.GetRootGameObjects())
            {
                foreach (CoreLevelContext context in root.GetComponentsInChildren<CoreLevelContext>(true))
                {
                    if (result == null)
                    {
                        result = context;
                        continue;
                    }

                    if (result == context) continue;
                    Debug.LogError($"[GameCore] {level.name} 包含多个 CoreLevelContext，每关只能放一个 LevelEndpoints。", context);
                    return null;
                }
            }
            return result;
        }

        static Tilemap ResolveTerrain(Scene level, CoreLevelContext context)
        {
            if (context.Terrain != null) return context.Terrain;
            foreach (GameObject root in level.GetRootGameObjects())
            {
                foreach (TilemapCollider2D collider in root.GetComponentsInChildren<TilemapCollider2D>(true))
                {
                    Tilemap map = collider.GetComponent<Tilemap>();
                    if (map != null) return map;
                }
            }
            return null;
        }

        void SubscribeLevelExits(Scene level)
        {
            foreach (GameObject root in level.GetRootGameObjects())
            {
                foreach (CoreLevelExit exit in root.GetComponentsInChildren<CoreLevelExit>(true))
                {
                    if (exit == null) continue;
                    exit.Reached += HandleLevelExit;
                    _levelExits.Add(exit);
                }
            }
        }

        void UnsubscribeLevelExits()
        {
            foreach (CoreLevelExit exit in _levelExits)
            {
                if (exit != null) exit.Reached -= HandleLevelExit;
            }
            _levelExits.Clear();
        }

        void HandleLevelExit(CoreLevelExit exit)
        {
            if (_transitioning || exit == null || exit.gameObject.scene != _currentLevel) return;
            LoadNextLevel();
        }

        int FindLevelIndex(string sceneName)
        {
            if (levelSceneNames == null) return -1;
            for (int i = 0; i < levelSceneNames.Length; i++)
            {
                if (levelSceneNames[i] == sceneName) return i;
            }

            // 兼容直接调用 LoadLevel("Level01") 和旧的纯场景名列表。
            string fileName = System.IO.Path.GetFileNameWithoutExtension(sceneName);
            for (int i = 0; i < levelSceneNames.Length; i++)
            {
                if (System.IO.Path.GetFileNameWithoutExtension(levelSceneNames[i]) == fileName) return i;
            }
            return -1;
        }
    }
}
