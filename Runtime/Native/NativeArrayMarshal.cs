using System;

namespace Jolt.Physics
{
    /// <summary>
    /// Helpers for marshaling native pointer arrays into managed arrays.
    /// Jolt's Array&lt;T&gt; parameters and return values surface as raw T* pointers in our generated
    /// native bindings. Without a paired count callback the wrapper cannot know how many elements
    /// to copy, so the default behavior is to return an empty managed array. To get real data, add a
    /// partial extension that overrides ToArrayOrEmpty&lt;T&gt; for the specific call site, or use
    /// ToArray&lt;T&gt; with a count once one is available.
    /// </summary>
    public static unsafe class NativeArrayMarshal
    {
        /// <summary>
        /// Placeholder for native arrays that come without a length. It always returns an empty array, because
        /// the element count cannot be known from the pointer alone.
        /// </summary>
        public static T[] ToArrayOrEmpty<T>(T* ptr) where T : unmanaged
        {
            if (ptr == null) return Array.Empty<T>();

            // The length is unknown without a paired count. Override per call site.
            return Array.Empty<T>();
        }

        /// <summary>
        /// Copies <paramref name="count"/> elements from a native buffer into a managed array. Used
        /// by generated out-array wrappers where the native bridge writes back both a <c>T**</c> and
        /// the resulting length through a paired <c>nuint*</c> parameter.
        /// </summary>
        public static T[] ToArrayOrEmpty<T>(T* ptr, nuint count) where T : unmanaged
        {
            if (ptr == null || count == 0) return Array.Empty<T>();

            T[] result = new T[count];
            for (nuint i = 0; i < count; i++)
            {
                result[i] = ptr[i];
            }

            return result;
        }

        /// <summary>
        /// Copies <paramref name="count"/> elements from a native buffer into a new managed array. Returns an empty
        /// array when the pointer is null or the count is zero or less.
        /// </summary>
        public static T[] ToArray<T>(T* ptr, int count) where T : unmanaged
        {
            if (ptr == null || count <= 0) return Array.Empty<T>();

            T[] result = new T[count];
            for (int i = 0; i < count; i++)
            {
                result[i] = ptr[i];
            }

            return result;
        }
    }
}