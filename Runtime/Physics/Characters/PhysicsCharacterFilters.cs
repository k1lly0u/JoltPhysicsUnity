namespace Jolt.Physics.Characters
{
    /// <summary>
    /// Shared <see cref="BodyFilter"/> and <see cref="ShapeFilter"/> that accept everything, backed by managed
    /// <see cref="BodyFilterEvents"/> and <see cref="ShapeFilterEvents"/> with no handlers. Characters pass null
    /// filters by default, which Jolt treats the same way without calling into C#. Use these as a starting point
    /// when you need a managed filter object, for example for <see cref="PhysicsCharacterVirtual.BodyFilterOverride"/>.
    ///
    /// <para>
    /// The cached instances are cleared on <see cref="Jolt.OnShutdown"/> so stale native handles are not handed out
    /// after Jolt shuts down and initializes again, as in play sessions without domain reload or an editor restart.
    /// </para>
    /// </summary>
    public static class PhysicsCharacterFilters
    {
        private static BodyFilterEvents _bodyEvents;
        private static ShapeFilterEvents _shapeEvents;
        private static BodyFilter _bodyFilter;
        private static ShapeFilter _shapeFilter;

        // Subscribe exactly once per AppDomain. Static constructors run lazily on first member access.
        static PhysicsCharacterFilters()
        {
            Jolt.OnShutdown += Clear;
        }

        /// <summary>A shared body filter that accepts every body. Created on first use and again after Jolt restarts.</summary>
        public static BodyFilter DefaultBodyFilter
        {
            get
            {
                if (_bodyFilter == null || _bodyFilter.IsNull)
                {
                    _bodyEvents ??= new BodyFilterEvents();
                    // The events object owns the native filter. The wrapper only borrows it.
                    _bodyFilter = new BodyFilter(_bodyEvents.Handle, ownsHandle: false);
                }

                return _bodyFilter;
            }
        }

        /// <summary>A shared shape filter that accepts every shape. Created on first use and again after Jolt restarts.</summary>
        public static ShapeFilter DefaultShapeFilter
        {
            get
            {
                if (_shapeFilter == null || _shapeFilter.IsNull)
                {
                    _shapeEvents ??= new ShapeFilterEvents();
                    _shapeFilter = new ShapeFilter(_shapeEvents.Handle, ownsHandle: false);
                }

                return _shapeFilter;
            }
        }

        /// <summary>
        /// Releases the cached filters so the next access re-creates them. Wired to <see cref="Jolt.OnShutdown"/>.
        /// </summary>
        public static void Clear()
        {
            _bodyFilter = null;
            _shapeFilter = null;
            _bodyEvents?.Dispose();
            _shapeEvents?.Dispose();
            _bodyEvents = null;
            _shapeEvents = null;
        }
    }
}
