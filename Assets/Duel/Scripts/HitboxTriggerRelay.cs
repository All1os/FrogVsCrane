using UnityEngine;

namespace DuelPrep
{
    /// <summary>
    /// Counts trigger contacts. Damage is decided by ArenaPhysics2D.
    /// Own file: Unity saves a script in a scene only if the file name matches the class.
    /// </summary>
    public class HitboxTriggerRelay : MonoBehaviour
    {
        public ArenaPhysics2D physicsSync;
        public Team team;

        void OnTriggerEnter2D(Collider2D other)
        {
            if (!physicsSync || !other || other.isTrigger) return;
            physicsSync.NotifyTriggerHit();
        }
    }
}
