using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace PianoMR
{
    /// <summary>
    /// A button on a world-space menu panel. It doesn't use Unity's EventSystem: the
    /// <see cref="MenuController"/> decides which button is highlighted (pointer or thumbstick)
    /// and calls <see cref="onPressed"/>.
    /// </summary>
    [RequireComponent(typeof(RectTransform))]
    public class MenuButton : MonoBehaviour
    {
        public UnityEvent onPressed = new UnityEvent();

        [SerializeField] Image background;
        [SerializeField] Text label;
        [SerializeField] Color normalColor = new Color(0.16f, 0.17f, 0.21f, 0.96f);
        [SerializeField] Color highlightColor = new Color(0.25f, 0.5f, 0.95f, 1f);
        [SerializeField] Color pressColor = new Color(0.75f, 0.88f, 1f, 1f);
        [SerializeField] float highlightScale = 1.05f;

        bool _highlighted;
        float _flash;

        public RectTransform Rect => (RectTransform)transform;
        public string Label => label != null ? label.text : name;

        public void SetHighlighted(bool on) => _highlighted = on;

        public void SetLabel(string text)
        {
            if (label != null) label.text = text;
        }

        /// <summary>Short bright flash, shown when the button is pressed.</summary>
        public void Flash() => _flash = 1f;

        /// <summary>True when a world-space point on the panel lies inside this button.</summary>
        public bool Contains(Vector3 worldPoint)
        {
            Vector2 local = Rect.InverseTransformPoint(worldPoint);
            return Rect.rect.Contains(local);
        }

        void Awake()
        {
            if (background == null) background = GetComponent<Image>();
            if (label == null) label = GetComponentInChildren<Text>();
            if (background != null) background.color = normalColor;
        }

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            _flash = Mathf.MoveTowards(_flash, 0f, dt * 5f);
            float k = 1f - Mathf.Exp(-18f * dt);

            if (background != null)
            {
                Color target = Color.Lerp(_highlighted ? highlightColor : normalColor, pressColor, _flash);
                background.color = Color.Lerp(background.color, target, k);
            }
            float scale = (_highlighted ? highlightScale : 1f) - _flash * 0.03f;
            transform.localScale = Vector3.Lerp(transform.localScale, Vector3.one * scale, k);
        }
    }
}
