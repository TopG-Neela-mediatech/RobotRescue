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

        private float targetX;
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
        }

        public void Setup(LevelData data, float startWorldX)
        {
            StopAll();
            pickupTolerance = data.PickupTolerance;
            float startX = Mathf.Clamp(craneRoot.InverseTransformPoint(new Vector3(startWorldX, 0f, 0f)).x, carriageRange.x, carriageRange.y);
            targetX = startX;
            SetCarriageX(startX);
            SetMagnetY(magnetRestY);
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
            UpdateLandingMarker();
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

        // The dotted marker shows where the magnet will reach the belt.
        private void UpdateLandingMarker()
        {
            if (!landingMarker.gameObject.activeSelf) return;
            RectTransform parent = (RectTransform)landingMarker.parent;
            float localX = parent.InverseTransformPoint(magnet.position).x;
            Vector2 p = landingMarker.anchoredPosition;
            p.x = localX;
            landingMarker.anchoredPosition = p;
        }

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
                    shutter.PlayBlocked();
                    magnet.DOShakeAnchorPos(0.3f, new Vector2(10f, 4f), 20).SetLink(gameObject);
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
            BeltItem item = conveyor.FindItemAt(magnet.position.x, pickupTolerance * craneRoot.lossyScale.x / Mathf.Max(0.0001f, conveyor.ItemsLayer.lossyScale.x));
            if (item == null)
            {
                consecutiveMisses++;
                sound.PlayEmptyPickup();
            }
            else if (!item.IsMagnetic)
            {
                consecutiveMisses = 0;
                sound.PlaySFX(SoundManager.SfxType.Thud);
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
                    yield return magnet.DOShakeAnchorPos(0.35f, new Vector2(12f, 0f), 18).SetLink(gameObject).WaitForCompletion();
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
