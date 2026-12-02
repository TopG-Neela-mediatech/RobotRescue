using System.Collections;
using DG.Tweening;
using UnityEngine;

namespace tmkoc.robotrescue
{
    // The rescue vehicle. Every installed part activates a visible mechanism:
    // axle -> wheels spin, gear -> winch turns, bracket -> arm mount appears, bolt -> arm locks and extends.
    public class VehicleRig : MonoBehaviour
    {
        [SerializeField] private RectTransform body;
        [SerializeField] private RectTransform[] wheels;
        [SerializeField] private RectTransform winch;
        [Tooltip("Filled image (vertical, origin bottom); extends by fillAmount so it never squashes.")]
        [SerializeField] private UnityEngine.UI.Image arm;
        [SerializeField] private RectTransform robotSeat;

        [Header("Fit points (installed parts stay here)")]
        [SerializeField] private RectTransform axlePoint;
        [SerializeField] private RectTransform gearPoint;
        [SerializeField] private RectTransform bracketPoint;
        [SerializeField] private RectTransform boltPoint;

        [SerializeField] private float armMountedScale = 0.35f;

        public RectTransform Body => body;
        public RectTransform RobotSeat => robotSeat;
        public bool ArmInstalled { get; private set; }
        public bool WinchInstalled { get; private set; }

        public void ResetRig()
        {
            DOTween.Kill(this);
            foreach (RectTransform w in wheels) { w.DOKill(); w.localRotation = Quaternion.identity; }
            winch.DOKill(); winch.localRotation = Quaternion.identity;
            arm.DOKill(); arm.fillAmount = 0f;
            arm.gameObject.SetActive(false);
            body.DOKill(true);
            foreach (RectTransform p in new[] { axlePoint, gearPoint, bracketPoint, boltPoint })
                for (int i = p.childCount - 1; i >= 0; i--) Destroy(p.GetChild(i).gameObject);
            ArmInstalled = false;
            WinchInstalled = false;
        }

        public RectTransform FitPointFor(PartType part)
        {
            switch (part)
            {
                case PartType.Axle: return axlePoint;
                case PartType.Gear: return gearPoint;
                case PartType.Bracket: return bracketPoint;
                case PartType.Bolt: return boltPoint;
                default: return axlePoint;
            }
        }

        public IEnumerator PlayMechanism(PartType part)
        {
            body.DOKill(true);
            body.DOPunchScale(Vector3.one * 0.06f, 0.4f, 6, 0.6f).SetLink(gameObject);
            switch (part)
            {
                case PartType.Axle:
                    yield return SpinWheels(2, 1.1f);
                    break;
                case PartType.Gear:
                    WinchInstalled = true;
                    yield return winch.DOLocalRotate(new Vector3(0f, 0f, -720f), 1.1f, RotateMode.FastBeyond360)
                        .SetRelative(true).SetEase(Ease.InOutSine).SetLink(gameObject).WaitForCompletion();
                    break;
                case PartType.Bracket:
                    arm.gameObject.SetActive(true);
                    yield return arm.DOFillAmount(armMountedScale, 0.5f).SetEase(Ease.OutBack).SetLink(gameObject).WaitForCompletion();
                    break;
                case PartType.Bolt:
                    ArmInstalled = true;
                    arm.gameObject.SetActive(true);
                    yield return arm.DOFillAmount(1f, 0.45f).SetEase(Ease.OutBack).SetLink(gameObject).WaitForCompletion();
                    yield return arm.DOFillAmount(armMountedScale, 0.35f).SetEase(Ease.InOutSine).SetLink(gameObject).WaitForCompletion();
                    break;
            }
        }

        public YieldInstruction SpinWheels(int turns, float duration)
        {
            Tween last = null;
            foreach (RectTransform w in wheels)
            {
                w.DOKill();
                last = w.DOLocalRotate(new Vector3(0f, 0f, -360f * turns), duration, RotateMode.FastBeyond360)
                    .SetRelative(true).SetEase(Ease.InOutSine).SetLink(gameObject);
            }
            return last?.WaitForCompletion();
        }

        public void StartDriving()
        {
            foreach (RectTransform w in wheels)
            {
                w.DOKill();
                w.DOLocalRotate(new Vector3(0f, 0f, -360f), 0.5f, RotateMode.FastBeyond360)
                    .SetRelative(true).SetEase(Ease.Linear).SetLoops(-1, LoopType.Incremental).SetLink(gameObject);
            }
            body.DOKill(true);
            body.DOAnchorPosY(body.anchoredPosition.y + 6f, 0.12f).SetLoops(-1, LoopType.Yoyo).SetLink(gameObject);
        }

        public void StopDriving()
        {
            foreach (RectTransform w in wheels) w.DOKill();
            body.DOKill(true);
            body.anchoredPosition = Vector2.zero;
        }

        public YieldInstruction ExtendArm(float duration)
        {
            if (!arm.gameObject.activeSelf) return null;
            return arm.DOFillAmount(1f, duration).SetEase(Ease.OutSine).SetLink(gameObject).WaitForCompletion();
        }

        public YieldInstruction RetractArm(float duration)
        {
            if (!arm.gameObject.activeSelf) return null;
            return arm.DOFillAmount(armMountedScale, duration).SetEase(Ease.InSine).SetLink(gameObject).WaitForCompletion();
        }

        public void SpinWinch(float duration)
        {
            if (!WinchInstalled) return;
            winch.DOLocalRotate(new Vector3(0f, 0f, 720f), duration, RotateMode.FastBeyond360).SetRelative(true).SetLink(gameObject);
        }
    }
}
