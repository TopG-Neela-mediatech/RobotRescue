using UnityEngine;
using UnityEngine.EventSystems;

namespace tmkoc.robotrescue
{
    // Put on the rail / carriage hit area: press or drag anywhere on it to move the carriage there.
    public class CraneDragHandle : MonoBehaviour, IPointerDownHandler, IDragHandler
    {
        [SerializeField] private CraneController crane;

        public void OnPointerDown(PointerEventData eventData) => crane.BeginDrag(eventData);
        public void OnDrag(PointerEventData eventData) => crane.DragTo(eventData);
    }
}
