using System.Collections;
using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

namespace tmkoc.robotrescue
{
    /// <summary>
    /// Move hint (same idea as Melt the Ice): a hand presses the crane and drags ONE faint, dark silhouette of it
    /// (carriage + cable + magnet) out from behind the real one, along the rail until it hangs over the part to pick
    /// (ahead of it on a moving belt). Then the hand taps LOWER and the silhouette magnet drops onto the part and lifts
    /// again. The silhouette fades and the demo repeats until the child touches the crane or LOWER.
    /// Level 1 shows it from the start; on every level it comes back after idleDelay seconds without a touch.
    /// Only the silhouette moves: the real crane never moves by itself.
    /// </summary>
    public class TutorialController : MonoBehaviour
    {
        [SerializeField] private RectTransform hand;
        [Tooltip("Fingertip offset from what the hand presses (hand-parent units).")]
        [SerializeField] private Vector2 handOffset = new Vector2(30f, -60f);
        [Tooltip("The LOWER button sits on the screen's bottom edge, so the hand tilts in from the right to press it " +
                 "(fingertip on the green knob, palm stays on screen).")]
        [SerializeField] private float buttonHandAngle = 70f;
        [SerializeField] private Vector2 buttonHandOffset = new Vector2(6f, -6f);
        [Tooltip("Green drop marker that follows the silhouette along the belt.")]
        [SerializeField] private RectTransform ghostMarker;
        [SerializeField] private CraneController crane;
        [SerializeField] private ConveyorController conveyor;
        [SerializeField] private RepairManager repairManager;

        [Header("Silhouette")]
        [SerializeField] private Color ghostColour = new Color(0.06f, 0.22f, 0.42f, 0.45f);

        [Header("Timing")]
        [SerializeField] private float idleDelay = 10f;
        [SerializeField] private float fadeTime = 0.25f;
        [SerializeField] private float dragDuration = 1.3f;
        [SerializeField] private float moveDuration = 0.55f;
        [SerializeField] private float pressDuration = 0.15f;
        [SerializeField] private float holdAtPart = 0.35f;
        [SerializeField] private float pauseBetween = 0.6f;
        [Tooltip("How far past the part the silhouette slides before coming back (shows it moves both ways).")]
        [SerializeField] private float slideOvershoot = 160f;
        [Tooltip("Taps on LOWER per demo.")]
        [SerializeField] private int tapCount = 2;
        [Tooltip("Longest the hand waits on LOWER for a closed shutter to open.")]
        [SerializeField] private float maxShutterWait = 5f;

        private RectTransform ghost, ghostCable, ghostMagnet;
        private CanvasGroup ghostGroup, handGroup;
        private Coroutine demoRoutine;
        private float idleTimer;
        private bool watching;
        // Level 1: the first full demo pass plays to the end whatever the child does.
        private bool mandatory, touchedDuringMandatory;

        public bool IsShowing => demoRoutine != null;

        private void Awake()
        {
            BuildGhost();
            handGroup = hand.GetComponent<CanvasGroup>();
            if (handGroup == null) handGroup = hand.gameObject.AddComponent<CanvasGroup>();
            handGroup.blocksRaycasts = false;
            handGroup.interactable = false;
            HideAll();
        }

        // One faint copy of the carriage, cable and magnet, sitting behind the real carriage until the hand drags it out.
        private void BuildGhost()
        {
            RectTransform carriage = crane.Carriage;
            ghost = Copy("CraneGhost", carriage, carriage.parent);
            ghost.SetSiblingIndex(carriage.GetSiblingIndex()); // behind the real crane
            ghostGroup = ghost.gameObject.AddComponent<CanvasGroup>();
            ghostGroup.blocksRaycasts = false;
            ghostGroup.interactable = false;
            ghostCable = Copy("Cable", crane.CableRect, ghost);
            ghostMagnet = Copy("Magnet", crane.MagnetRect, ghost);
            ghost.gameObject.SetActive(false);
        }

        private RectTransform Copy(string name, RectTransform source, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.layer = source.gameObject.layer;
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = source.anchorMin;
            rt.anchorMax = source.anchorMax;
            rt.pivot = source.pivot;
            rt.sizeDelta = source.sizeDelta;
            rt.anchoredPosition = source.anchoredPosition;
            var src = source.GetComponent<Image>();
            var img = go.GetComponent<Image>();
            if (src != null)
            {
                img.sprite = src.sprite;
                img.type = src.type;
                img.preserveAspect = src.preserveAspect;
                img.pixelsPerUnitMultiplier = src.pixelsPerUnitMultiplier;
            }
            img.color = ghostColour;
            img.raycastTarget = false;
            return rt;
        }

        // Level 1: the first full demo pass always plays to the end, even while the child is already playing (the crane
        // and LOWER stay usable the whole time). After it: if the child touched the screen during the pass the demo ends,
        // otherwise it keeps looping until the first touch.
        public void StartFirstLevelDemo()
        {
            mandatory = true;
            touchedDuringMandatory = false;
            StartDemo(false, true);
        }

        public void StartIdleWatch()
        {
            watching = true;
            idleTimer = 0f;
        }

        public void StopAll()
        {
            watching = false;
            mandatory = false;
            StopDemo();
        }

        // Any touch on the crane or LOWER hides the demo; the idle timer starts again.
        public void NotifyPlayerInteracted()
        {
            idleTimer = 0f;
            if (mandatory) { touchedDuringMandatory = true; return; }
            StopDemo();
        }

        // After repeated misses on a moving belt: one demo of dropping ahead of the part.
        public void ShowLeadHint()
        {
            GameManager.Instance.SoundManager.PlayLeadHint();
            StartDemo(false, false);
        }

        // Hint request: one demo toward the current part (the voice line is played by the caller).
        public void ShowHint()
        {
            idleTimer = 0f;
            StartDemo(false, false);
        }

        private void Update()
        {
            // Touching anywhere on the screen (or still holding a finger down) stops the demo and restarts the idle wait.
            // The demo never blocks input: the touch still reaches the crane / LOWER underneath.
            if (Input.GetMouseButton(0) || Input.touchCount > 0)
            {
                idleTimer = 0f;
                if (mandatory) touchedDuringMandatory = true;
                else if (demoRoutine != null) StopDemo();
                return;
            }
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
                StartDemo(true, true);
            }
        }

        private void StartDemo(bool withVoice, bool loop)
        {
            StopDemo();
            demoRoutine = StartCoroutine(DemoRoutine(withVoice, loop));
        }

        private void StopDemo()
        {
            if (demoRoutine != null) { StopCoroutine(demoRoutine); demoRoutine = null; }
            HideAll();
        }

        private IEnumerator DemoRoutine(bool withVoice, bool loop)
        {
            if (withVoice) GameManager.Instance.SoundManager.PlayIdle();
            do
            {
                BeltItem target = FindTarget();
                if (target == null) { yield return new WaitForSeconds(0.5f); continue; }
                repairManager.PulseCurrentSlot(); // the truck shows which part

                RectTransform carriage = crane.Carriage;
                RectTransform craneRoot = (RectTransform)carriage.parent;
                // Aim where the part will be when the silhouette magnet reaches it (ahead of it on a moving belt).
                float untilTouch = fadeTime + pressDuration + dragDuration * 1.6f + pressDuration + moveDuration
                                   + tapCount * pressDuration * 2f + crane.LowerDuration;
                float aimWorldX = crane.ClampWorldX(conveyor.PredictWorldX(target, untilTouch));
                float aimLocalX = craneRoot.InverseTransformPoint(new Vector3(aimWorldX, 0f, 0f)).x;

                // Start hidden behind the real crane, magnet at rest.
                ghost.gameObject.SetActive(true);
                ghost.anchoredPosition = carriage.anchoredPosition;
                ghost.localRotation = Quaternion.identity;
                SetGhostMagnetY(crane.MagnetRestY);
                ghostGroup.alpha = 0f;
                hand.gameObject.SetActive(true);
                hand.localScale = Vector3.one;
                handGroup.alpha = 0f;
                HandOn(ghost);
                ShowGhostMarker();

                // Fade in on the crane, press, and drag the silhouette out along the rail over the part.
                Sequence drag = DOTween.Sequence().SetId(this).SetLink(gameObject);
                drag.Append(ghostGroup.DOFade(1f, fadeTime));
                drag.Join(handGroup.DOFade(1f, fadeTime));
                drag.Append(hand.DOScale(0.88f, pressDuration).SetEase(Ease.OutQuad));
                // Slide past the part to show the magnet glides both ways along the rail, then back over the part.
                Vector2 range = crane.CarriageRange;
                float side = aimLocalX >= carriage.anchoredPosition.x ? 1f : -1f;
                float overshoot = Mathf.Clamp(aimLocalX + side * slideOvershoot, range.x, range.y);
                drag.Append(ghost.DOAnchorPosX(overshoot, dragDuration).SetEase(Ease.InOutSine)
                    .OnUpdate(() => { HandOn(ghost); FollowGhostMarker(); }));
                drag.Append(ghost.DOAnchorPosX(aimLocalX, dragDuration * 0.6f).SetEase(Ease.InOutSine)
                    .OnUpdate(() => { HandOn(ghost); FollowGhostMarker(); }));
                drag.Append(hand.DOScale(1f, pressDuration));
                yield return drag.WaitForCompletion();

                // Over to LOWER, wait for an open shutter if there is one, press it.
                Vector2 button = HandPoint(crane.GreenButtonWorld()) - handOffset + buttonHandOffset;
                hand.DOLocalRotate(new Vector3(0f, 0f, buttonHandAngle), moveDuration).SetEase(Ease.InOutSine).SetId(this).SetLink(gameObject);
                yield return hand.DOLocalMove(button, moveDuration).SetEase(Ease.InOutSine).SetId(this).SetLink(gameObject).WaitForCompletion();
                ShutterController shutter = crane.Shutter;
                float waited = 0f;
                while (shutter != null && shutter.IsActive && !shutter.IsOpen && waited < maxShutterWait)
                {
                    waited += Time.deltaTime;
                    yield return null;
                }
                // Tap, tap on the green knob (a ripple each time), like a finger pressing the button.
                for (int tap = 0; tap < tapCount; tap++)
                {
                    yield return hand.DOScale(0.82f, pressDuration).SetEase(Ease.OutQuad).SetId(this).SetLink(gameObject).WaitForCompletion();
                    UiFx.Instance?.TapRipple(RectTransformUtility.WorldToScreenPoint(null, crane.GreenButtonWorld()));
                    yield return hand.DOScale(1f, pressDuration).SetEase(Ease.OutQuad).SetId(this).SetLink(gameObject).WaitForCompletion();
                }

                // The silhouette magnet drops onto the part, sparkles, and lifts again.
                float rest = crane.MagnetRestY, bottom = crane.PickupLocalY;
                yield return DOTween.To(() => rest, SetGhostMagnetY, bottom, crane.LowerDuration).SetEase(Ease.InQuad)
                    .SetId(this).SetLink(gameObject).WaitForCompletion();
                UiFx.Instance?.Shine(ghostMagnet.position, 120f);
                yield return new WaitForSeconds(holdAtPart);
                yield return DOTween.To(() => bottom, SetGhostMagnetY, rest, crane.LowerDuration * 0.8f).SetEase(Ease.OutQuad)
                    .SetId(this).SetLink(gameObject).WaitForCompletion();

                // Fade away and start again from the real crane.
                Sequence fade = DOTween.Sequence().SetId(this).SetLink(gameObject);
                fade.Append(ghostGroup.DOFade(0f, fadeTime * 1.4f));
                fade.Join(handGroup.DOFade(0f, fadeTime * 1.4f));
                yield return fade.WaitForCompletion();
                HideAll();
                if (mandatory)
                {
                    // First full pass done: from now on any touch ends the demo. A child who already played is done.
                    mandatory = false;
                    if (touchedDuringMandatory) break;
                }
                yield return new WaitForSeconds(pauseBetween);
            } while (loop);

            HideAll();
            demoRoutine = null;
        }

        // Same cable maths as the real crane: the cable runs from the carriage down to the magnet's top.
        private void SetGhostMagnetY(float y)
        {
            Vector2 p = ghostMagnet.anchoredPosition;
            p.y = y;
            ghostMagnet.anchoredPosition = p;
            float magnetTop = y + ghostMagnet.rect.height;
            ghostCable.anchoredPosition = new Vector2(0f, crane.CableTopY);
            ghostCable.sizeDelta = new Vector2(ghostCable.sizeDelta.x, Mathf.Max(0f, crane.CableTopY - magnetTop + crane.CableOverlap));
        }

        // Local position (not anchoredPosition) so the hand lands on target whatever the PlayArea's anchors/pivot are.
        private void HandOn(RectTransform target) => hand.localPosition = HandPoint(target.position);

        private Vector2 HandPoint(Vector3 world) => (Vector2)((RectTransform)hand.parent).InverseTransformPoint(world) + handOffset;

        // The green drop marker rides on the belt under the silhouette (same size and height as the real marker).
        private void ShowGhostMarker()
        {
            if (ghostMarker == null) return;
            RectTransform real = crane.LandingMarker;
            ghostMarker.sizeDelta = real.sizeDelta;
            ghostMarker.DOKill(true);
            ghostMarker.localScale = Vector3.one;
            FollowGhostMarker();
            ghostMarker.gameObject.SetActive(true);
            ghostMarker.DOScale(1.1f, 0.4f).SetLoops(-1, LoopType.Yoyo).SetLink(ghostMarker.gameObject);
        }

        private void FollowGhostMarker()
        {
            if (ghostMarker == null) return;
            RectTransform parent = (RectTransform)ghostMarker.parent;
            float x = crane.ClampMarkerX(parent.InverseTransformPoint(ghost.position).x);
            ghostMarker.anchoredPosition = new Vector2(x, crane.LandingMarker.anchoredPosition.y);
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

        private void HideAll()
        {
            DOTween.Kill(this);
            if (hand != null)
            {
                hand.DOKill();
                hand.localScale = Vector3.one;
                hand.localEulerAngles = Vector3.zero;
                if (handGroup != null) { handGroup.DOKill(); handGroup.alpha = 1f; }
                hand.gameObject.SetActive(false);
            }
            if (ghost != null)
            {
                ghost.DOKill();
                if (ghostGroup != null) ghostGroup.DOKill();
                ghost.gameObject.SetActive(false);
            }
            if (ghostMarker != null)
            {
                ghostMarker.DOKill();
                ghostMarker.gameObject.SetActive(false);
            }
        }
    }
}
