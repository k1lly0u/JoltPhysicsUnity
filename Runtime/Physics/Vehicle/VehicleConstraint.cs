using System;

namespace Jolt.Physics
{
    /// <summary>
    /// Hand-written extensions to the generated <see cref="VehicleConstraint"/> wrapper.
    /// </summary>
    public unsafe partial class VehicleConstraint
    {
        /// <summary>
        /// Returns the constraint's runtime controller wrapped as its concrete type <typeparamref name="T"/>.
        /// <para>
        /// The generated <see cref="GetController"/> always produces a base <see cref="VehicleController"/>
        /// because the native controller pointer is opaque and carries no type information. Down-casting
        /// that base wrapper to, for example, <see cref="WheeledVehicleController"/> throws
        /// <see cref="InvalidCastException"/>. A vehicle knows its controller's concrete type from the
        /// <see cref="VehicleControllerSettings"/> it was built with, so it can request the correctly typed
        /// wrapper directly. Going through <see cref="NativeHandleCache"/> with the typed factory makes sure the
        /// controller handle is only ever wrapped once, as <typeparamref name="T"/>.
        /// </para>
        /// </summary>
        public T GetController<T>(Func<IntPtr, T> factory) where T : VehicleController
        {
            return NativeHandleCache.FromHandle<T>(Native_GetController(this), factory);
        }

        /// <summary>
        /// Returns wheel <paramref name="index"/> wrapped as its concrete type <typeparamref name="T"/>, which is
        /// <see cref="WheelWV"/> or <see cref="WheelTV"/>. The generated <see cref="GetWheel"/> only produces the
        /// base <see cref="Wheel"/>, so a cast to the derived wrapper fails. The wheel is owned by the constraint.
        /// </summary>
        public T GetWheel<T>(uint index, Func<IntPtr, T> factory) where T : Wheel
        {
            return NativeHandleCache.FromHandle<T>(Native_GetWheel(this, index), factory);
        }
    }
}
