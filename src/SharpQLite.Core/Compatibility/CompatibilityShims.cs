using System;
using System.Runtime.CompilerServices;

#if NETSTANDARD2_1
namespace System.Runtime.CompilerServices
{
    /// <summary>
    /// Compatibility shim for IsExternalInit in .NET Standard 2.1
    /// This attribute is required for init-only properties (record types)
    /// </summary>
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Property | AttributeTargets.Field, Inherited = false, AllowMultiple = false)]
    internal sealed class IsExternalInitAttribute : Attribute
    {
    }

    /// <summary>
    /// Compatibility shim for RequiredMemberAttribute in .NET Standard 2.1
    /// </summary>
    [AttributeUsage(AttributeTargets.Field | AttributeTargets.Property, Inherited = false, AllowMultiple = false)]
    internal sealed class RequiredMemberAttribute : Attribute
    {
    }

    /// <summary>
    /// Compatibility shim for CompilerFeatureRequiredAttribute in .NET Standard 2.1
    /// </summary>
    [AttributeUsage(AttributeTargets.All, Inherited = false, AllowMultiple = true)]
    internal sealed class CompilerFeatureRequiredAttribute : Attribute
    {
        public CompilerFeatureRequiredAttribute(string featureName)
        {
            FeatureName = featureName;
        }

        public string FeatureName { get; }
    }

    /// <summary>
    /// Compatibility shim for MethodImplOptions.AggressiveOptimization in .NET Standard 2.1
    /// </summary>
    [Flags]
    internal enum MethodImplOptions
    {
        Unmanaged = 0x0004,
        ForwardRef = 0x0010,
        PreserveSig = 0x0080,
        InternalCall = 0x1000,
        AggressiveInlining = 0x0200,
        AggressiveOptimization = 0x0100
    }
}
#endif

namespace SharpQLite.Compatibility
{
    /// <summary>
    /// Compatibility utilities for cross-framework support
    /// </summary>
    internal static class CompatibilityHelpers
    {
        /// <summary>
        /// Determines if the current runtime supports init-only properties
        /// </summary>
        public static bool SupportsInitOnlyProperties =>
#if NET5_0_OR_GREATER
            true;
#else
            false;
#endif

        /// <summary>
        /// Creates a copy of an object with updated property value
        /// For .NET Standard 2.1 where init-only properties aren't available
        /// </summary>
        public static T WithProperty<T, TProperty>(T source, Func<T, TProperty> getter, TProperty newValue, Func<T, TProperty, T> factory)
        {
            if (getter == null) throw new ArgumentNullException(nameof(getter));
            if (factory == null) throw new ArgumentNullException(nameof(factory));

            if (source == null)
                throw new ArgumentNullException(nameof(source));

            var currentValue = getter(source);
            if (Equals(currentValue, newValue))
                return source;

            return factory(source, newValue);
        }

        /// <summary>
        /// Creates a copy of an object with updated property value (simplified overload)
        /// </summary>
        public static T WithProperty<T, TProperty>(T source, TProperty newValue, Func<T, TProperty, T> factory)
        {
            if (factory == null) throw new ArgumentNullException(nameof(factory));

            if (source == null)
                throw new ArgumentNullException(nameof(source));

            return factory(source, newValue);
        }
    }

    /// <summary>
    /// Attribute to mark properties as init-only for documentation purposes
    /// in .NET Standard 2.1 where the actual init keyword isn't available
    /// </summary>
    [AttributeUsage(AttributeTargets.Property, Inherited = false, AllowMultiple = false)]
    internal sealed class InitOnlyAttribute : Attribute
    {
    }
}