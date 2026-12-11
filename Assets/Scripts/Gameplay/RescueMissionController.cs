using System.Collections;
using UnityEngine;

namespace tmkoc.robotrescue
{
    // Runs one level: sets up the belt, shutter, repair panel and crane, plays the intro,
    // then waits for the repair to finish and plays the rescue before reporting the win.
    public class RescueMissionController : MonoBehaviour
    {
        [SerializeField] private ConveyorController conveyor;
        [SerializeField] private ShutterController shutter;
        [SerializeField] private RepairManager repairManager;
        [SerializeField] private CraneController crane;
        [SerializeField] private TutorialController tutorial;
        [SerializeField] private RescueSequence rescue;
        [SerializeField] private LivesController lives;
        [Tooltip("Shared white pill holding the lives and the timer.")]
        [SerializeField] private GameObject timerLivesPanel;

        private Coroutine flowRoutine;
        private bool levelActive;

        public bool LevelActive => levelActive;

        private void Start()
        {
            GameManager.Instance.OnLevelReset += ResetLevel;
            GameManager.Instance.OnLevelLose += OnLevelLose;
            repairManager.OnAllRepaired += OnAllRepaired;
            SetupLevel();
        }

        private void ResetLevel()
        {
            GameManager.Instance.OnLevelStart -= BeginGameplay;
            if (flowRoutine != null) { StopCoroutine(flowRoutine); flowRoutine = null; }
            tutorial.StopAll();
            crane.StopAll();
            SetupLevel();
        }

        private void SetupLevel()
        {
            levelActive = false;
            LevelManager levelManager = GameManager.Instance.LevelManager;
            LevelData data = levelManager.CurrentLevelData;
            PartCatalog catalog = levelManager.PartCatalog;

            GameManager.Instance.SoundManager.ResetThrottles();
            rescue.ResetScene();
            conveyor.Setup(data, catalog);
            shutter.Setup(data);
            repairManager.Setup(data, catalog);
            crane.Setup(data, CraneStartWorldX(data));
            lives.ResetLives(data);
            GameManager.Instance.Robot?.PlayIdle();
            if (timerLivesPanel != null) timerLivesPanel.SetActive(data.TimeLimit > 0f || data.Lives > 0);
            GameManager.Instance.LevelManager.ShowTimerFull();

            // Wait for the level to start (it is delayed while the story plays); handles either Start order.
            if (levelManager.HasLevelStarted)
            {
                BeginGameplay();
            }
            else
            {
                GameManager.Instance.OnLevelStart -= BeginGameplay;
                GameManager.Instance.OnLevelStart += BeginGameplay;
            }
        }

        // Level 1 starts near, but slightly beside, the axle. Moving belts start the crane in the middle.
        private float CraneStartWorldX(LevelData data)
        {
            BeltItem first = data.RequiredParts.Length > 0 ? conveyor.FindFirst(data.RequiredParts[0]) : null;
            if (data.BeltMode == BeltMode.Stationary && first != null)
                return first.Rect.position.x + data.CraneStartOffset * conveyor.ItemsLayer.lossyScale.x;
            return conveyor.ItemsLayer.position.x;
        }

        private void BeginGameplay()
        {
            GameManager.Instance.OnLevelStart -= BeginGameplay;
            flowRoutine = StartCoroutine(IntroRoutine());
        }

        // One new constraint per level, introduced with a spoken prompt and a short highlight.
        private IEnumerator IntroRoutine()
        {
            LevelManager levelManager = GameManager.Instance.LevelManager;
            LevelData data = levelManager.CurrentLevelData;
            levelActive = true;

            conveyor.StartBelt();
            shutter.StartCycle();
            bool firstLevel = levelManager.currentLevelIndex == 0;
            if (!firstLevel)
            {
                crane.SetInputEnabled(true);
                levelManager.StartTimer();
            }
            GameManager.Instance.SoundManager.PlayLevelIntro(levelManager.currentLevelIndex);

            yield return new WaitForSeconds(0.3f);
            switch (data.IntroFocus)
            {
                case IntroFocus.Magnet: crane.PulseMagnet(); break;
                case IntroFocus.MovingBelt: conveyor.PulseChevrons(); break;
                case IntroFocus.RepairOrder: repairManager.PulseCurrentSlot(); break;
                case IntroFocus.Shutter: shutter.PulseIndicator(); break;
                case IntroFocus.Reversal: conveyor.PulseChevrons(); break;
            }

            if (firstLevel)
            {
                // Level 1: the whole demo plays once with the crane locked and the clock stopped, then play begins
                // (the demo keeps looping until the first touch).
                yield return tutorial.FirstLevelDemo();
                crane.SetInputEnabled(true);
                levelManager.StartTimer();
            }
            tutorial.StartIdleWatch();
            flowRoutine = null;
        }

        private void OnAllRepaired()
        {
            if (!levelActive) return;
            levelActive = false;
            flowRoutine = StartCoroutine(CompleteRoutine());
        }

        // Out of time or out of lives: freeze the workshop; the retry pop-up restarts the level.
        private void OnLevelLose()
        {
            if (!levelActive) return;
            levelActive = false;
            if (flowRoutine != null) { StopCoroutine(flowRoutine); flowRoutine = null; }
            crane.SetInputEnabled(false);
            tutorial.StopAll();
            conveyor.StopBelt();
            shutter.StopCycle();
            GameManager.Instance.Robot?.PlayLose();
        }

        private IEnumerator CompleteRoutine()
        {
            GameManager.Instance.LevelManager.StopTimer();
            if (timerLivesPanel != null) timerLivesPanel.SetActive(false);
            crane.SetInputEnabled(false);
            tutorial.StopAll();
            conveyor.StopBelt();
            shutter.Park();
            // The magnet is still rising from the last pickup; let it settle.
            while (crane.IsBusy) yield return null;
            yield return new WaitForSeconds(0.4f);

            yield return rescue.Play(GameManager.Instance.LevelManager.IsLastLevel);
            flowRoutine = null;
            GameManager.Instance.InvokeLevelWin();
        }

        private void OnDestroy()
        {
            if (GameManager.Instance != null)
            {
                GameManager.Instance.OnLevelStart -= BeginGameplay;
                GameManager.Instance.OnLevelReset -= ResetLevel;
                GameManager.Instance.OnLevelLose -= OnLevelLose;
            }
            if (repairManager != null) repairManager.OnAllRepaired -= OnAllRepaired;
        }
    }
}
