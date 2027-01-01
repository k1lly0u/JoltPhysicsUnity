namespace Jolt.Physics
{
    // Implement these on any MonoBehaviour on a body's GameObject or on a shape's GameObject to receive
    // contact callbacks on the main thread after each physics step, like Unity's OnCollisionEnter and OnTriggerEnter.
    //
    // Instead of an interface, a script can declare a method with the same name. It is found once per type
    // and cached, like Unity messages. These signatures work.
    //   void OnJoltCollisionEnter(JoltCollision collision)   or   void OnJoltCollisionEnter()
    //   void OnJoltTriggerEnter(PhysicsShape other)           or   (JoltCollision other)   or   ()
    // The interfaces are the IL2CPP-safe choice. With high managed stripping, mark message methods [Preserve].
    //
    // The three routes cost about the same, so pick the one that reads best. Message methods are not sent with
    // SendMessage. They are bound to a delegate once per script, so a call is a delegate call. In an IL2CPP release
    // build reaching the method adds about 4 ns for a C# event from JoltContactEvents.For, 7 ns for a message method
    // and 9 ns for an interface, on top of roughly 55 ns of fixed work per delivered callback.
    //
    // Like Unity, callbacks are also sent to disabled scripts. The JoltCollision passed in is reused after the
    // call returns unless JoltContactEvents.ReuseCollisionObjects is off. Call Clone() to keep it.

    /// <summary>Receives <c>OnJoltCollisionEnter</c> when this object starts touching another solid object.</summary>
    public interface IJoltCollisionEnterHandler
    {
        void OnJoltCollisionEnter(JoltCollision collision);
    }

    /// <summary>Receives <c>OnJoltCollisionStay</c> once per physics step per touching body pair.</summary>
    public interface IJoltCollisionStayHandler
    {
        void OnJoltCollisionStay(JoltCollision collision);
    }

    /// <summary>Receives <c>OnJoltCollisionExit</c> when this object stops touching another solid object.</summary>
    public interface IJoltCollisionExitHandler
    {
        void OnJoltCollisionExit(JoltCollision collision);
    }

    /// <summary>Receives <c>OnJoltTriggerEnter</c> when a sensor or trigger contact starts. <c>other.collider</c> is the other shape.</summary>
    public interface IJoltTriggerEnterHandler
    {
        void OnJoltTriggerEnter(JoltCollision other);
    }

    /// <summary>Receives <c>OnJoltTriggerStay</c> once per physics step per overlapping body pair.</summary>
    public interface IJoltTriggerStayHandler
    {
        void OnJoltTriggerStay(JoltCollision other);
    }

    /// <summary>Receives <c>OnJoltTriggerExit</c> when a sensor or trigger contact ends.</summary>
    public interface IJoltTriggerExitHandler
    {
        void OnJoltTriggerExit(JoltCollision other);
    }
}
