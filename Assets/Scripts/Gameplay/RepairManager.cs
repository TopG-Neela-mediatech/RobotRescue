using System;
using System.Collections;
using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

namespace tmkoc.robotrescue
{
    // The repair list lives on the truck itself (one grey cut-out per needed part; on ordered levels the next one glows).
    // Decides what happens to a steel part the magnet lifted: fit it into the vehicle, send it back to the belt (too
    // early), or a spare (steel but not needed): it goes back to its place on the belt.
    public class RepairManager : MonoBehaviour
    {
        public enum Outcome { Fit, TooEarly, Spare }

        [Header("Vehicle")]
        [SerializeField] private VehicleRig vehicle;


        [Header("Flight")]
        [SerializeField] private RectTransform flyLayer;
        [SerializeField] private float flyDuration = 0.8f;
        [SerializeField] private float flyJump = 160f;

        // One entry per required part, in the order the level lists them.
        private class Step { public PartType part; public bool done; }
        private readonly List<Step> slots = new List<Step>();
        private LevelData level;
        private int fittedCount;

        public event Action OnAllRepaired;
        public bool IsComplete => level != null && fittedCount >= slots.Count;
        public bool RequireOrder => level != null && level.RequireOrder;
        public VehicleRig Vehicle => vehicle;

        // The part the child should look for now (ordered levels), or the first missing one.
        public PartType CurrentTarget
        {
            get
            {
                foreach (Step s in slots) if (!s.done) return s.part;
                return PartType.None;
            }
        }

        public List<PartType> MissingParts
        {
            get
            {
                List<PartType> list = new List<PartType>();
                foreach (Step s in slots) if (!s.done) list.Add(s.part);
                return list;
            }
        }

        public void Setup(LevelData data, PartCatalog catalog)
        {
            ClearAll();
            level = data;
            fittedCount = 0;
            foreach (PartType part in data.RequiredParts) slots.Add(new Step { part = part });
            vehicle.ResetRig();
            vehicle.ShowSilhouettes(data, catalog);
            RefreshSlotStates();
        }

        // Ordered levels: the cut-out of the part to pick next glows on the truck, the later ones wait dimmed.
        private void RefreshSlotStates()
        {
            vehicle.HighlightNext(level.RequireOrder ? CurrentTarget : PartType.None);
        }

        public Outcome Evaluate(PartType part)
        {
            Step slot = FindOpenSlot(part);
            if (slot == null) return Outcome.Spare;
            if (level.RequireOrder && part != CurrentTarget) return Outcome.TooEarly;
            return Outcome.Fit;
        }

        private Step FindOpenSlot(PartType part)
        {
            foreach (Step s in slots)
                if (s.part == part && !s.done) return s;
            return null;
        }

        // A useful part flies onto its cut-out on the truck and the truck reacts.
        public IEnumerator FitPart(BeltItem item)
        {
            Step slot = FindOpenSlot(item.Type);
            SoundManager sound = GameManager.Instance.SoundManager;
            sound.PlaySFX(SoundManager.SfxType.Correct);
            // Correct part picked up: the robot smiles. For the last part it keeps smiling to the end of the level.
            GameManager.Instance.Robot?.Smile(fittedCount + 1 >= slots.Count);
            slot.done = true;
            vehicle.HighlightNext(PartType.None); // the glow leaves while the part is in the air

            // Throw the part onto its grey cut-out on the truck; it lands exactly over it and replaces it.
            RectTransform fitPoint = vehicle.FitPointFor(item.Type);
            UiFx.Instance?.Follow(item.Rect, flyDuration, new Color(1f, 0.95f, 0.55f, 0.7f), new Color(1f, 0.6f, 0.2f, 0f), 26f, 0.04f); // light trail
            yield return FlyTo(item.Rect, fitPoint, fitPoint.rect.size, 1f);

            item.Rect.SetParent(fitPoint, true);
            item.Rect.anchoredPosition = Vector2.zero;
            item.Rect.localRotation = Quaternion.identity;
            vehicle.ClearSilhouette(item.Type);
            UiFx.Instance?.Fit(fitPoint.TransformPoint(fitPoint.rect.center), Mathf.Max(fitPoint.rect.width, fitPoint.rect.height));
            item.Rect.DOPunchScale(Vector3.one * 0.25f, 0.35f, 6, 0.6f).SetLink(item.gameObject);
            GameManager.Instance.Robot?.PlayDance(1.4f);
            float voice = sound.PlayFitted(item.Type);
            yield return vehicle.PlayMechanism(item.Type);

            fittedCount++;
            RefreshSlotStates();
            if (IsComplete)
            {
                // Let the "it fits" line finish before the rescue starts.
                if (voice > 0f) yield return new WaitForSeconds(Mathf.Max(0f, voice - 1.2f));
                OnAllRepaired?.Invoke();
            }
        }

        // A spare steel part: magnetic, but not needed. No tray in the scene: a soft "not this one" and the crane puts
        // it back in its place on the belt.
        public void PlaySpare(BeltItem item)
        {
            SoundManager sound = GameManager.Instance.SoundManager;
            sound.PlaySFX(SoundManager.SfxType.Wrong); // metal, but not a part we need
            sound.PlaySpare();
            UiFx.Instance?.Spare(item.Rect.position);
        }

        // Too early in Levels 3-5: the current target pulses and the guide repeats its name.
        public void PlayTooEarly()
        {
            SoundManager sound = GameManager.Instance.SoundManager;
            sound.PlaySFX(SoundManager.SfxType.Wrong);
            sound.PlayNotYet(CurrentTarget);
            PulseCurrentSlot();
        }

        // Points at what is still needed, on the truck: the next part on ordered levels, every missing part otherwise.
        public void PulseCurrentSlot()
        {
            foreach (Step s in slots)
            {
                if (s.done) continue;
                vehicle.Attention(s.part);
                if (level.RequireOrder) return;
            }
        }

        private IEnumerator FlyTo(RectTransform item, RectTransform target, Vector2 size, float scale)
        {
            item.DOKill();
            item.SetParent(flyLayer, true);
            // Re-pivot to the centre without the part jumping on screen.
            Vector2 newPivot = new Vector2(0.5f, 0.5f);
            Vector2 shift = Vector2.Scale(newPivot - item.pivot, Vector2.Scale(item.rect.size, item.localScale));
            item.pivot = newPivot;
            item.localPosition += (Vector3)shift;
            Sequence seq = DOTween.Sequence().SetLink(item.gameObject);
            seq.Append(item.DOJump(target.position, flyJump * flyLayer.lossyScale.y, 1, flyDuration).SetEase(Ease.InOutSine));
            seq.Join(item.DOSizeDelta(size, flyDuration).SetEase(Ease.InOutSine));
            seq.Join(item.DOScale(scale, flyDuration));
            seq.Join(item.DOLocalRotate(new Vector3(0f, 0f, 360f), flyDuration, RotateMode.FastBeyond360));
            yield return seq.WaitForCompletion();
            item.anchorMin = item.anchorMax = new Vector2(0.5f, 0.5f);
        }

        private void ClearAll()
        {
            slots.Clear();
        }
    }
}
