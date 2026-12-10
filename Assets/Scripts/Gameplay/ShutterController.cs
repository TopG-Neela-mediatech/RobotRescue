using System.Collections;
using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

namespace tmkoc.robotrescue
{
    // Levels 4-5: a broad shutter above the belt opens and closes. The light panel's big lamp is green while the
    // opening is clear and red while closed; its three dots go out one by one as the current state runs down.
    // Once the magnet is through, the shutter waits for it.
    public class ShutterController : MonoBehaviour
    {
        [SerializeField] private GameObject shutterRoot;
        [Tooltip("Filled image (vertical, origin top); rolls up by fillAmount so the slats never squash.")]
        [SerializeField] private Image door;
        [SerializeField] private Image indicatorLight;
        [Tooltip("Dark ring around the lamp (tinted a deeper shade of the lamp colour).")]
        [SerializeField] private Image gaugeFill;
        [Tooltip("Countdown dots on the light panel plate; all lit at the start of a state, last one goes out at the end.")]
        [SerializeField] private Image[] timeDots;
        [SerializeField] private Color dotOffColour = new Color(0.8f, 0.83f, 0.88f, 1f);
        [Tooltip("World height where a closed shutter stops the magnet (top of the door).")]
        [SerializeField] private RectTransform stopLine;

        [SerializeField] private float rolledUpScale = 0.08f;
        [SerializeField] private float moveDuration = 0.45f;
        [SerializeField] private Color openColour = new Color(0.2f, 0.85f, 0.3f, 1f);
        [SerializeField] private Color closedColour = new Color(0.92f, 0.25f, 0.25f, 1f);

        private LevelData level;
        private Coroutine cycleRoutine;
        private bool holdOpen;

        public bool IsActive => level != null && level.HasShutter;
        public bool IsOpen { get; private set; } = true;
        public RectTransform StopLine => stopLine;

        public void Setup(LevelData data)
        {
            StopCycle();
            level = data;
            shutterRoot.SetActive(data.HasShutter);
            holdOpen = false;
            SetOpenImmediate();
        }

        public void StartCycle()
        {
            if (!IsActive) return;
            StopCycle();
            cycleRoutine = StartCoroutine(CycleRoutine());
        }

        public void StopCycle()
        {
            if (cycleRoutine != null) { StopCoroutine(cycleRoutine); cycleRoutine = null; }
            door.DOKill();
            indicatorLight.DOKill();
        }

        // Stops cycling and leaves the shutter open (used when the level is complete).
        public void Park()
        {
            StopCycle();
            if (!IsActive) return;
            door.DOFillAmount(rolledUpScale, moveDuration).SetLink(gameObject);
            IsOpen = true;
            SetLamp(openColour);
            SetTimeLeft(1f);
        }

        // The magnet is below the shutter: keep the opening until it comes back up.
        public void HoldOpen(bool hold) => holdOpen = hold;

        private void SetOpenImmediate()
        {
            door.DOKill();
            door.fillAmount = rolledUpScale;
            IsOpen = true;
            SetLamp(openColour);
            SetTimeLeft(1f);
        }

        private IEnumerator CycleRoutine()
        {
            while (true)
            {
                // Open
                IsOpen = true;
                SetLamp(openColour);
                yield return RunGauge(level.ShutterOpenDuration);
                while (holdOpen) yield return null;

                // Closing: the opening is no longer clear as soon as the door starts to move.
                IsOpen = false;
                SetLamp(closedColour);
                SetTimeLeft(1f);
                yield return door.DOFillAmount(1f, moveDuration).SetEase(Ease.OutBounce).SetLink(gameObject).WaitForCompletion();
                GameManager.Instance.SoundManager.PlaySFX(SoundManager.SfxType.Clang);
                yield return RunGauge(level.ShutterClosedDuration);

                // Opening
                yield return door.DOFillAmount(rolledUpScale, moveDuration).SetEase(Ease.InOutSine).SetLink(gameObject).WaitForCompletion();
            }
        }

        private IEnumerator RunGauge(float duration)
        {
            float t = 0f;
            while (t < duration)
            {
                t += Time.deltaTime;
                SetTimeLeft(1f - Mathf.Clamp01(t / duration));
                yield return null;
            }
            SetTimeLeft(0f);
        }

        private Color lampColour;

        private void SetLamp(Color colour)
        {
            lampColour = colour;
            indicatorLight.color = colour;
            if (gaugeFill != null) gaugeFill.color = Color.Lerp(colour, Color.black, 0.45f);
            SetTimeLeft(1f);
        }

        // fraction 1 = all dots lit, 0 = none.
        private void SetTimeLeft(float fraction)
        {
            if (timeDots == null) return;
            int lit = Mathf.CeilToInt(fraction * timeDots.Length - 0.001f);
            for (int i = 0; i < timeDots.Length; i++)
                if (timeDots[i] != null) timeDots[i].color = i < lit ? lampColour : dotOffColour;
        }

        // A closed shutter stops the magnet: small bounce on the door.
        public void PlayBlocked()
        {
            door.rectTransform.DOKill(true);
            door.rectTransform.DOShakeAnchorPos(0.3f, new Vector2(0f, 6f), 20).SetLink(gameObject);
            indicatorLight.rectTransform.DOKill(true);
            indicatorLight.rectTransform.DOPunchScale(Vector3.one * 0.4f, 0.4f, 6, 0.5f).SetLink(gameObject);
        }

        // Highlight used by the level intro demo.
        public void PulseIndicator()
        {
            indicatorLight.rectTransform.DOKill(true);
            indicatorLight.rectTransform.DOPunchScale(Vector3.one * 0.5f, 1.4f, 4, 0.5f).SetLink(gameObject);
        }
    }
}
