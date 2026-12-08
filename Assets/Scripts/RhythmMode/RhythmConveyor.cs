using System.Collections.Generic;
using UnityEngine;

namespace ChargeAndSmash.RhythmMode
{
    public class RhythmConveyor : MonoBehaviour
    {
        public static RhythmConveyor Instance { get; private set; }

        [Header("Waypoints")]
        public Transform spawnPoint;
        public Transform hitPoint;
        public Transform missPoint;

        [Header("Belt Visuals")]
        public SpriteRenderer beltTrackRenderer;
        public float beltScrollSpeed = 1.5f;

        [Header("Spawn Settings")]
        public GameObject rockPrefab;
        public Sprite normalRockSprite;
        public Sprite crackedRockSprite;
        public Sprite chargeRingSprite;

        [Tooltip("Spawn cadence in beats (e.g. 4.0 beats gives a clean 3-beat travel + 1-beat rest)")]
        public float spawnIntervalBeats = 4.0f;
        public bool autoSpawn = true;

        private readonly List<RhythmItem> spawnedRocks = new List<RhythmItem>();
        private float nextSpawnBeat = 0.5f;
        private int spawnSequenceIndex = 0;
        private Material beltMaterial;

        public RhythmItem ActiveRock { get; private set; }

        private void Awake()
        {
            if (Instance == null) Instance = this;
            else Destroy(gameObject);
        }

        private void Start()
        {
            if (beltTrackRenderer != null)
            {
                beltMaterial = beltTrackRenderer.material;
            }

            nextSpawnBeat = 0.5f; // First rock spawns half a beat after game start
        }

        private void Update()
        {
            if (RhythmGameManager.Instance == null || RhythmGameManager.Instance.currentState != RhythmGameState.Playing)
                return;

            float currentBeat = RhythmGameManager.Instance.currentBeatTime;

            // 1. Spawning
            if (autoSpawn && currentBeat >= nextSpawnBeat)
            {
                SpawnNextRock();
                nextSpawnBeat += spawnIntervalBeats;
            }

            // 2. Di chuyển các khối đá theo nhịp
            UpdateRockMovements();

            // 3. Cập nhật khối đá đang là mục tiêu (ActiveRock)
            UpdateActiveRock();

            // 4. Scroll băng chuyền visual
            if (beltMaterial != null)
            {
                beltMaterial.mainTextureOffset += new Vector2(Time.deltaTime * beltScrollSpeed, 0);
            }
        }

        private void SpawnNextRock()
        {
            if (rockPrefab == null || spawnPoint == null) return;

            GameObject obj = Instantiate(rockPrefab, spawnPoint.position, Quaternion.identity);
            RhythmItem item = obj.GetComponent<RhythmItem>();
            if (item == null) item = obj.AddComponent<RhythmItem>();

            // Luân phiên các loại đá: Sắt -> Vàng -> Kim Cương -> Vàng -> Sắt
            RockType[] pattern = { RockType.Iron, RockType.Gold, RockType.Diamond, RockType.Gold };
            RockType chosenType = pattern[spawnSequenceIndex % pattern.Length];
            spawnSequenceIndex++;

            item.Initialize(chosenType, normalRockSprite, crackedRockSprite, chargeRingSprite);
            spawnedRocks.Add(item);
        }

        private void UpdateRockMovements()
        {
            if (spawnPoint == null || hitPoint == null || missPoint == null) return;

            Vector3 pSpawn = spawnPoint.position;
            Vector3 pHit = hitPoint.position;
            Vector3 pMiss = missPoint.position;

            for (int i = spawnedRocks.Count - 1; i >= 0; i--)
            {
                RhythmItem rock = spawnedRocks[i];
                if (rock == null)
                {
                    spawnedRocks.RemoveAt(i);
                    continue;
                }

                float beats = rock.elapsedBeats;

                // Từ 0 -> 3.0 Beat: Di chuyển chính xác từ spawnPoint đến hitPoint
                if (beats <= rock.T0_Beats)
                {
                    float t = Mathf.Clamp01(beats / rock.T0_Beats);
                    rock.transform.position = Vector3.Lerp(pSpawn, pHit, t);
                }
                // Sau 3.0 Beat: Tiếp tục trôi từ hitPoint về missPoint
                else
                {
                    float tPast = Mathf.Clamp01((beats - rock.T0_Beats) / 1.5f);
                    rock.transform.position = Vector3.Lerp(pHit, pMiss, tPast);

                    // Khi vượt qua missPoint -> Rơi khỏi băng chuyền và hủy
                    if (beats >= rock.T0_Beats + 1.5f)
                    {
                        spawnedRocks.RemoveAt(i);
                        Destroy(rock.gameObject);
                        continue;
                    }
                }
            }
        }

        private void UpdateActiveRock()
        {
            RhythmItem closest = null;
            float smallestRemainingBeats = float.MaxValue;

            for (int i = 0; i < spawnedRocks.Count; i++)
            {
                RhythmItem rock = spawnedRocks[i];
                if (rock == null || rock.isResolved) continue;

                // Đang trên đường tới búa hoặc vừa tới búa (chưa qua khỏi búa quá xa)
                float remaining = rock.T0_Beats - rock.elapsedBeats;
                if (remaining >= -0.3f && remaining < smallestRemainingBeats)
                {
                    smallestRemainingBeats = remaining;
                    closest = rock;
                }
            }

            if (closest != ActiveRock)
            {
                ActiveRock = closest;
                if (ActiveRock != null && RhythmChargeBarUI.Instance != null)
                {
                    RhythmChargeBarUI.Instance.ConfigureForRock(ActiveRock);
                }
            }
        }

        public void RemoveRock(RhythmItem rock)
        {
            if (spawnedRocks.Contains(rock))
            {
                spawnedRocks.Remove(rock);
            }
            if (ActiveRock == rock)
            {
                ActiveRock = null;
            }
        }
    }
}
