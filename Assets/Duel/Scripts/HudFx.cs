using UnityEngine;
using UnityEngine.UI;

namespace DuelPrep
{
    // Saved position and scale of a HUD element; effects return to it.
    struct HudBaseTransform
    {
        public RectTransform rt;
        public Vector2 basePos;
        public Vector3 baseScale;
        public bool valid;

        public void Capture(RectTransform target)
        {
            rt = target;
            if (!rt)
            {
                valid = false;
                return;
            }
            basePos = rt.anchoredPosition;
            baseScale = rt.localScale;
            valid = true;
        }

        public void Restore()
        {
            if (!valid || !rt) return;
            rt.anchoredPosition = basePos;
            rt.localScale = baseScale;
        }

        public void ApplyPixelOffset(Vector2 offset)
        {
            if (!valid || !rt) return;
            rt.anchoredPosition = new Vector2(
                Mathf.Round(basePos.x + offset.x),
                Mathf.Round(basePos.y + offset.y));
        }

        // Scales around the visual centre even when the pivot is elsewhere.
        public void ApplyCenteredScale(float scale, bool keepInsideRightEdge = false)
        {
            if (!valid || !rt) return;
            rt.localScale = new Vector3(baseScale.x * scale, baseScale.y * scale, baseScale.z);

            Vector2 size = rt.rect.size;
            Vector2 piv = rt.pivot;
            float ox = -(scale - 1f) * baseScale.x * (0.5f - piv.x) * size.x;
            float oy = -(scale - 1f) * baseScale.y * (0.5f - piv.y) * size.y;
            if (keepInsideRightEdge && piv.x > 0.5f && basePos.x < 0f)
            {
                float maxRight = Mathf.Max(0f, -basePos.x - 4f);
                if (ox > maxRight) ox = maxRight;
            }
            rt.anchoredPosition = new Vector2(
                Mathf.Round(basePos.x + ox),
                Mathf.Round(basePos.y + oy));
        }
    }

    // Shake in whole pixels that fades out (unscaled time).
    struct HudShake
    {
        float timer;
        float duration;
        float amplitude;
        int hitCount;

        public bool IsActive => timer > 0f;

        public void Trigger(float amp, float dur)
        {
            amplitude = amp;
            duration = Mathf.Max(0.01f, dur);
            timer = duration;
            hitCount++;
        }

        public void Reset()
        {
            timer = 0f;
            duration = 0f;
            amplitude = 0f;
        }

        public Vector2 Step(float dt)
        {
            if (timer <= 0f) return Vector2.zero;
            float elapsed = duration - timer;
            float decay = timer / duration;
            float dir = (hitCount & 1) == 0 ? 1f : -1f;
            float ox = Mathf.Round(dir * Mathf.Cos(elapsed * 95f) * amplitude * decay);
            float oy = Mathf.Round(dir * Mathf.Sin(elapsed * 130f) * amplitude * 0.6f * decay);

            timer = Mathf.Max(0f, timer - dt);
            return timer > 0f ? new Vector2(ox, oy) : Vector2.zero;
        }
    }

    // Copy of a full pip that pops, shrinks and fades over the pip just lost.
    struct HudPipPop
    {
        const float PeakTime = 0.07f;

        public Image img;
        public RectTransform rt;
        public float elapsed;
        public float duration;
        public bool active;

        public void Start(Vector2 centerPos, Vector2 size, Sprite sprite, float dur)
        {
            if (!img || !rt) return;
            img.sprite = sprite;
            img.color = Color.white;
            rt.sizeDelta = size;
            rt.anchoredPosition = new Vector2(Mathf.Round(centerPos.x), Mathf.Round(centerPos.y));
            rt.localScale = Vector3.one;
            elapsed = 0f;
            duration = Mathf.Max(0.05f, dur);
            active = true;
            img.gameObject.SetActive(true);
        }

        public void Step(float dt)
        {
            if (!active) return;
            elapsed += dt;
            if (elapsed >= duration)
            {
                Clear();
                return;
            }
            if (elapsed < PeakTime)
            {
                float u = elapsed / PeakTime;
                float ease = 1f - (1f - u) * (1f - u);
                float sc = Mathf.Lerp(1f, 1.5f, ease);
                rt.localScale = new Vector3(sc, sc, 1f);
                img.color = Color.white;
            }
            else
            {
                float u = (elapsed - PeakTime) / Mathf.Max(0.01f, duration - PeakTime);
                float sc = Mathf.Lerp(1.5f, 0.2f, u * u);
                rt.localScale = new Vector3(sc, sc, 1f);
                img.color = new Color(1f, 1f, 1f, 1f - u);
            }
        }

        public void Clear()
        {
            active = false;
            elapsed = 0f;
            if (rt) rt.localScale = Vector3.one;
            if (img) img.gameObject.SetActive(false);
        }
    }

    // Small shard flying out of a broken pip.
    struct HudShard
    {
        public Image img;
        public RectTransform rt;
        public Vector2 pos;
        public Vector2 vel;
        public float elapsed;
        public float duration;
        public Color baseColor;
        public bool active;

        public void Start(Vector2 origin, Vector2 velocity, float life, Sprite sprite, Color color)
        {
            if (!img || !rt) return;
            img.sprite = sprite;
            baseColor = color;
            img.color = color;
            pos = origin;
            vel = velocity;
            elapsed = 0f;
            duration = Mathf.Max(0.05f, life);
            active = true;
            rt.anchoredPosition = new Vector2(Mathf.Round(pos.x), Mathf.Round(pos.y));
            rt.localScale = Vector3.one;
            img.gameObject.SetActive(true);
        }

        public void Step(float dt)
        {
            if (!active) return;
            elapsed += dt;
            if (elapsed >= duration)
            {
                Clear();
                return;
            }
            vel.y -= 160f * dt;
            pos += vel * dt;
            rt.anchoredPosition = new Vector2(Mathf.Round(pos.x), Mathf.Round(pos.y));
            float u = elapsed / duration;
            float sc = Mathf.Lerp(1f, 0.35f, u);
            rt.localScale = new Vector3(sc, sc, 1f);
            img.color = new Color(baseColor.r, baseColor.g, baseColor.b, 1f - u * u);
        }

        public void Clear()
        {
            active = false;
            elapsed = 0f;
            if (rt) rt.localScale = Vector3.one;
            if (img) img.gameObject.SetActive(false);
        }
    }

    // Helpers that create the effect objects.
    static class HudFxUtil
    {
        public static RectTransform CreateFxLayer(string name, Transform parent)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            return rt;
        }

        public static Image CreateCenteredImage(string name, Transform parent, Sprite sprite, Vector2 size, bool preserveAspect)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = size;
            var img = go.AddComponent<Image>();
            img.sprite = sprite;
            img.preserveAspect = preserveAspect;
            img.raycastTarget = false;
            return img;
        }

        public static Vector2 GetLocalCenter(RectTransform target, RectTransform relativeTo)
        {
            Vector3 world = target.TransformPoint(target.rect.center);
            Vector3 local = relativeTo.InverseTransformPoint(world);
            return new Vector2(Mathf.Round(local.x), Mathf.Round(local.y));
        }
    }
}
