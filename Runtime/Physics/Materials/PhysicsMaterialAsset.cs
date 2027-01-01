using UnityEngine;

namespace Jolt.Physics
{
    /// <summary>
    /// Surface properties of a shape, like Unity's PhysicsMaterial. Holds friction, bounciness and how both are
    /// combined with the surface it touches, see <see cref="JoltMaterialCombine"/>. Assign it to shapes. At runtime
    /// each asset owns one native <see cref="CustomPhysicsMaterial"/>, see <see cref="NativeMaterial"/>, and the contact
    /// listener applies the combine modes per contact pair. Values can be changed at runtime and take effect on the next step.
    /// <para><c>Jolt.Physics.PhysicsMaterial</c>, the generated binding of the native Jolt material, and
    /// <c>UnityEngine.PhysicsMaterial</c> share a name. A file with both <c>using UnityEngine;</c> and
    /// <c>using Jolt.Physics;</c> that writes plain <c>PhysicsMaterial</c> fails with the ambiguity error CS0104.
    /// Gameplay code normally only needs this asset type. When you do need the native one, write
    /// <c>Jolt.Physics.PhysicsMaterial</c> or add <c>using JoltMaterial = Jolt.Physics.PhysicsMaterial;</c>. Code inside
    /// <c>namespace Jolt.Physics</c> is not affected because the namespace's own type wins.</para>
    /// </summary>
    [CreateAssetMenu(fileName = "PhysicsMaterial", menuName = "Jolt/Physics Material", order = 1)]
    [HelpURL(JoltDocumentation.ComponentsUrl + "PhysicsMaterialAsset.html")]
    public class PhysicsMaterialAsset : ScriptableObject
    {
        [SerializeField, Tooltip("Unique identifier for this material. Used to find it by name and to derive its stable ID. Leave empty to use the asset name.")]
        private string uniqueName;

        [SerializeField, Tooltip("Colour used by the debug renderer for shapes with this material.")]
        private Color32 debugColor = new Color32(255, 0, 0, 255);

        [Header("Surface")]
        [SerializeField, Min(0f), Tooltip("Coefficient of friction. Jolt uses a single coefficient for static and dynamic friction. 0 is ice and about 1 is rubber.")]
        private float friction = 0.6f;

        [SerializeField, Range(0f, 1f), Tooltip("Bounciness, which is Jolt's restitution. 0 is no bounce and 1 bounces back with all of its speed.")]
        private float bounciness;

        [SerializeField, Tooltip("How the friction of two touching surfaces is combined. When the two surfaces use different modes the higher one wins, in the order Average, Minimum, Multiply, Maximum.")]
        private JoltMaterialCombine frictionCombine = JoltMaterialCombine.Average;

        [SerializeField, Tooltip("How the bounciness of two touching surfaces is combined. When the two surfaces use different modes the higher one wins, in the order Average, Minimum, Multiply, Maximum.")]
        private JoltMaterialCombine bounceCombine = JoltMaterialCombine.Average;

        #region Properties

        /// <summary>The unique name, or the asset name when none is set.</summary>
        public string UniqueName => string.IsNullOrEmpty(uniqueName) ? name : uniqueName;

        /// <summary>
        /// Stable 32-bit FNV-1a ID derived from <see cref="UniqueName"/>. Unlike <c>string.GetHashCode</c> it is
        /// the same on every runtime and platform, so it is safe to store. Used as the native material index.
        /// </summary>
        public int StableID => ComputeStableID(UniqueName);

        /// <summary>Colour the Jolt debug renderer uses for shapes with this material. Defaults to red.</summary>
        public Color32 DebugColor
        {
            get => debugColor;
            set
            {
                debugColor = value;
                PhysicsMaterialRegistry.Refresh(this);
            }
        }

        /// <summary>Coefficient of friction, clamped to 0 or more.</summary>
        public float Friction
        {
            get => friction;
            set
            {
                friction = Mathf.Max(0f, value);
                PhysicsMaterialRegistry.Refresh(this);
            }
        }

        /// <summary>Bounciness in [0, 1], Jolt's restitution.</summary>
        public float Bounciness
        {
            get => bounciness;
            set
            {
                bounciness = Mathf.Clamp01(value);
                PhysicsMaterialRegistry.Refresh(this);
            }
        }

        /// <summary>
        /// How the friction of two touching surfaces is combined, like PhysicsMaterial.frictionCombine. When the two
        /// surfaces use different modes the higher one wins, see <see cref="CombineModes"/>.
        /// </summary>
        public JoltMaterialCombine FrictionCombine
        {
            get => frictionCombine;
            set
            {
                frictionCombine = value;
                PhysicsMaterialRegistry.Refresh(this);
            }
        }

        /// <summary>
        /// How the bounciness of two touching surfaces is combined, like PhysicsMaterial.bounceCombine. When the two
        /// surfaces use different modes the higher one wins, see <see cref="CombineModes"/>.
        /// </summary>
        public JoltMaterialCombine BounceCombine
        {
            get => bounceCombine;
            set
            {
                bounceCombine = value;
                PhysicsMaterialRegistry.Refresh(this);
            }
        }

        /// <summary>
        /// The native material for this asset, created on first access while Jolt is running and null otherwise.
        /// Pass it to shape settings such as <c>ConvexShapeSettings.Material</c> or a mesh's material list. The
        /// registry owns it, so do not dispose it. It is released when Jolt shuts down.
        /// </summary>
        public CustomPhysicsMaterial NativeMaterial => PhysicsMaterialRegistry.GetOrCreate(this, markInUse: true);

        #endregion

        #region API

        /// <summary>Creates and registers the native material. Same as reading <see cref="NativeMaterial"/>.</summary>
        public void Create() => _ = NativeMaterial;

        /// <summary>Combines two values with the given mode.</summary>
        public static float Combine(float a, float b, JoltMaterialCombine mode)
        {
            switch (mode)
            {
                case JoltMaterialCombine.Minimum: return Mathf.Min(a, b);
                case JoltMaterialCombine.Multiply: return a * b;
                case JoltMaterialCombine.Maximum: return Mathf.Max(a, b);
                default: return (a + b) * 0.5f;
            }
        }

        /// <summary>The mode used when two surfaces with these modes touch. The higher priority wins.</summary>
        public static JoltMaterialCombine CombineModes(JoltMaterialCombine a, JoltMaterialCombine b)
            => a > b ? a : b;

        /// <summary>FNV-1a hash of the UTF-16 code units of <paramref name="value"/>, stable across runtimes.</summary>
        public static int ComputeStableID(string value)
        {
            unchecked
            {
                uint hash = 2166136261u;
                if (value != null)
                {
                    foreach (char c in value)
                    {
                        hash ^= (byte)c;
                        hash *= 16777619u;
                        hash ^= (byte)(c >> 8);
                        hash *= 16777619u;
                    }
                }

                return (int)hash;
            }
        }

        #endregion

        #region Unity

        private void OnValidate()
        {
            friction = Mathf.Max(0f, friction);
            bounciness = Mathf.Clamp01(bounciness);

            // Inspector edits in play mode apply to running contacts on the next step.
            PhysicsMaterialRegistry.Refresh(this);
        }

        #endregion
    }
}
