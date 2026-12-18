using System;
using System.Collections.Generic;
using UnityEngine;

namespace TekkyuAR
{
    /// <summary>
    /// What the physics ball touches. It keeps the contact normals of the last physics step, so the
    /// simulation knows what the ball rests on, and reports real hits: a wall met at speed, not the
    /// contacts a ball resting against a wall makes again and again while the hand trembles.
    /// Speeds are in metres per second at the real scale; the physics copy measures in cells.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public sealed class BallContacts : MonoBehaviour
    {
        public const float MinHitSpeed = 0.05f;   // m/s into the wall: slower touches are silent
        public const float MinHitInterval = 0.09f; // s: one wall struck once, not once per contact point

        readonly List<Vector3> normals = new List<Vector3>();
        float metresPerCell = 0.03f;
        float lastHitTime = -1f;

        /// <summary>A wall was struck: the contact point and the normal out of the wall in the physics copy, and the speed into it in m/s.</summary>
        public event Action<Vector3, Vector3, float> Hit;

        /// <summary>Normals (out of the walls) of the contacts of the last physics step.</summary>
        public IReadOnlyList<Vector3> Normals => normals;

        public bool IsTouching => normals.Count > 0;

        public void Init(float metresPerCell) => this.metresPerCell = metresPerCell;

        /// <summary>Called by the simulation once it has read the contacts, before the next physics step fills them again.</summary>
        public void ClearContacts() => normals.Clear();

        void OnCollisionEnter(Collision collision)
        {
            Collect(collision);
            if (collision.contactCount == 0) return;
            var contact = collision.GetContact(0);
            // Only the speed into the wall makes a sound: a ball rolling along a wall is not hitting it
            var speed = Mathf.Abs(Vector3.Dot(collision.relativeVelocity, contact.normal)) * metresPerCell;
            if (!IsHit(speed, Time.time - lastHitTime)) return;
            lastHitTime = Time.time;
            Hit?.Invoke(contact.point, contact.normal, speed);
        }

        void OnCollisionStay(Collision collision) => Collect(collision);

        void Collect(Collision collision)
        {
            for (var i = 0; i < collision.contactCount; i++) normals.Add(collision.GetContact(i).normal);
        }

        public static bool IsHit(float speedIntoWall, float sinceLastHit) =>
            speedIntoWall >= MinHitSpeed && sinceLastHit >= MinHitInterval;
    }
}
