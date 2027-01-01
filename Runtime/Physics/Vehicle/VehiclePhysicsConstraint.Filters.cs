namespace Jolt.Physics
{
    public abstract partial class VehiclePhysicsConstraint
    {
        private BodyFilter _wheelBodyFilter;
        private ObjectLayerMaskFilter _wheelLayerFilter;

        /// <summary>
        /// Applies the layer mask and the ignored bodies to every wheel cast. The chassis is always ignored, because
        /// Jolt only does that itself while no body filter is set.
        /// </summary>
        private void ApplyWheelCollisionFilters()
        {
            if (_collisionTesters == null)
                return;

            bool useLayerFilter = !wheelCollisionMask.IsEverything;
            if (useLayerFilter)
            {
                ulong nativeMask = wheelCollisionMask;
                if (_wheelLayerFilter == null)
                    _wheelLayerFilter = ObjectLayerMaskFilter.Create(nativeMask);
                else
                    _wheelLayerFilter.Mask = nativeMask;
            }

            bool useBodyFilter = false;
            for (int i = 0; i < ignoredBodies?.Length; i++)
            {
                if (ignoredBodies[i] && ignoredBodies[i].IsValid)
                {
                    useBodyFilter = true;
                    break;
                }
            }

            if (useBodyFilter)
            {
                _wheelBodyFilter ??= IgnoreMultipleBodiesFilter.Create();
                IgnoreMultipleBodiesFilter.Clear(_wheelBodyFilter);
                IgnoreMultipleBodiesFilter.IgnoreBody(_wheelBodyFilter, chassis.BodyID);
                foreach (PhysicsBody body in ignoredBodies)
                {
                    if (body && body.IsValid)
                        IgnoreMultipleBodiesFilter.IgnoreBody(_wheelBodyFilter, body.BodyID);
                }
            }

            foreach (VehicleCollisionTester tester in _collisionTesters)
            {
                tester.SetObjectLayerFilter(useLayerFilter ? _wheelLayerFilter : null);
                tester.SetBodyFilter(useBodyFilter ? _wheelBodyFilter : null);
            }
        }

        private static void ClearWheelCollisionFilters(VehicleCollisionTester tester)
        {
            tester.SetObjectLayerFilter(null);
            tester.SetBodyFilter(null);
        }

        private void DestroyWheelCollisionFilters()
        {
            _wheelBodyFilter?.Dispose();
            _wheelBodyFilter = null;
            _wheelLayerFilter?.Dispose();
            _wheelLayerFilter = null;
        }
    }
}
