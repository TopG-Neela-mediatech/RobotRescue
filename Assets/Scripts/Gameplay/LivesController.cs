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

        [SerializeField] private float shakeDuration = 0.3f;
        [SerializeField] private float shakeStrength = 20f;
        [SerializeField] private int shakeVibrato = 10;

        private int currentLives;
        private Vector2 basePosition;
        public bool Enabled { get; private set; }
        public bool IsOut => Enabled && currentLives <= 0;

        private void Awake()
        {
            basePosition = livesParent.anchoredPosition;
        }

        public void ResetLives(LevelData level)
        {
            livesParent.DOKill();
            livesParent.anchoredPosition = basePosition;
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
            livesParent.DOShakeAnchorPos(shakeDuration, shakeStrength, shakeVibrato)
                .SetLink(gameObject)
                .OnComplete(() =>
                {
                    livesParent.anchoredPosition = basePosition;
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
