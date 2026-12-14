using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace tmkoc.robotrescue
{
    public class LevelManager : MonoBehaviour
    {
        [SerializeField] private Button playSchoolBackButton;
        [SerializeField] private LevelData[] levels;
        [SerializeField] private PartCatalog partCatalog;
        [SerializeField] private StoryController storyController;

        [Header("Level Timer (BuildABot-style countdown)")]
        [SerializeField] private TMP_Text timerText;
        [Tooltip("Timer pulses red for the last few seconds.")]
        [SerializeField] private float warnAtSeconds = 10f;

        [Header("Win / Lose panel (shared Playschool WinLosePanelScript)")]
        [Tooltip("Spawned only when the scene runs without PlayschoolCommon (gameplay scene opened directly in the editor).")]
        [SerializeField] private GameObject winLosePanelFallbackPrefab;
        [Tooltip("Outside the Playschool app: seconds after the popup appears before the next level / retry loads by itself.")]
        [SerializeField] private float autoContinueDelay = 3f;

        private LevelData currentLevelData;
        private Coroutine timerRoutine;
        public int currentLevelIndex { get; private set; }
        public int TotalLevels => levels.Length;
        public bool IsLastLevel => currentLevelIndex == levels.Length - 1;
        public LevelData CurrentLevelData => currentLevelData;
        public PartCatalog PartCatalog => partCatalog;
        public bool HasLevelStarted { get; private set; }

        private void StartLevel()
        {
            HasLevelStarted = true;
            GameManager.Instance.InvokeLevelStart();
        }


        private void Awake()
        {
            SetDataSaver();
            SpawnWinLosePanel();
            SetTimerBannerActive(false);
            playSchoolBackButton.onClick.AddListener(() => SceneManager.LoadScene(TMKOCPlaySchoolConstants.TMKOCPlayMainMenu));
        }
        private void Start()
        {
            GameManager.Instance.OnLevelStart += OnLevelStart;
            GameManager.Instance.OnLevelWin += OnLevelWin;
            GameManager.Instance.OnLevelLose += OnLevelLose;

            // Progress comes from the Playschool level category: no saved progress means a first launch, so play the story.
            if (currentLevelIndex == 0 && storyController != null)
            {
                storyController.OnStoryFinished += OnStoryFinished;
                storyController.gameObject.SetActive(true);
            }
            else
            {
                if (storyController != null) storyController.gameObject.SetActive(false);
                StartLevel();
            }
        }
        private void OnStoryFinished()
        {
            storyController.OnStoryFinished -= OnStoryFinished;
            storyController.gameObject.SetActive(false);
            StartLevel();
        }
        private void OnLevelStart()
        {
            GameManager.Instance.SoundManager.PlayBGM();
        }
        // The rescue celebration has already played; save, then show the Playschool win pop-up (game-end panel after the last mission).
        private void OnLevelWin()
        {
            StopTimer();
            SaveLevel();
            if (IsLastLevel)
            {
                // Everything fixed: the ending story slide (with the final outro line), then the game-end panel.
                if (storyController != null && storyController.HasOutro) storyController.PlayOutro(FinishGame);
                else FinishGame();
                return;
            }
            ShowWinLosePanel(true, LoadNextLevel);
        }
        // All missions done (same as Sonu's Little Butterfly): inside the Playschool app the shared game-end panel pops up
        // straight away; standalone shows the win panel, which wraps back to the first mission.
        private void FinishGame()
        {
#if PLAYSCHOOL_MAIN
            EffectParticleControll.Instance.SpawnGameEndPanel();
            GameManager.Instance.SoundManager.StopBGM();
            GameOverEndPanel.Instance.AddTheListnerRetryGame();
#else
            ShowWinLosePanel(true, LoadNextLevel);
#endif
        }
        // Timer ran out or no lives left: the Playschool retry pop-up restarts this level.
        private void OnLevelLose()
        {
            StopTimer();
            ShowWinLosePanel(false, RetryLevel);
        }

        #region Win / Lose panel (shared WinLosePanelScript)
        // PlayschoolCommon spawns the shared popup (main app or PlayschoolMainScene); the fallback only when the scene is opened alone.
        private void SpawnWinLosePanel()
        {
            if (WinLosePanelScript.Instance != null) return;
            if (PlayschoolCommon.Instance != null) PlayschoolCommon.Instance.SpawnplayschoolWinLosePanel();
            else if (winLosePanelFallbackPrefab != null) Instantiate(winLosePanelFallbackPrefab);
        }

        // Inside the Playschool app the panel's Next / Restart button runs the logic. Outside it the same call is made and the
        // next level / retry also loads by itself after autoContinueDelay seconds. Either way the logic runs only once.
        private void ShowWinLosePanel(bool win, Action next)
        {
            bool done = false;
            Action once = () => { if (done) return; done = true; next?.Invoke(); };
            var panel = WinLosePanelScript.Instance;
            if (panel == null)
            {
                Debug.LogWarning("WinLosePanelScript missing; continuing without the popup.");
                once();
                return;
            }
#if PLAYSCHOOL_MAIN
            if (win) panel.ShowNextLevelPopUp(once);
            else panel.ShowRetryPopUp(once);
#else
            if (win) panel.ShowNextLevelPopUp(once);
            else panel.ShowRetryPopUp(once);
            StartCoroutine(AutoContinue(panel, () => done, once));
#endif
        }

#if !PLAYSCHOOL_MAIN
        // Presses the panel's Next / Restart button after the delay (runs the logic and closes the panel), unless the player already did.
        private IEnumerator AutoContinue(WinLosePanelScript panel, Func<bool> alreadyDone, Action fallback)
        {
            yield return new WaitForSeconds(autoContinueDelay);
            if (alreadyDone()) yield break;
            var field = typeof(WinLosePanelScript).GetField("nextOrRestartButton",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            var button = panel != null && field != null ? field.GetValue(panel) as Button : null;
            if (button != null) button.onClick.Invoke();
            if (!alreadyDone()) fallback(); // button had no listener: still continue
        }
#endif
        #endregion

        #region Save (HelperGameCategoryDataSaver only)
        private void SetDataSaver()
        {
            HelperGameCategoryDataSaver.Init(levels.Length);
            currentLevelIndex = HelperGameCategoryDataSaver.GetStartLevel();
            currentLevelData = levels[currentLevelIndex];
        }
        // LevelCompleted(n) on every win; the final win saves LevelCompleted(totalLevels).
        private void SaveLevel()
        {
            HelperGameCategoryDataSaver.LevelCompleted(currentLevelIndex + 1);
        }
        #endregion

        public void LoadNextLevel()
        {
            currentLevelIndex++;
            // Only reached standalone after the last mission (the app shows its game-end panel instead): start over.
            if (currentLevelIndex >= levels.Length) currentLevelIndex = 0;
            RestartLevel();
        }
        public void RetryLevel()
        {
            RestartLevel();
        }
        // Restarts the current level index in place without reloading the scene.
        private void RestartLevel()
        {
            StopTimer();
            currentLevelData = levels[currentLevelIndex];
            HasLevelStarted = false;
            GameManager.Instance.SoundManager.StopVoice();
            GameManager.Instance.InvokeLevelReset();
            StartLevel();
        }

        #region Timer
        // Called by RescueMissionController when the child can play; the tutorial level has no limit.
        public void StartTimer()
        {
            StopTimer();
            SetTimerBannerActive(currentLevelData.TimeLimit > 0f);
            if (currentLevelData.TimeLimit <= 0f) return;
            timerRoutine = StartCoroutine(TimerRoutine(currentLevelData.TimeLimit));
        }
        // Pauses the countdown the moment the repair is complete so the rescue can never time out.
        public void StopTimer()
        {
            // The last value stays on the panel; the panel itself hides when the repair is complete.
            if (timerRoutine != null) StopCoroutine(timerRoutine);
            timerRoutine = null;
        }
        // Shows the full time before the countdown starts, so the panel never pops in late.
        public void ShowTimerFull()
        {
            SetTimerBannerActive(currentLevelData.TimeLimit > 0f);
            if (currentLevelData.TimeLimit > 0f) UpdateTimerText(currentLevelData.TimeLimit);
        }
        private void SetTimerBannerActive(bool active)
        {
            if (timerText != null) timerText.transform.parent.gameObject.SetActive(active);
        }
        private IEnumerator TimerRoutine(float limit)
        {
            float remaining = limit;
            UpdateTimerText(remaining);
            while (remaining > 0f)
            {
                yield return null;
                remaining -= Time.deltaTime;
                UpdateTimerText(remaining);
            }
            timerRoutine = null;
            GameManager.Instance.SoundManager.PlayTimeUp();
            GameManager.Instance.InvokeLevelLose();
        }
        private void UpdateTimerText(float secondsRemaining)
        {
            if (timerText == null) return;
            int wholeSeconds = Mathf.CeilToInt(Mathf.Max(secondsRemaining, 0f));
            timerText.text = $"{wholeSeconds / 60:00}:{wholeSeconds % 60:00}";
            timerText.color = secondsRemaining <= warnAtSeconds ? new Color32(226, 46, 52, 255) : new Color32(0x00, 0x84, 0xF0, 255);
        }
        #endregion

        private void OnDestroy()
        {
            if (GameManager.Instance != null)
            {
                GameManager.Instance.OnLevelStart -= OnLevelStart;
                GameManager.Instance.OnLevelWin -= OnLevelWin;
                GameManager.Instance.OnLevelLose -= OnLevelLose;
            }
            if (storyController != null) storyController.OnStoryFinished -= OnStoryFinished;
        }
    }
}
