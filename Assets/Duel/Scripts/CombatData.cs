using System;
using UnityEngine;

namespace DuelPrep
{
    /// <summary>Boss attacks.</summary>
    public enum BossMove
    {
        StringHigh,
        StringLow,
        High,
        Low,
        Dash,
        Slam,
        Uppercut,
        Teleport,
        Counter
    }

    [Serializable]
    public struct PixelBox
    {
        public float left, right, top, bottom;

        public PixelBox(float l, float r, float t, float b)
        {
            left = l; right = r; top = t; bottom = b;
        }

        public Rect ToWorldRect(Vector2 origin, float facing, float ppu = 32f)
        {
            float xMin = facing >= 0f ? origin.x + left / ppu : origin.x - right / ppu;
            float xMax = facing >= 0f ? origin.x + right / ppu : origin.x - left / ppu;
            float yMin = origin.y - bottom / ppu;
            float yMax = origin.y - top / ppu;
            return Rect.MinMaxRect(xMin, yMin, xMax, yMax);
        }
    }

    /// <summary>One attack: damage, duration, hitbox, knockback.</summary>
    [Serializable]
    public class AttackSpec
    {
        public string name;
        public float damage = 1f;
        public int durationFrames = 5;
        public int clashLevel = 1; // 0 = unclashable, 1 = normal clash, 2 = heavy clash (breaks 1)
        public bool canParry = true;
        public bool dodgeable = true;
        public float aggroDistancePx = 128f;
        public float knockbackCreatorX;
        public float knockbackCreatorY;
        public float knockbackTargetX;
        public float knockbackTargetY;
        public float clashKnockbackCreatorX = -6f;
        public float clashKnockbackCreatorY = 0f;
        public int hitstopFrames = 12;
        public float shakeX = 15f;
        public float shakeY = 15f;
        public float zoomTarget = 1f;
        public int zoomStallFrames = 0;
        public PixelBox hitboxPx;
    }

    /// <summary>Sprite frames + speed + loop.</summary>
    [Serializable]
    public class SpriteClip
    {
        public string name;
        public Sprite[] frames;
        public float speed = 1f; // frames per 60Hz game frame
        public bool loop = true;
    }
}
