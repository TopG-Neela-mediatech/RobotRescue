using System.Collections;
using DG.Tweening;
using UnityEngine;

namespace tmkoc.robotrescue
{
    // Hand cue: drags along the rail from the carriage to where the magnet should be, then taps Lower.
    // It only demonstrates; the carriage itself does not move. Plays on the first level and after idling.
    public class TutorialController : MonoBehaviour
    {
        [SerializeField] private RectTransform hand;
        [SerializeField] private Vector2 handOffset = new Vector2(30f, -60f);
        [SerializeField] private RectTransform ghostMarker;
        [SerializeField] private CraneController crane;
        [SerializeField] private ConveyorController conveyor;
        [SerializeField] private RepairManager repairManager;

        [Header("Timing")]
        [SerializeField] private float idleDelay = 10f;
        [SerializeField] private float moveDuration = 0.5f;
        [SerializeField] private float dragDuration = 1.1f;
        [SerializeField] private float tapDuration = 0.22f;
        [SerializeField] private int firstLevelRepeats = 3;

        private Coroutine idleRoutine;
        private Coroutine demoRoutine;
        private float idleTimer;
        private bool watching;
        private int forcedDemosLeft;

        public bool IsShowing => demoRoutine != null;

        private void Awake()
        {
            HideHand();
        }

        // First level: repeat the demo until the child touches the crane.
        public void StartFirstLevelDemo()
        {
            forcedDemosLeft = firstLevelRepeats;
            StartDemo(false);
        }

        public void StartIdleWatch()
        {
            watching = true;
            idleTimer = 0f;
        }

        public void StopAll()
        {
            watching = false;
            forcedDemosLeft = 0;
            StopDemo();
        }

        public void NotifyPlayerInteracted()
        {
            idleTimer = 0f;
            forcedDemosLeft = 0;
            StopDemo();
        }

        // Level 2+: after repeated misses, demonstrate positioning ahead of the moving target.
        public void ShowLeadHint()
        {
            GameManager.Instance.SoundManager.PlayLeadHint();
            StartDemo(false);
        }

        // Hint button: one demo toward the current part (the voice line is played by the HUD).
        public void ShowHint()
        {
            idleTimer = 0f;
            StartDemo(false);
        }

        private void Update()
        {
            if (!watching || demoRoutine != null) return;
            if (!crane.InputEnabled || crane.IsBusy)
            {
                idleTimer = 0f;
                return;
            }
            idleTimer += Time.deltaTime;
            if (idleTimer >= idleDelay)
            {
                idleTimer = 0f;
                StartDemo(true);
            }
        }

        private void StartDemo(bool withVoice)
        {
            StopDemo();
            demoRoutine = StartCoroutine(DemoRoutine(withVoice));
        }

        private void StopDemo()
        {
            if (demoRoutine != null) { StopCoroutine(demoRoutine); demoRoutine = null; }
            HideHand();
        }

        private IEnumerator DemoRoutine(bool withVoice)
        {
            if (withVoice) GameManager.Instance.SoundManager.PlayIdle();
            do
            {
                BeltItem target = FindTarget();
                if (target == null) break;
                repairManager.PulseCurrentSlot();

                // Aim where the target will be when the magnet arrives (ahead of it on a moving belt).
                float demoTime = moveDuration + dragDuration + 2f * tapDuration;
                float aimWorldX = crane.ClampWorldX(conveyor.PredictWorldX(target, demoTime + crane.LowerDuration));

                RectTransform parent = (RectTransform)hand.parent;
                Vector2 start = LocalPoint(parent, new Vector3(crane.CarriageWorldX, crane.Carriage.position.y, 0f)) + handOffset;
                Vector2 end = LocalPoint(parent, new Vector3(aimWorldX, crane.Carriage.position.y, 0f)) + handOffset;
                Vector2 button = LocalPoint(parent, crane.LowerButtonRect.position) + handOffset;

                ShowGhost(aimWorldX, target);
                hand.gameObject.SetActive(true);
                hand.localScale = Vector3.one;
                hand.anchoredPosition = start + new Vector2(0f, -80f);
                yield return hand.DOAnchorPos(start, moveDuration).SetEase(Ease.OutSine).WaitForCompletion();
                yield return hand.DOScale(0.85f, tapDuration).WaitForCompletion();
                yield return hand.DOAnchorPos(end, dragDuration).SetEase(Ease.InOutSine).WaitForCompletion();
                yield return hand.DOScale(1f, tapDuration).WaitForCompletion();
                yield return hand.DOAnchorPos(button, moveDuration).SetEase(Ease.InOutSine).WaitForCompletion();
                yield return hand.DOPunchScale(Vector3.one * -0.2f, 0.35f, 4, 0.5f).WaitForCompletion();
                yield return new WaitForSeconds(0.4f);
                HideHand();
                yield return new WaitForSeconds(0.6f);
                forcedDemosLeft--;
            } while (forcedDemosLeft > 0);

            HideHand();
            demoRoutine = null;
        }

        // Ordered levels: the current step. Otherwise the nearest missing part that is on the belt.
        private BeltItem FindTarget()
        {
            if (repairManager.RequireOrder) return conveyor.FindFirst(repairManager.CurrentTarget);
            BeltItem best = null;
            float bestDistance = float.MaxValue;
            foreach (PartType part in repairManager.MissingParts)
            {
                foreach (BeltItem item in conveyor.Items)
                {
                    if (item.Type != part) continue;
                    float d = Mathf.Abs(item.Rect.position.x - crane.CarriageWorldX) + (conveyor.IsVisible(item) ? 0f : 10000f);
                    if (d < bestDistance) { bestDistance = d; best = item; }
                }
            }
            return best;
        }

        // Same framing as the crane's landing marker: sized to the target part, centred on it, kept on the belt.
        private void ShowGhost(float worldX, BeltItem target)
        {
            if (ghostMarker == null) return;
            RectTransform parent = (RectTransform)ghostMarker.parent;
            Vector2 size = ghostMarker.sizeDelta;
            float y = ghostMarker.anchoredPosition.y;
            if (target != null)
            {
                Vector2 itemSize = target.Rect.rect.size * (target.Rect.lossyScale.x / Mathf.Max(0.0001f, parent.lossyScale.x));
                size = new Vector2(Mathf.Max(itemSize.x + 36f, 140f), Mathf.Max(itemSize.y + 25f, 75f));
                y = parent.InverseTransformPoint(target.Rect.TransformPoint(target.Rect.rect.center)).y;
            }
            float half = parent.rect.width * 0.5f - size.x * 0.5f;
            float x = Mathf.Clamp(parent.InverseTransformPoint(new Vector3(worldX, 0f, 0f)).x, -half, half);
            ghostMarker.sizeDelta = size;
            ghostMarker.anchoredPosition = new Vector2(x, y);
            ghostMarker.gameObject.SetActive(true);
            ghostMarker.DOKill(true);
            ghostMarker.localScale = Vector3.one;
            ghostMarker.DOScale(1.15f, 0.4f).SetLoops(-1, LoopType.Yoyo).SetLink(ghostMarker.gameObject);
        }

        private static Vector2 LocalPoint(RectTransform parent, Vector3 world)
        {
            return parent.InverseTransformPoint(world);
        }

        private void HideHand()
        {
            if (hand != null)
            {
                hand.DOKill();
                hand.gameObject.SetActive(false);
            }
            if (ghostMarker != null)
            {
                ghostMarker.DOKill();
                ghostMarker.gameObject.SetActive(false);
            }
        }
    }
}
