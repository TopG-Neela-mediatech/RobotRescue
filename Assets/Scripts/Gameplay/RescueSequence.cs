using System.Collections;
using DG.Tweening;
using UnityEngine;

namespace tmkoc.robotrescue
{
    // End of every level: the repaired truck stays parked and the robot jumps down from its shelf onto the roof,
    // leaving a sparkle trail, kicking up dust on landing and celebrating with stars and confetti.
    // The final mission ends the same way (bigger confetti and the final outro line); there is no medal screen.
    public class RescueSequence : MonoBehaviour
    {
        [Header("Actors")]
        [SerializeField] private VehicleRig vehicle;
        [SerializeField] private RectTransform vehicleRoot;
        [SerializeField] private RectTransform robot;
        [SerializeField] private RectTransform robotLedgeSpot;
        [SerializeField] private CanvasGroup repairPanelGroup;

        [Header("Timing")]
        [SerializeField] private float jumpDuration = 0.9f;
        [SerializeField] private float jumpHeight = 140f;

        private Vector2 vehicleHome;
        private bool homeCaptured;

        private void Awake() => CaptureHome();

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
            vehicleRoot.anchoredPosition = vehicleHome;
            robot.SetParent(robotLedgeSpot, false);
            robot.anchoredPosition = Vector2.zero;
            robot.localScale = Vector3.one;
            robot.localRotation = Quaternion.identity;
            repairPanelGroup.alpha = 1f;
            UiFx.Instance?.Clear();
        }

        public IEnumerator Play(bool finalMission)
        {
            SoundManager sound = GameManager.Instance.SoundManager;
            UiFx fx = UiFx.Instance;
            repairPanelGroup.DOFade(0f, 0.3f).SetLink(gameObject);
            float rescueVoice = sound.PlayRescue();
            float voiceEnds = Time.time + Mathf.Max(0f, rescueVoice);

            // The robot crouches, hops off its shelf with a sparkle trail and lands on the truck's roof.
            yield return new WaitForSeconds(0.2f);
            yield return robot.DOScale(new Vector3(1.08f, 0.9f, 1f), 0.15f).SetEase(Ease.OutQuad).SetLink(gameObject).WaitForCompletion();
            robot.SetParent(vehicle.RobotSeat, true);
            robot.DOScale(Vector3.one, 0.25f).SetEase(Ease.OutBack).SetLink(gameObject);
            fx?.Follow(robot, jumpDuration, UiFx.Sun, new Color(1f, 0.6f, 0.9f, 0f), 46f, 0.02f);
            yield return robot.DOJumpAnchorPos(Vector2.zero, jumpHeight, 1, jumpDuration).SetEase(Ease.InOutSine).SetLink(gameObject).WaitForCompletion();
            fx?.Landing(vehicle.RobotSeat.position, 200f);
            vehicle.PlayLanding();
            robot.DOPunchScale(new Vector3(0.12f, -0.12f, 0f), 0.35f, 6, 0.5f).SetLink(gameObject);
            sound.PlaySFX(SoundManager.SfxType.Engine);
            yield return vehicle.SpinWheels(1, 0.7f);

            sound.PlaySFX(SoundManager.SfxType.Cheer);
            GameManager.Instance.Robot?.PlayDance();
            fx?.Celebrate(robot.position);
            fx?.Confetti(finalMission ? 1f : 0.6f);
            robot.DOJumpAnchorPos(Vector2.zero, 40f, 2, 0.8f).SetLink(gameObject);
            if (finalMission) StartCoroutine(SecondVolley());

            while (Time.time < voiceEnds || sound.IsVoicePlaying) yield return null;
            // Final mission: the closing line of the whole game instead of a level outro.
            float outro = finalMission ? sound.PlayFinalOutro() : sound.PlayLevelOutro();
            yield return new WaitForSeconds(Mathf.Max(1.2f, outro));
        }

        private IEnumerator SecondVolley()
        {
            yield return new WaitForSeconds(1.1f);
            UiFx.Instance?.Confetti(1f);
            UiFx.Instance?.Celebrate(vehicleRoot.position);
        }
    }
}
