using UnityEngine;

namespace ChargeAndSmash
{
    public enum ItemType
    {
        NormalRock,
        GoldOre,
        Gem,
        Iron
    }

    public class ConveyorItem : MonoBehaviour
    {
        public ItemType itemType = ItemType.NormalRock;
        [Range(0.15f, 0.85f)]
        public float targetEnergyPercent = 0.5f; // Random position on energy bar (0.15 to 0.85)
        public int baseScore = 100;
        public Color itemColor = new Color(0.92f, 0.91f, 0.86f);
        public bool wasHit = false;

        [Header("UI & Visual References")]
        public TextMesh beatText;
        public SpriteRenderer spriteRenderer;

        public void Initialize(ItemType type)
        {
            itemType = type;
            wasHit = false;

            // Pick a random target position on the energy bar for this item
            targetEnergyPercent = Random.Range(0.20f, 0.80f);

            switch (type)
            {
                case ItemType.NormalRock:
                    baseScore = 100;
                    itemColor = new Color(0.92f, 0.91f, 0.86f);
                    break;
                case ItemType.GoldOre:
                    baseScore = 250;
                    itemColor = new Color(1.0f, 0.82f, 0.2f);
                    break;
                case ItemType.Gem:
                    baseScore = 500;
                    itemColor = new Color(0.2f, 0.85f, 1.0f);
                    break;
                case ItemType.Iron:
                    baseScore = 300;
                    itemColor = new Color(0.5f, 0.55f, 0.6f);
                    break;
            }

            if (spriteRenderer != null)
            {
                spriteRenderer.color = itemColor;
            }

            if (beatText != null)
            {
                beatText.text = $"{targetEnergyPercent * 2.0f:0.0} beat";
            }
        }
    }
}
