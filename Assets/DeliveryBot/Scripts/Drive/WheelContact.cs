using UnityEngine;

namespace DeliveryBot.Drive
{
    /// <summary>
    /// Wheel contact shape. The URDF importer gives each wheel a convex mesh hull of its cylinder; PhysX simplifies
    /// the hull to a polygon, and the wheels ride up on its facets as speed rises (the centre 2 mm higher at 1 m/s),
    /// so the encoders under-read by up to 4 %. A sphere of the wheel radius rolls exactly round (within 0.1 %,
    /// .forge/sessions/81-wheel-underread/research.md).
    /// </summary>
    public static class WheelContact
    {
        /// <summary>
        /// Sphere that matches a cylinder collider's rim, in the collider object's local space.
        /// <paramref name="boundsCenter"/> and <paramref name="boundsExtents"/> are the mesh's local bounds,
        /// <paramref name="lossyScale"/> the collider object's world scale. The rim radius is the largest scaled
        /// extent (the cylinder axis has the smallest). Returns the local radius; <paramref name="worldRadius"/> is
        /// the same in metres. A SphereCollider scales its radius by the largest absolute scale axis.
        /// </summary>
        public static float SphereRadius(Vector3 boundsExtents, Vector3 lossyScale, out float worldRadius)
        {
            Vector3 s = new Vector3(Mathf.Abs(lossyScale.x), Mathf.Abs(lossyScale.y), Mathf.Abs(lossyScale.z));
            worldRadius = Mathf.Max(boundsExtents.x * s.x, Mathf.Max(boundsExtents.y * s.y, boundsExtents.z * s.z));
            float maxScale = Mathf.Max(s.x, Mathf.Max(s.y, s.z));
            return maxScale > 0f ? worldRadius / maxScale : 0f;
        }
    }
}
