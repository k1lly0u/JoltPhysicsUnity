/*#if JOLT_DOUBLE_PRECISION
using JoltRVec3 = Unity.Mathematics.double4;
#else
using JoltRVec3 = Unity.Mathematics.float4;
#endif

namespace Jolt.Physics
{
    public interface IBodyEvents
    {
        protected void OnBodyActivated(){}

        protected void OnBodyDeactivated(){}

        protected ValidateResult? OnContactValidate(PhysicsBodyPhysicsBody other, JoltRVec3 offset, CollideShapeResult collisionResult) => null;

        protected void OnContactAdded(PhysicsBody other, ContactManifold manifold, ref ContactSettings settings){}

        protected void OnContactPersisted(PhysicsBody other, ContactManifold manifold, ref ContactSettings settings){}

        protected void OnContactRemoved(Shape shape, PhysicsBody other, Shape otherShape){}
    }
}*/