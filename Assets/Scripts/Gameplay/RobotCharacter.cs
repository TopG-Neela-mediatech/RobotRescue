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
        [Header("Face (on the screen, follows Face_Bone)")]
        [SerializeField] private SpriteRenderer face;
        [SerializeField] private Sprite worriedFace; // level running: the robot is stuck
        [SerializeField] private Sprite normalFace;  // level complete: rescued

        private static readonly int IdleHash = Animator.StringToHash("Idle");
        private static readonly int DanceHash = Animator.StringToHash("Dance");
        private static readonly int SadHash = Animator.StringToHash("Sad");
        private static readonly int LoseHash = Animator.StringToHash("Lose");

        private Coroutine backToIdle;
        private bool locked; // won / lost: no more short reactions until the next level
        private bool smileHeld; // the last part is in: smile until the level ends

        // Level start: worried until it is rescued.
        public void PlayIdle()
        {
            locked = false;
            smileHeld = false;
            SetFace(worriedFace);
            StopBack();
            Fire(IdleHash);
        }

        // seconds <= 0: keep dancing (rescued).
        public void PlayDance(float seconds = 0f)
        {
            if (locked) return;
            StopBack();
            SetFace(normalFace); // every celebration smiles
            Fire(DanceHash);
            if (seconds > 0f) backToIdle = StartCoroutine(BackToIdle(seconds));
            else { locked = true; SetFace(normalFace); } // rescued: level complete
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
            smileHeld = false;
            SetFace(worriedFace);
            Fire(LoseHash);
        }

        // A correct part was picked up: smile. forGood (the last part): keep smiling until the level ends.
        public void Smile(bool forGood = false)
        {
            if (forGood) smileHeld = true;
            SetFace(normalFace);
        }

        private void SetFace(Sprite sprite)
        {
            if (face != null && sprite != null) face.sprite = sprite;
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
            if (!locked)
            {
                Fire(IdleHash);
                if (!smileHeld) SetFace(worriedFace); // celebration over: worried again until the next part
            }
        }

        private void StopBack()
        {
            if (backToIdle != null) StopCoroutine(backToIdle);
            backToIdle = null;
        }
    }
}
