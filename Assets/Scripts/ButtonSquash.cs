using UnityEngine;
using UnityEngine.EventSystems;

namespace Titanica
{
    /// <summary>Press squishes the button. It does not use scaled time, so it still moves on the game-over freeze.</summary>
    public class ButtonSquash : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
    {
        Vector3 _rest;

        void Awake()
        {
            _rest = transform.localScale;
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            transform.localScale = new Vector3(_rest.x * 0.94f, _rest.y * 0.88f, _rest.z);
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            transform.localScale = _rest;
        }
    }
}
