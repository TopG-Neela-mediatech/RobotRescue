using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

namespace tmkoc.robotrescue
{
    // One object on the tray / belt. Pivot is bottom-centre so it sits on the belt surface.
    [RequireComponent(typeof(Image))]
    public class BeltItem : MonoBehaviour
    {
        private Image image;
        public PartInfo Info { get; private set; }
        public PartType Type => Info.type;
        public bool IsMagnetic => Info.IsMagnetic;
        public RectTransform Rect { get; private set; }
        public Image Image => image;

        public void Init(PartInfo info)
        {
            Info = info;
            Rect = (RectTransform)transform;
            image = GetComponent<Image>();
            image.sprite = info.sprite;
            image.preserveAspect = true;
            image.raycastTarget = false;
            Rect.anchorMin = Rect.anchorMax = new Vector2(0.5f, 0.5f);
            Rect.pivot = new Vector2(0.5f, 0f);
            Rect.sizeDelta = info.size;
            Rect.localScale = Vector3.one;
            Rect.localRotation = Quaternion.identity;
            gameObject.name = "Item_" + info.type;
        }

        // Wood / plastic: a little shake as the magnet touches it and leaves it behind.
        public void Wobble()
        {
            Rect.DOKill(true);
            Rect.DOShakeRotation(0.35f, new Vector3(0f, 0f, 14f), 12, 90f).SetLink(gameObject);
        }

        public void Pulse()
        {
            Rect.DOKill(true);
            Rect.DOPunchScale(Vector3.one * 0.15f, 0.4f, 6, 0.6f).SetLink(gameObject);
        }
    }
}
