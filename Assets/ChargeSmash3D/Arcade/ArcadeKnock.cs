using UnityEngine;

namespace ChargeAndSmash.ThreeD.Arcade
{
    // ======================================================================================
    //  Item size by difficulty, and the hammer head knocking items off the belt.
    //
    //  Size: the harder an item is to smash (the % charge it needs), the bigger it is:
    //  fruit (30%) smallest, can (50%) a bit bigger, gem (70%) the biggest.
    //
    //  Knock: right after the hammer slams onto the belt, its head sits there for a moment. An item that
    //  rides into the head hits it and is thrown off the left or right of the belt, flying towards the player
    //  (the camera). A fruit leaves a juice splash on the screen, a can or gem leaves a light crack; both fade
    //  after a couple of seconds. Knocking an item off counts as letting it pass (no combo penalty, as before).
    // ======================================================================================
    public sealed partial class ArcadeGame
    {
        private const float KnockSeconds = .95f;   // flight time to the screen
        private ArcadeScreenFx screenFx;

        private static float CategoryScale(ArcadeObjectType type)
        {
            switch (type)
            {
                case ArcadeObjectType.Soft: return .75f;
                case ArcadeObjectType.Medium: return 1.15f;
                case ArcadeObjectType.Hard: return 1.65f;
                default: return 1f;
            }
        }

        private void InitScreenFx()
        {
            ArcadeScreenFx old = GetComponent<ArcadeScreenFx>();
            if (old != null) Destroy(old);
            screenFx = gameObject.AddComponent<ArcadeScreenFx>();
            screenFx.Init(hudCanvas);
        }

        // the real head of the hammer (its renderers), used to see whether an item is touching it
        private MeshRenderer[] hammerHeadParts;

        private void CacheHammerHead()
        {
            hammerHeadParts = new MeshRenderer[0];
            if (hammerPivot == null) return;
            var list = new System.Collections.Generic.List<MeshRenderer>();
            foreach (MeshRenderer r in hammerPivot.GetComponentsInChildren<MeshRenderer>())
                if (r.name == "Hammer head" || r.name == "Hammer red face" || r.name == "Hammer top enamel") list.Add(r);
            hammerHeadParts = list.ToArray();
        }

        private bool PointInHammerHead(Vector3 world)
        {
            foreach (MeshRenderer r in hammerHeadParts)
            {
                if (r == null) continue;
                MeshFilter mf = r.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) continue;
                Bounds lb = mf.sharedMesh.bounds;
                Vector3 local = r.transform.InverseTransformPoint(world);
                if (lb.Contains(local)) return true;
            }
            return false;
        }

        private static bool CanBeKnocked(MovingItem item)
        {
            return !item.sched.isFrenzyBonus;
        }

        // called from UpdateItems for an item that is still riding the belt: if it touches the hammer head, it is thrown off
        private void CheckKnock(MovingItem item, float x, double now)
        {
            if (item.knocked || item.falling || item.resolved || item.visual == null) return;
            if (!CanBeKnocked(item) || FeverActive || phase == Phase.Dropping) return;
            if (levelMode && beltFrozen) return; // tutorial: objects placed under the resting hammer stay put // a drop is settled at the moment of impact
            if (x < HammerX - .9f || x > HammerX + 2.2f) return;
            if (hammerHeadParts == null) CacheHammerHead();
            if (hammerHeadParts.Length == 0) return;
            float s = item.baseScale.x;
            float half = .4f * s;
            // points on the item's front face and centre, from the belt up to its top
            for (int i = 0; i < 3; i++)
            {
                float y = ObjectY + s * (.12f + .38f * i);
                if (PointInHammerHead(new Vector3(x - half, y, 0f)) || PointInHammerHead(new Vector3(x, y, 0f)))
                {
                    StartKnock(item);
                    return;
                }
            }
        }

        private void StartKnock(MovingItem item)
        {
            item.knocked = true;
            item.knockT = 0f;
            if (!item.passed)
            {
                item.passed = true;
                OnPassedHammer(item);
            }
            if (item.tag != null) item.tag.gameObject.SetActive(false);

            Camera c = cam != null ? cam : Camera.main;
            item.knockStart = item.visual.transform.position;
            float side = Random.value < .5f ? -1f : 1f;
            float sx = Screen.width * (.5f + side * Random.Range(.12f, .3f));
            float sy = Screen.height * Random.Range(.4f, .66f);
            item.knockEnd = c != null ? c.ScreenToWorldPoint(new Vector3(sx, sy, 6f)) : item.knockStart + new Vector3(side * 3f, 2f, -10f);
            item.knockArc = Random.Range(1.4f, 2.3f);
            item.fallSpin = new Vector3(Random.Range(-420f, 420f), Random.Range(-420f, 420f), Random.Range(-520f, 520f));
            Vector2 hud;
            item.knockHud = WorldToHud(item.knockEnd, out hud) ? hud : new Vector2(side * 380f, 80f);

            PlaySfx(ArcadeAudio.Id.Weak, .7f);
            if (juice != null) juice.Dust(item.knockStart + Vector3.up * .4f, new Color(.85f, .85f, .8f, .7f));
        }

        private void UpdateKnock(MovingItem item)
        {
            if (item.visual == null) { item.binned = true; return; }
            item.knockT += Time.deltaTime / KnockSeconds;
            float t = Mathf.Clamp01(item.knockT);
            float e = Mathf.Pow(t, 1.6f);
            Transform tr = item.visual.transform;
            tr.position = Vector3.Lerp(item.knockStart, item.knockEnd, e) + Vector3.up * (item.knockArc * Mathf.Sin(t * Mathf.PI));
            // an orthographic camera has no perspective, so the item is scaled up as it nears the glass
            tr.localScale = item.baseScale * (1f + 2.6f * t * t);
            tr.Rotate(item.fallSpin * Time.deltaTime, Space.World);
            if (item.knockT >= 1f) KnockImpact(item);
        }

        private void KnockImpact(MovingItem item)
        {
            ArcadeObjectType type = item.spec.type;
            if (screenFx != null)
            {
                if (type == ArcadeObjectType.Soft)
                    screenFx.Splash(item.knockHud, FruitJuice[Mathf.Clamp(item.variant, 0, FruitJuice.Length - 1)], 6);
                else
                    screenFx.Crack(item.knockHud);
            }
            if (feedbackSounds && audio != null)
            {
                if (type == ArcadeObjectType.Soft) audio.PlayItem(0, true, .75f);
                else audio.PlayItem(type == ArcadeObjectType.Medium ? 1 : 2, false, .75f);
            }
            if (juice != null) juice.HitStop(.04f);
            Destroy(item.visual);
            item.visual = null;
            item.binned = true;
        }
    }
}
