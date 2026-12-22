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
    //  rides into the head hops back a little (a small arc, no growth, no flight to the screen) and then drops
    //  off the front of the belt. Knocking an item off counts as letting it pass (no combo penalty).
    // ======================================================================================
    public sealed partial class ArcadeGame
    {
        private const float KnockSeconds = .7f;    // hop time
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

            // a small hop: it bounces back from the head (the belt carries items towards the hammer, so back = away from it),
            // rises a little, then really falls: gravity pulls it off the belt, past the desk and out of the bottom of the screen.
            // knockEnd is used as its velocity, knockT as the time since the hit.
            item.knockStart = item.visual.transform.position;
            item.knockEnd = new Vector3(Random.Range(1.3f, 2.0f), Random.Range(4.2f, 4.8f), -Random.Range(5f, 7f));
            item.fallSpin = new Vector3(Random.Range(-260f, 260f), Random.Range(-260f, 260f), Random.Range(-320f, 320f));

            PlaySfx(ArcadeAudio.Id.Weak, .7f);
            if (juice != null) juice.Dust(item.knockStart + Vector3.up * .4f, new Color(.85f, .85f, .8f, .7f));
        }

        private const float KnockGravity = 15f;

        private void UpdateKnock(MovingItem item)
        {
            if (item.visual == null) { item.binned = true; return; }
            float dt = Time.deltaTime;
            item.knockT += dt;
            Transform tr = item.visual.transform;
            Vector3 v = item.knockEnd;
            v.y -= KnockGravity * dt;
            item.knockEnd = v;
            Vector3 p = tr.position + v * dt;
            // it comes towards the player a little (orthographic camera: fake it with a slight scale-up)
            tr.position = p;
            tr.localScale = item.baseScale * (1f + .35f * Mathf.Clamp01(item.knockT / 1.2f));
            tr.Rotate(item.fallSpin * dt, Space.World);
            Camera c = cam != null ? cam : Camera.main;
            bool offScreen = c != null && c.WorldToViewportPoint(p).y < -.25f;
            if (offScreen || item.knockT > 3f) KnockImpact(item);
        }

        private void KnockImpact(MovingItem item)
        {
            Destroy(item.visual);
            item.visual = null;
            item.binned = true;
        }
    }
}
