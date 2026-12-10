using System.Collections;
using UnityEngine;

namespace tmkoc.robotrescue
{
    // The stranded robot (Build_A_Bot rig). The rig lives off-screen on its own layer; RobotRigCamera renders it into a
    // RenderTexture that a RawImage shows in the UI, so it moves with the canvas like any other UI element.
    // States: Idle (worried sway), Dance (RobotDance1: a part fits / rescued), Sad (head shake: wrong pick), Lose (slump).
    public class RobotCharacter : MonoBehaviour
    {
        [SerializeField] private Animator animator;

        private static readonly int IdleHash = Animator.StringToHash("Idle");
        private static readonly int DanceHash = Animator.StringToHash("Dance");
        private static readonly int SadHash = Animator.StringToHash("Sad");
        private static readonly int LoseHash = Animator.StringToHash("Lose");

        private Coroutine backToIdle;
        private bool locked; // won / lost: no more short reactions until the next level

        public void PlayIdle()
        {
            locked = false;
            StopBack();
            Fire(IdleHash);
        }

        // seconds <= 0: keep dancing (rescued).
        public void PlayDance(float seconds = 0f)
        {
            if (locked) return;
            StopBack();
            Fire(DanceHash);
            if (seconds > 0f) backToIdle = StartCoroutine(BackToIdle(seconds));
            else locked = true;
        }

        public void PlaySad()
        {
            if (locked) return;
            StopBack();
            Fire(SadHash); // the Sad state returns to Idle by itself
        }

        public void PlayLose()
        {
            StopBack();
            locked = true;
            Fire(LoseHash);
        }

        private void Fire(int trigger)
        {
            if (animator == null || !animator.isActiveAndEnabled) return;
            foreach (int t in new[] { IdleHash, DanceHash, SadHash, LoseHash }) animator.ResetTrigger(t);
            animator.SetTrigger(trigger);
        }

        private IEnumerator BackToIdle(float seconds)
        {
            yield return new WaitForSeconds(seconds);
            backToIdle = null;
            if (!locked) Fire(IdleHash);
        }

        private void StopBack()
        {
            if (backToIdle != null) StopCoroutine(backToIdle);
            backToIdle = null;
        }
    }
}
