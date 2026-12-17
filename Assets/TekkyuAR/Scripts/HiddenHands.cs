using System.Collections.Generic;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Interactors.Visuals;

namespace TekkyuAR
{
    /// <summary>
    /// Hides the rig's virtual hands: on see-through glasses the real hands are already there, and the
    /// drawn ones only cover them and the box. A hand's pointing ray shows only while it is on the panel,
    /// where it is needed to pick a button.
    /// </summary>
    public sealed class HiddenHands : MonoBehaviour
    {
        const float RescanSeconds = 1f; // the rig turns its hand objects on and off as hands come and go

        sealed class Ray
        {
            public NearFarInteractor nearFar;
            public XRRayInteractor ray;
            public Behaviour[] drivers;
            public LineRenderer[] lines;
            public bool? shown; // unknown until first set: a rescan must not trust the old state
        }

        readonly List<Ray> rays = new List<Ray>();
        XROrigin origin;
        float nextScan;

        void LateUpdate()
        {
            if (Time.unscaledTime >= nextScan)
            {
                nextScan = Time.unscaledTime + RescanSeconds;
                if (origin == null) origin = FindAnyObjectByType<XROrigin>();
                if (origin != null) Scan(origin.transform);
            }
            foreach (var ray in rays) Show(ray, OnPanel(ray));
        }

        void Scan(Transform rig)
        {
            foreach (var mesh in rig.GetComponentsInChildren<Renderer>(true))
                if (mesh is SkinnedMeshRenderer || mesh is MeshRenderer) mesh.enabled = false;

            rays.Clear();
            foreach (var nearFar in rig.GetComponentsInChildren<NearFarInteractor>(true))
                rays.Add(Collect(new Ray { nearFar = nearFar }, nearFar.transform));
            foreach (var ray in rig.GetComponentsInChildren<XRRayInteractor>(true))
                rays.Add(Collect(new Ray { ray = ray }, ray.transform));
        }

        static Ray Collect(Ray ray, Transform root)
        {
            var drivers = new List<Behaviour>();
            drivers.AddRange(root.GetComponentsInChildren<CurveVisualController>(true));
            drivers.AddRange(root.GetComponentsInChildren<XRInteractorLineVisual>(true));
            ray.drivers = drivers.ToArray();
            ray.lines = root.GetComponentsInChildren<LineRenderer>(true);
            return ray;
        }

        static bool OnPanel(Ray ray)
        {
            RaycastResult hit = default;
            var found = ray.nearFar != null ? ray.nearFar.isActiveAndEnabled && ray.nearFar.TryGetCurrentUIRaycastResult(out hit)
                : ray.ray != null && ray.ray.isActiveAndEnabled && ray.ray.TryGetCurrentUIRaycastResult(out hit);
            return found && hit.isValid;
        }

        static void Show(Ray ray, bool show)
        {
            if (ray.shown == show) return;
            ray.shown = show;
            // The drivers switch their line on every frame: turn them off along with it
            foreach (var driver in ray.drivers) if (driver != null) driver.enabled = show;
            foreach (var line in ray.lines) if (line != null) line.enabled = show;
        }
    }
}
