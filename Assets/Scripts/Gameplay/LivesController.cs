using DG.Tweening;
using TMPro;
using UnityEngine;

namespace tmkoc.robotrescue
{
    // Lives pill (AnimalClaw-style): a wrong pick costs a life; at zero the level is lost and the retry pop-up shows.
    // Wrong picks: lifting wood/plastic, or a repair part before its turn. Empty pickups and a closed shutter cost nothing.
    public class LivesController : MonoBehaviour
    {
        [SerializeField] private RectTransform livesParent;
        [SerializeField] private TextMeshProUGUI livesText;

        [Tooltip("Uniform punch when a life is lost (the group sits in the shared lives/timer pill's layout, so it is not moved).")]
        [SerializeField] private float punchDuration = 0.4f;
        [SerializeField] private float punchScale = 0.3f;

        private int currentLives;
        public bool Enabled { get; private set; }
        public bool IsOut => Enabled && currentLives <= 0;

        public void ResetLives(LevelData level)
        {
            livesParent.DOKill();
            livesParent.localScale = Vector3.one;
            Enabled = level.Lives > 0;
            currentLives = level.Lives;
            livesParent.gameObject.SetActive(Enabled);
            UpdateLivesText();
        }

        public void Hide() => livesParent.gameObject.SetActive(false);

        public void OnWrongPick()
        {
            if (!Enabled || currentLives <= 0) return;
            currentLives--;
            UpdateLivesText();

            livesParent.DOKill(true);
            livesParent.DOPunchScale(Vector3.one * punchScale, punchDuration, 6, 0.6f)
                .SetLink(gameObject)
                .OnComplete(() =>
                {
                    livesParent.localScale = Vector3.one;
                    if (currentLives <= 0)
                    {
                        GameManager.Instance.SoundManager.PlayRetry();
                        GameManager.Instance.InvokeLevelLose();
                    }
                });
        }

        private void UpdateLivesText()
        {
            livesText.text = Mathf.Max(0, currentLives).ToString();
        }
    }
}
