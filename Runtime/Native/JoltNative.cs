#nullable enable
using System;
using System.Runtime.InteropServices;

namespace Jolt.Physics
{
    /// <summary>
    /// Low-level entry points into the native Jolt library, plus hooks for Jolt's trace output and assert failures.
    /// Most users never call this directly. <see cref="Jolt"/> installs the handlers for you.
    /// </summary>
    public static unsafe partial class JoltNative
    {
        // Release Jolt is used everywhere, the Editor and Development builds included, because the
        // unoptimized debug build is many times slower. Define JOLT_NATIVE_DEBUG to load the debug
        // library, which has asserts on and can be debugged with its .pdb. iOS-family players link
        // the library statically, so symbols resolve from the main executable.
        #if (UNITY_IOS || UNITY_TVOS || UNITY_VISIONOS) && !UNITY_EDITOR
            /// <summary>Name of the native Jolt library that every P/Invoke in this package loads.</summary>
            public const string Library = "__Internal";
        #elif JOLT_DOUBLE_PRECISION
            #if JOLT_NATIVE_DEBUG
            /// <summary>Name of the native Jolt library that every P/Invoke in this package loads.</summary>
            public const string Library = "joltc_doubled";
            #else
            /// <summary>Name of the native Jolt library that every P/Invoke in this package loads.</summary>
            public const string Library = "joltc_double";
            #endif
        #else
            #if JOLT_NATIVE_DEBUG
            /// <summary>Name of the native Jolt library that every P/Invoke in this package loads.</summary>
            public const string Library = "joltcd";
            #else
            /// <summary>Name of the native Jolt library that every P/Invoke in this package loads.</summary>
            public const string Library = "joltc";
            #endif
        #endif

        #region Trace

        // Keep the managed thunk alive for as long as the native side may call it.
        private static TraceProc? _traceThunk;
        private static Action<string>? _traceManaged;

        /// <summary>
        /// Routes Jolt's trace messages to <paramref name="handler"/>, for example Debug.Log. Pass null to stop
        /// receiving them. Messages longer than 1023 characters are cut off.
        /// </summary>
        public static void SetTraceHandler(Action<string>? handler)
        {
            _traceManaged = handler;

            if (handler is null)
            {
                SetTraceProc(null!);
                _traceThunk = null;
                return;
            }

            _traceThunk ??= OnTraceNative;
            SetTraceProc(_traceThunk);
        }

        [AOT.MonoPInvokeCallback(typeof(TraceProc))]
        private static void OnTraceNative(byte* messageUtf8)
        {
            string msg = PtrToUtf8(messageUtf8);
            _traceManaged?.Invoke(msg);
        }

        #endregion

        #region Assert

        // Keep the managed thunk alive for as long as the native side may call it.
        private static AssertFailedProc? _assertThunk;

        private static Func<string, string, string, uint, bool>? _assertManaged;

        /// <summary>
        /// Routes failed Jolt asserts to <paramref name="handler"/>. Asserts only exist in the debug library, so
        /// with the release library this does nothing. The handler gets the expression, the message, the source file
        /// and the line, and returns true to break into the native debugger. Pass null to remove it, which leaves
        /// Jolt's own assert behaviour in place.
        /// </summary>
        public static void SetAssertFailureHandler(Func<string, string, string, uint, bool>? handler)
        {
            _assertManaged = handler;

            if (handler is null)
            {
                SetAssertFailedProc(null!);
                _assertThunk = null;
                return;
            }

            _assertThunk ??= OnAssertFailureNative;
            SetAssertFailedProc(_assertThunk);
        }

        [AOT.MonoPInvokeCallback(typeof(AssertFailedProc))]
        private static bool OnAssertFailureNative(byte* expressionUtf8, byte* messageUtf8, byte* fileUtf8, uint line)
        {
            if (_assertManaged is null)
                return false;

            return _assertManaged(
                PtrToUtf8(expressionUtf8),
                PtrToUtf8(messageUtf8),
                PtrToUtf8(fileUtf8),
                line);
        }

        private static string PtrToUtf8(byte* ptr)
        {
            if (ptr == null)
                return string.Empty;

            return Marshal.PtrToStringUTF8((IntPtr)ptr) ?? string.Empty;
        }

        #endregion
    }
}
