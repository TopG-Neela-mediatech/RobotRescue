using UnityEngine;
using UnityEngine.UI;

namespace tmkoc.robotrescue
{
    // Hint button (top-right): replays the voice guidance for the current step and shows the hand demo.
    public class HUDController : MonoBehaviour
    {
        [SerializeField] private Button hintButton;
        [SerializeField] private RepairManager repairManager;
        [SerializeField] private RescueMissionController missionController;
        [SerializeField] private TutorialController tutorial;

        private void Awake()
        {
            hintButton.onClick.AddListener(OnHint);
        }

        private void OnHint()
        {
            if (!missionController.LevelActive) return;
            LevelManager levelManager = GameManager.Instance.LevelManager;
            GameManager.Instance.SoundManager.PlayCurrentPrompt(levelManager.currentLevelIndex, repairManager.RequireOrder, repairManager.CurrentTarget);
            repairManager.PulseCurrentSlot();
            tutorial.ShowHint();
        }
    }
}
