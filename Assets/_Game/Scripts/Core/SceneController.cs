using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;

namespace DeliveryRider
{
    public enum ESceneType { NONE, Title, GameScene }

    [DefaultExecutionOrder(-200)]
    public sealed class SceneController : MonoBehaviour
    {
        [SerializeField] private string gameSceneName = "FourDistrictPrototype";
        public string GameSceneName { get => gameSceneName; set => gameSceneName = value; }
        public static SceneController Instance { get; private set; }
        public static bool IsLoading => Instance != null && Instance.loading;
        public ESceneType currentScene { get; set; } = ESceneType.Title;
        public RunProgress Progress { get; set; }
        private bool loading, transitionRunning, failed;
        private bool firstStart; // A new game has not been shown yet: its first day opens with the debt prologue.
        private LoadingScreenView view;
        private DeliverySession preparedSession;
        private string requestedScene;
        private EventSystem navigation;
        private bool navigationWasEnabled;

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            UpdateCurrentScene(gameObject.scene.name);
            DontDestroyOnLoad(gameObject);
            var prefab = Resources.Load<GameObject>("GlobalLoadingScreen");
            if (prefab == null) throw new InvalidOperationException("GlobalLoadingScreen prefab missing. Run Apply Loading Screen.");
            view = Instantiate(prefab).GetComponent<LoadingScreenView>();
            DontDestroyOnLoad(view.gameObject);
            view.Bind(Retry, ReturnToTitle);
            requestedScene = SceneManager.GetActiveScene().name;
            BeginLoading(requestedScene, true);
        }
        private void OnEnable() { if (Instance == this) SceneManager.sceneLoaded += OnSceneLoaded; }
        private void Start()
        {
            // Editor startup and directly opened scenes must not depend on a sceneLoaded notification.
            if (Instance == this && loading && !transitionRunning && !failed)
                PrepareLoadedScene(SceneManager.GetActiveScene());
        }
        private void OnDisable() => SceneManager.sceneLoaded -= OnSceneLoaded;
        private void OnDestroy()
        {
            if (Instance != this) return;
            RestoreNavigation();
            if (view != null) Destroy(view.gameObject);
            Instance = null; Time.timeScale = 1f;
        }
        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (mode != LoadSceneMode.Single) return;
            BlockNavigation();
            UpdateCurrentScene(scene.name);
            if (transitionRunning) return;
            PrepareLoadedScene(scene);
        }
        private void PrepareLoadedScene(Scene scene)
        {
            BlockNavigation();
            UpdateCurrentScene(scene.name);
            requestedScene = scene.name;
            if (!loading) BeginLoading(scene.name, true);
            transitionRunning = true;
            StartCoroutine(Guard(PresentLoadedScene(scene)));
        }
        private IEnumerator PresentLoadedScene(Scene scene)
        {
            yield return view.Present();
            yield return PrepareScene(scene);
        }
        private void UpdateCurrentScene(string name)
        {
            if (name == gameSceneName) currentScene = ESceneType.GameScene;
            else if (name == "TitleScene") currentScene = ESceneType.Title;
        }
        public void StartNewGame(int startDay, long startingDebt)
        {
            if (loading) return;
            RunProgress.DeleteSave(); Progress = new RunProgress(startDay, startingDebt);
            firstStart = true;
            NextScene(ESceneType.GameScene);
        }
        public bool ContinueGame()
        {
            if (loading) return false;
            var saved = RunProgress.Load();
            if (saved == null) return false;
            firstStart = false;
            Progress = saved; NextScene(ESceneType.GameScene); return true;
        }
        public void NextScene(ESceneType nextScene)
        {
            if (loading) return;
            requestedScene = nextScene == ESceneType.GameScene ? gameSceneName : "TitleScene";
            BeginLoading(requestedScene, false); transitionRunning = true;
            if (nextScene == ESceneType.GameScene) ShowKnownShift();
            StartCoroutine(Guard(LoadScene(requestedScene)));
        }
        // The next morning and a new game are known before their scene is, so the printer need not wait for it. Otherwise
        // the vehicle's name comes with the scene (PrepareScene).
        private void ShowKnownShift()
        {
            var leaving = FindFirstObjectByType<DeliverySession>();
            if (leaving != null && leaving.Progress != null && leaving.Progress == Progress)
            {
                int tier = leaving.TomorrowVehicleTier;
                view.SetShiftDetails(leaving.Progress.Day, tier == 0 ? "도보" : leaving.VehicleName(tier), leaving.Progress.Cash, leaving.Progress.Stars);
            }
            else if (firstStart && Progress != null && Progress.Stars == 0)
                view.SetShiftDetails(Progress.Day, "도보", Progress.Cash, Progress.Stars);
        }
        private void BeginLoading(string destination, bool immediate)
        {
            loading = true; failed = false; preparedSession = null;
            AudioManager.Instance?.StopBGM();
            Time.timeScale = 0f;
            Cursor.lockState = CursorLockMode.None; Cursor.visible = true;
            BlockNavigation();
            bool game = destination != "TitleScene";
            string place = destination == "FourDistrictPrototype_MyeongjiExpanded" ? "명지대 확장 구역"
                : destination == "FourDistrictPrototype_Myeongji" ? "명지대 앞" : "연습 골목";
            view.Show(game ? place : "오늘도 배달!", game, immediate);
        }
        private IEnumerator LoadScene(string destination)
        {
            yield return view.Present();
            var operation = SceneManager.LoadSceneAsync(destination);
            if (operation == null) throw new InvalidOperationException("Could not load " + destination);
            while (!operation.isDone)
            {
                view.SetProgress(0.55f * Mathf.Clamp01(operation.progress / 0.9f));
                yield return null;
            }
            yield return PrepareScene(SceneManager.GetActiveScene());
        }
        private IEnumerator PrepareScene(Scene scene)
        {
            // sceneLoaded precedes Start. Those callbacks skip their synchronous spawn while loading.
            yield return null;
            view.SetProgress(0.55f);
            OpeningCinematic opening = null;
            if (scene.name != "TitleScene")
            {
                preparedSession = InScene<DeliverySession>(scene);
                if (preparedSession == null) throw new InvalidOperationException("Game scene has no DeliverySession: " + scene.name);
                var run = preparedSession.Progress;
                view.SetShiftDetails(run.Day, preparedSession.TodayVehicleTier == 0 ? "도보" : preparedSession.VehicleName(preparedSession.TodayVehicleTier), run.Cash, run.Stars);
                opening = OpeningCinematic.Prepare(preparedSession);
                var traffic = InScene<TrafficNetwork>(scene);
                var people = InScene<PedestrianNetwork>(scene);
                var hazards = InScene<HazardPlanner>(scene);
                yield return null;
                if (traffic != null && traffic.isActiveAndEnabled)
                    yield return traffic.PrepareForScene(p => view.SetProgress(0.55f + p * 0.15f));
                view.SetProgress(0.70f);
                yield return null;
                if (people != null && people.isActiveAndEnabled)
                    yield return people.PrepareForScene(p => view.SetProgress(0.70f + p * 0.15f));
                view.SetProgress(0.85f);
                yield return null;
                if (hazards != null && hazards.isActiveAndEnabled)
                    yield return hazards.PrepareForScene(p => view.SetProgress(0.85f + p * 0.13f));
            }
            view.SetProgress(0.98f);
            // Allow spawned actors' Start callbacks, camera and UI to prepare their first visible frame.
            yield return null;
            yield return null;
            if (opening != null) { opening.Raise(firstStart); yield return null; }
            if (preparedSession != null) firstStart = false;
            yield return view.Finish();
        }
        private static T InScene<T>(Scene scene) where T : Component
        {
            foreach (var component in FindObjectsByType<T>(FindObjectsSortMode.None))
                if (component.gameObject.scene == scene) return component;
            return null;
        }
        // Catch failures in nested jobs too; a placement below its target (including zero) still completes.
        private IEnumerator Guard(IEnumerator job)
        {
            var stack = new Stack<IEnumerator>(); stack.Push(job);
            Exception error = null;
            try
            {
                while (stack.Count > 0)
                {
                    var current = stack.Peek(); bool next = false; object value = null;
                    try { next = current.MoveNext(); if (next) value = current.Current; }
                    catch (Exception exception) { error = exception; break; }
                    if (!next) { (stack.Pop() as IDisposable)?.Dispose(); continue; }
                    if (value is IEnumerator nested) stack.Push(nested);
                    else yield return value;
                }
            }
            finally
            {
                while (stack.Count > 0) (stack.Pop() as IDisposable)?.Dispose();
                transitionRunning = false;
            }
            if (error != null)
            {
                failed = true; Time.timeScale = 0f;
                RestoreNavigation();
                view.ShowError(); Debug.LogException(error, this); yield break;
            }
            loading = false;
            RestoreNavigation();
            if (preparedSession != null) preparedSession.ResumeAfterLoading();
            else
            {
                Time.timeScale = 1f; Cursor.lockState = CursorLockMode.None; Cursor.visible = true;
                AudioManager.Instance?.PlayBGM("BGM_title");
            }
        }
        private void Retry()
        {
            if (!failed || transitionRunning) return;
            BeginLoading(requestedScene, true); transitionRunning = true;
            StartCoroutine(Guard(LoadScene(requestedScene)));
        }
        private void BlockNavigation()
        {
            var current = EventSystem.current;
            if (current == null) return;
            if (current != navigation) { navigation = current; navigationWasEnabled = current.sendNavigationEvents; }
            current.sendNavigationEvents = false;
            current.SetSelectedGameObject(null);
        }
        private void RestoreNavigation()
        { if (navigation != null) navigation.sendNavigationEvents = navigationWasEnabled; }
        private void ReturnToTitle()
        {
            if (!failed || transitionRunning) return;
            requestedScene = "TitleScene";
            BeginLoading(requestedScene, true); transitionRunning = true;
            StartCoroutine(Guard(LoadScene(requestedScene)));
        }
        public void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
