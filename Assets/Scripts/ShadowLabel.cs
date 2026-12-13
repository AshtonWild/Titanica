using TMPro;
using UnityEngine;

namespace Titanica
{
    /// <summary>Copies the source line so the offset copy can sit behind it as a drop shadow.</summary>
    public class ShadowLabel : MonoBehaviour
    {
        public TMP_Text source;
        TMP_Text _self;

        void Awake()
        {
            _self = GetComponent<TMP_Text>();
        }

        void LateUpdate()
        {
            if (source != null && _self.text != source.text)
                _self.text = source.text;
        }
    }
}
