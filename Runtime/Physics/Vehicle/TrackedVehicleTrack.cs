using System;
using UnityEngine;

namespace Jolt.Physics
{
    /// <summary>
    /// One track of a <see cref="TrackedVehiclePhysicsConstraint"/>. It lists the wheels that run inside the track and
    /// the driven wheel that the engine turns. All wheels of a track spin at the same speed.
    /// </summary>
    [AddComponentMenu("Jolt/Vehicles/Tracked Vehicle - Track")]
    [JoltDocs("struct_vehicle_track_settings.html")]
    [JoltSource("Physics/Vehicle/TrackedVehicleController.h")]
    [JoltWraps("VehicleTrack", "VehicleTrackSettings")]
    [HelpURL(JoltDocumentation.ComponentsUrl + "TrackedVehicleTrack.html")]
    public class TrackedVehicleTrack : MonoBehaviour
    {
        #region Fields

        [SerializeField, Tooltip("The driven wheel of this track. The engine torque turns this wheel.")]
        private TrackedVehicleWheel drivenWheel;

        [SerializeField, Tooltip("All wheels that run inside this track. The driven wheel must be in this list too.")]
        private TrackedVehicleWheel[] wheels;

        [SerializeField, Tooltip("Rotational inertia of the track in kg m^2.")]
        private float inertia = 10f;

        [SerializeField, Tooltip("Angular damping applied to the track.")]
        private float angularDamping = 0.5f;

        [SerializeField, Tooltip("Maximum braking torque applied to the track in Nm.")]
        private float maxBrakeTorque = 15000f;

        [SerializeField, Tooltip("Differential ratio between drive shaft and track wheels.")]
        private float differentialRatio = 6f;

        private TrackedVehiclePhysicsConstraint _vehicle;
        private TrackSide _side;

        #endregion

        #region Properties

        /// <summary>The wheels that share this track, including the driven wheel.</summary>
        public TrackedVehicleWheel[] Wheels => wheels;

        /// <summary>The native Jolt track, or null while the vehicle is not built.</summary>
        public unsafe VehicleTrack* Track => _vehicle ? _vehicle.GetTrack(_side) : null;

        /// <summary>
        /// Angular velocity of the driven wheel, will determine the speed of the entire track
        /// </summary>
        public unsafe float AngularVelocity
        {
            get { VehicleTrack* track = Track; return track == null ? 0f : track->GetAngularVelocity(); }
            set
            {
                if (Track != null)
                    Track->SetAngularVelocity(value);
            }
        }

        #endregion

        /// <summary>
        /// Called by the vehicle while it is built. Copies the driven wheel, inertia, damping, brake torque, differential
        /// ratio and wheel indices into the native track settings. Wheels that have no index yet are written as index 0.
        /// </summary>
        public unsafe void ApplyToTrackSettings(VehicleTrackSettings* settings)
        {
            settings->DrivenWheel = (uint)drivenWheel.WheelIndex;
            settings->Inertia = inertia;
            settings->AngularDamping = angularDamping;
            settings->MaxBrakeTorque = maxBrakeTorque;
            settings->DifferentialRatio = differentialRatio;

            uint[] wheelIndices = new uint[wheels.Length];
            for (int i = 0; i < wheels.Length; i++)
            {
                TrackedVehicleWheel wheel = wheels[i];
                if (!wheel || !wheel.IsValid)
                    continue;

                wheelIndices[i] = (uint)wheel.WheelIndex;
            }

            settings->SetWheels(wheelIndices);
        }

        /// <summary>Called by the vehicle once it is built, so <see cref="Track"/> can find the native track for this side.</summary>
        public void OnPostSetup(TrackedVehiclePhysicsConstraint vehicle, TrackSide side)
        {
            // The vehicle binds the native wheels itself.
            _vehicle = vehicle;
            _side = side;
        }
    }
}
