// -----------------------------------------------------------------------------
//  CS16Importer - BSPColliderBuilder.cs
//  Attaches collision to the imported geometry. Runtime-safe.
// -----------------------------------------------------------------------------
using UnityEngine;

namespace CS16Importer
{
    public static class BSPColliderBuilder
    {
        /// <summary>
        /// Adds a static (non convex) MeshCollider built from the model's solid surfaces.
        /// Returns null when the model has no solid geometry.
        /// </summary>
        public static MeshCollider AddSolidCollider(GameObject target, BspBuiltModel model, BspLog log = null)
        {
            if (target == null || model == null || model.CollisionMesh == null) return null;
            if (model.CollisionMesh.vertexCount < 3) return null;

            var mc = target.AddComponent<MeshCollider>();
            mc.sharedMesh = model.CollisionMesh;
            mc.convex = false;
            mc.isTrigger = false;
            return mc;
        }

        /// <summary>
        /// Adds a trigger volume. GoldSrc trigger brushes are almost always axis aligned
        /// boxes, so a BoxCollider reproduces them exactly and never fails to cook.
        /// Set <paramref name="useConvexMesh"/> for angled or oddly shaped triggers.
        /// </summary>
        public static Collider AddTriggerVolume(GameObject target, BspBuiltModel model,
                                                bool useConvexMesh = false, BspLog log = null)
        {
            if (target == null || model == null) return null;

            Mesh mesh = model.CollisionMesh != null ? model.CollisionMesh : model.VisualMesh;

            if (mesh == null || mesh.vertexCount < 3)
            {
                // Some trigger brushes are textured entirely with surfaces we discard.
                // Fall back to the model's own bounding box from the MODELS lump.
                var sb = model.SourceBounds;
                if (sb.size.sqrMagnitude <= 0f)
                {
                    log?.Warn($"Model {model.ModelIndex}: trigger volume has no usable geometry.");
                    return null;
                }
                var fallback = target.AddComponent<BoxCollider>();
                fallback.center = sb.center;
                fallback.size = Vector3.Max(sb.size, new Vector3(0.01f, 0.01f, 0.01f));
                fallback.isTrigger = true;
                return fallback;
            }

            if (useConvexMesh)
            {
                var mc = target.AddComponent<MeshCollider>();
                mc.sharedMesh = mesh;
                mc.convex = true;
                mc.isTrigger = true;
                return mc;
            }

            var bounds = mesh.bounds;
            var box = target.AddComponent<BoxCollider>();
            box.center = bounds.center;
            box.size = Vector3.Max(bounds.size, new Vector3(0.01f, 0.01f, 0.01f));
            box.isTrigger = true;
            return box;
        }

        /// <summary>
        /// A collider that blocks movement but is invisible (used for clip / sky brushes
        /// that were removed from the visual mesh but must stay solid).
        /// </summary>
        public static MeshCollider AddInvisibleCollider(GameObject parent, string name, Mesh mesh)
        {
            if (parent == null || mesh == null || mesh.vertexCount < 3) return null;

            var go = new GameObject(name);
            go.transform.SetParent(parent.transform, false);
            var mc = go.AddComponent<MeshCollider>();
            mc.sharedMesh = mesh;
            mc.convex = false;
            return mc;
        }
    }
}
