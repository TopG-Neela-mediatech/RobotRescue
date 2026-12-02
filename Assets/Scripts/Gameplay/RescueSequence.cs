using System.Collections;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace tmkoc.robotrescue
{
    // End of every level: the repaired vehicle drives to the ledge, picks up the robot and brings it home.
    // After the final mission the Magnetic Rescue Hero medal is awarded.
    public class RescueSequence : MonoBehaviour
    {
        [Header("Actors")]
        [SerializeField] private VehicleRig vehicle;
        [SerializeField] private RectTransform vehicleRoot;
        [SerializeField] private RectTransform robot;
        [SerializeField] private RectTransform robotLedgeSpot;
        [SerializeField] private RectTransform ledgeStop;
        [SerializeField] private CanvasGroup repairPanelGroup;

        [Header("Celebration")]
        [SerializeField] private RectTransform starBurstParent;
        [SerializeField] private Image starTemplate;
        [SerializeField] private int starCount = 12;

        [Header("Medal")]
        [SerializeField] private CanvasGroup medalPanel;
        [SerializeField] private RectTransform medal;
        [SerializeField] private RectTransform medalRays;
        [SerializeField] private TextMeshProUGUI medalTitle;
        [Tooltip("Ribbon holding the title; scaled in as one piece.")]
        [SerializeField] private RectTransform medalTitleRoot;
        [SerializeField] private float medalMinDisplay = 4f;

        [Header("Timing")]
        [SerializeField] private float driveDuration = 1.4f;

        private Vector2 vehicleHome;
        private bool homeCaptured;

        private void Awake()
        {
            CaptureHome();
            starTemplate.gameObject.SetActive(false);
            medalPanel.gameObject.SetActive(false);
        }

        private void CaptureHome()
        {
            if (homeCaptured) return;
            vehicleHome = vehicleRoot.anchoredPosition;
            homeCaptured = true;
        }

        public void ResetScene()
        {
            CaptureHome();
            DOTween.Kill(this);
            vehicleRoot.DOKill();
            robot.DOKill();
            vehicle.StopDriving();
            vehicleRoot.anchoredPosition = vehicleHome;
            robot.SetParent(robotLedgeSpot, false);
            robot.anchoredPosition = Vector2.zero;
            robot.localScale = Vector3.one;
            robot.localRotation = Quaternion.identity;
            repairPanelGroup.alpha = 1f;
            medalPanel.gameObject.SetActive(false);
            for (int i = starBurstParent.childCount - 1; i >= 0; i--)
            {
                GameObject child = starBurstParent.GetChild(i).gameObject;
                if (child != starTemplate.gameObject) Destroy(child);
            }
        }

        public IEnumerator Play()
        {
            SoundManager sound = GameManager.Instance.SoundManager;
            repairPanelGroup.DOFade(0f, 0.3f).SetLink(gameObject);
            float rescueVoice = sound.PlayRescue();
            float voiceEnds = Time.time + Mathf.Max(0f, rescueVoice);

            // Drive to the ledge.
            sound.PlaySFX(SoundManager.SfxType.Engine);
            vehicle.StartDriving();
            Vector2 stop = ((RectTransform)vehicleRoot.parent).InverseTransformPoint(ledgeStop.position);
            yield return vehicleRoot.DOAnchorPos(stop, driveDuration).SetEase(Ease.InOutSine).SetLink(gameObject).WaitForCompletion();
            vehicle.StopDriving();

            // Arm / winch lift the robot onto the platform (the robot hops on when there is no arm yet).
            YieldInstruction arm = vehicle.ExtendArm(0.45f);
            if (arm != null) yield return arm;
            vehicle.SpinWinch(0.8f);
            robot.SetParent(vehicle.RobotSeat, true);
            robot.localScale = Vector3.one;
            yield return robot.DOJumpAnchorPos(Vector2.zero, 120f, 1, 0.8f).SetEase(Ease.OutQuad).SetLink(gameObject).WaitForCompletion();
            robot.DOPunchScale(Vector3.one * 0.12f, 0.35f, 6, 0.5f).SetLink(gameObject);
            YieldInstruction retract = vehicle.RetractArm(0.35f);
            if (retract != null) yield return retract;

            // Bring it home.
            vehicle.StartDriving();
            yield return vehicleRoot.DOAnchorPos(vehicleHome, driveDuration).SetEase(Ease.InOutSine).SetLink(gameObject).WaitForCompletion();
            vehicle.StopDriving();

            sound.PlaySFX(SoundManager.SfxType.Cheer);
            StarBurst(robot.position);
            robot.DOJumpAnchorPos(Vector2.zero, 40f, 2, 0.8f).SetLink(gameObject);

            while (Time.time < voiceEnds || sound.IsVoicePlaying) yield return null;
            float outro = sound.PlayLevelOutro();
            yield return new WaitForSeconds(Mathf.Max(1.2f, outro));
        }

        public IEnumerator ShowMedal()
        {
            SoundManager sound = GameManager.Instance.SoundManager;
            medalPanel.gameObject.SetActive(true);
            medalPanel.alpha = 0f;
            medal.localScale = Vector3.zero;
            TitleRoot.localScale = Vector3.zero;
            medalPanel.DOFade(1f, 0.3f).SetLink(gameObject);
            medalRays.DOKill();
            medalRays.DORotate(new Vector3(0f, 0f, -360f), 8f, RotateMode.FastBeyond360).SetEase(Ease.Linear)
                .SetLoops(-1, LoopType.Incremental).SetLink(medalRays.gameObject);
            yield return medal.DOScale(1f, 0.7f).SetEase(Ease.OutBack).SetLink(gameObject).WaitForCompletion();
            TitleRoot.DOScale(1f, 0.4f).SetEase(Ease.OutBack).SetLink(gameObject);
            medal.DOScale(1.06f, 0.6f).SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Yoyo).SetLink(medal.gameObject);
            sound.PlaySFX(SoundManager.SfxType.Cheer);
            StarBurst(medal.position);

            float voice = sound.PlayFinalOutro();
            yield return new WaitForSeconds(Mathf.Max(medalMinDisplay, voice + 0.5f));

            medal.DOKill();
            medalRays.DOKill();
            yield return medalPanel.DOFade(0f, 0.3f).SetLink(gameObject).WaitForCompletion();
            medalPanel.gameObject.SetActive(false);
        }

        private Transform TitleRoot => medalTitleRoot != null ? medalTitleRoot : medalTitle.transform;

        private void StarBurst(Vector3 worldCentre)
        {
            for (int i = 0; i < starCount; i++)
            {
                Image star = Instantiate(starTemplate, starBurstParent);
                star.gameObject.SetActive(true);
                RectTransform rt = star.rectTransform;
                rt.position = worldCentre;
                rt.localScale = Vector3.one * Random.Range(0.5f, 1f);
                float angle = i * Mathf.PI * 2f / starCount + Random.Range(-0.2f, 0.2f);
                Vector2 to = rt.anchoredPosition + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * Random.Range(180f, 320f);
                float d = Random.Range(0.7f, 1f);
                rt.DOAnchorPos(to, d).SetEase(Ease.OutQuad).SetLink(star.gameObject);
                rt.DORotate(new Vector3(0f, 0f, Random.Range(-360f, 360f)), d, RotateMode.FastBeyond360).SetLink(star.gameObject);
                star.DOFade(0f, d).SetEase(Ease.InQuad).SetDelay(0.2f).SetLink(star.gameObject)
                    .OnComplete(() => Destroy(star.gameObject));
            }
        }
    }
}
