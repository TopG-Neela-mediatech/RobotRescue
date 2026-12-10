using System;
using System.Collections;
using DG.Tweening;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace tmkoc.robotrescue
{
    // Magnet crane: drag the carriage along the rail, tap Lower, the magnet drops (always the same timing),
    // tries a pickup and rises automatically.
    public class CraneController : MonoBehaviour
    {
        [Header("Crane parts")]
        [SerializeField] private RectTransform craneRoot;
        [SerializeField] private RectTransform carriage;
        [Tooltip("Pivot top-centre; height follows the magnet.")]
        [SerializeField] private RectTransform cable;
        [Tooltip("Pivot bottom-centre, child of the carriage.")]
        [SerializeField] private RectTransform magnet;
        [SerializeField] private RectTransform holdPoint;
        [SerializeField] private RectTransform landingMarker;
        [SerializeField] private Button lowerButton;

        [Header("Systems")]
        [SerializeField] private ConveyorController conveyor;
        [SerializeField] private ShutterController shutter;
        [SerializeField] private RepairManager repairManager;
        [SerializeField] private TutorialController tutorial;
        [SerializeField] private LivesController lives;

        [Header("Rail")]
        [SerializeField] private Vector2 carriageRange = new Vector2(-480f, 480f);
        [SerializeField] private float followSharpness = 14f;

        [Header("Magnet")]
        [SerializeField] private float magnetRestY = -230f;
        [Tooltip("World height where the magnet bottom meets the top of the objects.")]
        [SerializeField] private RectTransform pickupLine;
        [SerializeField] private float cableTopY = -30f;
        [SerializeField] private float cableOverlap = 40f;
        [SerializeField] private float lowerDuration = 0.9f;
        [SerializeField] private float riseDuration = 0.8f;
        [SerializeField] private float attachDuration = 0.15f;

        [Header("Lead hint (moving belt)")]
        [SerializeField] private int missesBeforeLeadHint = 2;

        [Header("Landing marker")]
        [Tooltip("Extra width around a part when the marker locks onto it.")]
        [SerializeField] private float markerPadding = 36f;
        [SerializeField] private float markerSharpness = 18f;
        [Tooltip("Marker alpha when it frames a part / when no part is in reach.")]
        [SerializeField] private float markerAlpha = 0.95f, markerIdleAlpha = 0.35f;

        [Header("Magnet sway")]
        [Tooltip("Degrees of lean per canvas unit/second of carriage speed.")]
        [SerializeField] private float swayPerSpeed = 0.012f;
        [SerializeField] private float maxSway = 9f;
        [SerializeField] private float swayStiffness = 60f;
        [SerializeField] private float swayDamping = 5f;

        private float swayAngle, swayVelocity, lastCarriageX;
        private bool lockedOnPart, shaking;
        private float targetX;
        private Vector2 markerRestPos, markerRestSize;
        private Image markerImage;
        private float pickupTolerance = 80f;
        private bool inputEnabled;
        private bool firstStickPlayed;
        private int consecutiveMisses;
        private Coroutine lowerRoutine;
        private Vector3 lowerButtonScale;

        public bool IsBusy { get; private set; }
        public bool InputEnabled => inputEnabled;
        public float LowerDuration => lowerDuration;
        public RectTransform Carriage => carriage;
        public RectTransform LowerButtonRect => (RectTransform)lowerButton.transform;
        public RectTransform LandingMarker => landingMarker;
        public event Action OnPlayerInteracted;

        private void Awake()
        {
            lowerButton.onClick.AddListener(Lower);
            lowerButtonScale = lowerButton.transform.localScale;
            markerRestPos = landingMarker.anchoredPosition;
            markerRestSize = landingMarker.sizeDelta;
            markerImage = landingMarker.GetComponent<Image>();
        }

        public void Setup(LevelData data, float startWorldX)
        {
            StopAll();
            pickupTolerance = data.PickupTolerance;
            float startX = Mathf.Clamp(craneRoot.InverseTransformPoint(new Vector3(startWorldX, 0f, 0f)).x, carriageRange.x, carriageRange.y);
            targetX = startX;
            SetCarriageX(startX);
            SetMagnetY(magnetRestY);
            swayAngle = swayVelocity = 0f;
            lastCarriageX = startX;
            ApplySway();
            consecutiveMisses = 0;
            firstStickPlayed = false;
            SetInputEnabled(false);
        }

        public void SetInputEnabled(bool enabled)
        {
            inputEnabled = enabled;
            lowerButton.interactable = enabled;
            landingMarker.gameObject.SetActive(enabled);
        }

        #region Drag (called by CraneDragHandle)
        public void BeginDrag(PointerEventData eventData)
        {
            if (!inputEnabled) return;
            NotifyInteraction();
            DragTo(eventData);
        }

        public void DragTo(PointerEventData eventData)
        {
            if (!inputEnabled || IsBusy) return;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(craneRoot, eventData.position, eventData.pressEventCamera, out Vector2 local))
            {
                targetX = Mathf.Clamp(local.x, carriageRange.x, carriageRange.y);
            }
        }
        #endregion

        private void Update()
        {
            float x = carriage.anchoredPosition.x;
            if (!IsBusy && !Mathf.Approximately(x, targetX))
            {
                float next = Mathf.Lerp(x, targetX, 1f - Mathf.Exp(-followSharpness * Time.deltaTime));
                if (Mathf.Abs(next - targetX) < 0.5f) next = targetX;
                SetCarriageX(next);
            }
            UpdateSway();
            UpdateLandingMarker();
            UpdateLowerPulse();
        }

        // The magnet hangs like a pendulum: it lags behind when the carriage moves and swings gently back to rest.
        private void UpdateSway()
        {
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            if (dt <= 0f) return;
            float x = carriage.anchoredPosition.x;
            float velocity = (x - lastCarriageX) / dt;
            lastCarriageX = x;
            float target = IsBusy ? 0f : Mathf.Clamp(-velocity * swayPerSpeed, -maxSway, maxSway);
            float stiffness = IsBusy ? swayStiffness * 3f : swayStiffness;
            float damping = IsBusy ? swayDamping * 2.5f : swayDamping;
            swayVelocity += ((target - swayAngle) * stiffness - swayVelocity * damping) * dt;
            swayAngle += swayVelocity * dt;
            ApplySway();
        }

        private void ApplySway()
        {
            float length = Mathf.Max(0f, cable.sizeDelta.y - cableOverlap);
            cable.localEulerAngles = new Vector3(0f, 0f, swayAngle);
            magnet.localEulerAngles = new Vector3(0f, 0f, swayAngle);
            if (shaking) return; // a shake owns the magnet's x for a moment
            Vector2 p = magnet.anchoredPosition;
            p.x = length * Mathf.Sin(swayAngle * Mathf.Deg2Rad);
            magnet.anchoredPosition = p;
        }

        private Tween ShakeMagnet(float duration, Vector2 strength, int vibrato)
        {
            shaking = true;
            return magnet.DOShakeAnchorPos(duration, strength, vibrato).SetLink(gameObject)
                .OnKill(() => shaking = false).OnComplete(() => shaking = false);
        }

        // When a part is in reach the LOWER button gently breathes: "press me now".
        private void UpdateLowerPulse()
        {
            Transform t = lowerButton.transform;
            if (DOTween.IsTweening(t)) return; // press / release animation owns the scale
            float target = lockedOnPart && inputEnabled && !IsBusy ? 1f + 0.06f * (0.5f + 0.5f * Mathf.Sin(Time.time * 6f)) : 1f;
            t.localScale = Vector3.Lerp(t.localScale, lowerButtonScale * target, 1f - Mathf.Exp(-14f * Time.deltaTime));
        }

        private void SetCarriageX(float x)
        {
            Vector2 p = carriage.anchoredPosition;
            p.x = x;
            carriage.anchoredPosition = p;
        }

        private void SetMagnetY(float y)
        {
            Vector2 p = magnet.anchoredPosition;
            p.y = y;
            magnet.anchoredPosition = p;
            float magnetTop = y + magnet.rect.height;
            cable.anchoredPosition = new Vector2(0f, cableTopY);
            cable.sizeDelta = new Vector2(cable.sizeDelta.x, Mathf.Max(0f, cableTopY - magnetTop + cableOverlap));
        }

        // The marker frames the part a pickup would grab right now (same check as Lower). With nothing in reach it
        // follows the magnet at its resting size, so it never sits half on one part and half on the next.
        private void UpdateLandingMarker()
        {
            if (!landingMarker.gameObject.activeSelf) return;
            RectTransform parent = (RectTransform)landingMarker.parent;
            Vector2 targetPos = new Vector2(parent.InverseTransformPoint(magnet.position).x, markerRestPos.y);
            Vector2 targetSize = markerRestSize;
            BeltItem item = IsBusy ? null : conveyor.FindItemAt(magnet.position.x, WorldPickupTolerance());
            if (item != null && !conveyor.IsVisible(item, 40f)) item = null; // never lock onto a part fading off the belt end
            lockedOnPart = item != null;
            float alpha = item != null || IsBusy ? markerAlpha : markerIdleAlpha;
            if (item != null)
            {
                Vector3 centre = item.Rect.TransformPoint(item.Rect.rect.center);
                Vector3 local = parent.InverseTransformPoint(centre);
                Vector2 itemSize = item.Rect.rect.size * (item.Rect.lossyScale.x / Mathf.Max(0.0001f, parent.lossyScale.x));
                // The marker is 9-sliced, so its corner brackets stay crisp at any size.
                targetSize = new Vector2(Mathf.Max(itemSize.x + markerPadding, 140f), Mathf.Max(itemSize.y + markerPadding * 0.7f, markerRestSize.y));
                targetPos = new Vector2(local.x, local.y);
            }
            float k = 1f - Mathf.Exp(-markerSharpness * Time.deltaTime);
            landingMarker.anchoredPosition = Vector2.Lerp(landingMarker.anchoredPosition, targetPos, k);
            landingMarker.sizeDelta = Vector2.Lerp(landingMarker.sizeDelta, targetSize, k);
            Color c = markerImage.color;
            c.a = Mathf.Lerp(c.a, alpha, k);
            markerImage.color = c;
        }

        private float WorldPickupTolerance() =>
            pickupTolerance * craneRoot.lossyScale.x / Mathf.Max(0.0001f, conveyor.ItemsLayer.lossyScale.x);

        // Bottom centre of the magnet, where effects spark.
        private Vector3 MagnetTip() => magnet.TransformPoint(new Vector3(magnet.rect.center.x, magnet.rect.yMin, 0f));

        private float LocalYOf(RectTransform line) => carriage.InverseTransformPoint(line.position).y;

        public void Lower()
        {
            if (!inputEnabled || IsBusy) return;
            NotifyInteraction();
            lowerRoutine = StartCoroutine(LowerRoutine());
        }

        private void NotifyInteraction()
        {
            OnPlayerInteracted?.Invoke();
            tutorial.NotifyPlayerInteracted();
        }

        private IEnumerator LowerRoutine()
        {
            IsBusy = true;
            targetX = carriage.anchoredPosition.x; // the carriage stops where it is while the magnet works
            PressButton();
            SoundManager sound = GameManager.Instance.SoundManager;
            sound.PlaySFX(SoundManager.SfxType.MagnetDown);

            float bottomY = LocalYOf(pickupLine);
            float distance = magnetRestY - bottomY;
            BeltItem lifted = null;

            // A closed shutter stops the magnet before it enters.
            if (shutter.IsActive)
            {
                float shutterY = LocalYOf(shutter.StopLine);
                float part = Mathf.Clamp01((magnetRestY - shutterY) / distance);
                yield return MagnetTo(shutterY, lowerDuration * part, Ease.Linear);
                if (!shutter.IsOpen)
                {
                    sound.PlaySFX(SoundManager.SfxType.Clang);
                    UiFx.Instance?.Clang(MagnetTip());
                    shutter.PlayBlocked();
                    ShakeMagnet(0.3f, new Vector2(10f, 4f), 20);
                    sound.PlayShutterClosed();
                    yield return new WaitForSeconds(0.3f);
                    yield return MagnetTo(magnetRestY, riseDuration * part, Ease.OutQuad);
                    FinishAttempt();
                    yield break;
                }
                shutter.HoldOpen(true);
                yield return MagnetTo(bottomY, lowerDuration * (1f - part), Ease.Linear);
            }
            else
            {
                yield return MagnetTo(bottomY, lowerDuration, Ease.Linear);
            }

            // Pickup attempt.
            BeltItem item = conveyor.FindItemAt(magnet.position.x, WorldPickupTolerance());
            if (item == null)
            {
                consecutiveMisses++;
                UiFx.Instance?.EmptyTouch(MagnetTip());
                sound.PlayEmptyPickup();
            }
            else if (!item.IsMagnetic)
            {
                consecutiveMisses = 0;
                sound.PlaySFX(SoundManager.SfxType.Thud);
                UiFx.Instance?.NoStick(item.Rect.TransformPoint(item.Rect.rect.center));
                item.Wobble();
                sound.PlayNoStick();
                GameManager.Instance.Robot?.PlaySad();
                lives.OnWrongPick();
            }
            else
            {
                consecutiveMisses = 0;
                lifted = item;
                conveyor.Detach(item);
                item.Rect.SetParent(holdPoint, true);
                // Steel sticks: the object jumps up to the magnet with a metallic click.
                item.Rect.DOAnchorPos(new Vector2(0f, -item.Rect.rect.height + 12f), attachDuration).SetEase(Ease.OutBack).SetLink(item.gameObject);
                sound.PlaySFX(SoundManager.SfxType.MetalClick);
                UiFx.Instance?.MagnetGrab(MagnetTip());
                if (!firstStickPlayed)
                {
                    firstStickPlayed = true;
                    sound.PlayFirstStick();
                }
                yield return new WaitForSeconds(attachDuration);
            }

            yield return MagnetTo(magnetRestY, riseDuration, Ease.OutQuad);
            shutter.HoldOpen(false);

            if (lifted != null)
            {
                yield return ResolveLifted(lifted);
            }
            else if (consecutiveMisses >= missesBeforeLeadHint && conveyor.CurrentSpeed != 0f)
            {
                // After repeated misses on a moving belt, show where to wait ahead of the target.
                consecutiveMisses = 0;
                tutorial.ShowLeadHint();
            }
            FinishAttempt();
        }

        private IEnumerator ResolveLifted(BeltItem item)
        {
            switch (repairManager.Evaluate(item.Type))
            {
                case RepairManager.Outcome.Fit:
                    yield return repairManager.FitPart(item);
                    break;
                case RepairManager.Outcome.Spare:
                    yield return repairManager.SendToSpare(item);
                    break;
                case RepairManager.Outcome.TooEarly:
                    repairManager.PlayTooEarly();
                    GameManager.Instance.Robot?.PlaySad();
                    lives.OnWrongPick();
                    yield return ShakeMagnet(0.35f, new Vector2(12f, 0f), 18).WaitForCompletion();
                    conveyor.ReturnItem(item, 0.55f);
                    yield return new WaitForSeconds(0.55f);
                    break;
            }
        }

        private void FinishAttempt()
        {
            ReleaseButton();
            IsBusy = false;
            lowerRoutine = null;
        }

        private YieldInstruction MagnetTo(float y, float duration, Ease ease)
        {
            magnet.DOKill();
            return DOTween.To(() => magnet.anchoredPosition.y, SetMagnetY, y, Mathf.Max(0.01f, duration))
                .SetEase(ease).SetTarget(magnet).SetLink(gameObject).WaitForCompletion();
        }

        private void PressButton()
        {
            Transform t = lowerButton.transform;
            t.DOKill();
            t.DOScale(lowerButtonScale * 0.9f, 0.08f).SetLink(gameObject);
            lowerButton.interactable = false;
        }

        private void ReleaseButton()
        {
            Transform t = lowerButton.transform;
            t.DOKill();
            t.DOScale(lowerButtonScale, 0.12f).SetEase(Ease.OutBack).SetLink(gameObject);
            lowerButton.interactable = inputEnabled;
        }

        // Intro demo: the magnet bobs to show what it is.
        public void PulseMagnet()
        {
            magnet.DOKill(true);
            magnet.DOPunchScale(Vector3.one * 0.25f, 1.2f, 4, 0.5f).SetLink(gameObject);
        }

        public float CarriageWorldX => carriage.position.x;
        public float WorldXForLocal(float localX) => craneRoot.TransformPoint(new Vector3(localX, 0f, 0f)).x;
        public float ClampWorldX(float worldX)
        {
            float local = craneRoot.InverseTransformPoint(new Vector3(worldX, 0f, 0f)).x;
            return WorldXForLocal(Mathf.Clamp(local, carriageRange.x, carriageRange.y));
        }

        public void StopAll()
        {
            if (lowerRoutine != null) { StopCoroutine(lowerRoutine); lowerRoutine = null; }
            magnet.DOKill();
            for (int i = holdPoint.childCount - 1; i >= 0; i--) Destroy(holdPoint.GetChild(i).gameObject);
            IsBusy = false;
            lowerButton.transform.DOKill();
            lowerButton.transform.localScale = lowerButtonScale;
        }
    }
}
