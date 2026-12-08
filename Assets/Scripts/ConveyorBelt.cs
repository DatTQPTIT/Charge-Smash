using UnityEngine;
using System.Collections.Generic;

namespace ChargeAndSmash
{
    public class ConveyorBelt : MonoBehaviour
    {
        public static ConveyorBelt Instance { get; private set; }

        [Header("Positions")]
        public Transform spawnPoint;
        public Transform hitPoint;
        public Transform missPoint;

        [Header("Belt Settings")]
        public float speed = 3.5f;
        public float spawnIntervalBeats = 2.5f;
        public float targetZoneRadius = 1.2f;
        public GameObject itemPrefab;

        public ConveyorItem lockedItem { get; private set; }

        private List<ConveyorItem> activeItems = new List<ConveyorItem>();
        private float spawnTimer = 0f;

        private void Awake()
        {
            if (Instance == null) Instance = this;
            else Destroy(gameObject);
        }

        private void Update()
        {
            if (GameManager.Instance == null || GameManager.Instance.currentState != GameState.Playing)
                return;

            bool isCharging = HammerController.Instance != null && HammerController.Instance.isCharging;

            // Handle Item Spawning (only when not charging)
            if (!isCharging)
            {
                spawnTimer += Time.deltaTime;
                float timePerBeat = 60f / GameManager.Instance.bpm;
                float spawnTime = spawnIntervalBeats * timePerBeat;

                if (spawnTimer >= spawnTime)
                {
                    spawnTimer = 0f;
                    SpawnRandomItem();
                }
            }

            // Move Items Leftward
            for (int i = activeItems.Count - 1; i >= 0; i--)
            {
                ConveyorItem item = activeItems[i];
                if (item == null)
                {
                    activeItems.RemoveAt(i);
                    continue;
                }

                // If player is holding SPACE (charging) and this is the locked target item:
                if (isCharging && item == lockedItem)
                {
                    // Move smoothly towards hit point and HOLD it there!
                    float targetX = hitPoint.position.x;
                    if (item.transform.position.x > targetX)
                    {
                        float newX = Mathf.MoveTowards(item.transform.position.x, targetX, speed * 2.5f * Time.deltaTime);
                        item.transform.position = new Vector3(newX, item.transform.position.y, item.transform.position.z);
                    }
                    else
                    {
                        item.transform.position = new Vector3(targetX, item.transform.position.y, item.transform.position.z);
                    }
                }
                else if (isCharging && item != lockedItem)
                {
                    // Pause other items behind while current locked item is held for charging
                }
                else
                {
                    // Normal belt movement when not charging
                    item.transform.Translate(Vector3.left * speed * Time.deltaTime, Space.World);

                    // Check miss point
                    if (!item.wasHit && item.transform.position.x < missPoint.position.x)
                    {
                        GameManager.Instance.RegisterMiss();
                        Destroy(item.gameObject);
                        activeItems.RemoveAt(i);
                    }
                }
            }
        }

        public void SpawnRandomItem()
        {
            if (itemPrefab == null || spawnPoint == null) return;

            GameObject itemObj = Instantiate(itemPrefab, spawnPoint.position, Quaternion.identity, transform);
            ConveyorItem item = itemObj.GetComponent<ConveyorItem>();
            if (item != null)
            {
                int rnd = Random.Range(0, 100);
                ItemType type = ItemType.NormalRock;
                if (rnd > 85) type = ItemType.Gem;
                else if (rnd > 65) type = ItemType.GoldOre;
                else if (rnd > 45) type = ItemType.Iron;

                item.Initialize(type);
                activeItems.Add(item);
            }
        }

        public ConveyorItem GetItemInTargetZone()
        {
            ConveyorItem closest = null;
            float minDistance = float.MaxValue;

            if (hitPoint == null) return null;

            foreach (var item in activeItems)
            {
                if (item == null || item.wasHit) continue;
                float dist = Mathf.Abs(item.transform.position.x - hitPoint.position.x);
                if (dist <= targetZoneRadius && dist < minDistance)
                {
                    minDistance = dist;
                    closest = item;
                }
            }
            return closest;
        }

        public ConveyorItem GetClosestIncomingItem()
        {
            ConveyorItem closest = null;
            float minDistance = float.MaxValue;

            if (hitPoint == null) return null;

            foreach (var item in activeItems)
            {
                if (item == null || item.wasHit) continue;
                float diff = item.transform.position.x - hitPoint.position.x;
                if (diff >= -targetZoneRadius && diff < minDistance)
                {
                    minDistance = diff;
                    closest = item;
                }
            }
            return closest ?? GetItemInTargetZone();
        }

        public ConveyorItem GetClosestTargetItem()
        {
            return lockedItem ?? GetItemInTargetZone() ?? GetClosestIncomingItem();
        }

        public void LockTargetItem(ConveyorItem item)
        {
            lockedItem = item;
        }

        public void ClearLockedItem()
        {
            lockedItem = null;
        }

        public void RemoveItem(ConveyorItem item)
        {
            if (item == lockedItem) lockedItem = null;
            if (activeItems.Contains(item))
            {
                activeItems.Remove(item);
            }
            Destroy(item.gameObject);
        }

        public void ClearAllItems()
        {
            lockedItem = null;
            foreach (var item in activeItems)
            {
                if (item != null) Destroy(item.gameObject);
            }
            activeItems.Clear();
            spawnTimer = 0f;
        }
    }
}
