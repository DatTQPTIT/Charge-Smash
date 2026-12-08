using UnityEngine;

namespace ChargeAndSmash
{
    public class TargetPulse : MonoBehaviour
    {
        public float pulseSpeed = 4f;
        public float minScale = 1.6f;
        public float maxScale = 1.9f;

        private SpriteRenderer sr;

        private void Start()
        {
            sr = GetComponent<SpriteRenderer>();
        }

        private void Update()
        {
            float t = (Mathf.Sin(Time.time * pulseSpeed) + 1f) * 0.5f;
            float scale = Mathf.Lerp(minScale, maxScale, t);
            transform.localScale = new Vector3(scale, scale, 1f);

            if (sr != null)
            {
                Color c = sr.color;
                c.a = Mathf.Lerp(0.75f, 1.0f, t);
                sr.color = c;
            }
        }
    }
}
